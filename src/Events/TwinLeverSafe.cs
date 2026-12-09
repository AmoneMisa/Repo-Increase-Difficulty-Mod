using System.Collections.Generic;
using ExitGames.Client.Photon;
using HarmonyLib;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;

namespace IncreaseHardMod.Events;

/// <summary>
/// Twin-Lever Safe (random level event): a safe stands somewhere on the level, with two levers, A and B, in two other
/// rooms. It opens only while two different players hold the interact key at both levers at the same time for a
/// moment. Inside: team money plus a bonus (an upgrade, a skill point for everyone, a costume piece or a cosmetic box).
///
/// Authority: the HOST rolls the event, places the props, decides who holds which lever and opens the safe. Guests
/// report "I am holding lever A/B" several times a second while they hold the key (event 149); the host checks they
/// really stand there. The host broadcasts the whole state (event 148) and every client builds the same local props.
/// Nothing here is a network object.
/// </summary>
internal static class TwinLeverSafe
{
    internal const byte EventCode = 148, HoldCode = 149;
    private const byte Locked = 0, Open = 1;
    internal static readonly Vector3 SafeSize = new(1f, 1.2f, .85f), LeverSize = new(.5f, 1.3f, .45f);
    private const string StatusKey = "ihm.safe";

    // ---- state (host authoritative, mirrored on clients)
    private static string _key = "";
    private static bool _has, _pending;
    private static Vector3 _safe;
    private static float _safeYaw;
    private static readonly Vector3[] Levers = new Vector3[2];
    private static readonly float[] LeverYaw = new float[2];
    private static byte _phase, _held; // _held: bit 0 lever A, bit 1 lever B
    private static float _progress;
    private static int _money;
    private static SafeBonus _bonus;
    private static string _bonusItem = "";

    // ---- host only
    private sealed class Report { public int Lever; public float At; }
    private static readonly Dictionary<int, Report> Reports = new(); // actor -> latest hold report
    private static string _sent;
    private static float _nextSync;

    // ---- local
    private static SafeVisual _safeVisual;
    private static readonly LeverVisual[] LeverVisuals = new LeverVisual[2];
    private static int _myLever = -1;
    private static float _nextReport;
    private static bool _introShown;
    private static byte _shownPhase;

    private static bool Host => SemiFunc.IsMasterClientOrSingleplayer();
    private static bool Russian => Localization.GameLanguage.Russian;

