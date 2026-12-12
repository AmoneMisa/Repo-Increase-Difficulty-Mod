using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using HarmonyLib;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Random = UnityEngine.Random;

namespace IncreaseHardMod.Events;

/// <summary>
/// New Year event (by the host's calendar, 20 December to 14 January, or as configured): every run level gets
/// snow piles and ice puddles, and a filled extraction quota brings a short snowfall.
/// <list type="bullet">
/// <item>Snow piles: press interact at one to take a snowball (up to three), press it elsewhere to throw one.
/// A snowball does not hurt players (snow on their screen and a short slowdown), hurts monsters a little and turns
/// them on the thrower, and where it lands it makes a noise that draws monsters away.</item>
/// <item>Ice puddles: on ice a player keeps sliding and may slip into a tumble when running; a walking monster
/// that steps on one may slip and be stunned for a moment.</item>
/// </list>
/// Authority: the HOST decides whether the level has the event and where the piles and puddles go, and broadcasts
/// that (event 140); every client builds the same local props. A throw is sent by the thrower to everyone (event
/// 141) and every client flies the same snowball. Each client checks hits on its own player; the host alone hurts
/// monsters, makes the noise and slips monsters. Nothing here is a network object.
/// </summary>
internal static class WinterEvent
{
    internal const byte EventCode = 140, ThrowCode = 141;
    private const string StatusKey = "ihm.winter";
    internal static readonly Vector3 PileSize = new(1.3f, .6f, 1.3f);

    private struct Ice
    {
        public Vector3 At;
        public float Radius, Yaw;
        public IcePuddleShape.Edge Edge; // the ragged outline the puddle mesh is built with

        public static Ice Make(Vector3 at, float radius, float yaw) =>
            new() { At = at, Radius = radius, Yaw = yaw, Edge = new IcePuddleShape.Edge(IcePuddleShape.Seed(at.x, at.y, at.z)) };

        /// <summary>The puddle's radius in the direction of a point <paramref name="dx"/>, <paramref name="dz"/> from its centre.</summary>
        public float RadiusToward(float dx, float dz)
        {
            // Into the puddle's own frame (it is turned by Yaw), where the outline was made.
            var local = Quaternion.Euler(0f, -Yaw, 0f) * new Vector3(dx, 0f, dz);
            float a = Mathf.Atan2(local.z, local.x);
            return Radius * Edge.At(a < 0f ? a + Mathf.PI * 2f : a);
        }
    }

    // ---- state (host authoritative, mirrored on clients)
    private static string _key = "";
    private static bool _has;
    private static readonly List<Vector3> Piles = new();
    private static readonly List<Ice> Puddles = new();

    // ---- host only
    private static string _decided = "";
    private static string _sent;
    private static float _nextSync;
    private sealed class MonsterTrack { public Vector3 Last; public bool OnIce; public float LastSlip = -100f; public bool Flying; }
    private static readonly Dictionary<int, MonsterTrack> Monsters = new();

    // ---- local
    private static readonly List<GameObject> Props = new();
    private static bool _built, _introShown, _throwHintShown;
    private static int _carried;
    private static float _lastTake = -10f, _lastThrow = -10f, _lastSlip = -100f;
    private static bool _frictionApplied;
    private static float _frictionBase = 5f, _lastYaw;
    private static SnowballHand _hand;

    private static bool Host => SemiFunc.IsMasterClientOrSingleplayer();
    private static bool Russian => Localization.GameLanguage.Russian;

    /// <summary>This level has the event (on this client).</summary>
    internal static bool Here => _has && _key == EventProps.LevelKey();

    internal static IEnumerable<Vector3> Positions()
    {
        if (!Here) yield break;
        foreach (var p in Piles) yield return p;
        foreach (var i in Puddles) yield return i.At;
    }

