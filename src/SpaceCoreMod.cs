using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Xml.Serialization;
using GameHub.ModRuntime;
using HarmonyLib;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;

namespace GameHub.Stardew.SpaceCore;

public sealed class SpaceCoreConfig
{
    public bool ShowCustomSkillsPanel { get; set; } = true;
    public bool VerboseEventLogging { get; set; } = false;
}

internal sealed class CustomPropertyRegistration
{
    public Type DeclaringType { get; init; } = null!;
    public string Name { get; init; } = "";
    public Type PropertyType { get; init; } = null!;
    public MethodInfo Getter { get; init; } = null!;
    public MethodInfo Setter { get; init; } = null!;
}

public sealed class SpaceCoreMod : IGameHubMod
{
    private static SpaceCoreMod? _instance;

    private IGameHubHost _host = null!;
    private SpaceCoreConfig _config = new();
    private CustomSkillsManager _skills = null!;
    private Harmony? _harmony;

    private readonly List<Type> _serializerTypes = new();
    private readonly List<CustomPropertyRegistration> _customProperties = new();
    private readonly ConcurrentDictionary<string, List<Func<object>>> _assetLoaders = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, List<Action<object>>> _assetEditors = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, List<Action<object?>>> _namedEvents = new(StringComparer.OrdinalIgnoreCase);

    private SpaceCoreApiImpl _api = null!;

    public void Initialize(IGameHubHost host)
    {
        _instance = this;
        _host = host;
        ModI18n.Initialize(host.ModDirectory);
        _config = host.Config.Read<SpaceCoreConfig>();
        _skills = new CustomSkillsManager(host);
        _api = new SpaceCoreApiImpl(this);

        _skills.SkillLevelUp += (sender, args) =>
        {
            _api.RaiseSkillLevelUp(sender, args);
            DispatchNamedEvent("SkillLevelUp", args);
        };

        host.Registry.RegisterApi(_api);

        InstallHarmonyPatches();

        host.Events.AssetRequested += OnAssetRequested;
        host.Events.GameLaunched += OnGameLaunched;

        host.Console.RegisterCommand("spacecore_status", "Logs SpaceCore custom skills, serializer types, and hooks.", (_, _) =>
        {
            host.Log.Info($"SpaceCore status: {_skills.GetSkillIds().Length} custom skill(s), {_serializerTypes.Count} serializer type(s), {_assetLoaders.Count} asset loader(s), {_assetEditors.Count} asset editor(s).");
        });

        host.Log.Info($"SpaceCore (GameHub) v{host.ModVersion} initialized.");
    }

    public void Shutdown()
    {
        _harmony?.UnpatchAll("com.gamehub.stardew.spacecore");
        _instance = null;
    }

    private void OnGameLaunched(object? sender, GhGameLaunchedEventArgs e)
    {
        TryRegisterGmcm();
    }

    private void InstallHarmonyPatches()
    {
        _harmony = new Harmony("com.gamehub.stardew.spacecore");
        int patched = 0;

        patched += TryPatch(
            AccessTools.DeclaredMethod(typeof(GameLocation), "performAction",
                new[] { typeof(string[]), typeof(Farmer), typeof(xTile.Dimensions.Location) }),
            prefix: nameof(GameLocation_PerformAction_Prefix));

        patched += TryPatch(
            AccessTools.DeclaredMethod(typeof(Farmer), "doneEating", Type.EmptyTypes),
            prefix: nameof(Farmer_DoneEating_Prefix),
            postfix: nameof(Farmer_DoneEating_Postfix));

        patched += TryPatch(
            AccessTools.DeclaredMethod(typeof(NPC), "receiveGift",
                new[] { typeof(StardewValley.Object), typeof(Farmer), typeof(bool), typeof(float), typeof(bool) }),
            postfix: nameof(Npc_ReceiveGift_Postfix));

        patched += TryPatch(
            AccessTools.DeclaredMethod(typeof(SkillsPage), "draw", new[] { typeof(SpriteBatch) }),
            postfix: nameof(SkillsPage_Draw_Postfix));

        patched += TryPatch(
            AccessTools.DeclaredMethod(typeof(Game1), "InitializeSerializers", Type.EmptyTypes),
            postfix: nameof(Game1_InitializeSerializers_Postfix));

        _host.Log.Info($"SpaceCore installed {patched}/5 Harmony hooks.");
    }

    private int TryPatch(MethodBase? target, string? prefix = null, string? postfix = null)
    {
        if (target == null)
        {
            _host.Log.Warn($"SpaceCore Harmony target not found (prefix={prefix}, postfix={postfix}).");
            return 0;
        }
        try
        {
            var pre = prefix != null ? new HarmonyMethod(typeof(SpaceCoreMod), prefix) : null;
            var post = postfix != null ? new HarmonyMethod(typeof(SpaceCoreMod), postfix) : null;
            _harmony!.Patch(target, prefix: pre, postfix: post);
            return 1;
        }
        catch (Exception ex)
        {
            _host.Log.Error($"SpaceCore failed to patch {target.DeclaringType?.Name}.{target.Name}", ex);
            return 0;
        }
    }