    private static void Clear()
    {
        if (_safeVisual != null) Object.Destroy(_safeVisual.gameObject);
        for (int i = 0; i < 2; i++)
            if (LeverVisuals[i] != null) Object.Destroy(LeverVisuals[i].gameObject);
        _has = false; _key = ""; _phase = Locked; _held = 0; _progress = 0f; _money = 0; _bonus = SafeBonus.None; _bonusItem = "";
        Reports.Clear(); _sent = null; _myLever = -1; _introShown = false; _shownPhase = Locked;
        Hud.HudNotify.Clear(StatusKey);
    }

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
            float chance = Testing.TestShortcuts.ForceSafe.Value ? 100f : ModConfig.SafeEventChancePercent.Value;
            _pending = level && (ModConfig.SafeEventEnabled.Value || Testing.TestShortcuts.ForceSafe.Value) && SemiFunc.IsMultiplayer() &&
                       LevelEventRules.RollSafe(Random.value, chance, EventProps.Living());
        }
    }

    internal static IEnumerable<Vector3> Positions()
    {
        if (!_has || _key != EventProps.LevelKey()) yield break;
        yield return _safe;
        yield return Levers[0];
        yield return Levers[1];
    }

    // ================================================================ per frame (ModNetwork.Update)

    internal static void Tick()
    {
        try
        {
            if (LevelGenerator.Instance == null || !LevelGenerator.Instance.Generated) return;
            if (Host && _pending) { _pending = false; Place(); }
            if (!_has || _key != EventProps.LevelKey()) { if (_has && !Host) Clear(); return; }
            Build();
            WatchHold();
            if (Host) HostTick();
            ClientTick();
        }
        catch (System.Exception e) { Plugin.Log.LogWarning("[Safe] Tick failed: " + e); }
    }

    // ================================================================ host: placement

    private static void Place()
    {
        var spots = EventProps.Spots(SafeSize, EventProps.Occupied());
        var truck = EventProps.Truck();
        // The safe goes away from the truck (with some chance in it); each candidate is tried until two lever spots fit around it.
        var scored = new List<(EventProps.Spot Spot, float Score)>();
        foreach (var s in spots)
            scored.Add((s, (truck.HasValue ? Mathf.Min((s.Floor - truck.Value).magnitude, 60f) : 30f) * Random.Range(.6f, 1f)));
        scored.Sort((a, b) => b.Score.CompareTo(a.Score));
        var leverSpots = EventProps.Spots(LeverSize, EventProps.Occupied());
        foreach (var (safe, _) in scored)
        {
            var levers = new List<EventProps.Spot>();
            foreach (var s in leverSpots)
            {
                float d = Vector3.Distance(s.Floor, safe.Floor);
                if (d >= SafeRules.MinSafeGap && d <= SafeRules.MaxSafeGap && (s.Room == null || s.Room != safe.Room)) levers.Add(s);
            }
            for (int tries = 0; tries < 60 && levers.Count >= 2; tries++)
            {
                var a = levers[Random.Range(0, levers.Count)];
                var b = levers[Random.Range(0, levers.Count)];
                if (Vector3.Distance(a.Floor, b.Floor) < SafeRules.MinLeverGap || a.Room != null && a.Room == b.Room) continue;
                _key = EventProps.LevelKey();
                _has = true;
                _safe = safe.Floor; _safeYaw = safe.Yaw;
                Levers[0] = a.Floor; LeverYaw[0] = a.Yaw;
                Levers[1] = b.Floor; LeverYaw[1] = b.Yaw;
                _phase = Locked;
                Plugin.Log.LogInfo($"[Safe] Safe at {_safe}, levers at {Levers[0]} and {Levers[1]}.");
                return;
            }
        }
        Plugin.Log.LogInfo("[Safe] No room for the safe and two levers on this level.");
    }

    // ================================================================ host: running

    private static void HostTick()
    {
        if (_phase == Locked)
        {
            int a = Holder(0), b = Holder(1);
            byte held = (byte)((a != 0 ? 1 : 0) | (b != 0 ? 2 : 0));
            bool both = SafeRules.BothHeld(a, b);
            _progress = SafeRules.Progress(_progress, both, Time.deltaTime);
            if (held != _held) { _held = held; _nextSync = 0f; }
            if (_progress >= SafeRules.HoldSeconds) OpenSafe();
        }
        Broadcast(force: false);
    }

    // The actor holding a lever, or 0: a fresh report from a living player who really stands at it.
    private static int Holder(int lever)
    {
        float now = Time.time;
        foreach (var kv in Reports)
        {
            if (kv.Value.Lever != lever || now - kv.Value.At > SafeRules.ReportTimeout) continue;
            var avatar = Avatar(kv.Key);
            if (EventProps.Near(avatar, Levers[lever], SafeRules.LeverRadius + .6f)) return kv.Key;
        }
        return 0;
    }

    private static PlayerAvatar Avatar(int actor)
    {
        if (PhotonNetwork.LocalPlayer != null && actor == PhotonNetwork.LocalPlayer.ActorNumber) return SemiFunc.PlayerAvatarLocal();
        string steam = Skills.SkillStore.SteamIdOfActor(actor);
        return string.IsNullOrEmpty(steam) ? null : SemiFunc.PlayerAvatarGetFromSteamID(steam);
    }

    private static void OpenSafe()
    {
        _phase = Open;
        _held = 3;
        _money = SafeRules.Money(Random.value, ModConfig.SafeMoneyMin.Value, ModConfig.SafeMoneyMax.Value, Difficulty.Steps);
        Quests.QuestMoney.Grant(_money);
        _bonus = SafeRules.Bonus(Random.value, ModConfig.CostumeRewardsEnabled.Value);
        var front = _safe + Quaternion.Euler(0f, _safeYaw, 0f) * new Vector3(0f, 0f, SafeSize.z * .5f + .6f) + Vector3.up * .8f;
        if (_bonus == SafeBonus.Upgrade)
        {
            var item = Quests.QuestRewards.PickAvailableUpgrade();
            if (item != null && Quests.QuestRewards.SpawnItemAt(item, front, Quaternion.Euler(0f, _safeYaw, 0f)))
                _bonusItem = Quests.QuestRewards.Label(item);
            else _bonus = SafeBonus.SkillPoint;
        }
        else if (_bonus == SafeBonus.Cosmetic && Quests.QuestRewards.SpawnCosmetic(Quests.QuestRank.F, front) == null)
            _bonus = SafeBonus.SkillPoint;
        if (_bonus == SafeBonus.Costume) Cosmetics.CostumeRewards.GrantToAll("twin-lever safe");
        if (_bonus == SafeBonus.SkillPoint) Quests.QuestRewards.GrantSkillPointsToAll(1, "twin-lever safe");
        Plugin.Log.LogInfo($"[Safe] Opened: ${_money} + {_bonus} {_bonusItem}.");
        Broadcast(force: true);
    }

    /// <summary>Host: a guest reports holding (0/1) or letting go of (255) a lever.</summary>
    internal static void HandleHold(EventData e)
    {
        if (!Host || !_has || e.CustomData is not byte lever || lever > 1 && lever != 255) return;
        SetReport(e.Sender, lever);
    }

    private static void SetReport(int actor, byte lever)
    {
        if (lever == 255) { Reports.Remove(actor); return; }
        if (!Reports.TryGetValue(actor, out var r)) Reports[actor] = r = new Report();
        r.Lever = lever;
        r.At = Time.time;
    }

    // ================================================================ every client

    // The local player holding the interact key at a lever. Reports go to the host while held, and once on letting go.
    private static void WatchHold()
    {
        int lever = -1;
        var me = SemiFunc.PlayerAvatarLocal();
        bool busy = (ChatManager.instance != null && ChatManager.instance.chatActive) || Skills.SkillTreeScreen.IsOpen;
        if (_phase == Locked && !busy && SemiFunc.InputHold(InputKey.Interact))
            for (int i = 0; i < 2; i++)
                if (EventProps.Near(me, Levers[i], SafeRules.LeverRadius)) { lever = i; break; }
        if (lever == _myLever && (lever < 0 || Time.time < _nextReport)) return;
        _myLever = lever;
        _nextReport = Time.time + .2f;
        byte wire = lever < 0 ? (byte)255 : (byte)lever;
        if (Host) SetReport(LocalActor(), wire);
        else if (PhotonNetwork.InRoom)
            PhotonNetwork.RaiseEvent(HoldCode, wire, new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient }, SendOptions.SendUnreliable);
    }

    private static int LocalActor() => PhotonNetwork.LocalPlayer != null && PhotonNetwork.LocalPlayer.ActorNumber != 0 ? PhotonNetwork.LocalPlayer.ActorNumber : 1;

    private static void Build()
    {
        if (_safeVisual == null) _safeVisual = SafeVisual.Create(_safe, _safeYaw);
        for (int i = 0; i < 2; i++)
            if (LeverVisuals[i] == null) LeverVisuals[i] = LeverVisual.Create(Levers[i], LeverYaw[i], i);
    }

    private static void ClientTick()
    {
        bool open = _phase == Open;
        _safeVisual.Set(open, _held, _progress / SafeRules.HoldSeconds);
        for (int i = 0; i < 2; i++)
            LeverVisuals[i].Set((_held & (1 << i)) != 0 || i == _myLever, open, _held == 3 && !open);

        if (!_introShown)
        {
            _introShown = true;
            if (!open)
                Hud.HudNotify.Toast(Russian ? "НА УРОВНЕ СПРЯТАН СЕЙФ: НАЙДИТЕ РЫЧАГИ A И B И ТЯНИТЕ ИХ ВДВОЁМ"
                    : "A SAFE IS HIDDEN ON THIS LEVEL: FIND LEVERS A AND B AND PULL THEM TOGETHER", Hud.HudStyle.Title, 6f, "ihm.safe.intro");
        }
        if (_phase != _shownPhase)
        {
            _shownPhase = _phase;
            if (open)
            {
                _safeVisual.Opened();
                EventProps.Focus((Russian ? "СЕЙФ ОТКРЫТ: " : "SAFE OPEN: ") + PrizeText(), new Color(1f, .82f, .3f));
            }
        }
        Status();
    }

    private static string PrizeText()
    {
        string money = "$" + _money.ToString("N0");
        string bonus = _bonus switch
        {
            SafeBonus.Upgrade => (Russian ? "УЛУЧШЕНИЕ" : "UPGRADE") + (string.IsNullOrEmpty(_bonusItem) ? "" : ": " + _bonusItem.ToUpperInvariant()),
            SafeBonus.SkillPoint => Russian ? "ОЧКО НАВЫКА ВСЕМ" : "A SKILL POINT FOR EVERYONE",
            SafeBonus.Costume => Russian ? "ЧАСТЬ КОСТЮМА ВСЕМ" : "A COSTUME PIECE FOR EVERYONE",
            SafeBonus.Cosmetic => Russian ? "КОСМЕТИЧЕСКИЙ ЯЩИК" : "A COSMETIC BOX",
            _ => "",
        };
        return bonus.Length == 0 ? money : money + " + " + bonus;
    }

    // The prompt line in the upper centre while the local player stands at a lever or by the safe.
    private static void Status()
    {
        if (_phase != Locked) return;
        var me = SemiFunc.PlayerAvatarLocal();
        string other(int i) => (_held & (1 << (1 - i))) != 0
            ? (Russian ? "ВТОРОЙ ДЕРЖАТ" : "THE OTHER ONE IS HELD")
            : (Russian ? "ВТОРОЙ НИКТО НЕ ДЕРЖИТ" : "NOBODY HOLDS THE OTHER ONE");
        for (int i = 0; i < 2; i++)
        {
            if (!EventProps.Near(me, Levers[i], SafeRules.LeverRadius + 1f)) continue;
            string name = i == 0 ? "A" : "B";
            string text = _myLever == i
                ? (Russian ? $"ДЕРЖИТЕ РЫЧАГ {name} · {other(i)}" : $"HOLDING LEVER {name} · {other(i)}")
                : (Russian ? $"[{EventProps.InteractKey()}] ДЕРЖАТЬ РЫЧАГ {name}" : $"HOLD [{EventProps.InteractKey()}] ON LEVER {name}");
            Hud.HudNotify.Status(StatusKey, text, Hud.HudStyle.Caution);
            return;
        }
        if (EventProps.Near(me, _safe, 3f))
            Hud.HudNotify.Status(StatusKey, Russian ? "ЗАПЕРТО: ДВА ИГРОКА ДОЛЖНЫ ОДНОВРЕМЕННО ДЕРЖАТЬ РЫЧАГИ A И B"
                : "LOCKED: TWO PLAYERS MUST HOLD LEVERS A AND B AT THE SAME TIME", Hud.HudStyle.Caution);
    }

    // ================================================================ pings

    internal static bool TryAim(Ray ray, float maxDistance, out Vector3 marker, out float distance, out string label, bool info)
    {
        marker = default; distance = float.MaxValue; label = null;
        if (!_has || _key != EventProps.LevelKey() || _phase != Locked) return false;
        if (Patches.Effects.PingTargets.RayBox(ray, _safe, _safeYaw, SafeSize, maxDistance, out float d) && d < distance)
        {
            distance = d; marker = _safe + Vector3.up * SafeSize.y * .5f;
            label = Russian ? (info ? "Сейф (два рычага одновременно)" : "Сейф") : (info ? "Safe (two levers at once)" : "Safe");
        }
        for (int i = 0; i < 2; i++)
            if (Patches.Effects.PingTargets.RayBox(ray, Levers[i], LeverYaw[i], LeverSize, maxDistance, out d) && d < distance)
            {
                distance = d; marker = Levers[i] + Vector3.up * LeverSize.y * .6f;
                string name = i == 0 ? "A" : "B";
                label = Russian ? "Рычаг " + name : "Lever " + name;
            }
        return distance < float.MaxValue;
    }

    internal static void Flare(Vector3 near, float seconds)
    {
        if (_safeVisual != null && (near - _safe).sqrMagnitude < 4f) _safeVisual.Flare(seconds);
        for (int i = 0; i < 2; i++)
            if (LeverVisuals[i] != null && (near - Levers[i]).sqrMagnitude < 4f) LeverVisuals[i].Flare(seconds);
    }

    // ================================================================ sync

    private static void Broadcast(bool force)
    {
        if (!SemiFunc.IsMultiplayer() || !PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient || !_has) return;
        float now = Time.time;
        string signature = $"{_key}|{_phase}|{_held}|{PhotonNetwork.CurrentRoom.PlayerCount}";
        bool moving = _held == 3 && _phase == Locked;
        if (!force && signature == _sent && !(moving && now >= _nextSync) && now < _nextSync + 8f) return;
        _sent = signature;
        _nextSync = now + .15f;
        var pos = new[]
        {
            _safe.x, _safe.y, _safe.z, _safeYaw,
            Levers[0].x, Levers[0].y, Levers[0].z, LeverYaw[0],
            Levers[1].x, Levers[1].y, Levers[1].z, LeverYaw[1],
            _progress,
        };
        PhotonNetwork.RaiseEvent(EventCode, new object[] { _key, pos, _phase, _held, _money, (byte)_bonus, _bonusItem ?? "" },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
    }

    internal static void HandleEvent(EventData e)
    {
        if (e.CustomData is not object[] d || d.Length != 7 || d[0] is not string key || key.Length > 256 ||
            d[1] is not float[] pos || pos.Length != 13 || d[2] is not byte phase || phase > Open || d[3] is not byte held || held > 3 ||
            d[4] is not int money || money < 0 || d[5] is not byte bonus || bonus > (byte)SafeBonus.Cosmetic || d[6] is not string item || item.Length > 96)
            return;
        foreach (var f in pos) if (!Networking.NetworkPayload.Finite(f) || Mathf.Abs(f) > 100000f) return;
        var safe = new Vector3(pos[0], pos[1], pos[2]);
        if (key != _key || (safe - _safe).sqrMagnitude > .01f)
        {
            Clear();
            _key = key;
            _has = true;
            // First sight of an already opened safe (a late joiner): show it open, no announcement.
            _shownPhase = phase;
            _introShown = phase == Open;
        }
        _safe = safe; _safeYaw = pos[3];
        Levers[0] = new Vector3(pos[4], pos[5], pos[6]); LeverYaw[0] = pos[7];
        Levers[1] = new Vector3(pos[8], pos[9], pos[10]); LeverYaw[1] = pos[11];
        _progress = pos[12];
        _phase = phase; _held = held; _money = money; _bonus = (SafeBonus)bonus; _bonusItem = item;
    }
}

