using System.Collections.Generic;
using ExitGames.Client.Photon;
using HarmonyLib;
using IncreaseHardMod.Hud;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace IncreaseHardMod.Cards;

/// <summary>
/// Card album perks: chances, not flat stats. Each grows with a part of the player's own album (CardRules):
///  - Bubble (Riches + Upgrades): a hit may raise a bubble that soaks up to 25-100 damage for 5 s, 1-3 times a level.
///  - Stomp (Monsters): landing on a monster from above may stun it for 1.5-4 s (the game's own stun).
///  - Escape (Extractors + Pets): a monster chasing the player may lose them - it goes blind for a few seconds and
///    the player gets a short burst of speed, 1-2 times a level.
/// The album lives on each player's PC, so each client tells the host its perk levels (<see cref="EventCode"/>).
/// Bubble is the hurt player's own (damage is applied on their client); Stomp is spotted by the jumper and applied
/// by the host, which owns the monsters; Escape is decided by the host on the monster's sighting of the player.
/// </summary>
internal sealed class CardPerks : MonoBehaviour
{
    internal const byte EventCode = 144; // see the event-code list in ModNetwork
    private enum Op : byte { Levels = 0, Stomp = 1, Escaped = 2, Bubble = 3 }

    private static readonly int[] LocalLevels = new int[CardRules.Perks.Length];
    private static string _levelsFrom;

    // Local player.
    private static int _bubbleUses, _bubbleLeft;
    private static float _bubbleUntil;
    private static bool _stompRolled;
    private static string _sentLevels;
    private static Object _level;

    // Host.
    private static readonly Dictionary<int, int[]> HostLevels = new();      // actor -> perk levels
    private static readonly Dictionary<int, int> HostEscapes = new();       // actor -> escapes used this level
    private static readonly Dictionary<int, float> HostStompAt = new();     // actor -> last stomp
    private sealed class Chase { public float Start, Last; public bool Rolled; }
    private static readonly Dictionary<long, Chase> Chases = new();

    private static readonly Dictionary<int, GameObject> Bubbles = new();   // avatar view id -> bubble
    private static readonly RaycastHit[] Hits = new RaycastHit[12];
    private static Material _bubbleMaterial;

    private static string T(string en, string ru) => CardCollection.T(en, ru);

    internal static int Level(CardPerk perk)
    {
        if (ModConfig.CardsEnabled == null || !ModConfig.CardsEnabled.Value) return 0;
        string saved = ModConfig.CardCollection.Value ?? "";
        if (saved != _levelsFrom)
        {
            var counts = CardCollection.Counts;
            foreach (var p in CardRules.Perks) LocalLevels[(int)p] = CardRules.PerkLevel(counts, p);
            _levelsFrom = saved;
        }
        return LocalLevels[(int)perk];
    }

    private void Update()
    {
        var level = (Object)LevelGenerator.Instance;
        if (level != _level)
        {
            _level = level; _bubbleUses = 0; _bubbleLeft = 0; _bubbleUntil = 0f; _sentLevels = null;
            HostEscapes.Clear(); Chases.Clear(); HostStompAt.Clear();
        }
        SendLevels();
        if (_bubbleLeft > 0 && Time.time >= _bubbleUntil) { _bubbleLeft = 0; ShowBubble(PlayerAvatar.instance, 0f); }
        TryStomp();
    }

    // ---- levels to the host ------------------------------------------------------------------------------

    private static void SendLevels()
    {
        if (!PhotonNetwork.InRoom || PhotonNetwork.IsMasterClient) return;
        string now = Level(CardPerk.Stomp) + "," + Level(CardPerk.Bubble) + "," + Level(CardPerk.Escape);
        if (now == _sentLevels) return;
        _sentLevels = now;
        Raise(new object[] { (byte)Op.Levels, Level(CardPerk.Stomp), Level(CardPerk.Bubble), Level(CardPerk.Escape) }, ReceiverGroup.MasterClient);
    }

    private static int HostLevel(PlayerAvatar player, CardPerk perk)
    {
        if (player == null) return 0;
        if (player.isLocal) return Level(perk);
        var owner = player.photonView != null ? player.photonView.Owner : null;
        return owner != null && HostLevels.TryGetValue(owner.ActorNumber, out var levels) ? levels[(int)perk] : 0;
    }

    private static void Raise(object[] data, ReceiverGroup group) =>
        PhotonNetwork.RaiseEvent(EventCode, data, new RaiseEventOptions { Receivers = group }, SendOptions.SendReliable);