    private static bool GameLocation_PerformAction_Prefix(
        GameLocation __instance,
        string[] action,
        Farmer who,
        xTile.Dimensions.Location tileLocation,
        ref bool __result)
    {
        var inst = _instance;
        if (inst == null || action == null || action.Length == 0)
            return true;

        var args = new SpaceActionEventArgs
        {
            Location = __instance,
            Farmer = who,
            Action = string.Join(' ', action),
            ActionArgs = action,
            TileX = tileLocation.X,
            TileY = tileLocation.Y
        };

        inst._api.RaiseActionActivated(__instance, args);
        inst.DispatchNamedEvent("ActionActivated", args);

        if (inst._config.VerboseEventLogging)
            inst._host.Log.Debug($"ActionActivated: '{args.Action}' at ({args.TileX},{args.TileY}) cancel={args.Cancel}");

        if (args.Cancel)
        {
            __result = true;
            return false;
        }
        return true;
    }

    private static void Farmer_DoneEating_Prefix(Farmer __instance, out Item? __state)
    {
        __state = __instance.itemToEat;
    }

    private static void Farmer_DoneEating_Postfix(Farmer __instance, Item? __state)
    {
        var inst = _instance;
        if (inst == null || __state == null) return;

        var args = new SpaceItemEatenEventArgs
        {
            Farmer = __instance,
            Item = __state
        };
        inst._api.RaiseItemEaten(__instance, args);
        inst.DispatchNamedEvent("ItemEaten", args);

        if (inst._config.VerboseEventLogging)
            inst._host.Log.Debug($"ItemEaten: {__instance.Name} ate {__state.Name}");
    }

    private static void Npc_ReceiveGift_Postfix(NPC __instance, StardewValley.Object o, Farmer giver)
    {
        var inst = _instance;
        if (inst == null) return;

        var args = new SpaceGiftEventArgs
        {
            Recipient = __instance,
            Giver = giver,
            Gift = o
        };
        inst._api.RaiseAfterGiftGiven(__instance, args);
        inst.DispatchNamedEvent("AfterGiftGiven", args);

        if (inst._config.VerboseEventLogging)
            inst._host.Log.Debug($"AfterGiftGiven: {giver?.Name} -> {__instance.Name} ({o?.Name})");
    }

    private static void SkillsPage_Draw_Postfix(SkillsPage __instance, SpriteBatch b)
    {
        var inst = _instance;
        if (inst == null || !inst._config.ShowCustomSkillsPanel) return;
        inst._skills.DrawSkillsOverlay(__instance, b);
    }

    private static void Game1_InitializeSerializers_Postfix()
    {
        var inst = _instance;
        if (inst == null || inst._serializerTypes.Count == 0) return;

        try
        {
            Type[] extra = inst._serializerTypes.Distinct().ToArray();
            SaveGame.serializer = new XmlSerializer(typeof(SaveGame), extra);
            SaveGame.farmerSerializer = new XmlSerializer(typeof(Farmer), extra);
            SaveGame.locationSerializer = new XmlSerializer(typeof(GameLocation), extra);
            inst._host.Log.Info($"SpaceCore extended SaveGame XmlSerializers with {extra.Length} custom type(s).");
        }
        catch (Exception ex)
        {
            inst._host.Log.Error("SpaceCore failed to rebuild extended XmlSerializers", ex);
        }
    }

    private void OnAssetRequested(object? sender, GhAssetRequestedEventArgs e)
    {
        string norm = GhAssetRequestedEventArgs.Normalize(e.AssetName);

        if (_assetLoaders.TryGetValue(norm, out var loaders) && loaders.Count > 0)
        {
            var last = loaders[loaders.Count - 1];
            e.LoadFrom(last, GhAssetLoadPriority.Medium);
        }

        if (_assetEditors.TryGetValue(norm, out var editors))
        {
            foreach (var ed in editors)
                e.Edit(ed, GhAssetEditPriority.Default);
        }
    }

    private void DispatchNamedEvent(string name, object? payload)
    {
        if (!_namedEvents.TryGetValue(name, out var list) || list.Count == 0)
            return;

        Action<object?>[] snapshot;
        lock (list) snapshot = list.ToArray();

        foreach (var cb in snapshot)
        {
            try { cb(payload); }
            catch (Exception ex) { _host.Log.Error($"SpaceCore named event '{name}' handler failed", ex); }
        }
    }