/// <summary>Local safe prop: a squat steel safe with a round door, a dial and two lamps for levers A and B.</summary>
internal sealed class SafeVisual : MonoBehaviour
{
    private static readonly Color Off = new(.25f, .05f, .05f), Held = new(1f, .65f, .15f), Done = new(.35f, 1f, .4f);
    private Transform _door, _dial;
    private readonly Material[] _lamps = new Material[2];
    private Light _inside, _beacon;
    private float _openedAt = -10f, _flareUntil = -10f;
    private bool _open;
    private float _progress;

    internal static SafeVisual Create(Vector3 floor, float yaw)
    {
        var root = new GameObject("IHM Twin-Lever Safe");
        root.transform.SetPositionAndRotation(floor, Quaternion.Euler(0f, yaw, 0f));
        var v = root.AddComponent<SafeVisual>();
        v.Build();
        return v;
    }

    internal void Flare(float seconds) => _flareUntil = Mathf.Max(_flareUntil, Time.time + Mathf.Max(.5f, seconds));

    private void Build()
    {
        var s = TwinLeverSafe.SafeSize;
        var steel = EventProps.Mat(new Color(.2f, .23f, .26f), 0f, .55f, .8f);
        var dark = EventProps.Mat(new Color(.08f, .08f, .09f), 0f, .3f, .6f);
        var brass = EventProps.Mat(new Color(.85f, .65f, .25f), .3f, .7f, .9f);
        var gold = EventProps.Mat(new Color(1f, .8f, .3f), 1.6f, .8f, 1f);
        // Body: back, sides, top and bottom as solid walls (the front is the door), so the open safe shows its inside.
        const float t = .08f;
        EventProps.Part(transform, PrimitiveType.Cube, "Back", new Vector3(0f, s.y * .5f, -s.z * .5f + t * .5f), new Vector3(s.x, s.y, t), steel, true);
        EventProps.Part(transform, PrimitiveType.Cube, "Left", new Vector3(-s.x * .5f + t * .5f, s.y * .5f, 0f), new Vector3(t, s.y, s.z), steel, true);
        EventProps.Part(transform, PrimitiveType.Cube, "Right", new Vector3(s.x * .5f - t * .5f, s.y * .5f, 0f), new Vector3(t, s.y, s.z), steel, true);
        EventProps.Part(transform, PrimitiveType.Cube, "Top", new Vector3(0f, s.y - t * .5f, 0f), new Vector3(s.x, t, s.z), steel, true);
        EventProps.Part(transform, PrimitiveType.Cube, "Bottom", new Vector3(0f, t * .5f, 0f), new Vector3(s.x, t, s.z), steel, true);
        EventProps.Part(transform, PrimitiveType.Cube, "Inside", new Vector3(0f, s.y * .5f, 0f), new Vector3(s.x - 2 * t, s.y - 2 * t, s.z - 2 * t), dark, false);
        // A heap of gold inside, seen once the door swings open.
        EventProps.Part(transform, PrimitiveType.Cube, "Gold", new Vector3(0f, t + .1f, 0f), new Vector3(s.x * .6f, .2f, s.z * .5f), gold, false);
        // Feet.
        foreach (var (x, z) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
            EventProps.Part(transform, PrimitiveType.Cube, "Foot", new Vector3(x * (s.x * .5f - .08f), -.02f, z * (s.z * .5f - .08f)), new Vector3(.12f, .06f, .12f), dark, false);

        // Door: hinged on the left edge, a thick plate with a round dial and a spoked handle.
        _door = new GameObject("Door Hinge").transform;
        _door.SetParent(transform, false);
        _door.localPosition = new Vector3(-s.x * .5f, s.y * .5f, s.z * .5f);
        EventProps.Part(_door, PrimitiveType.Cube, "Door", new Vector3(s.x * .5f, 0f, -.04f), new Vector3(s.x, s.y, .08f), steel, true);
        EventProps.Part(_door, PrimitiveType.Cube, "Rim", new Vector3(s.x * .5f, 0f, .002f), new Vector3(s.x * .86f, s.y * .86f, .01f), dark, false);
        _dial = EventProps.Part(_door, PrimitiveType.Cylinder, "Dial", new Vector3(s.x * .5f, .12f, .03f), new Vector3(.26f, .03f, .26f), brass, false, new Vector3(90f, 0f, 0f));
        EventProps.Part(_dial, PrimitiveType.Cube, "Mark", new Vector3(0f, 1.1f, .38f), new Vector3(.08f, .2f, .3f), dark, false);
        for (int i = 0; i < 3; i++)
            EventProps.Part(_door, PrimitiveType.Cylinder, "Spoke", new Vector3(s.x * .5f, -.22f, .05f), new Vector3(.03f, .12f, .03f), brass, false, new Vector3(0f, 0f, i * 60f));

        // Lamps for levers A and B on the top edge, labelled.
        for (int i = 0; i < 2; i++)
        {
            _lamps[i] = EventProps.Mat(Off, 1f);
            float x = (i == 0 ? -1f : 1f) * s.x * .22f;
            EventProps.Part(transform, PrimitiveType.Sphere, "Lamp", new Vector3(x, s.y + .06f, s.z * .3f), Vector3.one * .12f, _lamps[i], false);
            var label = EventProps.Label(transform, new Vector3(x, s.y + .22f, s.z * .3f), i == 0 ? "A" : "B", 2.2f, new Color(1f, .9f, .7f));
            label.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // readable from the front of the safe
        }

        _inside = EventProps.Lamp(transform, new Vector3(0f, s.y * .5f, .1f), new Color(1f, .8f, .35f), 3f, 0f);
        _beacon = EventProps.Lamp(transform, new Vector3(0f, s.y + .4f, .4f), new Color(1f, .78f, .32f), 3.5f, .8f);
        EventProps.Obstacle(gameObject, s);
    }

    internal void Set(bool open, byte held, float progress)
    {
        _open = open;
        _progress = Mathf.Clamp01(progress);
        for (int i = 0; i < 2; i++)
            EventProps.Glow(_lamps[i], open ? Done : (held & (1 << i)) != 0 ? Held : Off, open || (held & (1 << i)) != 0 ? 2.2f : .8f);
    }

    internal void Opened()
    {
        _openedAt = Time.time;
        try { Visuals.ItemAudio.Cue("ping_upgrade", .8f).Play(transform.position); }
        catch (System.Exception e) { Plugin.Log.LogWarning("[Safe] Open sound failed: " + e.Message); }
    }

    private void Update()
    {
        if (_door == null) return;
        float now = Time.time;
        // The door swings open over a second; an already open safe (late join) shows it open.
        float swing = !_open ? 0f : _openedAt < 0f ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((now - _openedAt) / 1.1f));
        _door.localRotation = Quaternion.Euler(0f, -105f * swing, 0f);
        // The dial spins while both levers are held, faster as the lock gives.
        if (!_open && _progress > 0f) _dial.Rotate(0f, (200f + 600f * _progress) * Time.deltaTime, 0f, Space.Self);
        _inside.intensity = _open ? 1.6f * swing : 0f;
        bool flaring = now < _flareUntil;
        _beacon.enabled = !_open;
        _beacon.intensity = flaring ? 2.4f + Patches.Effects.PingTargets.FlarePulse(_flareUntil) : .6f + .25f * Mathf.Sin(now * 2f);
    }
}