    /// <summary>ModNetwork: every message of <see cref="EventCode"/>; <paramref name="fromHost"/> = sent by the host.</summary>
    internal static void HandleEvent(EventData e, bool fromHost)
    {
        if (e.CustomData is not object[] d || d.Length < 1 || d[0] is not byte op) return;
        try
        {
            switch ((Op)op)
            {
                case Op.Levels when PhotonNetwork.IsMasterClient && d.Length == 4 && d[1] is int s && d[2] is int b && d[3] is int x:
                    HostLevels[e.Sender] = new[] { Mathf.Clamp(s, 0, CardRules.MaxPerkLevel), Mathf.Clamp(b, 0, CardRules.MaxPerkLevel), Mathf.Clamp(x, 0, CardRules.MaxPerkLevel) };
                    break;
                case Op.Stomp when PhotonNetwork.IsMasterClient && d.Length == 2 && d[1] is int index:
                    HostStomp(Sender(e.Sender), index);
                    break;
                case Op.Escaped when fromHost:
                    Escaped();
                    break;
                case Op.Bubble when d.Length == 3 && d[1] is int view && d[2] is float seconds:
                    var who = SemiFunc.PlayerAvatarGetFromPhotonID(view);
                    if (who != null && who.photonView != null && who.photonView.Owner != null && who.photonView.Owner.ActorNumber == e.Sender)
                        ShowBubble(who, Mathf.Clamp(seconds, 0f, CardRules.BubbleSeconds));
                    break;
            }
        }
        catch (System.Exception ex) { Plugin.Log.LogWarning("[Cards] Perk message ignored: " + ex.Message); }
    }

    private static PlayerAvatar Sender(int actor)
    {
        foreach (var p in SemiFunc.PlayerGetList())
            if (p != null && p.photonView != null && p.photonView.Owner != null && p.photonView.Owner.ActorNumber == actor) return p;
        return null;
    }

    // ---- Bubble (the hurt player's client) ---------------------------------------------------------------

