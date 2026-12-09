using System;
using System.Collections.Generic;

namespace IncreaseHardMod.Events;

// Engine-free rules for the level events and the Cursed Loot modifier (no Unity), shared with tests/EventTests.
// Random numbers come in as 0..1 values so every rule can be checked with fixed inputs.

/// <summary>What a cursed valuable does to the team while someone carries it.</summary>
public enum CurseKind : byte { Lure = 0, Drain = 1 }

public static class CursedLootRules
{
    /// <summary>Valuables worth this much or more are left alone (ritual rewards, the Golden Egg and similar jackpots).</summary>
    public const float MaxBaseValue = 60000f;
    /// <summary>Seconds between two monster lures while a Lure valuable is carried.</summary>
    public const float LureInterval = 4f;
    /// <summary>How far a lure reaches: monsters within this range come to investigate the carrier.</summary>
    public const float LureRange = 28f;
    /// <summary>Seconds between two health ticks while a Drain valuable is carried.</summary>
    public const float DrainInterval = 1f;
    /// <summary>Drain never takes a carrier below this much health: the curse wears you down, it does not kill.</summary>
    public const int DrainFloor = 10;

    /// <summary>How many valuables to curse: the configured count, but never more than a third of the eligible ones.</summary>
    public static int Count(int configured, int eligible)
    {
        if (configured <= 0 || eligible <= 0) return 0;
        return Math.Min(configured, Math.Max(1, eligible / 3));
    }

    /// <summary>A cursed valuable's value: the base value times the multiplier, rounded to whole $100.</summary>
    public static float Value(float baseValue, float multiplier)
    {
        if (baseValue <= 0f || multiplier <= 1f) return baseValue;
        return (float)Math.Round(baseValue * multiplier / 100f, MidpointRounding.AwayFromZero) * 100f;
    }

    public static bool Eligible(float baseValue, bool soul, bool tiny) => !soul && !tiny && baseValue > 0f && baseValue < MaxBaseValue;

    /// <summary>Half the curses lure monsters, half drain health.</summary>
    public static CurseKind Kind(float roll) => roll < .5f ? CurseKind.Lure : CurseKind.Drain;

    /// <summary>Health one drain tick takes from a carrier at <paramref name="health"/> (0 once at the floor).</summary>
    public static int DrainDamage(int health, int perTick)
    {
        if (perTick <= 0 || health <= DrainFloor) return 0;
        return Math.Min(perTick, health - DrainFloor);
    }
}

/// <summary>Which random events a level gets. Each is rolled on its own; the safe needs two living players.</summary>
public static class LevelEventRules
{
    public static bool RollSafe(float roll, float chancePercent, int livingPlayers) =>
        livingPlayers >= 2 && chancePercent > 0f && roll * 100f < chancePercent;

    public static bool RollMerchant(float roll, float chancePercent) => chancePercent > 0f && roll * 100f < chancePercent;
}

/// <summary>The bonus the safe holds besides its money.</summary>
public enum SafeBonus : byte { None = 0, Upgrade = 1, SkillPoint = 2, Costume = 3, Cosmetic = 4 }

public static class SafeRules
{
    /// <summary>How close (metres, flat) a player must stand to work a lever.</summary>
    public const float LeverRadius = 1.6f;
    /// <summary>Both levers must be held together this long to open the safe.</summary>
    public const float HoldSeconds = 1.5f;
    /// <summary>A guest's "I hold it" report counts for this long (guests report several times a second).</summary>
    public const float ReportTimeout = .6f;
    /// <summary>Levers stand at least this far apart (and in different rooms), and this far from the safe.</summary>
    public const float MinLeverGap = 14f, MinSafeGap = 8f;
    /// <summary>...but not farther from the safe than this, so the team is not sent across the whole map.</summary>
    public const float MaxSafeGap = 45f;

    /// <summary>Money in the safe, in whole $1K: the configured range, plus 5% per difficulty step.</summary>
    public static int Money(float roll, int min, int max, int steps)
    {
        int lo = Math.Max(1000, min), hi = Math.Max(lo, max);
        float depth = 1f + .05f * Math.Max(0, steps);
        int dollars = (int)Math.Round((lo + (hi - lo) * Clamp01(roll)) * depth / 1000f, MidpointRounding.AwayFromZero) * 1000;
        return Math.Max(1000, dollars);
    }