    private static void Clear()
    {
        foreach (var go in Props) if (go != null) UnityEngine.Object.Destroy(go);
        Props.Clear();
        SnowballFlight.ClearAll();
        if (_hand != null) UnityEngine.Object.Destroy(_hand.gameObject);
        _hand = null;
        RestoreFriction();
        _has = false; _key = ""; _built = false; _introShown = false; _throwHintShown = false;
        Piles.Clear(); Puddles.Clear(); Monsters.Clear();
        _carried = 0; _sent = null;
        Hud.HudNotify.Clear(StatusKey);
    }

    // ================================================================ per frame (ModNetwork.Update)

    internal static void Tick()
    {
        try
        {
            bool level;
            try { level = LevelGenerator.Instance != null && LevelGenerator.Instance.Generated && SemiFunc.RunIsLevel(); }
            catch { level = false; }
            if (!level) { if (_has || _carried > 0 || _frictionApplied) Clear(); _decided = ""; return; }
            string key = EventProps.LevelKey();
            if (Host && key != _decided)
            {
                _decided = key;
                Clear();
                var now = DateTime.Now;
                if (WinterRules.Active(ModConfig.WinterEventMode.Value, now.Month, now.Day)) Place(key);
            }
            if (!Here) { if (_has) Clear(); return; }
            Build();
            if (Host) { HostMonsters(); Broadcast(force: false); }
            LocalPlayer();
        }
        catch (Exception e) { Plugin.Log.LogWarning("[Winter] Tick failed: " + e); }
    }

    // ================================================================ host: placement

    private static void Place(string key)
    {
        var occupied = EventProps.Occupied();
        var spots = EventProps.Spots(PileSize, occupied);
        Shuffle(spots);
        int piles = WinterRules.PileCount(Random.value);
        foreach (var s in spots)
        {
            if (Piles.Count >= piles) break;
            if (Far(s.Floor, Piles, 10f)) Piles.Add(s.Floor);
        }
        occupied.AddRange(Piles);
        float across = WinterRules.IceRadiusMax * 2f * IcePuddleShape.Edge.MaxShare; // room for the ragged edge's farthest lobe
        var iceSpots = EventProps.Spots(new Vector3(across, .3f, across), occupied);
        Shuffle(iceSpots);
        int puddles = WinterRules.IceCount(Random.value);
        var taken = new List<Vector3>();
        foreach (var s in iceSpots)
        {
            if (Puddles.Count >= puddles) break;
            if (!Far(s.Floor, taken, 8f)) continue;
            taken.Add(s.Floor);
            Puddles.Add(Ice.Make(s.Floor, WinterRules.IceRadius(Random.value), Random.Range(0f, 360f)));
        }
        if (Piles.Count == 0 && Puddles.Count == 0) { Plugin.Log.LogInfo("[Winter] No room for snow piles or ice on this level."); return; }
        _key = key;
        _has = true;
        Plugin.Log.LogInfo($"[Winter] New Year event: {Piles.Count} snow piles, {Puddles.Count} ice puddles.");
        Broadcast(force: true);
    }

    private static bool Far(Vector3 at, List<Vector3> others, float gap)
    {
        foreach (var o in others) if ((o - at).sqrMagnitude < gap * gap) return false;
        return true;
    }

    private static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    // ================================================================ host: monsters on ice

    private static void HostMonsters()
    {
        var director = EnemyDirector.instance;
        if (director == null || director.enemiesSpawned == null || Puddles.Count == 0) return;
        float now = Time.time, dt = Mathf.Max(Time.deltaTime, .001f);
        foreach (var parent in director.enemiesSpawned)
        {
            if (parent == null || !parent.Spawned || parent.Enemy == null) continue;
            var enemy = parent.Enemy;
            int id = parent.GetInstanceID();
            if (!Monsters.TryGetValue(id, out var track))
            {
                // Flying and floating monsters glide over the ice.
                bool flying = parent.GetComponentInChildren<EnemyFloater>(true) != null || parent.GetComponentInChildren<EnemyBowtie>(true) != null;
                Monsters[id] = track = new MonsterTrack { Flying = flying, Last = Feet(enemy) };
            }
            var feet = Feet(enemy);
            float speed = new Vector3(feet.x - track.Last.x, 0f, feet.z - track.Last.z).magnitude / dt;
            track.Last = feet;
            if (track.Flying || !enemy.HasStateStunned || enemy.HasGrounded && !enemy.Grounded.grounded) { track.OnIce = false; continue; }
            bool onIce = OnIce(feet);
            if (onIce && !track.OnIce && WinterRules.MonsterSlips(Random.value, speed, now - track.LastSlip))
            {
                track.LastSlip = now;
                enemy.StateStunned.Set(WinterRules.MonsterStunSeconds);
                WinterVisuals.Crack(feet);
            }
            track.OnIce = onIce;
        }
    }

