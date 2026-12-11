using System.Collections.Generic;
using HarmonyLib;
using Photon.Pun;
using UnityEngine;
using C = IncreaseHardMod.Skills.SkillCatalog;

namespace IncreaseHardMod.Skills;

/// <summary>
/// Game side of the roles (numbers in <see cref="RoleRules"/>, nodes in <see cref="SkillCatalog"/>). Most of a role is
/// a set of effect factors that the existing perk hooks already ask <see cref="TradeOffs.Factor"/> for; this class
/// adds the role's own factor, the Squire aura of teammates in the same room, max HP, and the Connoisseur's
/// appraisal of loot. Skill levels are synced stats, so every client works out the same role for every player.
/// </summary>
internal static class Roles
{
    private const float AuraReach = 25f, AuraNear = 7f, AuraCacheSeconds = .5f;

    /// <summary>The role a player holds and its level (null, 0 for none).</summary>
    internal static (Role Role, int Level) Held(string steamId)
    {
        if (string.IsNullOrEmpty(steamId)) return (null, 0);
        foreach (var role in RoleRules.All)
        {
            int level = SkillStore.Level(steamId, role.Id);
            if (level > 0) return (role, level);
        }
        return (null, 0);
    }

    // ---- team make-up ----------------------------------------------------------------------------------------

    private static readonly Dictionary<string, int> Holders = new(System.StringComparer.Ordinal);
    private static int _distinct;
    private static float _teamAt = -10f;

    /// <summary>Counts each role among the players in the game (cached for a second).</summary>
    private static void Team()
    {
        if (Time.time - _teamAt < 1f) return;
        _teamAt = Time.time;
        Holders.Clear();
        var players = GameDirector.instance != null ? GameDirector.instance.PlayerList : null;
        if (players != null)
            foreach (var p in players)
            {
                var (role, _) = p != null ? Held(p.steamID) : (null, 0);
                if (role != null) Holders[role.Id] = Holders.TryGetValue(role.Id, out int n) ? n + 1 : 1;
            }
        _distinct = Holders.Count;
    }

    internal static int HoldersOf(string roleId) { Team(); return roleId != null && Holders.TryGetValue(roleId, out int n) ? n : 0; }
    internal static int DistinctRoles { get { Team(); return _distinct; } }

    internal static float Factor(string steamId, Fx fx)
    {
        var (role, level) = Held(steamId);
        if (role == null) return 1f;
        float f = RoleRules.Factor(role, level, fx, RoleRules.UpScale(HoldersOf(role.Id)));
        if (fx == Fx.DamageDealt) f *= RoleRules.TeamBonus(DistinctRoles).Dealt;
        else if (fx == Fx.DamageTaken) f *= RoleRules.TeamBonus(DistinctRoles).Taken;
        return f;
    }

    internal static float Sum(string steamId, Fx fx)
    {
        var (role, level) = Held(steamId);
        return role == null ? 0f : RoleRules.Sum(role, level, fx, RoleRules.UpScale(HoldersOf(role.Id)));
    }

    // ---- auras (Squire, Healer, Druid, Tracker): teammates in the same room ---------------------------------

    private sealed class AuraState { public float At = -1f, Share; }
    private static readonly Dictionary<(int, string), AuraState> AuraCache = new();

    /// <summary>How much of a role's aura a player gets: 0 with none of its holders in their room, 1 for one at level 5.</summary>
    internal static float AuraShare(PlayerAvatar player, string roleId)
    {
        if (player == null) return 0f;
        var key = (player.GetInstanceID(), roleId);
        if (!AuraCache.TryGetValue(key, out var state)) AuraCache[key] = state = new AuraState();
        if (state.At >= 0f && Time.time - state.At < AuraCacheSeconds) return state.Share;
        state.At = Time.time;
        state.Share = 0f;
        var players = GameDirector.instance != null ? GameDirector.instance.PlayerList : null;
        if (players == null || player.isDisabled) return 0f;
        List<int> levels = null;
        foreach (var other in players)
        {
            if (other == null || other == player || other.isDisabled) continue;
            int level = SkillStore.Level(other.steamID, roleId);
            if (level <= 0 || !SameRoom(player, other)) continue;
            (levels ??= new List<int>()).Add(level);
        }
        if (levels != null) state.Share = RoleRules.AuraShare(levels);
        return state.Share;
    }

    private static bool SameRoom(PlayerAvatar a, PlayerAvatar b)
    {
        float distance = Vector3.Distance(a.transform.position, b.transform.position);
        if (distance > AuraReach) return false;
        if (distance <= AuraNear) return true;
        var ra = a.RoomVolumeCheck != null ? a.RoomVolumeCheck.CurrentRooms : null;
        var rb = b.RoomVolumeCheck != null ? b.RoomVolumeCheck.CurrentRooms : null;
        if (ra == null || rb == null) return false;
        foreach (var room in ra) if (room != null && rb.Contains(room)) return true;
        return false;
    }

    internal static float AuraFactor(PlayerAvatar player, Fx fx)
    {
        float f = 1f;
        foreach (var role in RoleRules.All)
        {
            if (role.Aura.Length == 0) continue;
            bool used = false;
            foreach (var (kind, _) in role.Aura) if (kind == fx) { used = true; break; }
            if (used) f *= RoleRules.AuraFactor(role, AuraShare(player, role.Id), fx);
        }
        return f;
    }

