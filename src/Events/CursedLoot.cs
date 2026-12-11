using System.Collections.Generic;
using ExitGames.Client.Photon;
using HarmonyLib;
using IncreaseHardMod.Modifiers;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace IncreaseHardMod.Events;

/// <summary>
/// CursedLoot modifier: a few valuables of the level are cursed. Each is worth several times its value, but while
/// anybody carries it, it either calls monsters to the carrier (Lure) or slowly drains the carrier's health (Drain).
///
/// Authority: the HOST picks the valuables a few seconds after the level is generated, once the game has given every
/// valuable its value (so the haul goal was already counted from the plain values), raises their value through the
/// game's own DollarValueSetRPC and runs the curse effects. It broadcasts which valuables are cursed and how
/// (event 146); every client adds the glow and shows the carrier's warning. Late joiners get the list again when the
/// player count changes.
/// </summary>
internal static class CursedLoot
{
    internal const byte EventCode = 146;

    private sealed class Curse
    {
        public int View;
        public CurseKind Kind;
        public float Value;
        public ValuableObject Valuable;
        public float NextTick;
        public CursedGlow Glow;
    }

    private static readonly List<Curse> Curses = new();
    private static readonly Dictionary<int, float> NextDrain = new(); // host: per player actor, next health tick
    private static string _key = "";
    private static bool _pending;
    private static float _pickAt, _giveUpAt;
    private static int _revision;
    private static string _sent;

    private static bool Host => SemiFunc.IsMasterClientOrSingleplayer();
    private static bool Russian => Localization.GameLanguage.Russian;

    private static string LevelKey() => RunManager.instance != null && RunManager.instance.levelCurrent != null
        ? RunManager.instance.levelsCompleted + ":" + RunManager.instance.levelCurrent.name : "";

    private static void Clear()
    {
        foreach (var c in Curses)
            if (c.Glow != null) Object.Destroy(c.Glow);
        Curses.Clear();
        NextDrain.Clear();
        _key = "";
        _pending = false;
        _sent = null;
        Hud.HudNotify.Clear(StatusKey);
    }

    private const string StatusKey = "ihm.cursed";