    private static Vector3 Feet(Enemy enemy) =>
        enemy.HasRigidbody && enemy.Rigidbody != null ? enemy.Rigidbody.transform.position : enemy.transform.position;

    private static bool OnIce(Vector3 at)
    {
        foreach (var i in Puddles)
        {
            float dx = at.x - i.At.x, dz = at.z - i.At.z;
            if (WinterRules.OnIce(dx, at.y - i.At.y, dz, i.RadiusToward(dx, dz))) return true;
        }
        return false;
    }

    // ================================================================ every client: the local player

    private static void LocalPlayer()
    {
        var me = SemiFunc.PlayerAvatarLocal();
        var pc = PlayerController.instance;
        if (me == null || pc == null) return;
        bool alive = !me.isDisabled;
        float now = Time.time;

        // Ice: slide, and maybe slip into a tumble.
        bool grounded = pc.CollisionGrounded != null && pc.CollisionGrounded.Grounded;
        bool onIce = alive && !me.isTumbling && grounded && OnIce(me.transform.position);
        SetFriction(pc, onIce);
        // The game keeps movement relative to where the player faces, so turning would steer the slide with the
        // view. On ice the slide keeps its world direction: undo this frame's turn on the carried velocity.
        float yaw = pc.transform.eulerAngles.y;
        if (onIce)
        {
            var undo = Quaternion.Euler(0f, -Mathf.DeltaAngle(_lastYaw, yaw), 0f);
            pc.VelocityRelativeNew = undo * pc.VelocityRelativeNew;
            pc.VelocityRelative = undo * pc.VelocityRelative;
        }
        _lastYaw = yaw;
        if (onIce && pc.rb != null)
        {
            var v = pc.rb.linearVelocity;
            float speed = new Vector3(v.x, 0f, v.z).magnitude;
            if (WinterRules.Slips(Random.value, pc.sprinting, pc.Crouching, speed, Time.deltaTime, now - _lastSlip)) Slip(me, v);
        }

        // Snowballs: take at a pile, throw anywhere else.
        if (!alive) { _carried = 0; }
        bool busy = (ChatManager.instance != null && ChatManager.instance.chatActive) || Skills.SkillTreeScreen.IsOpen || me.isTumbling;
        int pile = alive ? NearPile(me) : -1;
        bool holding = me.physGrabber != null && me.physGrabber.grabbed;
        if (!busy && alive && SemiFunc.InputDown(InputKey.Interact))
        {
            if (pile >= 0 && WinterRules.CanTake(_carried, now - _lastTake))
            {
                _carried = WinterRules.Take(_carried);
                _lastTake = now;
                WinterVisuals.Scoop(Piles[pile]);
                if (!_throwHintShown)
                {
                    _throwHintShown = true;
                    Hud.HudNotify.Toast(Russian ? $"[{EventProps.InteractKey()}] ВДАЛИ ОТ СУГРОБА: БРОСИТЬ СНЕЖОК"
                        : $"[{EventProps.InteractKey()}] AWAY FROM THE PILE: THROW A SNOWBALL", Hud.HudStyle.Ice, 4f, "ihm.winter.throw");
                }
            }
            else if (pile < 0 && !holding && WinterRules.CanThrow(_carried, now - _lastThrow)) Throw();
        }
        if (pile >= 0 && _carried < WinterRules.MaxCarried)
            Hud.HudNotify.Status(StatusKey, (Russian ? $"[{EventProps.InteractKey()}] ВЗЯТЬ СНЕЖОК" : $"[{EventProps.InteractKey()}] TAKE A SNOWBALL") +
                $" · {_carried}/{WinterRules.MaxCarried}", Hud.HudStyle.Ice);

        if (_hand == null && Camera.main != null) _hand = SnowballHand.Create(Camera.main.transform);
        if (_hand != null) _hand.Show(alive && !holding && !me.isTumbling ? _carried : 0);
    }

