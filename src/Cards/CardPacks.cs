using System.Collections.Generic;
using ExitGames.Client.Photon;
using HarmonyLib;
using IncreaseHardMod.Hud;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace IncreaseHardMod.Cards;

/// <summary>Marks a card pack valuable and its set (set on the prefab when it is registered).</summary>
internal sealed class CardPackLoot : MonoBehaviour
{
    public int Set;
    internal CardSet CardSet => (CardSet)Mathf.Clamp(Set, 0, CardRules.Sets.Length - 1);
}

/// <summary>
/// Card packs on levels, host side. When a run level is built the host places PacksPerLevelMin-Max packs, each of a
/// random set, on free small loot spots. A pack is worth exactly $100 (never scaled). Every pack the team extracts
/// gives each player in the room one unopened pack of its set (event 145, host to everyone; the host applies its own).
/// </summary>
internal static class CardPacks
{
    internal const byte EventCode = 145;
    private static readonly HashSet<int> Counted = new();
    private static bool Host => SemiFunc.IsMasterClientOrSingleplayer();
    internal static bool Is(Component c) => c != null && c.GetComponent<CardPackLoot>() != null;

    [HarmonyPatch(typeof(ValuableObject), nameof(ValuableObject.DollarValueSetLogic))]
    private static class ExactValue
    {
        [HarmonyPrefix]
        private static void Prefix(ValuableObject __instance)
        {
            if (!__instance.dollarValueSet && Is(__instance)) __instance.dollarValueOverride = CardRules.PackValue;
        }
    }

