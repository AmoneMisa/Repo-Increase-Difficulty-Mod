using System;

namespace IncreaseHardMod.Events;

// Engine-free rules for the New Year event (snow piles, snowballs, ice puddles, snow at a filled quota), shared
// with tests/EventTests. Random numbers come in as 0..1 values so every rule can be checked with fixed inputs.

/// <summary>When the New Year event runs: by the host's calendar, on every level, or never.</summary>
public enum WinterMode { Auto = 0, Always = 1, Off = 2 }

public static class WinterRules
{
    // ---- season
    /// <summary>The season by the host's calendar: 20 December to 14 January, both days included.</summary>
    public static bool InSeason(int month, int day) => month == 12 && day >= 20 || month == 1 && day >= 1 && day <= 14;

    /// <summary>Whether a run level gets the event.</summary>
    public static bool Active(WinterMode mode, int month, int day) =>
        mode == WinterMode.Always || mode == WinterMode.Auto && InSeason(month, day);

    // ---- level layout
    public const int MinPiles = 3, MaxPiles = 6, MinIce = 4, MaxIce = 8;
    /// <summary>Ice puddles are this big across (radius, metres), so a running player can still steer around one.</summary>
    public const float IceRadiusMin = 1.1f, IceRadiusMax = 1.8f;

    public static int PileCount(float roll) => MinPiles + Pick(roll, MaxPiles - MinPiles + 1);
    public static int IceCount(float roll) => MinIce + Pick(roll, MaxIce - MinIce + 1);
    public static float IceRadius(float roll) => IceRadiusMin + (IceRadiusMax - IceRadiusMin) * Clamp01(roll);

    // ---- snowballs
    /// <summary>A player carries at most this many snowballs.</summary>
    public const int MaxCarried = 3;
    /// <summary>How close (metres, flat) a player must stand to a pile to take a snowball, and the pause between two.</summary>
    public const float PileReach = 1.9f, TakeCooldown = .35f;
    /// <summary>Seconds between two throws by the same player.</summary>
    public const float ThrowCooldown = .45f;
    /// <summary>Launch speed (m/s) and the most a received throw may claim, so a bad packet cannot fire a bullet.</summary>
    public const float ThrowSpeed = 17f, MaxThrowSpeed = 25f;
    /// <summary>A snowball melts in flight after this long if it has hit nothing.</summary>
    public const float FlightSeconds = 5f;
    /// <summary>How near (metres) a snowball must pass a player's body to hit them.</summary>
    public const float PlayerHitRadius = .5f;
    /// <summary>A hit player sees snow on the screen this long and moves a little slower for part of it.</summary>
    public const float SplatSeconds = 2.5f, SplatSlowSeconds = .8f, SplatSpeed = .75f;
    /// <summary>A snowball hurts monsters only a little: enough to get their attention.</summary>
    public const int MonsterDamage = 2;
    /// <summary>Where a snowball lands it makes a noise monsters within this range come to check.</summary>
    public const float NoiseRange = 12f;

    public static int Take(int carried) => Math.Min(MaxCarried, Math.Max(0, carried) + 1);
    public static bool CanTake(int carried, float sinceLast) => carried < MaxCarried && sinceLast >= TakeCooldown;
    public static bool CanThrow(int carried, float sinceLast) => carried > 0 && sinceLast >= ThrowCooldown;

    // ---- ice
    /// <summary>Movement friction on ice (the game's own is 5): the player keeps sliding and turns slowly.</summary>
    public const float IceFriction = .6f;
    /// <summary>Chance per second of slipping while running on ice, and while walking. Crouching never slips.</summary>
    public const float SprintSlipPerSecond = .9f, WalkSlipPerSecond = .12f;
    /// <summary>A slip tumbles the player this long; after getting up there is a grace period before the next one.</summary>
    public const float SlipTumbleSeconds = 1.2f, SlipGrace = 3f;
    /// <summary>Below this speed (m/s) nobody slips.</summary>
    public const float SlipMinSpeed = 1.2f;
    /// <summary>A walking monster that steps onto ice slips with this chance and is stunned for a moment.</summary>
    public const float MonsterSlipChance = .35f, MonsterStunSeconds = 1.4f, MonsterSlipGrace = 8f, MonsterMinSpeed = .8f;

    /// <summary>Whether the player slips in this frame of <paramref name="dt"/> seconds on ice.</summary>
    public static bool Slips(float roll, bool sprinting, bool crouching, float speed, float dt, float sinceLastSlip)
    {
        if (crouching || speed < SlipMinSpeed || sinceLastSlip < SlipGrace || dt <= 0f) return false;
        float perSecond = sprinting ? SprintSlipPerSecond : WalkSlipPerSecond;
        return Clamp01(roll) < 1f - (float)Math.Exp(-perSecond * Math.Min(dt, .25f));
    }

    /// <summary>Whether a monster that just stepped onto ice slips.</summary>
    public static bool MonsterSlips(float roll, float speed, float sinceLastSlip) =>
        speed >= MonsterMinSpeed && sinceLastSlip >= MonsterSlipGrace && Clamp01(roll) < MonsterSlipChance;

    /// <summary>Whether a point stands on an ice puddle: inside its radius and not a floor above or below.</summary>
    public static bool OnIce(float dx, float dy, float dz, float radius) => Math.Abs(dy) < .8f && dx * dx + dz * dz <= radius * radius;

    // ---- quota
    /// <summary>Seconds of snowfall once an extraction point's quota is filled.</summary>
    public const float SnowfallSeconds = 9f;

    private static int Pick(float roll, int count) => Math.Min(count - 1, (int)(Clamp01(roll) * count));
    private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
}