    private static int NearPile(PlayerAvatar me)
    {
        for (int i = 0; i < Piles.Count; i++)
            if (EventProps.Near(me, Piles[i], WinterRules.PileReach)) return i;
        return -1;
    }

    private static void SetFriction(PlayerController pc, bool onIce)
    {
        if (onIce && !_frictionApplied)
        {
            _frictionBase = pc.MoveFriction;
            pc.MoveFriction = WinterRules.IceFriction;
            _frictionApplied = true;
        }
        else if (!onIce && _frictionApplied) RestoreFriction();
    }

    private static void RestoreFriction()
    {
        if (!_frictionApplied) return;
        _frictionApplied = false;
        if (PlayerController.instance != null) PlayerController.instance.MoveFriction = _frictionBase;
    }

    private static void Slip(PlayerAvatar me, Vector3 velocity)
    {
        _lastSlip = Time.time;
        var tumble = me.tumble;
        if (tumble == null) return;
        // The game's own tumble, as when a hit knocks a player over: requested from the owner, run by the host.
        tumble.TumbleRequest(_isTumbling: true, _playerInput: false);
        tumble.TumbleOverrideTime(WinterRules.SlipTumbleSeconds);
        var push = new Vector3(velocity.x, 0f, velocity.z);
        tumble.TumbleForce(push.normalized * Mathf.Clamp(push.magnitude * 1.5f, 3f, 9f) + Vector3.up * 1.5f);
        tumble.TumbleTorque(Vector3.Cross(Vector3.up, push.normalized) * 12f);
        WinterVisuals.Crack(me.transform.position);
    }