    // ---- Dodge (Shadow) and Block (Tank, Psycho): on the hurt player's own client ---------------------------

    [HarmonyPatch(typeof(PlayerHealth), nameof(PlayerHealth.Hurt))]
    private static class Avoid
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.VeryLow)] // after difficulty scaling, before shields and bubbles spend anything
        private static bool Prefix(PlayerHealth __instance, ref int damage, bool hurtByHeal, bool __runOriginal)
        {
            if (!__runOriginal) return false;
            var avatar = __instance.playerAvatar;
            if (!SkillEffects.On || hurtByHeal || damage <= 0 || avatar == null || !avatar.isLocal || __instance.invincibleTimer > 0f ||
                __instance.godMode || avatar.deadSet || Monsters.MonsterAfflictions.DotDamage > 0) return true;
            float dodge = TradeOffs.Sum(avatar, Fx.DodgeChance), block = TradeOffs.Sum(avatar, Fx.BlockChance);
            if (dodge <= 0f && block <= 0f) return true;
            int before = damage;
            damage = RoleRules.Avoid(damage, dodge, block, Random.value);
            if (damage == before) return true;
            bool ru = Localization.GameLanguage.Russian;
            Hud.HudNotify.Toast(damage == 0 ? (ru ? "УВЕРНУЛИСЬ!" : "DODGED!") : (ru ? "БЛОК: ПОЛОВИНА УРОНА" : "BLOCKED: HALF DAMAGE"), Hud.HudStyle.Good, 1.2f, "roles.avoid");
            return damage > 0;
        }
    }

    // ---- weapons ------------------------------------------------------------------------------------------

    /// <summary>Gunslinger and Psycho: the role's factor for one weapon (1 for weapons they don't touch).</summary>
    internal static float WeaponFactor(PlayerAvatar shooter, SkillEffects.Weapon weapon) => weapon switch
    {
        SkillEffects.Weapon.Handgun or SkillEffects.Weapon.Revolver or SkillEffects.Weapon.HandheldLaser or SkillEffects.Weapon.PoisonCrossbow
            => TradeOffs.Factor(shooter, Fx.LightGunDamage),
        SkillEffects.Weapon.Shotgun => TradeOffs.Factor(shooter, Fx.ShotgunDamage),
        _ => 1f,
    };

    // ---- max HP (Tank, Shadow) ----------------------------------------------------------------------------

    // The game reads max HP once, when a level starts (PlayerHealth.Fetch: 100 + this), from synced stats.
    [HarmonyPatch(typeof(StatsManager), nameof(StatsManager.GetPlayerMaxHealth))]
    private static class MaxHealth
    {
        [HarmonyPostfix]
        private static void Postfix(string _steamID, ref int __result)
        {
            if (!SkillEffects.On) return;
            __result = RoleRules.MaxHealthExtra(__result, Factor(_steamID, Fx.MaxHealth) * TradeOffRules.Factor(id => SkillStore.Level(_steamID, id) > 0, Fx.MaxHealth));
        }
    }

    // ---- Connoisseur: loot is worth more once they pick it up (host) ----------------------------------------

    private static readonly HashSet<int> Appraised = new();
    private static Object _appraisedLevel;

    [HarmonyPatch(typeof(PhysGrabObject), nameof(PhysGrabObject.GrabPlayerAddRPC))]
    private static class Appraise
    {
        [HarmonyPostfix]
        private static void Postfix(PhysGrabObject __instance, int photonViewID)
        {
            if (!SemiFunc.IsMasterClientOrSingleplayer() || !SkillEffects.On || __instance == null) return;
            try
            {
                var valuable = __instance.GetComponent<ValuableObject>();
                if (valuable == null || !valuable.dollarValueSet || valuable.dollarValueOriginal <= 0f || Cards.CardPacks.Is(valuable)) return;
                if ((Object)LevelGenerator.Instance != _appraisedLevel) { Appraised.Clear(); _appraisedLevel = LevelGenerator.Instance; }
                var grabber = PhotonView.Find(photonViewID)?.GetComponent<PhysGrabber>();
                var who = grabber != null ? grabber.playerAvatar : null;
                if (who == null || !Appraised.Add(valuable.GetInstanceID())) return; // the first hands decide
                float bonus = Sum(who.steamID, Fx.LootValue);
                if (bonus <= 0f) return;
                float original = valuable.dollarValueOriginal * (1f + bonus), current = valuable.dollarValueCurrent * (1f + bonus);
                valuable.dollarValueOriginal = original;
                valuable.dollarValueCurrent = current;
                if (SemiFunc.IsMultiplayer() && valuable.photonView != null)
                {
                    valuable.photonView.RPC(nameof(ValuableObject.DollarValueSetRPC), RpcTarget.Others, original);
                    if (current < original) Networking.ModNetwork.Instance?.BroadcastRepair(valuable, current);
                }
                Plugin.Log.LogInfo($"[Roles] {SemiFunc.PlayerGetName(who)} appraised {valuable.name}: +{bonus:P0} -> ${current:0}.");
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Roles] Appraisal skipped: " + e.Message); }
        }
    }
}
