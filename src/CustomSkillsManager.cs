using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GameHub.ModRuntime;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;

namespace GameHub.Stardew.SpaceCore;

internal sealed class CustomSkillDefinition
{
    public static readonly int[] DefaultExperienceCurve =
    {
        100, 380, 770, 1300, 2150, 3300, 4800, 6900, 10000, 15000
    };

    public string Id { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public int[] ExperienceCurve { get; init; } = DefaultExperienceCurve;
}

internal sealed class CustomSkillsManager
{
    private const string ModDataPrefix = "com.gamehub.stardew.spacecore/skill_xp/";

    private readonly IGameHubHost _host;
    private readonly Dictionary<string, CustomSkillDefinition> _skills = new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler<SpaceSkillLevelUpEventArgs>? SkillLevelUp;

    public CustomSkillsManager(IGameHubHost host)
    {
        _host = host;
    }

    public void RegisterSkill(string id, string displayName, int[]? experienceCurve = null)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Skill id must be non-empty.", nameof(id));

        var curve = experienceCurve != null && experienceCurve.Length > 0
            ? (int[])experienceCurve.Clone()
            : CustomSkillDefinition.DefaultExperienceCurve;

        _skills[id.Trim()] = new CustomSkillDefinition
        {
            Id = id.Trim(),
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? id.Trim() : displayName.Trim(),
            ExperienceCurve = curve
        };

        _host.Log.Info($"Registered custom skill '{id}' ({displayName}, max level {curve.Length}).");
    }

    public string[] GetSkillIds() => _skills.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToArray();

    public IReadOnlyCollection<CustomSkillDefinition> GetAllDefinitions() => _skills.Values;

    public int GetExperience(Farmer? farmer, string skillId)
    {
        if (farmer == null || string.IsNullOrWhiteSpace(skillId))
            return 0;

        string key = ModDataPrefix + skillId.Trim();
        if (farmer.modData.TryGetValue(key, out string? raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int xp))
            return Math.Max(0, xp);
        return 0;
    }

    public int GetLevel(Farmer? farmer, string skillId)
    {
        if (farmer == null || !_skills.TryGetValue(skillId.Trim(), out var def))
            return 0;

        int xp = GetExperience(farmer, skillId);
        int level = 0;
        for (int i = 0; i < def.ExperienceCurve.Length; i++)
        {
            if (xp >= def.ExperienceCurve[i])
                level = i + 1;
            else
                break;
        }
        return level;
    }

    public void AddExperience(Farmer? farmer, string skillId, int amount)
    {
        if (farmer == null || amount <= 0 || !_skills.TryGetValue(skillId.Trim(), out var def))
            return;

        int oldLevel = GetLevel(farmer, def.Id);
        int newXp = GetExperience(farmer, def.Id) + amount;
        farmer.modData[ModDataPrefix + def.Id] = newXp.ToString(CultureInfo.InvariantCulture);
        int newLevel = GetLevel(farmer, def.Id);

        if (newLevel > oldLevel)
        {
            _host.Log.Info($"Farmer '{farmer.Name}' leveled up custom skill '{def.DisplayName}' ({oldLevel} -> {newLevel}).");
            SkillLevelUp?.Invoke(this, new SpaceSkillLevelUpEventArgs
            {
                Farmer = farmer,
                SkillId = def.Id,
                OldLevel = oldLevel,
                NewLevel = newLevel
            });
        }
    }

    public void DrawSkillsOverlay(SkillsPage page, SpriteBatch b)
    {
        if (_skills.Count == 0 || Game1.player == null || Game1.smallFont == null)
            return;

        int panelW = 280;
        int rowH = 34;
        int panelH = 44 + _skills.Count * rowH;
        int x = Math.Min(Game1.uiViewport.Width - panelW - 16, page.xPositionOnScreen + page.width + 8);
        int y = page.yPositionOnScreen + 48;

        if (x + panelW > Game1.uiViewport.Width - 8)
        {
            x = page.xPositionOnScreen + 24;
            y = page.yPositionOnScreen + page.height - panelH - 16;
        }

        IClickableMenu.drawTextureBox(
            b, Game1.menuTexture, new Rectangle(0, 256, 60, 60),
            x, y, panelW, panelH, Color.White, 0.8f, drawShadow: true);

        Utility.drawTextWithShadow(b, ModI18n.Get("skills.header", "Custom Skills"), Game1.smallFont, new Vector2(x + 18, y + 12), Color.DarkRed);

        int idx = 0;
        foreach (var def in _skills.Values.OrderBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            int lvl = GetLevel(Game1.player, def.Id);
            int ry = y + 40 + idx * rowH;
            string line = ModI18n.Format("skills.level", "{0}: Lv.{1}", def.DisplayName, lvl);
            Utility.drawTextWithShadow(b, line, Game1.smallFont, new Vector2(x + 18, ry), Game1.textColor);
            idx++;
        }
    }
}