    [HarmonyPatch(typeof(LevelGenerator), nameof(LevelGenerator.GenerateDone))]
    private static class OnGenerated
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            if (!Host) return;
            Clear();
            bool level;
            try { level = SemiFunc.RunIsLevel(); } catch { level = false; }
            if (!level || !ModifierManager.Current.Has(ModifierType.CursedLoot)) return;
            _key = LevelKey();
            _pending = true;
            _pickAt = Time.time + 3f;
            _giveUpAt = Time.time + 20f;
        }
    }

    /// <summary>Whether this valuable is cursed (for ping labels and other features that must leave it alone).</summary>
    internal static bool IsCursed(ValuableObject valuable)
    {
        if (valuable == null || _key != LevelKey()) return false;
        foreach (var c in Curses)
            if (c.Valuable == valuable) return true;
        return false;
    }

    // ---------------------------------------------------------------- per frame (ModNetwork.Update)

    internal static void Tick()
    {
        try
        {
            if (LevelGenerator.Instance == null || !LevelGenerator.Instance.Generated) return;
            if (Host && _pending && Time.time >= _pickAt && _key == LevelKey()) TryPick();
            if (Curses.Count == 0 || _key != LevelKey()) { Hud.HudNotify.Clear(StatusKey); return; }
            Resolve();
            if (Host) HostEffects();
            LocalWarning();
            if (Host) Broadcast(force: false);
        }
        catch (System.Exception e) { Plugin.Log.LogWarning("[Cursed] Tick failed: " + e.Message); }
    }

    // ---------------------------------------------------------------- host: picking

    private static void TryPick()
    {
        var all = Object.FindObjectsByType<ValuableObject>(FindObjectsSortMode.None);
        bool ready = true;
        foreach (var v in all)
            if (v != null && !v.dollarValueSet) { ready = false; break; }
        if (!ready && Time.time < _giveUpAt) { _pickAt = Time.time + 1f; return; }
        _pending = false;

        var eligible = new List<ValuableObject>();
        foreach (var v in all)
        {
            if (v == null || !v.dollarValueSet || Cards.CardPacks.Is(v)) continue; // a card pack keeps its exact $100
            bool soul = v.GetComponent<EnemyValuable>() != null;
            bool tiny = v.volumeType == ValuableVolume.Type.Tiny;
            if (CursedLootRules.Eligible(v.dollarValueOriginal, soul, tiny)) eligible.Add(v);
        }
        int count = CursedLootRules.Count(ModConfig.CursedLootCount.Value, eligible.Count);
        float multiplier = ModConfig.CursedLootMultiplier.Value;
        for (int i = 0; i < count && eligible.Count > 0; i++)
        {
            int at = Random.Range(0, eligible.Count);
            var v = eligible[at];
            eligible.RemoveAt(at);
            float value = CursedLootRules.Value(v.dollarValueOriginal, multiplier);
            v.dollarValueOriginal = value;
            v.dollarValueCurrent = value;
            if (SemiFunc.IsMultiplayer() && v.photonView != null)
                v.photonView.RPC(nameof(ValuableObject.DollarValueSetRPC), RpcTarget.Others, value);
            var view = v.GetComponent<PhotonView>();
            Curses.Add(new Curse
            {
                View = view != null ? view.ViewID : 0, Kind = CursedLootRules.Kind(Random.value), Value = value, Valuable = v,
                NextTick = Time.time + CursedLootRules.LureInterval,
            });
        }
        _revision++;
        Plugin.Log.LogInfo($"[Cursed] Cursed {Curses.Count} valuables ({eligible.Count + Curses.Count} eligible).");
    }

    // ---------------------------------------------------------------- every client

    private static void Resolve()
    {
        foreach (var c in Curses)
        {
            if (c.Valuable == null && c.View != 0)
            {
                var view = PhotonView.Find(c.View);
                if (view != null) c.Valuable = view.GetComponent<ValuableObject>();
                if (c.Valuable != null && !Host && c.Valuable.dollarValueOriginal + 1f < c.Value)
                {
                    // A late joiner saw the plain value: bring it up to the cursed one, keeping any damage taken.
                    float ratio = c.Value / Mathf.Max(1f, c.Valuable.dollarValueOriginal);
                    c.Valuable.dollarValueOriginal = c.Value;
                    c.Valuable.dollarValueCurrent = Mathf.Min(c.Value, c.Valuable.dollarValueCurrent * ratio);
                }
            }
            if (c.Valuable != null && c.Glow == null)
                c.Glow = CursedGlow.Attach(c.Valuable, c.Kind);
        }
    }

    private static List<PlayerAvatar> Carriers(ValuableObject v)
    {
        var list = new List<PlayerAvatar>();
        var grab = v != null ? v.GetComponent<PhysGrabObject>() : null;
        if (grab == null || grab.playerGrabbing == null) return list;
        foreach (var g in grab.playerGrabbing)
            if (g != null && g.playerAvatar != null && !g.playerAvatar.isDisabled && !list.Contains(g.playerAvatar))
                list.Add(g.playerAvatar);
        return list;
    }

    private static void HostEffects()
    {
        float now = Time.time;
        int drain = Mathf.Max(0, ModConfig.CursedLootDrainPerTick.Value);
        foreach (var c in Curses)
        {
            if (c.Valuable == null) continue;
            var carriers = Carriers(c.Valuable);
            if (carriers.Count == 0) { c.NextTick = Mathf.Max(c.NextTick, now + 1f); continue; }
            if (c.Kind == CurseKind.Lure)
            {
                if (now < c.NextTick) continue;
                c.NextTick = now + CursedLootRules.LureInterval;
                SemiFunc.EnemyInvestigate(c.Valuable.transform.position, CursedLootRules.LureRange);
                Broadcast(force: true, pulse: c.View); // every client hears the whisper and sees the flare
                c.Glow?.Pulse();
            }
            else
            {
                foreach (var p in carriers)
                {
                    int actor = p.photonView != null ? p.photonView.OwnerActorNr : 0;
                    if (NextDrain.TryGetValue(actor, out float at) && now < at) continue;
                    NextDrain[actor] = now + CursedLootRules.DrainInterval;
                    if (p.playerHealth == null) continue;
                    int damage = CursedLootRules.DrainDamage(p.playerHealth.health, drain);
                    if (damage > 0) p.playerHealth.HurtOther(damage, Vector3.zero, false);
                }
            }
        }
    }

    // The local carrier's warning line, in the upper centre while they hold a cursed valuable.
    private static void LocalWarning()
    {
        var me = SemiFunc.PlayerAvatarLocal();
        if (me == null) return;
        foreach (var c in Curses)
        {
            if (c.Valuable == null || !Carriers(c.Valuable).Contains(me)) continue;
            string text = c.Kind == CurseKind.Lure
                ? (Russian ? "ПРОКЛЯТАЯ ЦЕННОСТЬ: МОНСТРЫ ИДУТ НА ЗОВ" : "CURSED: IT CALLS THE MONSTERS")
                : (Russian ? "ПРОКЛЯТАЯ ЦЕННОСТЬ: ОТНИМАЕТ ЗДОРОВЬЕ" : "CURSED: IT DRAINS YOUR HEALTH");
            Hud.HudNotify.Status(StatusKey, text, Hud.HudStyle.Bad);
            return;
        }
    }

    // ---------------------------------------------------------------- networking

    private static void Broadcast(bool force, int pulse = 0)
    {
        if (!SemiFunc.IsMultiplayer() || !PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient) return;
        string signature = _key + "|" + _revision + "|" + PhotonNetwork.CurrentRoom.PlayerCount;
        if (!force && signature == _sent) return;
        _sent = signature;
        var views = new int[Curses.Count];
        var kinds = new byte[Curses.Count];
        var values = new float[Curses.Count];
        for (int i = 0; i < Curses.Count; i++)
        {
            views[i] = Curses[i].View;
            kinds[i] = (byte)Curses[i].Kind;
            values[i] = Curses[i].Value;
        }
        PhotonNetwork.RaiseEvent(EventCode, new object[] { _key, views, kinds, values, pulse },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
    }

    /// <summary>Client: the host's list of cursed valuables (and, now and then, which one just called the monsters).</summary>
    internal static void HandleEvent(EventData e)
    {
        if (e.CustomData is not object[] d || d.Length != 5 || d[0] is not string key || key.Length > 256 ||
            d[1] is not int[] views || d[2] is not byte[] kinds || d[3] is not float[] values || d[4] is not int pulse ||
            views.Length > 16 || kinds.Length != views.Length || values.Length != views.Length)
            return;
        foreach (var k in kinds) if (k > (byte)CurseKind.Drain) return;
        foreach (var v in values) if (!Networking.NetworkPayload.Finite(v) || v < 0f || v > 10000000f) return;

        bool same = key == _key && Curses.Count == views.Length;
        if (same)
            for (int i = 0; i < views.Length; i++)
                if (Curses[i].View != views[i]) { same = false; break; }
        if (!same)
        {
            Clear();
            _key = key;
            for (int i = 0; i < views.Length; i++)
                Curses.Add(new Curse { View = views[i], Kind = (CurseKind)kinds[i], Value = values[i] });
        }
        if (pulse != 0)
            foreach (var c in Curses)
                if (c.View == pulse) c.Glow?.Pulse();
    }
}