    [HarmonyPatch(typeof(LevelGenerator), nameof(LevelGenerator.GenerateDone))]
    private static class OnGenerated
    {
        [HarmonyPostfix]
        private static void Postfix()
        {
            Counted.Clear();
            bool level;
            try { level = SemiFunc.RunIsLevel(); } catch { level = false; }
            if (!Host || !level || !ModConfig.CardsEnabled.Value) return;
            try { Place(); }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Cards] Placing card packs failed: " + e.Message); }
        }
    }

    private static void Place()
    {
        var director = ValuableDirector.instance;
        if (director == null) return;
        int want = CardRules.PacksForLevel(Random.value, ModConfig.CardPacksMin.Value, ModConfig.CardPacksMax.Value);
        if (want <= 0) return;
        var spots = new List<ValuableVolume>();
        foreach (var vol in Object.FindObjectsByType<ValuableVolume>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (vol != null && vol.VolumeType <= ValuableVolume.Type.Small) spots.Add(vol);
        for (int i = spots.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (spots[i], spots[j]) = (spots[j], spots[i]); }
        var truck = Events.EventProps.Truck();
        int placed = 0;
        foreach (var vol in spots)
        {
            if (placed >= want) break;
            if (truck.HasValue && (vol.transform.position - truck.Value).sqrMagnitude < 144f) continue; // not by the truck
            if (vol.OverlapBoxCheck(SemiFunc.LayerMaskGetPhysGrabObject()).Length > 0) continue;
            var set = CardRules.RollSet(Random.value);
            var prefab = Valuables.InteractiveValuables.RitualPrefab(CardPackArt.Key(set));
            if (prefab == null) continue;
            var pack = director.SpawnValuable(prefab, vol);
            if (pack == null) continue;
            placed++;
            Plugin.Log.LogInfo($"[Cards] Placed a {CardRules.Key(set)} card pack.");
        }
    }

    // The extraction tube takes the first object of the haul list one at a time; the final sweep takes the rest.
    [HarmonyPatch(typeof(ExtractionPoint), nameof(ExtractionPoint.DestroyTheFirstPhysObjectsInHaulList))]
    private static class OnExtractFirst
    {
        [HarmonyPrefix]
        private static void Prefix(out GameObject __state)
        {
            var list = RoundDirector.instance != null ? RoundDirector.instance.dollarHaulList : null;
            __state = list != null && list.Count > 0 ? list[0] : null;
        }

        [HarmonyPostfix]
        private static void Postfix(GameObject __state)
        {
            // Counted only once it really left the list (the game may skip a step for a cosmetic world object).
            var list = RoundDirector.instance != null ? RoundDirector.instance.dollarHaulList : null;
            if (__state != null && (list == null || !list.Contains(__state))) Extracted(__state);
        }
    }

    [HarmonyPatch(typeof(ExtractionPoint), nameof(ExtractionPoint.DestroyAllPhysObjectsInHaulList))]
    private static class OnExtractAll
    {
        [HarmonyPrefix]
        private static void Prefix()
        {
            var list = RoundDirector.instance != null ? RoundDirector.instance.dollarHaulList : null;
            if (list == null) return;
            foreach (var go in list) Extracted(go);
        }
    }

    private static void Extracted(GameObject go)
    {
        var pack = go != null ? go.GetComponent<CardPackLoot>() : null;
        if (!Host || pack == null || go.GetComponent<PhysGrabObject>() == null) return;
        if (!Counted.Add(go.GetInstanceID())) return;
        var set = pack.CardSet;
        Plugin.Log.LogInfo($"[Cards] A {CardRules.Key(set)} card pack was extracted: one pack for every player.");
        if (SemiFunc.IsMultiplayer() && PhotonNetwork.InRoom)
            PhotonNetwork.RaiseEvent(EventCode, new object[] { (int)set }, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
        Receive(set);
    }

    /// <summary>Client: the host says the team extracted a pack (ModNetwork checks the sender is the host).</summary>
    internal static void HandleEvent(EventData e)
    {
        if (e.CustomData is not object[] d || d.Length != 1 || d[0] is not int set || set < 0 || set >= CardRules.Sets.Length) return;
        Receive((CardSet)set);
    }

    private static void Receive(CardSet set)
    {
        CardCollection.AddPacks(set, 1);
        string name = CardCollection.SetName(set).ToUpperInvariant();
        HudNotify.Toast(CardCollection.T($"CARD PACK EXTRACTED: {name}!  OPEN IT IN THE SHOP [{ModConfig.CardAlbumKey.Value}]",
            $"ПАКЕТ КАРТОЧЕК СДАН: {name}!  ОТКРОЙТЕ В МАГАЗИНЕ [{ModConfig.CardAlbumKey.Value}]"), HudStyle.Title, 5f, "card_pack");
        try { Visuals.ItemAudio.Cue("courier_find", .35f).Play(PlayerAvatar.instance.transform.position); } catch { }
    }
}

/// <summary>
/// The local player's own cards and unopened packs, saved in their BepInEx config (like the courier gacha). Packs are
/// opened only here, on the player's own machine, so every player's album is their own.
/// </summary>
internal static class CardCollection
{
    private static Dictionary<string, int> _counts, _packs;
    private static string _countsFrom, _packsFrom;

    internal static string T(string en, string ru) => Localization.GameLanguage.Russian ? ru : en;

    internal static string SetName(CardSet set) => set switch
    {
        CardSet.Riches => T("Riches", "Богатства"),
        CardSet.Extractors => T("Extractors", "Экстракторы"),
        CardSet.Pets => T("Pets", "Питомцы"),
        CardSet.Upgrades => T("Upgrades", "Улучшения"),
        _ => T("Monsters", "Монстры"),
    };

    private static Dictionary<string, int> Read(string saved, ref Dictionary<string, int> cache, ref string from)
    {
        saved ??= "";
        if (cache == null || from != saved) { cache = CardRules.Parse(saved); from = saved; }
        return cache;
    }

    internal static Dictionary<string, int> Counts => Read(ModConfig.CardCollection.Value, ref _counts, ref _countsFrom);
    private static Dictionary<string, int> PackCounts => Read(ModConfig.CardPacks.Value, ref _packs, ref _packsFrom);

    internal static int Count(string id) => Counts.TryGetValue(id, out int n) ? n : 0;
    internal static int Packs(CardSet set) => PackCounts.TryGetValue(CardRules.Key(set), out int n) ? n : 0;

    internal static int AllPacks
    {
        get { int n = 0; foreach (var set in CardRules.Sets) n += Packs(set); return n; }
    }

    internal static void AddPacks(CardSet set, int count)
    {
        var packs = new Dictionary<string, int>(PackCounts, System.StringComparer.Ordinal);
        packs[CardRules.Key(set)] = Mathf.Clamp(Packs(set) + count, 0, CardRules.MaxPacks);
        ModConfig.CardPacks.Value = CardRules.Write(packs);
    }

    /// <summary>Opens one pack of a set: spends it, adds its cards and returns them, each with whether it was new. Null with no pack.</summary>
    internal static List<(CardInfo Card, bool New)> OpenPack(CardSet set)
    {
        if (Packs(set) <= 0) return null;
        AddPacks(set, -1);
        var counts = new Dictionary<string, int>(Counts, System.StringComparer.Ordinal);
        var result = new List<(CardInfo, bool)>();
        foreach (var card in CardRules.OpenPack(set, () => Random.value))
        {
            counts.TryGetValue(card.Id, out int had);
            result.Add((card, had == 0));
            counts[card.Id] = Mathf.Min(CardRules.MaxCount, had + 1);
        }
        ModConfig.CardCollection.Value = CardRules.Write(counts);
        Plugin.Log.LogInfo($"[Cards] Opened a {CardRules.Key(set)} pack: " + string.Join(", ", result.ConvertAll(r => r.Item1.Id + (r.Item2 ? " (new)" : ""))));
        return result;
    }
}
