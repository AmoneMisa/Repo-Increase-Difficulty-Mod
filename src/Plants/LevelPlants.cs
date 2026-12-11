using System.Collections.Generic;
using ExitGames.Client.Photon;
using HarmonyLib;
using IncreaseHardMod.Events;
using IncreaseHardMod.Hud;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace IncreaseHardMod.Plants;

/// <summary>
/// Level plants: Venus flytraps on walls and spore mushrooms on floors (rules in <see cref="PlantRules"/>).
///
/// Authority: the HOST places them when a run level is generated, watches every player's position (snaps, steps),
/// owns every timer and the kill, and broadcasts the whole state (<see cref="EventCode"/>) on each change and every
/// 1.5 s for late joiners. Guests send only "I struggled free" and "I pried it open" (<see cref="RequestCode"/>);
/// the host checks the sender really is the victim, or really stands at the plant. Every client builds the same local
/// props; nothing here is a network object.
/// </summary>
internal static class LevelPlants
{
    internal const byte EventCode = 143, RequestCode = 142;
    private const byte OpEscape = 0, OpRescue = 1;

    internal sealed class Plant
    {
        public PlantKind Kind;
        public Vector3 Pos;   // flytrap: the anchor on the wall at mouth height; spores: the floor
        public float Yaw;     // flytrap: facing out of the wall
        public PlantPhase Phase;
        public int Victim;
        public float Until;   // flytrap eating: when the victim dies (local clock)
        public Vector3 Mouth => Pos + Quaternion.Euler(0f, Yaw, 0f) * Vector3.forward * PlantRules.MouthOut;
        public float Floor => Kind == PlantKind.Flytrap ? Pos.y - PlantRules.MouthHeight : Pos.y;
    }

    private static readonly List<Plant> Plants = new();
    private static readonly Dictionary<int, float> Spored = new(); // actor -> until (local clock)
    private static string _key = "";
    private static bool _pending;

    // host
    private static readonly Dictionary<(int, int), float> Dwell = new();
    private static readonly Dictionary<int, float> Immune = new(), NextLure = new();
    private static bool _dirty;
    private static float _nextSync;

    // local
    private static readonly Dictionary<int, PlantVisual> Visuals = new();
    private static readonly Dictionary<int, SporeCloud> Clouds = new();
    private static float _mash, _rescue;
    private static int _mashPlant = -1, _rescuePlant = -1;
    private static bool _mashSent, _rescueSent;
    private static int _shownVictim = -1;

    private static bool Host => SemiFunc.IsMasterClientOrSingleplayer();
    private static bool Russian => Localization.GameLanguage.Russian;
    private static string L(string en, string ru) => Russian ? ru : en;