/// <summary>Local look of a cursed valuable: a sickly glow that breathes, faster while carried, and flares (with a
/// whisper) when a Lure curse calls the monsters. Lives on the valuable, so it dies with it.</summary>
internal sealed class CursedGlow : MonoBehaviour
{
    private static readonly Color LureColour = new(.75f, .2f, 1f), DrainColour = new(.35f, 1f, .3f);
    private Light _light;
    private PhysGrabObject _grab;
    private float _pulseAt = -10f;

    internal static CursedGlow Attach(ValuableObject valuable, CurseKind kind)
    {
        var glow = valuable.gameObject.AddComponent<CursedGlow>();
        glow._grab = valuable.GetComponent<PhysGrabObject>();
        var go = new GameObject("IHM Curse Glow");
        go.transform.SetParent(valuable.transform, false);
        go.transform.localPosition = Vector3.up * .3f;
        glow._light = go.AddComponent<Light>();
        glow._light.type = LightType.Point;
        glow._light.color = kind == CurseKind.Lure ? LureColour : DrainColour;
        glow._light.range = 2.6f;
        glow._light.shadows = LightShadows.None;
        return glow;
    }

    internal void Pulse()
    {
        _pulseAt = Time.time;
        try { Visuals.ItemAudio.Cue("valuable_mirror_whisper", .55f).Play(transform.position); }
        catch (System.Exception e) { Plugin.Log.LogWarning("[Cursed] Whisper sound failed: " + e.Message); }
    }

    private void Update()
    {
        if (_light == null) return;
        bool carried = _grab != null && _grab.playerGrabbing != null && _grab.playerGrabbing.Count > 0;
        float t = Time.time;
        float breath = .5f + .5f * Mathf.Sin(t * (carried ? 6f : 1.8f));
        float flare = Mathf.Clamp01(1f - (t - _pulseAt) / .8f);
        _light.intensity = .55f + breath * (carried ? .9f : .45f) + flare * 3f;
        _light.range = 2.6f + flare * 2.5f;
    }

    private void OnDestroy()
    {
        if (_light != null) Destroy(_light.gameObject);
    }
}