/// <summary>Local lever prop: a post with a lever that swings down while someone holds it, and a lamp.</summary>
internal sealed class LeverVisual : MonoBehaviour
{
    private Transform _pivot, _label;
    private Material _lamp;
    private Light _light;
    private float _angle = -40f, _flareUntil = -10f;
    private bool _down, _open, _ready, _wasDown;

    internal static LeverVisual Create(Vector3 floor, float yaw, int index)
    {
        var root = new GameObject("IHM Safe Lever " + (index == 0 ? "A" : "B"));
        root.transform.SetPositionAndRotation(floor, Quaternion.Euler(0f, yaw, 0f));
        var v = root.AddComponent<LeverVisual>();
        v.Build(index);
        return v;
    }

    internal void Flare(float seconds) => _flareUntil = Mathf.Max(_flareUntil, Time.time + Mathf.Max(.5f, seconds));

    private void Build(int index)
    {
        var steel = EventProps.Mat(new Color(.22f, .24f, .27f), 0f, .5f, .8f);
        var red = EventProps.Mat(new Color(.75f, .12f, .1f), .2f, .5f, .2f);
        var yellow = EventProps.Mat(new Color(.95f, .75f, .15f), .15f, .4f, .2f);
        EventProps.Part(transform, PrimitiveType.Cube, "Base", new Vector3(0f, .05f, 0f), new Vector3(.5f, .1f, .45f), steel, true);
        EventProps.Part(transform, PrimitiveType.Cube, "Post", new Vector3(0f, .55f, -.1f), new Vector3(.3f, 1f, .18f), steel, true);
        EventProps.Part(transform, PrimitiveType.Cube, "Stripe", new Vector3(0f, .3f, -.005f), new Vector3(.31f, .08f, .01f), yellow, false);
        _pivot = new GameObject("Pivot").transform;
        _pivot.SetParent(transform, false);
        _pivot.localPosition = new Vector3(0f, .85f, .02f);
        EventProps.Part(_pivot, PrimitiveType.Cylinder, "Arm", new Vector3(0f, .22f, 0f), new Vector3(.05f, .22f, .05f), steel, false);
        EventProps.Part(_pivot, PrimitiveType.Sphere, "Knob", new Vector3(0f, .46f, 0f), Vector3.one * .12f, red, false);
        _lamp = EventProps.Mat(new Color(.25f, .05f, .05f), .8f);
        EventProps.Part(transform, PrimitiveType.Sphere, "Lamp", new Vector3(0f, 1.1f, -.1f), Vector3.one * .1f, _lamp, false);
        _label = EventProps.Label(transform, new Vector3(0f, 1.55f, -.1f), index == 0 ? "A" : "B", 4f, new Color(1f, .85f, .4f)).transform;
        _light = EventProps.Lamp(transform, new Vector3(0f, 1.2f, .2f), new Color(1f, .7f, .25f), 3f, .5f);
        EventProps.Obstacle(gameObject, TwinLeverSafe.LeverSize);
    }

