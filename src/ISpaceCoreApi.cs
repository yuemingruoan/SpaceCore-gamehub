using System;
using System.Collections.Generic;
using System.Reflection;
using StardewValley;

namespace GameHub.Stardew.SpaceCore;

public sealed class SpaceActionEventArgs : EventArgs
{
    public GameLocation Location { get; init; } = null!;
    public Farmer Farmer { get; init; } = null!;
    public string Action { get; init; } = "";
    public string[] ActionArgs { get; init; } = Array.Empty<string>();
    public int TileX { get; init; }
    public int TileY { get; init; }
    public bool Cancel { get; set; }
}

public sealed class SpaceItemEatenEventArgs : EventArgs
{
    public Farmer Farmer { get; init; } = null!;
    public Item? Item { get; init; }
}

public sealed class SpaceGiftEventArgs : EventArgs
{
    public NPC Recipient { get; init; } = null!;
    public Farmer Giver { get; init; } = null!;
    public StardewValley.Object Gift { get; init; } = null!;
}

public sealed class SpaceSkillLevelUpEventArgs : EventArgs
{
    public Farmer Farmer { get; init; } = null!;
    public string SkillId { get; init; } = "";
    public int OldLevel { get; init; }
    public int NewLevel { get; init; }
}

/// <summary>
/// Public GameHub inter-mod API exposed by com.gamehub.stardew.spacecore
/// via IGameHubModRegistry.RegisterApi.
/// </summary>
public interface ISpaceCoreApi
{
    // Custom skills
    void RegisterSkill(string id, string displayName, int[]? experienceCurve = null);
    string[] GetCustomSkills();
    int GetExperienceForCustomSkill(Farmer farmer, string skillId);
    int GetLevelForCustomSkill(Farmer farmer, string skillId);
    void AddExperienceForCustomSkill(Farmer farmer, string skillId, int amount);

    // Custom events
    event EventHandler<SpaceActionEventArgs>? ActionActivated;
    event EventHandler<SpaceItemEatenEventArgs>? ItemEaten;
    event EventHandler<SpaceGiftEventArgs>? AfterGiftGiven;
    event EventHandler<SpaceSkillLevelUpEventArgs>? SkillLevelUp;
    void RegisterEventHandler(string eventName, Action<object?> callback);

    // Custom serializer types & custom properties
    void RegisterSerializerType(Type type);
    IReadOnlyList<Type> GetRegisteredSerializerTypes();
    void RegisterCustomProperty(Type declaringType, string name, Type propType, MethodInfo getter, MethodInfo setter);

    // Custom asset hooks layered on GameHub.ModRuntime AssetRequested
    void RegisterAssetLoader(string assetName, Func<object> loader);
    void RegisterAssetEditor(string assetName, Action<object> editor);
}