    private static void Throw()
    {
        var cam = Camera.main;
        if (cam == null) return;
        _carried--;
        _lastThrow = Time.time;
        var origin = cam.transform.position + cam.transform.forward * .45f - cam.transform.up * .08f;
        var velocity = cam.transform.forward * WinterRules.ThrowSpeed + Vector3.up * 1.2f;
        int actor = LocalActor();
        SnowballFlight.Launch(origin, velocity, actor, SemiFunc.PlayerAvatarLocal());
        if (SemiFunc.IsMultiplayer() && PhotonNetwork.InRoom)
            PhotonNetwork.RaiseEvent(ThrowCode, new[] { origin.x, origin.y, origin.z, velocity.x, velocity.y, velocity.z },
                new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
    }

    private static int LocalActor() => PhotonNetwork.LocalPlayer != null && PhotonNetwork.LocalPlayer.ActorNumber != 0 ? PhotonNetwork.LocalPlayer.ActorNumber : 1;

    internal static PlayerAvatar Avatar(int actor)
    {
        if (!SemiFunc.IsMultiplayer() || PhotonNetwork.LocalPlayer != null && actor == PhotonNetwork.LocalPlayer.ActorNumber) return SemiFunc.PlayerAvatarLocal();
        string steam = Skills.SkillStore.SteamIdOfActor(actor);
        return string.IsNullOrEmpty(steam) ? null : SemiFunc.PlayerAvatarGetFromSteamID(steam);
    }

    // ================================================================ snowball hits (from SnowballFlight)

    /// <summary>The local player was hit by someone else's snowball.</summary>
    internal static void LocalHit()
    {
        Hud.HudConditions.Start(Hud.PlayerCondition.Snowed, WinterRules.SplatSeconds);
        if (PlayerController.instance != null) PlayerController.instance.OverrideSpeed(WinterRules.SplatSpeed, WinterRules.SplatSlowSeconds);
    }

    /// <summary>Host: a snowball hit a monster. A little damage, and the monster turns on the thrower.</summary>
    internal static void HostHitMonster(Enemy enemy, Vector3 direction, int thrower)
    {
        if (!Host || enemy == null) return;
        if (enemy.HasHealth && enemy.Health != null) enemy.Health.Hurt(WinterRules.MonsterDamage, direction.normalized);
        var avatar = Avatar(thrower);
        if (avatar != null && !avatar.isDisabled) enemy.SetChaseTarget(avatar);
    }

    /// <summary>Host: a snowball landed on something else. Monsters nearby come to check the noise.</summary>
    internal static void HostLanded(Vector3 at)
    {
        if (Host) SemiFunc.EnemyInvestigate(at, WinterRules.NoiseRange);
    }

    // ================================================================ quota snowfall

    [HarmonyPatch(typeof(ExtractionPoint), nameof(ExtractionPoint.StateSetRPC))]
    private static class OnExtractionState
    {
        [HarmonyPostfix]
        private static void Postfix(ExtractionPoint __instance, ExtractionPoint.State state)
        {
            try
            {
                if (state != ExtractionPoint.State.Success || __instance.stateSetTo != state || !Here) return;
                WinterVisuals.Snowfall(__instance.transform.position);
                Hud.HudNotify.Toast(Russian ? "КВОТА СОБРАНА · С НОВЫМ ГОДОМ!" : "QUOTA FILLED · HAPPY NEW YEAR!", Hud.HudStyle.Title, 4f, "ihm.winter.quota");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Winter] Snowfall failed: " + e.Message); }
        }
    }

    // ================================================================ local props

    private static void Build()
    {
        if (_built) return;
        _built = true;
        foreach (var p in Piles) Props.Add(WinterVisuals.Pile(p));
        foreach (var i in Puddles) Props.Add(WinterVisuals.Puddle(i.At, i.Radius, i.Yaw));
        if (!_introShown)
        {
            _introShown = true;
            Hud.HudNotify.Toast(Russian ? "НОВОГОДНИЙ ИВЕНТ: НА УРОВНЕ СУГРОБЫ СО СНЕЖКАМИ И СКОЛЬЗКИЙ ЛЁД"
                : "NEW YEAR EVENT: SNOW PILES WITH SNOWBALLS AND SLIPPERY ICE ON THIS LEVEL", Hud.HudStyle.Title, 6f, "ihm.winter.intro");
        }
    }

    // ================================================================ sync

    private static void Broadcast(bool force)
    {
        if (!SemiFunc.IsMultiplayer() || !PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient || !_has) return;
        float now = Time.time;
        string signature = $"{_key}|{PhotonNetwork.CurrentRoom.PlayerCount}";
        if (!force && signature == _sent && now < _nextSync) return;
        _sent = signature;
        _nextSync = now + 8f;
        var piles = new float[Piles.Count * 3];
        for (int i = 0; i < Piles.Count; i++) { piles[i * 3] = Piles[i].x; piles[i * 3 + 1] = Piles[i].y; piles[i * 3 + 2] = Piles[i].z; }
        var ice = new float[Puddles.Count * 5];
        for (int i = 0; i < Puddles.Count; i++)
        {
            var p = Puddles[i];
            ice[i * 5] = p.At.x; ice[i * 5 + 1] = p.At.y; ice[i * 5 + 2] = p.At.z; ice[i * 5 + 3] = p.Radius; ice[i * 5 + 4] = p.Yaw;
        }
        PhotonNetwork.RaiseEvent(EventCode, new object[] { _key, piles, ice },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
    }

    internal static void HandleEvent(EventData e)
    {
        if (e.CustomData is not object[] d || d.Length != 3 || d[0] is not string key || key.Length > 256 ||
            d[1] is not float[] piles || piles.Length % 3 != 0 || piles.Length > WinterRules.MaxPiles * 3 ||
            d[2] is not float[] ice || ice.Length % 5 != 0 || ice.Length > WinterRules.MaxIce * 5)
            return;
        foreach (var f in piles) if (!Networking.NetworkPayload.Finite(f) || Mathf.Abs(f) > 100000f) return;
        foreach (var f in ice) if (!Networking.NetworkPayload.Finite(f) || Mathf.Abs(f) > 100000f) return;
        if (key == _key && _has) return; // the periodic repeat of what this client already shows
        Clear();
        _key = key;
        _has = true;
        for (int i = 0; i < piles.Length; i += 3) Piles.Add(new Vector3(piles[i], piles[i + 1], piles[i + 2]));
        for (int i = 0; i < ice.Length; i += 5)
            Puddles.Add(Ice.Make(new Vector3(ice[i], ice[i + 1], ice[i + 2]),
                Mathf.Clamp(ice[i + 3], WinterRules.IceRadiusMin, WinterRules.IceRadiusMax), ice[i + 4]));
    }

    /// <summary>Another player threw a snowball: fly the same one here.</summary>
    internal static void HandleThrow(EventData e)
    {
        if (!Here || e.CustomData is not float[] d || d.Length != 6) return;
        foreach (var f in d) if (!Networking.NetworkPayload.Finite(f) || Mathf.Abs(f) > 100000f) return;
        var origin = new Vector3(d[0], d[1], d[2]);
        var velocity = Vector3.ClampMagnitude(new Vector3(d[3], d[4], d[5]), WinterRules.MaxThrowSpeed);
        var thrower = Avatar(e.Sender);
        // A throw starts at the thrower's head: anything far from them is a bad packet.
        if (thrower != null && (thrower.transform.position - origin).sqrMagnitude > 9f) return;
        SnowballFlight.Launch(origin, velocity, e.Sender, thrower);
    }
}

/// <summary>One snowball in flight, flown the same way on every client.</summary>
internal sealed class SnowballFlight : MonoBehaviour
{
    private static readonly List<SnowballFlight> All = new();
    private static Material _material;
    private const float Radius = .07f;
    private Vector3 _velocity;
    private int _thrower;
    private PlayerAvatar _throwerAvatar;
    private float _born;

    internal static void Launch(Vector3 origin, Vector3 velocity, int thrower, PlayerAvatar throwerAvatar)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "IHM Snowball";
        Destroy(go.GetComponent<Collider>());
        go.transform.position = origin;
        go.transform.localScale = Vector3.one * Radius * 2f;
        _material ??= EventProps.Mat(new Color(.93f, .96f, 1f), .15f, .2f, 0f);
        go.GetComponent<MeshRenderer>().sharedMaterial = _material;
        var flight = go.AddComponent<SnowballFlight>();
        flight._velocity = velocity;
        flight._thrower = thrower;
        flight._throwerAvatar = throwerAvatar;
        flight._born = Time.time;
        All.Add(flight);
        try { Visuals.ItemAudio.Cue("sickle_throw", .25f).Play(origin); } catch { }
    }

    internal static void ClearAll()
    {
        foreach (var f in All) if (f != null) Destroy(f.gameObject);
        All.Clear();
    }

    private void OnDestroy() => All.Remove(this);

    private static int _mask = -1;
    private static int Mask
    {
        get
        {
            // Players are checked by their body shape below (their colliders sit on other objects than the avatar).
            if (_mask == -1) _mask = SemiFunc.LayerMaskGetShouldHits() & ~LayerMask.GetMask("Player");
            return _mask;
        }
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        if (Time.time - _born > WinterRules.FlightSeconds) { Destroy(gameObject); return; }
        var from = transform.position;
        _velocity += Physics.gravity * dt;
        var step = _velocity * dt;
        var to = from + step;

        // Players first: a snowball that reaches someone's body hits them, never its own thrower.
        var players = SemiFunc.PlayerGetList();
        if (players != null)
            foreach (var p in players)
            {
                if (p == null || p.isDisabled || p == _throwerAvatar) continue;
                // An unknown thrower (left, or not resolved yet) is somewhere next to the start: give the snowball a moment to clear them.
                if (_throwerAvatar == null && Time.time - _born < .12f) continue;
                var feet = p.transform.position;
                if (SegmentDistance(from, to, feet + Vector3.up * .25f, feet + Vector3.up * 1.5f) > WinterRules.PlayerHitRadius) continue;
                if (p.isLocal) WinterEvent.LocalHit();
                Pop(to);
                return;
            }

        if (Physics.SphereCast(from, Radius, step.normalized, out var hit, step.magnitude, Mask, QueryTriggerInteraction.Ignore))
        {
            // A tumbling player's body is a physics object: a hit on it is a hit on that player.
            var tumble = hit.collider.GetComponentInParent<PlayerTumble>();
            if (tumble != null && tumble.playerAvatar != null)
            {
                if (tumble.playerAvatar == _throwerAvatar) { transform.position = to; return; }
                if (tumble.playerAvatar.isLocal) WinterEvent.LocalHit();
                Pop(hit.point);
                return;
            }
            var parent = hit.collider.GetComponentInParent<EnemyParent>();
            var enemy = parent != null ? parent.Enemy : hit.collider.GetComponentInParent<Enemy>();
            if (enemy != null) WinterEvent.HostHitMonster(enemy, _velocity, _thrower);
            else WinterEvent.HostLanded(hit.point);
            Pop(hit.point + hit.normal * .05f);
            return;
        }
        transform.position = to;
    }

    private void Pop(Vector3 at)
    {
        WinterVisuals.Splat(at);
        Destroy(gameObject);
    }

    // Shortest distance between segments ab and cd (the snowball's step and a player's body axis).
    private static float SegmentDistance(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        float best = float.MaxValue;
        for (int i = 0; i <= 4; i++)
        {
            var p = Vector3.Lerp(a, b, i / 4f);
            var cd = d - c;
            float t = Mathf.Clamp01(Vector3.Dot(p - c, cd) / cd.sqrMagnitude);
            best = Mathf.Min(best, (p - (c + cd * t)).magnitude);
        }
        return best;
    }
}

/// <summary>The local player's carried snowballs, low at the right of the view.</summary>
internal sealed class SnowballHand : MonoBehaviour
{
    private readonly List<GameObject> _balls = new();