    /// <param name="down">Someone holds this lever.</param><param name="open">The safe is open.</param>
    /// <param name="ready">Both levers are held: the lock is giving.</param>
    internal void Set(bool down, bool open, bool ready)
    {
        _down = down || open;
        _open = open;
        _ready = ready;
        if (_down && !_wasDown && !open)
            try { Visuals.ItemAudio.Cue("link_a_activate", .45f).Play(transform.position); }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Safe] Lever sound failed: " + e.Message); }
        _wasDown = _down;
    }

    private void Update()
    {
        if (_pivot == null) return;
        float target = _down ? 45f : -40f;
        _angle = Mathf.MoveTowards(_angle, target, 360f * Time.deltaTime);
        _pivot.localRotation = Quaternion.Euler(_angle, 0f, 0f);
        Color c = _open || _ready ? new Color(.35f, 1f, .4f) : _down ? new Color(1f, .65f, .15f) : new Color(.6f, .1f, .08f);
        EventProps.Glow(_lamp, c, _down || _open ? 2.2f : .9f);
        _light.color = c;
        float now = Time.time;
        _light.intensity = now < _flareUntil ? 2.2f + Patches.Effects.PingTargets.FlarePulse(_flareUntil) : _down ? 1.2f : .5f;
        EventProps.Face(_label);
    }
}