    private void TryRegisterGmcm()
    {
        var gmcm = _host.Registry.GetApi<IGmcmBridge>("com.gamehub.stardew.gmcm");
        if (gmcm == null) return;

        gmcm.Register(
            modId: _host.ModId,
            modName: _host.ModName,
            reset: () => _config = new SpaceCoreConfig(),
            save: () => _host.Config.Write(_config));

        gmcm.AddSectionTitle(_host.ModId, () => ModI18n.Get("gmcm.section", "SpaceCore Settings"));
        gmcm.AddBoolOption(
            _host.ModId,
            getValue: () => _config.ShowCustomSkillsPanel,
            setValue: v => _config.ShowCustomSkillsPanel = v,
            name: () => ModI18n.Get("gmcm.show_skills_panel.name", "Show Custom Skills Panel"),
            tooltip: () => ModI18n.Get("gmcm.show_skills_panel.tooltip", "Display registered SpaceCore custom skills next to the Skills page."));
        gmcm.AddBoolOption(
            _host.ModId,
            getValue: () => _config.VerboseEventLogging,
            setValue: v => _config.VerboseEventLogging = v,
            name: () => ModI18n.Get("gmcm.verbose_logging.name", "Verbose SpaceEvents Logging"),
            tooltip: () => ModI18n.Get("gmcm.verbose_logging.tooltip", "Log SpaceEvents (actions, gifts, eaten items) to gamehub_stardew_loader.log."));
    }

    private sealed class SpaceCoreApiImpl : ISpaceCoreApi
    {
        private readonly SpaceCoreMod _owner;
        public SpaceCoreApiImpl(SpaceCoreMod owner) => _owner = owner;

        public event EventHandler<SpaceActionEventArgs>? ActionActivated;
        public event EventHandler<SpaceItemEatenEventArgs>? ItemEaten;
        public event EventHandler<SpaceGiftEventArgs>? AfterGiftGiven;
        public event EventHandler<SpaceSkillLevelUpEventArgs>? SkillLevelUp;

        internal void RaiseActionActivated(object? s, SpaceActionEventArgs e) => ActionActivated?.Invoke(s, e);
        internal void RaiseItemEaten(object? s, SpaceItemEatenEventArgs e) => ItemEaten?.Invoke(s, e);
        internal void RaiseAfterGiftGiven(object? s, SpaceGiftEventArgs e) => AfterGiftGiven?.Invoke(s, e);
        internal void RaiseSkillLevelUp(object? s, SpaceSkillLevelUpEventArgs e) => SkillLevelUp?.Invoke(s, e);

        public void RegisterSkill(string id, string displayName, int[]? experienceCurve = null)
            => _owner._skills.RegisterSkill(id, displayName, experienceCurve);

        public string[] GetCustomSkills() => _owner._skills.GetSkillIds();

        public int GetExperienceForCustomSkill(Farmer farmer, string skillId)
            => _owner._skills.GetExperience(farmer, skillId);

        public int GetLevelForCustomSkill(Farmer farmer, string skillId)
            => _owner._skills.GetLevel(farmer, skillId);

        public void AddExperienceForCustomSkill(Farmer farmer, string skillId, int amount)
            => _owner._skills.AddExperience(farmer, skillId, amount);

        public void RegisterEventHandler(string eventName, Action<object?> callback)
        {
            if (string.IsNullOrWhiteSpace(eventName) || callback == null) return;
            var list = _owner._namedEvents.GetOrAdd(eventName.Trim(), _ => new List<Action<object?>>());
            lock (list) list.Add(callback);
        }

        public void RegisterSerializerType(Type type)
        {
            if (type == null) throw new ArgumentNullException(nameof(type));
            if (!_owner._serializerTypes.Contains(type))
            {
                _owner._serializerTypes.Add(type);
                _owner._host.Log.Info($"Registered custom serializer type: {type.FullName}");
            }
        }

        public IReadOnlyList<Type> GetRegisteredSerializerTypes() => _owner._serializerTypes.AsReadOnly();

        public void RegisterCustomProperty(Type declaringType, string name, Type propType, MethodInfo getter, MethodInfo setter)
        {
            _owner._customProperties.Add(new CustomPropertyRegistration
            {
                DeclaringType = declaringType,
                Name = name,
                PropertyType = propType,
                Getter = getter,
                Setter = setter
            });
            _owner._host.Log.Info($"Registered custom property {declaringType.Name}.{name} ({propType.Name})");
        }

        public void RegisterAssetLoader(string assetName, Func<object> loader)
        {
            string norm = GhAssetRequestedEventArgs.Normalize(assetName);
            var list = _owner._assetLoaders.GetOrAdd(norm, _ => new List<Func<object>>());
            lock (list) list.Add(loader);
            _owner._host.Content.InvalidateCache(norm);
        }

        public void RegisterAssetEditor(string assetName, Action<object> editor)
        {
            string norm = GhAssetRequestedEventArgs.Normalize(assetName);
            var list = _owner._assetEditors.GetOrAdd(norm, _ => new List<Action<object>>());
            lock (list) list.Add(editor);
            _owner._host.Content.InvalidateCache(norm);
        }
    }
}

public interface IGmcmBridge
{
    void Register(string modId, string modName, Action reset, Action save, bool titleScreenOnly = false);
    void AddSectionTitle(string modId, Func<string> text, Func<string>? tooltip = null);
    void AddBoolOption(string modId, Func<bool> getValue, Action<bool> setValue, Func<string> name, Func<string>? tooltip = null, string? fieldId = null);
}