    internal static SnowballHand Create(Transform camera)
    {
        var go = new GameObject("IHM Snowball Hand");
        go.transform.SetParent(camera, false);
        go.transform.localPosition = new Vector3(.3f, -.24f, .55f);
        var hand = go.AddComponent<SnowballHand>();
        var mat = EventProps.Mat(new Color(.93f, .96f, 1f), .12f, .2f, 0f);
        for (int i = 0; i < WinterRules.MaxCarried; i++)
        {
            var ball = EventProps.Part(go.transform, PrimitiveType.Sphere, "Snowball", new Vector3(-.075f * i, .015f * (i % 2), .03f * i),
                Vector3.one * .085f, mat, false);
            ball.gameObject.layer = camera.gameObject.layer;
            hand._balls.Add(ball.gameObject);
        }
        go.layer = camera.gameObject.layer;
        hand.Show(0);
        return hand;
    }

    internal void Show(int count)
    {
        for (int i = 0; i < _balls.Count; i++)
            if (_balls[i].activeSelf != i < count) _balls[i].SetActive(i < count);
    }

    private void Update()
    {
        // A slight sway, so the snowballs read as held rather than glued to the screen.
        float t = Time.time;
        transform.localRotation = Quaternion.Euler(Mathf.Sin(t * 1.7f) * 2f, Mathf.Sin(t * 1.1f) * 3f, 0f);
    }
}