    [HarmonyPatch(typeof(PlayerHealth), nameof(PlayerHealth.Hurt))]
    private static class Hurt
    {
        // After the difficulty scaling, level modifiers and shields: the bubble takes what is left.
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Last - 1)]
        private static bool Prefix(PlayerHealth __instance, ref int damage, bool hurtByHeal, bool __runOriginal)
        {
            if (!__runOriginal) return false;
            var avatar = __instance.playerAvatar;
            if (hurtByHeal || damage <= 0 || avatar == null || !avatar.isLocal || __instance.invincibleTimer > 0f || __instance.godMode ||
                avatar.deadSet || GameDirector.instance == null || GameDirector.instance.currentState != GameDirector.gameState.Main)
                return true;
            if (_bubbleLeft <= 0 && Monsters.MonsterAfflictions.DotDamage <= 0)
            {
                int level = Level(CardPerk.Bubble);
                if (level > 0 && _bubbleUses < CardRules.Uses(CardPerk.Bubble, level) && Random.value < CardRules.Chance(CardPerk.Bubble, level))
                {
                    _bubbleUses++;
                    _bubbleLeft = CardRules.BubbleAbsorb(level);
                    _bubbleUntil = Time.time + CardRules.BubbleSeconds;
                    ShowBubble(avatar, CardRules.BubbleSeconds);
                    if (PhotonNetwork.InRoom && avatar.photonView != null)
                        Raise(new object[] { (byte)Op.Bubble, avatar.photonView.ViewID, CardRules.BubbleSeconds }, ReceiverGroup.Others);
                    HudNotify.Toast(T($"BUBBLE! BLOCKS {_bubbleLeft} DAMAGE FOR {CardRules.BubbleSeconds:0} S", $"ПУЗЫРЬ! ПОГЛОТИТ {_bubbleLeft} УРОНА ЗА {CardRules.BubbleSeconds:0} С"),
                        HudStyle.Good, 2.5f, "card_bubble");
                    Sound("ping_upgrade", .45f, avatar.transform.position);
                }
            }
            if (_bubbleLeft <= 0 || Time.time >= _bubbleUntil) return true;
            damage = CardRules.Absorb(damage, ref _bubbleLeft);
            if (_bubbleLeft <= 0)
            {
                ShowBubble(avatar, 0f);
                if (PhotonNetwork.InRoom && avatar.photonView != null)
                    Raise(new object[] { (byte)Op.Bubble, avatar.photonView.ViewID, 0f }, ReceiverGroup.Others);
            }
            return damage > 0;
        }
    }

    private static void ShowBubble(PlayerAvatar who, float seconds)
    {
        if (who == null || who.photonView == null) return;
        int key = who.photonView.ViewID;
        if (Bubbles.TryGetValue(key, out var old) && old != null) Destroy(old);
        Bubbles.Remove(key);
        if (seconds <= 0f) return;
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "IHM Card Bubble";
        Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(who.transform, false);
        go.transform.localPosition = new Vector3(0f, .9f, 0f);
        go.transform.localScale = Vector3.one * 1.9f;
        if (_bubbleMaterial == null)
        {
            var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            _bubbleMaterial = new Material(shader) { name = "IHM Card Bubble", color = new Color(.45f, .85f, 1f, .18f), hideFlags = HideFlags.HideAndDontSave };
        }
        var renderer = go.GetComponent<Renderer>();
        renderer.sharedMaterial = _bubbleMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        // The owner sees it from inside: keep it out of their own camera's way.
        if (who.isLocal) go.transform.localScale = Vector3.one * 2.4f;
        Bubbles[key] = go;
        Destroy(go, seconds);
    }

    // ---- Stomp (spotted by the jumper, applied by the host) ----------------------------------------------

    private static void TryStomp()
    {
        var controller = PlayerController.instance;
        if (controller == null || controller.rb == null || controller.playerAvatarScript == null || !SemiFunc.RunIsLevel()) return;
        if (controller.CollisionGrounded != null && controller.CollisionGrounded.Grounded) { _stompRolled = false; return; }
        if (_stompRolled || controller.rb.velocity.y > -1.5f || controller.playerAvatarScript.isDisabled) return;
        int level = Level(CardPerk.Stomp);
        if (level <= 0) return;
        var from = controller.transform.position + Vector3.up * .4f;
        int count = Physics.SphereCastNonAlloc(from, .35f, Vector3.down, Hits, .9f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var c = Hits[i].collider;
            if (c == null || c.GetComponentInParent<PlayerAvatar>() != null || c.GetComponentInParent<PlayerController>() != null) continue;
            var parent = c.GetComponentInParent<EnemyParent>();
            var enemy = parent != null && parent.Spawned ? parent.Enemy : null;
            if (enemy == null) continue;
            _stompRolled = true; // one try per landing
            if (Random.value >= CardRules.Chance(CardPerk.Stomp, level)) return;
            var v = controller.rb.velocity;
            controller.rb.velocity = new Vector3(v.x, 6f, v.z);
            HudNotify.Toast(T("STOMP! THE MONSTER IS STUNNED", "ПРЫЖОК НА МОНСТРА! ОН ОГЛУШЁН"), HudStyle.Good, 2f, "card_stomp");
            Sound("sticky_hit", .5f, controller.transform.position);
            int index = SemiFunc.EnemyGetIndex(enemy);
            if (SemiFunc.IsMasterClientOrSingleplayer()) HostStomp(controller.playerAvatarScript, index);
            else Raise(new object[] { (byte)Op.Stomp, index }, ReceiverGroup.MasterClient);
            return;
        }
    }

    private static void HostStomp(PlayerAvatar who, int index)
    {
        if (who == null || who.isDisabled) return;
        int level = HostLevel(who, CardPerk.Stomp);
        if (level <= 0) return;
        int key = who.photonView != null ? who.photonView.ViewID : 0;
        if (HostStompAt.TryGetValue(key, out float at) && Time.time - at < 1f) return;
        var enemy = SemiFunc.EnemyGetFromIndex(index);
        if (enemy == null || !enemy.HasStateStunned || enemy.StateStunned == null) return;
        var centre = enemy.CenterTransform != null ? enemy.CenterTransform.position : enemy.transform.position;
        if ((centre - who.transform.position).sqrMagnitude > 36f) return; // the jumper must be on it
        HostStompAt[key] = Time.time;
        enemy.StateStunned.Set(CardRules.StompStun(level));
        Plugin.Log.LogInfo($"[Cards] {SemiFunc.PlayerGetName(who)} stomped a monster: stunned for {CardRules.StompStun(level):0.#} s.");
    }

    // ---- Escape (the host, on a monster's sighting) ------------------------------------------------------

    [HarmonyPatch(typeof(EnemyVision), nameof(EnemyVision.VisionTrigger))]
    private static class Sighting
    {
        [HarmonyPrefix]
        private static bool Prefix(EnemyVision __instance, PlayerAvatar player, bool __runOriginal)
        {
            if (!__runOriginal) return false;
            if (!SemiFunc.IsMasterClientOrSingleplayer() || player == null || __instance.Enemy == null) return true;
            try
            {
                int level = HostLevel(player, CardPerk.Escape);
                if (level <= 0) return true;
                int actor = player.isLocal || player.photonView == null || player.photonView.Owner == null ? -1 : player.photonView.Owner.ActorNumber;
                long key = ((long)__instance.Enemy.GetInstanceID() << 32) ^ (uint)actor;
                float now = Time.time;
                if (!Chases.TryGetValue(key, out var chase) || now - chase.Last > 8f) Chases[key] = chase = new Chase { Start = now };
                chase.Last = now;
                // One try per chase, once it is under way.
                if (chase.Rolled || now - chase.Start < 1.5f) return true;
                chase.Rolled = true;
                HostEscapes.TryGetValue(actor, out int used);
                if (used >= CardRules.Uses(CardPerk.Escape, level) || Random.value >= CardRules.Chance(CardPerk.Escape, level)) return true;
                HostEscapes[actor] = used + 1;
                var enemy = __instance.Enemy;
                __instance.DisableVision(CardRules.EscapeBlindSeconds);
                enemy.DisableChase(CardRules.EscapeBlindSeconds);
                int id = player.photonView != null ? player.photonView.ViewID : -1;
                if (__instance.VisionTriggered.ContainsKey(id)) __instance.VisionTriggered[id] = false;
                if (__instance.VisionsTriggered.ContainsKey(id)) __instance.VisionsTriggered[id] = 0;
                if (enemy.CurrentState is EnemyState.ChaseBegin or EnemyState.Chase or EnemyState.ChaseSlow) enemy.CurrentState = EnemyState.ChaseEnd;
                if (player.isLocal) Escaped();
                else Raise(new object[] { (byte)Op.Escaped }, new RaiseEventOptions { TargetActors = new[] { actor } });
                Plugin.Log.LogInfo($"[Cards] {SemiFunc.PlayerGetName(player)} escaped a chase.");
                return false;
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Cards] Escape check skipped: " + e.Message); return true; }
        }
    }

    private static void Raise(object[] data, RaiseEventOptions options) =>
        PhotonNetwork.RaiseEvent(EventCode, data, options, SendOptions.SendReliable);

    private static void Escaped()
    {
        var controller = PlayerController.instance;
        if (controller != null) controller.OverrideSpeed(CardRules.EscapeBurstSpeed, CardRules.EscapeBurstSeconds);
        HudNotify.Toast(T("YOU SLIPPED AWAY! THE MONSTER LOST YOU", "ВЫ ОТОРВАЛИСЬ! МОНСТР ПОТЕРЯЛ ВАС"), HudStyle.Good, 2.5f, "card_escape");
        if (controller != null) Sound("courier_poof", .45f, controller.transform.position);
    }

    private static void Sound(string key, float volume, Vector3 at)
    {
        try { Visuals.ItemAudio.Cue(key, volume).Play(at); } catch { }
    }

    // ---- album text -----------------------------------------------------------------------------------------

    internal static string Name(CardPerk perk) => perk switch
    {
        CardPerk.Stomp => T("STOMP", "ПРЫЖОК НА МОНСТРА"),
        CardPerk.Bubble => T("BUBBLE", "ПУЗЫРЬ"),
        _ => T("ESCAPE", "ОТРЫВ ОТ ПОГОНИ"),
    };

    /// <summary>What a perk does at a level, for the album.</summary>
    internal static string Describe(CardPerk perk, int level)
    {
        string pct = (CardRules.Chance(perk, level) * 100).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%";
        int uses = CardRules.Uses(perk, level);
        return perk switch
        {
            CardPerk.Bubble => T($"{pct} on a hit: blocks {CardRules.BubbleAbsorb(level)} damage for {CardRules.BubbleSeconds:0} s, {uses}x a level",
                                 $"{pct} при уроне: поглощает {CardRules.BubbleAbsorb(level)} урона за {CardRules.BubbleSeconds:0} с, {uses} р. за уровень"),
            CardPerk.Stomp => T($"{pct} on landing on a monster: stun {CardRules.StompStun(level):0.#} s",
                                $"{pct} при прыжке на монстра: оглушение {CardRules.StompStun(level):0.#} с"),
            _ => T($"{pct} in a chase: the monster loses you, {uses}x a level",
                   $"{pct} при погоне: монстр теряет вас, {uses} р. за уровень"),
        };
    }
}
