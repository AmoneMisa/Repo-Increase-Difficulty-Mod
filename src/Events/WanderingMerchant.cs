using System.Collections.Generic;
using ExitGames.Client.Photon;
using HarmonyLib;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;

namespace IncreaseHardMod.Events;

/// <summary>
/// Wandering Merchant (random level event): some time into the level a merchant stops in one of its rooms for a few
/// minutes. He wants particular valuables of this level (two, three on deeper levels), and he names what he gives for
/// each one in advance: an upgrade, a skill point for everyone, a weapon for this level, a costume piece or a
/// cosmetic box. Bring a wanted valuable onto his rug before he leaves and he trades. The wanted valuables shimmer
/// gold so the team can find them; a wanted valuable that breaks apart is replaced by another one.
///
/// Authority: the HOST rolls the event, picks the wishes, watches the rug and grants the rewards; it broadcasts the
/// whole state (event 147) and every client builds the same local merchant. Nothing here is a network object.
/// </summary>
internal static class WanderingMerchant
{
    internal const byte EventCode = 147;
    private const byte Waiting = 0, Present = 1, Gone = 2;
    private const byte Open = 0, Traded = 1;
    internal static readonly Vector3 Size = new(1.6f, 2f, 1.9f);   // merchant, his pack and the rug in front
    internal static readonly Vector3 RugSize = new(1.3f, .9f, 1f);
    private static readonly Vector3 RugCentre = new(0f, 0f, .4f);   // the rug lies in front of him
    private static readonly Color Gold = new(1f, .82f, .3f);

    private sealed class Wish
    {
        public int View;
        public string Name = "";
        public MerchantReward Reward;
        public byte State;
        public string Given = "";      // what was given, for the label (item name for upgrades and weapons)
        public ValuableObject Target;  // resolved locally
        public MerchantMark Mark;
    }

    // ---- state (host authoritative, mirrored on clients)
    private static string _key = "";
    private static bool _has;
    private static byte _phase;
    private static Vector3 _pos;
    private static float _yaw, _endsAt, _arriveAt;
    private static readonly List<Wish> Wishes = new();

    // ---- host only
    private static bool _pending;
    private static float _nextScan;
    private static int _revision;
    private static string _sent;
    private static float _nextSync;

    // ---- local
    private static MerchantVisual _visual;
    private static Hud.HudListPanel _panel;
    private static byte _shownPhase;

    private static bool Host => SemiFunc.IsMasterClientOrSingleplayer();
    private static bool Russian => Localization.GameLanguage.Russian;

