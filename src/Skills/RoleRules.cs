using System;
using System.Collections.Generic;

namespace IncreaseHardMod.Skills;

/// <summary>A role: the tree's last, most expensive pick. Strong upsides that grow over five levels, downsides that
/// apply in full from the first level. One role per player.</summary>
public sealed class Role
{
    public string Id;
    /// <summary>Points that must already be spent in other pages' normal perks.</summary>
    internal (SkillPage Page, int Points)[] Needs;
    /// <summary>Upsides at level 5; a level gives its share (factor 1.8 at level 5 is 1.16 at level 1).</summary>
    public (Fx Fx, float Value)[] Up = Array.Empty<(Fx, float)>();
    /// <summary>Downsides, in full from level 1.</summary>
    public (Fx Fx, float Value)[] Down = Array.Empty<(Fx, float)>();
    /// <summary>Squire: what the role gives teammates in the same room, at level 5 (see <see cref="RoleRules.AuraShare"/>).</summary>
    public (Fx Fx, float Value)[] Aura = Array.Empty<(Fx, float)>();
    public string Up5, Down5, Up5Ru, DownRu;
}

/// <summary>
/// Engine-free rules for the roles (no Unity), shared by the game and tests/SkillTreeTests. A role has five levels at
/// <see cref="CostPerLevel"/> points each; each level needs a later run level (<see cref="MapLevelFor"/>), and the role
/// needs points spent in the pages it builds on. Only one role per player.
/// </summary>
public static class RoleRules
{
    public const int MaxLevel = 5, CostPerLevel = 8, FirstMapLevel = 20, MapLevelStep = 5;
    /// <summary>The tree's normal status cap (SkillCatalog.StatusCapSeconds); a role's raised cap grows from it.</summary>
    public const float StatusCap = 8f;
    /// <summary>Every Squire after the strongest adds this share of its own aura (3 Squires = 140%, not 300%).</summary>
    public const float ExtraSquireShare = .2f;

    private static readonly Dictionary<string, Role> ById = new(StringComparer.Ordinal);
    internal static IEnumerable<Role> All => ById.Values;
    internal static Role Find(string id) => id != null && ById.TryGetValue(id, out var r) ? r : null;

    internal static Role Define(string id, (SkillPage, int)[] needs, string up5, string down, string up5Ru, string downRu,
        (Fx, float)[] up, (Fx, float)[] downs)
    {
        var role = new Role { Id = id, Needs = needs, Up = up, Down = downs, Up5 = up5, Down5 = down, Up5Ru = up5Ru, DownRu = downRu };
        ById[id] = role;
        return role;
    }

    /// <summary>Levels completed in the run needed to buy a role's <paramref name="level"/>: 20, 25, 30, 35, 40.</summary>
    public static int MapLevelFor(int level) => FirstMapLevel + MapLevelStep * (Math.Max(1, Math.Min(MaxLevel, level)) - 1);

    private static float Share(int level) => Math.Max(0, Math.Min(MaxLevel, level)) / (float)MaxLevel;

    /// <summary>The role's multiplier for <paramref name="fx"/> at <paramref name="level"/> (1 when it has none).</summary>
    public static float Factor(Role role, int level, Fx fx, float upScale = 1f)
    {
        if (role == null || level <= 0) return 1f;
        float f = 1f, share = Share(level) * upScale;
        foreach (var (kind, v) in role.Up) if (kind == fx) f *= 1f + (v - 1f) * share;
        foreach (var (kind, v) in role.Down) if (kind == fx) f *= v;
        return f;
    }

    /// <summary>The role's additive amount of <paramref name="fx"/> at <paramref name="level"/>.</summary>
    public static float Sum(Role role, int level, Fx fx, float upScale = 1f)
    {
        if (role == null || level <= 0) return 0f;
        float sum = 0f, share = Share(level) * upScale;
        foreach (var (kind, v) in role.Up) if (kind == fx) sum += fx == Fx.StatusCapSeconds ? StatusCap + (v - StatusCap) * share : v * share;
        foreach (var (kind, v) in role.Down) if (kind == fx) sum += v;
        return sum;
    }

    /// <summary>
    /// How much Squire aura a player gets from the Squires around them, given each Squire's level: the strongest one
    /// counts in full, every other one adds <see cref="ExtraSquireShare"/> of its own (as a share of level 5).
    /// </summary>
    public static float AuraShare(IEnumerable<int> squireLevels)
    {
        var shares = new List<float>();
        foreach (int l in squireLevels) if (l > 0) shares.Add(Share(l));
        if (shares.Count == 0) return 0f;
        shares.Sort();
        float total = shares[shares.Count - 1];
        for (int i = 0; i < shares.Count - 1; i++) total += shares[i] * ExtraSquireShare;
        return total;
    }

    /// <summary>The aura's multiplier for <paramref name="fx"/> at a given <see cref="AuraShare"/>.</summary>
    public static float AuraFactor(Role role, float share, Fx fx)
    {
        if (role == null || share <= 0f) return 1f;
        float f = 1f;
        foreach (var (kind, v) in role.Aura) if (kind == fx) f *= 1f + (v - 1f) * share;
        return f;
    }

    // ---- team make-up: different roles pay, the same role twice doesn't ---------------------------------------

    /// <summary>Upsides of a role another player in the game also holds are this much weaker (for both of them).</summary>
    public const float DuplicateUpScale = .7f;
    /// <summary>Per distinct role in the game beyond the first: role holders deal this much more and take this much less.</summary>
    public const float TeamStep = .03f;
    public const int TeamMaxSteps = 4;

    public static float UpScale(int holdersOfThisRole) => holdersOfThisRole > 1 ? DuplicateUpScale : 1f;

    /// <summary>Team bonus for a role holder: (damage dealt factor, damage taken factor) for <paramref name="distinctRoles"/>.</summary>
    public static (float Dealt, float Taken) TeamBonus(int distinctRoles)
    {
        int steps = Math.Max(0, Math.Min(TeamMaxSteps, distinctRoles - 1));
        return (1f + TeamStep * steps, 1f - TeamStep * steps);
    }

    /// <summary>A single hit after Dodge (no damage) and Block (half) rolls; <paramref name="roll"/> in [0,1).</summary>
    public static int Avoid(int damage, float dodge, float block, double roll)
    {
        if (damage <= 0) return damage;
        if (roll < dodge) return 0;
        if (roll < dodge + block) return Math.Max(1, damage / 2);
        return damage;
    }

    /// <summary>Max HP with a factor, as the game's "extra over 100" number (never below 10 HP in total).</summary>
    public static int MaxHealthExtra(int extra, float factor) =>
        Math.Abs(factor - 1f) < 1e-4f ? extra : Math.Max(10, (int)Math.Round((100 + extra) * factor)) - 100;
}