    private static void Clear()
    {
        foreach (var v in Visuals.Values) if (v != null) Object.Destroy(v.gameObject);
        foreach (var c in Clouds.Values) if (c != null) Object.Destroy(c.gameObject);
        Visuals.Clear(); Clouds.Clear(); Plants.Clear(); Spored.Clear();
        Dwell.Clear(); Immune.Clear(); NextLure.Clear();
        _key = ""; _dirty = false; _nextSync = 0f;
        _mash = _rescue = 0f; _mashPlant = _rescuePlant = -1; _mashSent = _rescueSent = false; _shownVictim = -1;
        SporeScreen.Set(0f);
        HudNotify.Clear("ihm.plant");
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
            _pending = level && ModConfig.LevelPlantsEnabled.Value &&
                       Random.value * 100f < (Testing.TestShortcuts.ForcePlants.Value ? 100f : ModConfig.LevelPlantsChancePercent.Value);
        }
    }

    internal static IEnumerable<Vector3> Positions()
    {
        if (_key != EventProps.LevelKey()) yield break;
        foreach (var p in Plants) yield return p.Kind == PlantKind.Flytrap ? new Vector3(p.Mouth.x, p.Floor, p.Mouth.z) : p.Pos;
    }

    // ================================================================ per frame (ModNetwork.Update)

    internal static void Tick()
    {
        try
        {
            if (LevelGenerator.Instance == null || !LevelGenerator.Instance.Generated) return;
            if (Host && _pending) { _pending = false; Place(); }
            if (_key.Length == 0 || _key != EventProps.LevelKey()) { if (_key.Length > 0) Clear(); return; }
            if (Host) HostTick();
            ClientTick();
        }
        catch (System.Exception e) { Plugin.Log.LogWarning("[Plants] Tick failed: " + e); }
    }

    // ================================================================ host: placement

    private static void Place()
    {
        var points = SemiFunc.LevelPointsGetAll();
        if (points == null) return;
        var usable = new List<LevelPoint>();
        foreach (var p in points)
            if (p != null && !p.Truck && !p.inStartRoom && (p.Room == null || (!p.Room.Truck && !p.Room.Extraction))) usable.Add(p);
        var avoid = EventProps.Occupied();
        var truck = EventProps.Truck();
        if (truck.HasValue) avoid.Add(truck.Value);

        // Flytraps: on a wall next to a level point, mouth at chest height.
        int traps = PlantRules.FlytrapCount(usable.Count, Random.value);
        Shuffle(usable);
        foreach (var p in usable)
        {
            if (traps <= 0) break;
            if (!WallSpot(p.transform.position, out var anchor, out float yaw)) continue;
            var floor = new Vector3(anchor.x, anchor.y - PlantRules.MouthHeight, anchor.z);
            if (!Clear(floor, avoid)) continue;
            Plants.Add(new Plant { Kind = PlantKind.Flytrap, Pos = anchor, Yaw = yaw });
            avoid.Add(floor);
            traps--;
        }
        // Spore mushrooms: a patch on open floor.
        var spots = EventProps.Spots(new Vector3(.9f, .4f, .9f), avoid);
        int patches = PlantRules.SporeCount(usable.Count, Random.value);
        for (int i = 0; i < spots.Count * 3 && patches > 0; i++)
        {
            var s = spots[Random.Range(0, spots.Count)];
            if (!Clear(s.Floor, avoid)) continue;
            Plants.Add(new Plant { Kind = PlantKind.Spores, Pos = s.Floor, Yaw = Random.Range(0f, 360f) });
            avoid.Add(s.Floor);
            patches--;
        }
        if (Plants.Count == 0) return;
        _key = EventProps.LevelKey();
        _dirty = true;
        Plugin.Log.LogInfo($"[Plants] Placed {Plants.FindAll(p => p.Kind == PlantKind.Flytrap).Count} flytraps and " +
                           $"{Plants.FindAll(p => p.Kind == PlantKind.Spores).Count} spore patches.");
    }

    private static bool Clear(Vector3 at, List<Vector3> avoid)
    {
        foreach (var a in avoid) if ((a - at).sqrMagnitude < PlantRules.MinGap * PlantRules.MinGap) return false;
        return true;
    }

    private static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (list[i], list[j]) = (list[j], list[i]); }
    }

    /// <summary>A flat, solid wall within 3.5 m of a level point, with room for the plant's head in front of it.</summary>
    private static bool WallSpot(Vector3 point, out Vector3 anchor, out float yaw)
    {
        anchor = default; yaw = 0f;
        int mask = SemiFunc.LayerMaskGetVisionObstruct();
        if (!Physics.Raycast(point + Vector3.up * 1f, Vector3.down, out var ground, 3f, mask, QueryTriggerInteraction.Ignore)) return false;
        float start = Random.Range(0f, 360f);
        for (int i = 0; i < 8; i++)
        {
            var dir = Quaternion.Euler(0f, start + i * 45f, 0f) * Vector3.forward;
            var from = ground.point + Vector3.up * PlantRules.MouthHeight;
            if (!Physics.Raycast(from, dir, out var hit, 3.5f, mask, QueryTriggerInteraction.Ignore) || hit.distance < 1.2f) continue;
            if (Mathf.Abs(hit.normal.y) > .25f) continue;
            if (hit.collider.attachedRigidbody != null && !hit.collider.attachedRigidbody.isKinematic) continue;
            if (hit.collider.GetComponentInParent<PhysGrabObject>() != null || hit.collider.GetComponentInParent<PhysGrabHinge>() != null) continue;
            var normal = new Vector3(hit.normal.x, 0f, hit.normal.z).normalized;
            // The wall must carry on around the spot (not a pillar's edge or a door frame) and the head must fit.
            bool wide = true;
            var side = Vector3.Cross(Vector3.up, normal);
            foreach (var off in new[] { side * .45f, -side * .45f, Vector3.up * .45f, -Vector3.up * .45f })
                if (!Physics.Raycast(hit.point + normal * .25f + off, -normal, .5f, mask, QueryTriggerInteraction.Ignore)) { wide = false; break; }
            if (!wide) continue;
            var mouth = hit.point + normal * PlantRules.MouthOut;
            if (Physics.CheckSphere(mouth, .3f, mask, QueryTriggerInteraction.Ignore)) continue;
            anchor = hit.point + normal * .03f;
            yaw = Quaternion.LookRotation(normal).eulerAngles.y;
            return true;
        }
        return false;
    }

    // ================================================================ host: running

    private static void HostTick()
    {
        float now = Time.time, dt = Time.deltaTime;
        var players = SemiFunc.PlayerGetList();
        for (int i = 0; i < Plants.Count; i++)
        {
            var plant = Plants[i];
            if (plant.Phase == PlantPhase.Gone) continue;
            if (plant.Kind == PlantKind.Flytrap) HostFlytrap(i, plant, players, now, dt);
            else HostSpores(plant, players, now);
        }
        // Spored players draw monsters to them now and then.
        var expired = new List<int>();
        foreach (var kv in Spored)
        {
            if (now >= kv.Value) { expired.Add(kv.Key); continue; }
            if (NextLure.TryGetValue(kv.Key, out float next) && now < next) continue;
            NextLure[kv.Key] = now + PlantRules.SporeLureEvery;
            var avatar = Avatar(kv.Key);
            if (avatar != null && !avatar.isDisabled && EnemyDirector.instance != null)
                EnemyDirector.instance.SetInvestigate(avatar.transform.position, PlantRules.SporeLureRadius);
        }
        foreach (var a in expired) { Spored.Remove(a); NextLure.Remove(a); _dirty = true; }
        Broadcast();
    }

    private static void HostFlytrap(int index, Plant plant, List<PlayerAvatar> players, float now, float dt)
    {
        if (plant.Phase == PlantPhase.Eating)
        {
            var victim = Avatar(plant.Victim);
            if (victim == null || victim.isDisabled || victim.deadSet) { Gone(plant); return; }
            if (now >= plant.Until)
            {
                Plugin.Log.LogInfo($"[Plants] A flytrap ate {victim.playerName}.");
                victim.PlayerDeath(-1);
                Gone(plant);
            }
            return;
        }
        if (players == null) return;
        foreach (var p in players)
        {
            if (p == null) continue;
            int actor = ActorOf(p);
            var key = (index, actor);
            bool can = !p.isDisabled && !p.deadSet && !Eaten(actor) && (!Immune.TryGetValue(actor, out float until) || now >= until);
            float dwell = PlantRules.Dwell(Dwell.TryGetValue(key, out float d) ? d : 0f, can && InReach(plant, p.transform.position), dt);
            Dwell[key] = dwell;
            if (!PlantRules.Snaps(dwell)) continue;
            plant.Phase = PlantPhase.Eating;
            plant.Victim = actor;
            plant.Until = now + PlantRules.SwallowSeconds;
            Dwell.Clear();
            _dirty = true;
            return;
        }
    }

    private static void HostSpores(Plant plant, List<PlayerAvatar> players, float now)
    {
        if (players == null) return;
        bool stepped = false;
        foreach (var p in players)
        {
            if (p == null || p.isDisabled) continue;
            var d = p.transform.position - plant.Pos;
            if (Mathf.Abs(d.y) < 1.2f && d.x * d.x + d.z * d.z <= PlantRules.SporeTrigger * PlantRules.SporeTrigger) { stepped = true; break; }
        }
        if (!stepped) return;
        foreach (var p in players)
        {
            if (p == null || p.isDisabled) continue;
            if ((p.transform.position - plant.Pos).sqrMagnitude > PlantRules.SporeCloudRadius * PlantRules.SporeCloudRadius) continue;
            Spored[ActorOf(p)] = now + PlantRules.SporeSeconds;
            NextLure[ActorOf(p)] = now + .5f;
        }
        if (EnemyDirector.instance != null) EnemyDirector.instance.SetInvestigate(plant.Pos, PlantRules.SporeLureRadius);
        Gone(plant);
    }

    private static void Gone(Plant plant)
    {
        plant.Phase = PlantPhase.Gone;
        if (plant.Victim != 0) Immune[plant.Victim] = Time.time + PlantRules.ReleaseImmunity;
        _dirty = true;
    }

    private static bool Eaten(int actor)
    {
        foreach (var p in Plants) if (p.Phase == PlantPhase.Eating && p.Victim == actor) return true;
        return false;
    }

    private static bool InReach(Plant plant, Vector3 at)
    {
        var mouth = plant.Mouth;
        float dx = at.x - mouth.x, dz = at.z - mouth.z, dy = at.y - plant.Floor;
        return dx * dx + dz * dz <= PlantRules.FlytrapReach * PlantRules.FlytrapReach && dy > -.6f && dy < PlantRules.FlytrapReachHeight;
    }

    /// <summary>Host: a request from a player (or the host's own).</summary>
    private static void HostRequest(int actor, byte op, int index)
    {
        if (index < 0 || index >= Plants.Count) return;
        var plant = Plants[index];
        if (plant.Kind != PlantKind.Flytrap || plant.Phase != PlantPhase.Eating) return;
        if (op == OpEscape && actor != plant.Victim) return;
        if (op == OpRescue)
        {
            var helper = Avatar(actor);
            if (helper == null || helper.isDisabled || actor == plant.Victim ||
                (helper.transform.position - plant.Mouth).sqrMagnitude > (PlantRules.RescueReach + 1.5f) * (PlantRules.RescueReach + 1.5f)) return;
        }
        Plugin.Log.LogInfo(op == OpEscape ? "[Plants] A player struggled out of a flytrap." : "[Plants] A teammate pried a flytrap open.");
        Gone(plant);
    }

    internal static void HandleRequest(EventData e)
    {
        if (!Host || e.CustomData is not object[] d || d.Length != 3 || d[0] is not string key || key != _key ||
            d[1] is not byte op || op > OpRescue || d[2] is not int index) return;
        HostRequest(e.Sender, op, index);
    }

    private static void Broadcast()
    {
        if (!_dirty && Time.time < _nextSync) return;
        _dirty = false;
        _nextSync = Time.time + 1.5f;
        if (!SemiFunc.IsMultiplayer() || !PhotonNetwork.InRoom) return;
        int n = Plants.Count;
        var kinds = new byte[n];
        var phases = new byte[n];
        var victims = new int[n];
        var pos = new float[n * 5];
        for (int i = 0; i < n; i++)
        {
            var p = Plants[i];
            kinds[i] = (byte)p.Kind; phases[i] = (byte)p.Phase; victims[i] = p.Victim;
            pos[i * 5] = p.Pos.x; pos[i * 5 + 1] = p.Pos.y; pos[i * 5 + 2] = p.Pos.z; pos[i * 5 + 3] = p.Yaw;
            pos[i * 5 + 4] = p.Phase == PlantPhase.Eating ? Mathf.Max(0f, p.Until - Time.time) : 0f;
        }
        var sporedActors = new int[Spored.Count];
        var sporedLeft = new float[Spored.Count];
        int k = 0;
        foreach (var kv in Spored) { sporedActors[k] = kv.Key; sporedLeft[k] = Mathf.Max(0f, kv.Value - Time.time); k++; }
        PhotonNetwork.RaiseEvent(EventCode, new object[] { _key, kinds, phases, victims, pos, sporedActors, sporedLeft },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
    }

    // ================================================================ every client

    internal static void HandleEvent(EventData e)
    {
        if (e.CustomData is not object[] d || d.Length != 7 || d[0] is not string key || key.Length > 256 ||
            d[1] is not byte[] kinds || kinds.Length > 32 || d[2] is not byte[] phases || phases.Length != kinds.Length ||
            d[3] is not int[] victims || victims.Length != kinds.Length || d[4] is not float[] pos || pos.Length != kinds.Length * 5 ||
            d[5] is not int[] sporedActors || sporedActors.Length > 64 || d[6] is not float[] sporedLeft || sporedLeft.Length != sporedActors.Length)
            return;
        foreach (var f in pos) if (!Networking.NetworkPayload.Finite(f) || Mathf.Abs(f) > 100000f) return;
        foreach (var f in sporedLeft) if (!Networking.NetworkPayload.Finite(f) || f < 0f || f > 60f) return;
        for (int i = 0; i < kinds.Length; i++) if (kinds[i] > (byte)PlantKind.Spores || phases[i] > (byte)PlantPhase.Gone) return;
        if (key != _key || kinds.Length != Plants.Count)
        {
            Clear();
            _key = key;
            for (int i = 0; i < kinds.Length; i++) Plants.Add(new Plant());
        }
        for (int i = 0; i < kinds.Length; i++)
        {
            var p = Plants[i];
            p.Kind = (PlantKind)kinds[i];
            p.Pos = new Vector3(pos[i * 5], pos[i * 5 + 1], pos[i * 5 + 2]);
            p.Yaw = pos[i * 5 + 3];
            p.Phase = (PlantPhase)phases[i];
            p.Victim = victims[i];
            p.Until = Time.time + Mathf.Clamp(pos[i * 5 + 4], 0f, PlantRules.SwallowSeconds);
        }
        Spored.Clear();
        for (int i = 0; i < sporedActors.Length; i++) Spored[sporedActors[i]] = Time.time + sporedLeft[i];
    }

    private static void ClientTick()
    {
        var me = SemiFunc.PlayerAvatarLocal();
        int mine = me != null ? ActorOf(me) : -1;
        for (int i = 0; i < Plants.Count; i++)
        {
            var plant = Plants[i];
            if (!Visuals.TryGetValue(i, out var visual) || visual == null)
            {
                if (plant.Phase == PlantPhase.Gone) continue; // gone before this client saw it
                Visuals[i] = visual = PlantVisual.Create(plant);
            }
            bool someoneClose = false;
            if (plant.Kind == PlantKind.Flytrap && plant.Phase == PlantPhase.Waiting)
            {
                var list = SemiFunc.PlayerGetList();
                if (list != null) foreach (var p in list) if (p != null && !p.isDisabled && InReach(plant, p.transform.position)) { someoneClose = true; break; }
            }
            visual.Drive(plant.Phase, someoneClose, plant.Phase == PlantPhase.Eating ? Avatar(plant.Victim) : null);
        }
        Swallowed(me, mine);
        Pry(me, mine);
        Spores(mine);
    }

    // The local player in a flytrap's mouth: the struggle meter and the countdown.
    private static void Swallowed(PlayerAvatar me, int mine)
    {
        int index = Plants.FindIndex(p => p.Kind == PlantKind.Flytrap && p.Phase == PlantPhase.Eating && p.Victim == mine);
        if (index != _mashPlant) { _mashPlant = index; _mash = 0f; _mashSent = false; }
        if (index < 0 || me == null || me.isDisabled)
        {
            if (_shownVictim >= 0) { _shownVictim = -1; HudNotify.Clear("ihm.plant"); FlytrapScreen.Set(false); }
            return;
        }
        if (_shownVictim != index)
        {
            _shownVictim = index;
            FlytrapScreen.Set(true);
        }
        bool busy = ChatManager.instance != null && ChatManager.instance.chatActive;
        if (!_mashSent)
        {
            _mash = PlantRules.Mash(_mash, !busy && SemiFunc.InputDown(InputKey.Jump), Time.deltaTime);
            if (PlantRules.Escaped(_mash))
            {
                _mashSent = true;
                Request(OpEscape, index);
            }
        }
        float left = Mathf.Max(0f, Plants[index].Until - Time.time);
        string key = JumpKey();
        HudNotify.Status("ihm.plant",
            L($"A FLYTRAP SWALLOWED YOU! MASH [{key}]: {Mathf.RoundToInt(_mash / PlantRules.MashPresses * 100f)}% · {left:0.0} S",
              $"ВАС СЛОПАЛА МУХОЛОВКА! ЖМИТЕ [{key}]: {Mathf.RoundToInt(_mash / PlantRules.MashPresses * 100f)}% · {left:0.0} С"),
            HudStyle.Bad);
    }

    // The local player next to a flytrap that holds a teammate: hold interact to pry it open.
    private static void Pry(PlayerAvatar me, int mine)
    {
        int index = -1;
        if (me != null && !me.isDisabled)
            for (int i = 0; i < Plants.Count; i++)
            {
                var p = Plants[i];
                if (p.Kind != PlantKind.Flytrap || p.Phase != PlantPhase.Eating || p.Victim == mine) continue;
                if ((me.transform.position - new Vector3(p.Mouth.x, p.Floor, p.Mouth.z)).sqrMagnitude > PlantRules.RescueReach * PlantRules.RescueReach) continue;
                index = i; break;
            }
        if (index != _rescuePlant) { _rescuePlant = index; _rescue = 0f; _rescueSent = false; }
        if (index < 0) { if (_shownVictim < 0) HudNotify.Clear("ihm.plant.help"); return; }
        bool busy = (ChatManager.instance != null && ChatManager.instance.chatActive) || Skills.SkillTreeScreen.IsOpen;
        _rescue = PlantRules.Rescue(_rescue, !busy && SemiFunc.InputHold(InputKey.Interact), Time.deltaTime);
        if (!_rescueSent && PlantRules.Rescued(_rescue)) { _rescueSent = true; Request(OpRescue, index); }
        var victim = Avatar(Plants[index].Victim);
        string name = victim != null ? victim.playerName : L("A TEAMMATE", "СОЮЗНИКА");
        HudNotify.Status("ihm.plant.help",
            L($"HOLD [{EventProps.InteractKey()}] TO PRY THE FLYTRAP OPEN AND FREE {name}: {Mathf.RoundToInt(_rescue / PlantRules.RescueSeconds * 100f)}%",
              $"ДЕРЖИТЕ [{EventProps.InteractKey()}], ЧТОБЫ РАЗЖАТЬ МУХОЛОВКУ И СПАСТИ {name}: {Mathf.RoundToInt(_rescue / PlantRules.RescueSeconds * 100f)}%"),
            HudStyle.Caution);
    }

    private static void Request(byte op, int index)
    {
        if (Host) { HostRequest(LocalActor(), op, index); return; }
        if (PhotonNetwork.InRoom)
            PhotonNetwork.RaiseEvent(RequestCode, new object[] { _key, op, index },
                new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient }, SendOptions.SendReliable);
    }

    // Spore clouds on every spored player; the haze on the local one's screen.
    private static void Spores(int mine)
    {
        float now = Time.time;
        var gone = new List<int>();
        foreach (var kv in Clouds) if (!Spored.TryGetValue(kv.Key, out float until) || now >= until) gone.Add(kv.Key);
        foreach (var a in gone) { if (Clouds[a] != null) Clouds[a].Stop(); Clouds.Remove(a); }
        foreach (var kv in Spored)
        {
            if (now >= kv.Value || Clouds.ContainsKey(kv.Key)) continue;
            var avatar = Avatar(kv.Key);
            if (avatar == null) continue;
            Clouds[kv.Key] = SporeCloud.Attach(avatar, kv.Key == mine);
            if (kv.Key == mine)
                HudNotify.Toast(L("SPORES! YOU CAN'T SEE WELL, YOUR FLASHLIGHT FAILS AND MONSTERS SMELL YOU",
                    "СПОРЫ! ОБЗОР ХУЖЕ, ФОНАРЬ БАРАХЛИТ, МОНСТРЫ ЧУЮТ ВАС"), HudStyle.Bad, 4f, "ihm.spores");
        }
        SporeScreen.Set(Spored.TryGetValue(mine, out float mineUntil) ? PlantRules.Haze(mineUntil - now) : 0f);
    }

    /// <summary>The local player's movement while in a flytrap's mouth (FixedUpdate): held at the mouth.</summary>
    internal static void TickLocal()
    {
        if (_mashPlant < 0 || _mashPlant >= Plants.Count) return;
        var plant = Plants[_mashPlant];
        if (plant.Phase != PlantPhase.Eating) return;
        var controller = PlayerController.instance;
        if (controller == null || controller.rb == null || controller.rb.isKinematic) return;
        controller.OverrideSpeed(0f, .12f);
        controller.OverrideJumpCooldown(.2f);
        controller.JumpImpulse = false;
        controller.JumpInputBuffer = 0f;
        var target = plant.Mouth - Vector3.up * 1.05f + Quaternion.Euler(0f, plant.Yaw, 0f) * Vector3.forward * .15f;
        var delta = target - controller.rb.position;
        controller.rb.linearVelocity = new Vector3(Mathf.Clamp(delta.x * 10f, -8f, 8f), Mathf.Clamp(delta.y * 8f, -4f, 4f), Mathf.Clamp(delta.z * 10f, -8f, 8f));
    }

    /// <summary>Flashlight factors (brightness, reach) for a player: dim and stuttering while spored.</summary>
    internal static (float Bright, float Range) Flashlight(PlayerAvatar owner)
    {
        if (owner == null || Spored.Count == 0 || !Spored.TryGetValue(ActorOf(owner), out float until) || Time.time >= until) return (1f, 1f);
        return (PlantRules.FlashFlicker(Time.time + owner.GetInstanceID() % 7), PlantRules.SporeFlashRange);
    }

    // ================================================================ helpers

    private static string JumpKey()
    {
        try { return SemiFunc.InputDisplayReplaceTags("[jump]", "", ""); }
        catch { return "SPACE"; }
    }

    private static int LocalActor() => PhotonNetwork.LocalPlayer != null && PhotonNetwork.LocalPlayer.ActorNumber != 0 ? PhotonNetwork.LocalPlayer.ActorNumber : 1;

    internal static int ActorOf(PlayerAvatar p)
    {
        if (p == null) return -1;
        if (!SemiFunc.IsMultiplayer() || p.photonView == null) return 1;
        return p.photonView.OwnerActorNr;
    }

    private static PlayerAvatar Avatar(int actor)
    {
        var list = SemiFunc.PlayerGetList();
        if (list == null) return null;
        foreach (var p in list) if (p != null && ActorOf(p) == actor) return p;
        return null;
    }
}
