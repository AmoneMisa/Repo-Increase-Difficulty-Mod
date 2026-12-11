using System;

namespace IncreaseHardMod.Plants;

internal enum PlantKind : byte { Flytrap = 0, Spores = 1 }

/// <summary>What a placed plant is doing now (sent in the host's state).</summary>
internal enum PlantPhase : byte { Waiting = 0, Eating = 1, Gone = 2 }

/// <summary>
/// Engine-free rules of the two level plants (checked by tests/PlantTests):
/// the Venus flytrap on walls (ignores loot; eats a player who stands next to it too long; escape by mashing one key,
/// or a teammate frees them; dead after 8 s; the plant is gone once it has eaten), and the spore mushrooms on floors
/// (stepping on them covers nearby players in spores for 10 s: hazy view, failing flashlight, monsters drawn to them;
/// the mushrooms are gone after that).
/// </summary>
internal static class PlantRules
{
    // ---- flytrap
    /// <summary>How close to its mouth (flat distance, m) counts as "too close", and the height band around the mouth.</summary>
    public const float FlytrapReach = 1.5f, FlytrapReachHeight = 1.9f;
    /// <summary>Seconds in reach before it snaps.</summary>
    public const float FlytrapDwell = 1.2f;
    /// <summary>Seconds in the mouth before the player dies.</summary>
    public const float SwallowSeconds = 8f;
    /// <summary>Presses of the struggle key needed; the meter loses this many presses a second.</summary>
    public const float MashPresses = 16f, MashDecay = 1.6f;
    /// <summary>A teammate holds the interact key this long within <see cref="RescueReach"/> of the plant to pry it open.</summary>
    public const float RescueSeconds = 1.5f, RescueReach = 2.6f;
    /// <summary>After getting out a player can't be eaten by another flytrap for this long.</summary>
    public const float ReleaseImmunity = 4f;
    /// <summary>Mouth height above the floor, and its distance out from the wall.</summary>
    public const float MouthHeight = 1.25f, MouthOut = .55f;

    // ---- spores
    /// <summary>Stepping within this flat distance (m) of the patch sets it off; players within the cloud radius get spored.</summary>
    public const float SporeTrigger = .75f, SporeCloudRadius = 4.5f;
    public const float SporeSeconds = 10f;
    /// <summary>Every this many seconds a spored player draws monsters within <see cref="SporeLureRadius"/> m to them.</summary>
    public const float SporeLureEvery = 2f, SporeLureRadius = 16f;
    /// <summary>Flashlight brightness and reach while spored (before the flicker).</summary>
    public const float SporeFlashBright = .3f, SporeFlashRange = .45f;

    // ---- placement
    public const float MinGap = 7f;

    /// <summary>Flytraps on a level with <paramref name="levelPoints"/> usable points: 1 to 3.</summary>
    public static int FlytrapCount(int levelPoints, double roll) =>
        levelPoints <= 0 ? 0 : Math.Clamp(1 + levelPoints / 30 + (roll < .35 ? 1 : 0), 1, 3);

    /// <summary>Spore patches on a level: 2 to 4.</summary>
    public static int SporeCount(int levelPoints, double roll) =>
        levelPoints <= 0 ? 0 : Math.Clamp(2 + levelPoints / 40 + (roll < .4 ? 1 : 0), 2, 4);

    /// <summary>Dwell timer next to a flytrap: grows while in reach, resets when the player steps away.</summary>
    public static float Dwell(float prev, bool inReach, float dt) => inReach ? prev + Math.Max(0f, dt) : 0f;

    public static bool Snaps(float dwell) => dwell >= FlytrapDwell;

    /// <summary>The struggle meter (in presses) after one frame.</summary>
    public static float Mash(float prev, bool pressed, float dt) =>
        Math.Clamp(prev + (pressed ? 1f : 0f) - MashDecay * Math.Max(0f, dt), 0f, MashPresses);

    public static bool Escaped(float mash) => mash >= MashPresses;

    /// <summary>A teammate's prying: grows while they hold the key in reach, falls back twice as fast otherwise.</summary>
    public static float Rescue(float prev, bool holding, float dt) =>
        Math.Clamp(prev + (holding ? 1f : -2f) * Math.Max(0f, dt), 0f, RescueSeconds);

    public static bool Rescued(float rescue) => rescue >= RescueSeconds;

    /// <summary>Flashlight brightness factor while spored: dim, with a stutter (t in seconds).</summary>
    public static float FlashFlicker(float t)
    {
        double wave = Math.Sin(t * 23.0) * Math.Sin(t * 7.3 + 1.1);
        return wave > .55 ? .05f : SporeFlashBright * (float)(.75 + .25 * Math.Sin(t * 3.1));
    }

    /// <summary>How thick the spore haze is on screen with <paramref name="left"/> seconds to go: fades out over the last 2 s.</summary>
    public static float Haze(float left) => left <= 0f ? 0f : Math.Min(1f, left / 2f);
}