    /// <summary>The bonus prize: upgrade 35%, skill point for everyone 30%, costume piece 20% (when costumes are on), cosmetic box otherwise.</summary>
    public static SafeBonus Bonus(float roll, bool costumes)
    {
        roll = Clamp01(roll);
        if (roll < .35f) return SafeBonus.Upgrade;
        if (roll < .65f) return SafeBonus.SkillPoint;
        if (roll < .85f) return costumes ? SafeBonus.Costume : SafeBonus.Cosmetic;
        return SafeBonus.Cosmetic;
    }

    /// <summary>Both levers count as held only when two different players hold them.</summary>
    public static bool BothHeld(int holderA, int holderB) => holderA != 0 && holderB != 0 && holderA != holderB;

    /// <summary>Unlock progress after <paramref name="dt"/> seconds: grows while both are held, resets the moment either lets go.</summary>
    public static float Progress(float progress, bool bothHeld, float dt) => bothHeld ? progress + Math.Max(0f, dt) : 0f;

    private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
}

/// <summary>What the merchant gives for a wanted valuable.</summary>
public enum MerchantReward : byte { None = 0, Upgrade = 1, SkillPoint = 2, Costume = 3, Weapon = 4, Cosmetic = 5 }

public static class MerchantRules
{
    public const int MaxWishes = 3;

    /// <summary>The merchant's stay in seconds: the configured minutes, at least one.</summary>
    public static float StaySeconds(float minutes) => Math.Max(60f, minutes * 60f);

    /// <summary>How many valuables the merchant asks for: two, or three on deeper levels (from difficulty step 6).</summary>
    public static int WishCount(int steps, int candidates) => Math.Min(candidates, steps >= 6 ? 3 : 2);

    /// <summary>
    /// Which candidates the merchant asks for, by index into <paramref name="values"/>: valuables from the middle
    /// and upper part of the level's loot (40th-90th percentile by value), never the same one twice. A cheap trinket
    /// would make the trade free; the single most valuable piece would make it a trap.
    /// </summary>
    public static List<int> PickWishes(IReadOnlyList<float> values, int count, Func<float> random)
    {
        var picked = new List<int>();
        if (values == null || values.Count == 0 || count <= 0) return picked;
        var order = new List<int>();
        for (int i = 0; i < values.Count; i++) order.Add(i);
        order.Sort((a, b) => values[a].CompareTo(values[b]));
        int lo = (int)Math.Floor(order.Count * .4f), hi = Math.Max(lo + 1, (int)Math.Ceiling(order.Count * .9f));
        hi = Math.Min(hi, order.Count);
        var band = order.GetRange(lo, hi - lo);
        if (band.Count < count) band = order; // a sparse level: any valuable will do
        while (picked.Count < count && band.Count > 0)
        {
            int at = Math.Min(band.Count - 1, (int)(Clamp01(random()) * band.Count));
            picked.Add(band[at]);
            band.RemoveAt(at);
        }
        return picked;
    }

    /// <summary>Rewards for the wishes, all different while there are kinds left: upgrade, skill point, weapon, costume or cosmetic.</summary>
    public static List<MerchantReward> PickRewards(int count, bool costumes, Func<float> random)
    {
        var pool = new List<MerchantReward> { MerchantReward.Upgrade, MerchantReward.SkillPoint, MerchantReward.Weapon,
            costumes ? MerchantReward.Costume : MerchantReward.Cosmetic };
        var result = new List<MerchantReward>();
        for (int i = 0; i < count; i++)
        {
            if (pool.Count == 0) pool.Add(MerchantReward.Upgrade);
            int at = Math.Min(pool.Count - 1, (int)(Clamp01(random()) * pool.Count));
            result.Add(pool[at]);
            pool.RemoveAt(at);
        }
        return result;
    }

    /// <summary>"m:ss" for the merchant's countdown.</summary>
    public static string Clock(float seconds)
    {
        int s = Math.Max(0, (int)Math.Ceiling(seconds));
        return (s / 60) + ":" + (s % 60).ToString("00");
    }

    private static float Clamp01(float v) => v < 0f ? 0f : v >= 1f ? .9999f : v;
}