    private static void Clear()
    {
        if (_visual != null) Object.Destroy(_visual.gameObject);
        foreach (var w in Wishes) if (w.Mark != null) Object.Destroy(w.Mark);
        Wishes.Clear();
        _has = false; _key = ""; _phase = Waiting; _shownPhase = Waiting; _sent = null; _pending = false;
        _panel?.Hide();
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
            bool force = Testing.TestShortcuts.ForceMerchant.Value;
            _pending = level && (ModConfig.MerchantEventEnabled.Value || force) &&
                       LevelEventRules.RollMerchant(Random.value, force ? 100f : ModConfig.MerchantEventChancePercent.Value);
            // He turns up a little into the level, not the moment the truck doors open.
            _arriveAt = Time.time + (force ? 10f : Random.Range(30f, 120f));
        }
    }

    internal static IEnumerable<Vector3> Positions()
    {
        if (_has && _key == EventProps.LevelKey()) yield return _pos;
    }

    // ================================================================ per frame (ModNetwork.Update)

    internal static void Tick()
    {
        try
        {
            if (LevelGenerator.Instance == null || !LevelGenerator.Instance.Generated) { _panel?.Hide(); return; }
            if (Host && _pending && Time.time >= _arriveAt) { _pending = false; Arrive(); }
            if (!_has || _key != EventProps.LevelKey()) { if (_has && !Host) Clear(); _panel?.Hide(); return; }
            if (Host) HostTick();
            ClientTick();
        }
        catch (System.Exception e) { Plugin.Log.LogWarning("[Merchant] Tick failed: " + e); }
    }

    // ================================================================ host: arrival and wishes

    private static void Arrive()
    {
        var spots = EventProps.Spots(Size, EventProps.Occupied());
        var truck = EventProps.Truck();
        if (truck.HasValue) spots.RemoveAll(s => (s.Floor - truck.Value).sqrMagnitude < 144f); // at least 12 m from the truck
        if (spots.Count == 0) { Plugin.Log.LogInfo("[Merchant] No room for the merchant on this level."); return; }
        var spot = spots[Random.Range(0, spots.Count)];

        var candidates = Candidates(null);
        int count = MerchantRules.WishCount(Difficulty.Steps, candidates.Count);
        if (count == 0) { Plugin.Log.LogInfo("[Merchant] Nothing on this level the merchant would want."); return; }
        var values = new List<float>();
        foreach (var c in candidates) values.Add(c.dollarValueOriginal);
        var picked = MerchantRules.PickWishes(values, count, () => Random.value);
        var rewards = MerchantRules.PickRewards(picked.Count, ModConfig.CostumeRewardsEnabled.Value, () => Random.value);

        _key = EventProps.LevelKey();
        _has = true;
        _phase = Present;
        _pos = spot.Floor;
        _yaw = spot.Yaw;
        _endsAt = Time.time + MerchantRules.StaySeconds(ModConfig.MerchantStayMinutes.Value);
        Wishes.Clear();
        for (int i = 0; i < picked.Count; i++)
            Wishes.Add(NewWish(candidates[picked[i]], rewards[i]));
        _revision++;
        Plugin.Log.LogInfo($"[Merchant] Arrived at {_pos} for {ModConfig.MerchantStayMinutes.Value:0.#} min, wants {Wishes.Count} valuables.");
    }

    private static Wish NewWish(ValuableObject v, MerchantReward reward)
    {
        var view = v.GetComponent<PhotonView>();
        return new Wish
        {
            View = view != null ? view.ViewID : 0, Target = v, Reward = reward,
            Name = Patches.Effects.PingController.Clean(v.name),
        };
    }

    // Valuables the merchant may ask for: real loot lying on the level (not souls, not in the truck, not in a cart's
    // reach of the extraction yet, not already wanted).
    private static List<ValuableObject> Candidates(HashSet<ValuableObject> skip)
    {
        var list = new List<ValuableObject>();
        var truck = EventProps.Truck();
        foreach (var v in Object.FindObjectsByType<ValuableObject>(FindObjectsSortMode.None))
        {
            if (v == null || !v.dollarValueSet || v.GetComponent<EnemyValuable>() != null) continue;
            if (v.dollarValueOriginal <= 0f || v.dollarValueOriginal >= CursedLootRules.MaxBaseValue) continue;
            if (skip != null && skip.Contains(v)) continue;
            if (truck.HasValue && (v.transform.position - truck.Value).sqrMagnitude < 100f) continue;
            if (CursedLoot.IsCursed(v)) continue; // one twist per valuable is enough
            if (Cards.CardPacks.Is(v)) continue; // a card pack is for the team's albums, not for trade
            list.Add(v);
        }
        return list;
    }

    // ================================================================ host: running

    private static void HostTick()
    {
        float now = Time.time;
        if (_phase == Present)
        {
            ReplaceLostWishes();
            if (now >= _nextScan) { _nextScan = now + .25f; ScanRug(); }
            bool allDone = Wishes.TrueForAll(w => w.State == Traded);
            if (allDone && _endsAt > now + 8f) { _endsAt = now + 8f; _revision++; } // nothing left to trade: he packs up
            if (now >= _endsAt) { _phase = Gone; _revision++; Plugin.Log.LogInfo("[Merchant] Left."); }
        }
        Broadcast(force: false);
    }

    // A wanted valuable that broke apart (or was destroyed) gives way to another one, for the same reward.
    private static void ReplaceLostWishes()
    {
        foreach (var w in Wishes)
        {
            if (w.State != Open || w.Target != null) continue;
            var skip = new HashSet<ValuableObject>();
            foreach (var o in Wishes) if (o.Target != null) skip.Add(o.Target);
            var candidates = Candidates(skip);
            if (candidates.Count == 0) { w.State = Traded; w.Given = ""; _revision++; continue; }
            var values = new List<float>();
            foreach (var c in candidates) values.Add(c.dollarValueOriginal);
            var replacement = NewWish(candidates[MerchantRules.PickWishes(values, 1, () => Random.value)[0]], w.Reward);
            if (w.Mark != null) Object.Destroy(w.Mark);
            w.View = replacement.View; w.Target = replacement.Target; w.Name = replacement.Name; w.Mark = null;
            _revision++;
            Plugin.Log.LogInfo($"[Merchant] A wanted valuable was lost; now he wants {w.Name}.");
        }
    }

    private static void ScanRug()
    {
        var rot = Quaternion.Euler(0f, _yaw, 0f);
        var centre = _pos + rot * RugCentre + Vector3.up * (RugSize.y * .5f);
        foreach (var hit in Physics.OverlapBox(centre, RugSize * .5f, rot, ~0, QueryTriggerInteraction.Ignore))
        {
            var v = hit != null ? hit.GetComponentInParent<ValuableObject>() : null;
            if (v == null) continue;
            foreach (var w in Wishes)
            {
                if (w.State != Open || w.Target != v) continue;
                Trade(w);
                return;
            }
        }
    }

    private static void Trade(Wish w)
    {
        var grab = w.Target.GetComponent<PhysGrabObject>();
        if (grab == null || grab.dead) return;
        grab.DestroyPhysGrabObject();
        var rot = Quaternion.Euler(0f, _yaw, 0f);
        var at = _pos + rot * RugCentre + Vector3.up * 1.1f;
        var reward = w.Reward;
        string given = "";
        if (reward == MerchantReward.Upgrade || reward == MerchantReward.Weapon)
        {
            var item = reward == MerchantReward.Upgrade ? Quests.QuestRewards.PickAvailableUpgrade() : Quests.QuestRewards.PickWeaponOrGrenade();
            if (item != null && Quests.QuestRewards.SpawnItemAt(item, at, rot)) given = Quests.QuestRewards.Label(item);
            else reward = MerchantReward.SkillPoint;
        }
        else if (reward == MerchantReward.Cosmetic && Quests.QuestRewards.SpawnCosmetic(Quests.QuestRank.F, at) == null)
            reward = MerchantReward.SkillPoint;
        if (reward == MerchantReward.Costume) Cosmetics.CostumeRewards.GrantToAll("wandering merchant");
        if (reward == MerchantReward.SkillPoint) Quests.QuestRewards.GrantSkillPointsToAll(1, "wandering merchant");
        w.Reward = reward;
        w.Given = given;
        w.State = Traded;
        _revision++;
        Plugin.Log.LogInfo($"[Merchant] Traded {w.Name} for {reward} {given}.");
        Announce(w);
        _visual?.Thanks();
        Broadcast(force: true);
    }

    // ================================================================ every client

    private static void ClientTick()
    {
        if (_phase != Waiting && _visual == null) _visual = MerchantVisual.Create(_pos, _yaw, _phase == Gone);
        foreach (var w in Wishes)
        {
            if (w.Target == null && w.View != 0)
            {
                var view = PhotonView.Find(w.View);
                if (view != null) w.Target = view.GetComponent<ValuableObject>();
            }
            bool wanted = _phase == Present && w.State == Open && w.Target != null;
            if (wanted && w.Mark == null) w.Mark = MerchantMark.Attach(w.Target);
            if (!wanted && w.Mark != null) { Object.Destroy(w.Mark); w.Mark = null; }
        }

        if (_phase != _shownPhase)
        {
            if (_phase == Present && _shownPhase == Waiting)
                Hud.HudNotify.Toast(Russian ? "ПРИШЁЛ СТРАНСТВУЮЩИЙ ТОРГОВЕЦ: ОН МЕНЯЕТ ЦЕННОСТИ НА РЕДКИЕ ВЕЩИ"
                    : "A WANDERING MERCHANT HAS ARRIVED: HE TRADES VALUABLES FOR RARE THINGS", Gold, 6f, "ihm.merchant");
            if (_phase == Gone)
            {
                _visual?.Leave();
                if (_shownPhase == Present)
                    Hud.HudNotify.Toast(Russian ? "ТОРГОВЕЦ УШЁЛ" : "THE MERCHANT HAS LEFT", Gold, 4f, "ihm.merchant");
            }
            _shownPhase = _phase;
        }
        Panel();
    }

    /// <summary>Client: a trade the host just made (from the state change), shown in the focus text.</summary>
    private static void Announce(Wish w) =>
        EventProps.Focus((Russian ? "ТОРГОВЕЦ: " : "MERCHANT: ") + w.Name.ToUpperInvariant() + " → " + RewardText(w), Gold);

    private static string RewardText(Wish w)
    {
        string item = string.IsNullOrEmpty(w.Given) ? "" : ": " + w.Given.ToUpperInvariant();
        return w.Reward switch
        {
            MerchantReward.Upgrade => (Russian ? "УЛУЧШЕНИЕ" : "UPGRADE") + item,
            MerchantReward.Weapon => (Russian ? "ОРУЖИЕ НА УРОВЕНЬ" : "WEAPON FOR THIS LEVEL") + item,
            MerchantReward.SkillPoint => Russian ? "ОЧКО НАВЫКА ВСЕМ" : "SKILL POINT FOR EVERYONE",
            MerchantReward.Costume => Russian ? "ЧАСТЬ КОСТЮМА ВСЕМ" : "COSTUME PIECE FOR EVERYONE",
            MerchantReward.Cosmetic => Russian ? "КОСМЕТИЧЕСКИЙ ЯЩИК" : "COSMETIC BOX",
            _ => "",
        };
    }

    // The merchant's list at the top right while he is here: what he wants, what he gives, and his clock.
    private static void Panel()
    {
        if (_phase != Present || Wishes.Count == 0) { _panel?.Hide(); return; }
        _panel ??= new Hud.HudListPanel("merchant", Hud.HudCorner.TopRight, order: 120);
        float left = Mathf.Max(0f, _endsAt - Time.time);
        _panel.Title = (Russian ? "ТОРГОВЕЦ  " : "MERCHANT  ") + MerchantRules.Clock(left);
        var rows = new List<Hud.HudListRow>();
        foreach (var w in Wishes)
            rows.Add(new Hud.HudListRow(w.Name.ToUpperInvariant(), w.State == Traded ? "✓" : RewardText(w),
                w.State == Traded ? Hud.HudStyle.Good : Hud.HudStyle.Text));
        _panel.SetRows(rows);
        _panel.FooterColor = Hud.HudStyle.Info;
        _panel.Footer = Russian ? "ПРИНЕСИТЕ НА КОВЁР ТОРГОВЦА" : "BRING THEM TO HIS RUG";
        _panel.Show();
    }

    // ================================================================ pings

    internal static bool TryAim(Ray ray, float maxDistance, out Vector3 marker, out float distance, out string label, bool info)
    {
        marker = default; distance = float.MaxValue; label = null;
        if (!_has || _key != EventProps.LevelKey() || _phase != Present) return false;
        if (!Patches.Effects.PingTargets.RayBox(ray, _pos, _yaw, Size, maxDistance, out float d)) return false;
        distance = d;
        marker = _pos + Vector3.up * 1.6f;
        label = Russian ? (info ? "Торговец (меняет ценности)" : "Торговец") : (info ? "Merchant (trades valuables)" : "Merchant");
        return true;
    }

    internal static void Flare(float seconds) => _visual?.Flare(seconds);

    // ================================================================ sync

    private static void Broadcast(bool force)
    {
        if (!SemiFunc.IsMultiplayer() || !PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient || !_has) return;
        float now = Time.time;
        string signature = $"{_key}|{_revision}|{PhotonNetwork.CurrentRoom.PlayerCount}";
        // The clock is re-sent now and then so a client's countdown never drifts far.
        if (!force && signature == _sent && now < _nextSync) return;
        _sent = signature;
        _nextSync = now + 10f;
        int n = Wishes.Count;
        var views = new int[n];
        var names = new string[n];
        var rewards = new byte[n];
        var states = new byte[n];
        var given = new string[n];
        for (int i = 0; i < n; i++)
        {
            views[i] = Wishes[i].View; names[i] = Wishes[i].Name ?? ""; rewards[i] = (byte)Wishes[i].Reward;
            states[i] = Wishes[i].State; given[i] = Wishes[i].Given ?? "";
        }
        PhotonNetwork.RaiseEvent(EventCode,
            new object[] { _key, new[] { _pos.x, _pos.y, _pos.z, _yaw, Mathf.Max(0f, _endsAt - now) }, _phase, views, names, rewards, states, given },
            new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
    }

    internal static void HandleEvent(EventData e)
    {
        if (e.CustomData is not object[] d || d.Length != 8 || d[0] is not string key || key.Length > 256 ||
            d[1] is not float[] pos || pos.Length != 5 || d[2] is not byte phase || phase > Gone ||
            d[3] is not int[] views || views.Length > MerchantRules.MaxWishes || d[4] is not string[] names || names.Length != views.Length ||
            d[5] is not byte[] rewards || rewards.Length != views.Length || d[6] is not byte[] states || states.Length != views.Length ||
            d[7] is not string[] given || given.Length != views.Length)
            return;
        foreach (var f in pos) if (!Networking.NetworkPayload.Finite(f) || Mathf.Abs(f) > 100000f) return;
        for (int i = 0; i < views.Length; i++)
            if (names[i] == null || names[i].Length > 64 || given[i] == null || given[i].Length > 96 ||
                rewards[i] > (byte)MerchantReward.Cosmetic || states[i] > Traded) return;

        if (key != _key)
        {
            Clear();
            _key = key;
            _has = true;
            // A late joiner meets him as he is: no arrival toast for a merchant already standing there.
            _shownPhase = phase == Present ? Present : phase;
        }
        _pos = new Vector3(pos[0], pos[1], pos[2]);
        _yaw = pos[3];
        _endsAt = Time.time + pos[4];
        _phase = phase;
        while (Wishes.Count > views.Length) { var last = Wishes[Wishes.Count - 1]; if (last.Mark != null) Object.Destroy(last.Mark); Wishes.RemoveAt(Wishes.Count - 1); }
        while (Wishes.Count < views.Length) Wishes.Add(new Wish());
        for (int i = 0; i < views.Length; i++)
        {
            var w = Wishes[i];
            bool tradedNow = w.State == Open && states[i] == Traded && w.View == views[i];
            if (w.View != views[i]) { w.View = views[i]; w.Target = null; if (w.Mark != null) { Object.Destroy(w.Mark); w.Mark = null; } }
            w.Name = names[i]; w.Reward = (MerchantReward)rewards[i]; w.State = states[i]; w.Given = given[i];
            if (tradedNow) { Announce(w); _visual?.Thanks(); }
        }
    }
}
