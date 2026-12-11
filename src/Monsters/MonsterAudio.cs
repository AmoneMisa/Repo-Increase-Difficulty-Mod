using System;
using System.Collections.Generic;
using UnityEngine;

namespace IncreaseHardMod.Monsters;

/// <summary>
/// Monster cues through the native Sound path (mixer, distance, occlusion).
/// Magic and swings are procedural (see MonsterSynth.cs); voices, bites, blows, rustles, metal and bells are rebuilt from CC0
/// recordings mixed with that synthesis (tools/build_monster_audio.py, falling back to the procedural cue); the witch laugh, the gorgon's hoofsteps and bellow, the fairy's wings and the twins' laugh and footsteps use user-supplied embedded recordings.
/// </summary>
internal static partial class MonsterAudio
{
    private static readonly Dictionary<Cue, Sound> Sounds = new();

    internal static void Play(Cue cue, Vector3 position, float volume = 1f, float pitch = 1f)
    {
        try
        {
            if (!Sounds.TryGetValue(cue, out var sound))
                Sounds[cue] = sound = cue == Cue.WitchLaugh ? Visuals.ItemAudio.Cue("monster_witch_laugh", .32f)
                    // The fairy's wings: a user-supplied 2.4 s recording with soft ends, replayed with overlap while she flies.
                    : cue == Cue.FairyFlight ? Visuals.ItemAudio.Cue("monster_fairy_flight", .5f)
                    // The bull's bellow: a user-supplied recording, pitched down for the roar before the charge.
                    : cue == Cue.Moo ? Visuals.ItemAudio.Cue("monster_gorgon_moo", .5f)
                    // Hansel and Gretel's mischievous laugh as they seize a player: a user-supplied recording.
                    : cue == Cue.TwinsLaugh ? Visuals.ItemAudio.Cue("monster_twins_laugh", .5f)
                    : new Sound
                {
                    // Hoofsteps: four steps cut from a user-supplied recording of a large animal; the game picks one at random.
                    Sounds = cue is Cue.Hoof or Cue.HoofRun ? HoofClips("monster_gorgon_hoof", 4) :
                             cue == Cue.Gait ? HoofClips("monster_gorgon_gait", 2) :
                             cue == Cue.TwinsStep ? HoofClips("monster_twins_step", 5) : Recorded(cue) ?? new[] { Make(cue) }, Volume = .5f, VolumeRandom = .05f, Pitch = 1f, PitchRandom = .06f,
                    SpatialBlend = 1f, Doppler = 0f,
                };
            sound.Type = TypeOf(cue);
            sound.Volume = (cue == Cue.WitchLaugh ? .32f : .5f) * volume;
            sound.Pitch = pitch;
            sound.Play(position);
        }
        catch (Exception e) { Plugin.Log.LogWarning($"[Monsters] Sound {cue} failed: {e.Message}"); }
    }

    /// <summary>
    /// The native audio type, which picks the game's source preset (falloff curve, mixer group) as for its own enemies:
    /// attacks carry like native attacks, steps and small movement noises fall off fast, voices stay Default.
    /// </summary>
    internal static AudioManager.AudioType TypeOf(Cue cue) => cue switch
    {
        Cue.Bite or Cue.Chomp or Cue.Spit or Cue.Squeeze or Cue.Thud or Cue.Stomp or Cue.Fireball or Cue.Petrify or
            Cue.Swing or Cue.SwingWide or Cue.Slash or Cue.Zap or Cue.Charge or Cue.BladeDraw => AudioManager.AudioType.Attack,
        Cue.Step or Cue.Hoof or Cue.Gait or Cue.TwinsStep or Cue.Rustle or Cue.Slither or Cue.Flap or Cue.Sparkle or
            Cue.Hum or Cue.FairyFlight => AudioManager.AudioType.HighFalloff,
        _ => AudioManager.AudioType.Default,
    };

    /// <summary>
    /// The cue rebuilt from CC0 recordings (tools/build_monster_audio.py): monster_cue_<cue>, or its variants
    /// monster_cue_<cue>1..n for voices, of which the game picks one at random. Null to synthesise it.
    /// </summary>
    private static AudioClip[] Recorded(Cue cue)
    {
        string key = "monster_cue_" + cue.ToString().ToLowerInvariant();
        try { return new[] { Visuals.ItemAudio.Load(key) }; }
        catch (System.IO.FileNotFoundException) { }
        var clips = new List<AudioClip>();
        for (int i = 1; i <= 8; i++)
        {
            try { clips.Add(Visuals.ItemAudio.Load(key + i)); }
            catch (System.IO.FileNotFoundException) { break; }
        }
        return clips.Count > 0 ? clips.ToArray() : null;
    }

    private static AudioClip[] HoofClips(string key, int count)
    {
        try
        {
            var clips = new AudioClip[count];
            for (int i = 0; i < clips.Length; i++) clips[i] = Visuals.ItemAudio.Load(key + (i + 1));
            return clips;
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"[Monsters] Recording {key} missing ({e.Message}); using a synthesized step.");
            return new[] { Make(key.Contains("twins") ? Cue.Step : Cue.Hoof) };
        }
    }

    private static AudioClip Make(Cue cue)
    {
        var data = Render(cue);
        var clip = AudioClip.Create("IHM monster " + cue, data.Length, 1, SynthRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
