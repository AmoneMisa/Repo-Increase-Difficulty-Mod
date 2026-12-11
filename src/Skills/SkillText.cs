using UnityEngine;
using C = IncreaseHardMod.Skills.SkillCatalog;

namespace IncreaseHardMod.Skills;

/// <summary>Player-facing perk descriptions for the tree screen, with the numbers the current config gives.</summary>
internal static class SkillText
{
    private static string Pct(float fraction) => Mathf.RoundToInt(fraction * 100f) + "%";
    private static string Sec(float seconds) => seconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s";

    // An old upgrade's per-level step expressed per tree level (old ladder of oldMax levels squeezed into the node).
    private static float PerLevel(float oldPerLevel, int oldMax, string node) =>
        oldPerLevel * Mathf.Max(1, oldMax) / Mathf.Max(1, C.Find(node).MaxLevel);

    /// <summary>The game's language is Russian (shared check in Localization/ModifierText.cs).</summary>
    internal static bool Russian => Localization.GameLanguage.Russian;

    /// <summary>A node's display name: Russian for every perk when the game is Russian.</summary>
    internal static string Name(SkillNode node) =>
        Russian && !string.IsNullOrEmpty(node.NameRu) ? node.NameRu : node.Name;

    private static string SecRu(float seconds) => seconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " с";

    // The instinct line: trigger, buff, then the level ladder shared by all of them.
    private static string Instinct(string trigger, string buff) => $"When {trigger.Substring(0, 1).ToLowerInvariant()}{trigger.Substring(1)}: {buff} for 3/4/5 s (by level). Cooldown 60/45/30 s.";

    // ---- roles: effect lines with the numbers of one level --------------------------------------------------

    private static string Signed(float f) => (f >= 0 ? "+" : "") + Mathf.RoundToInt(f * 100f) + "%";

    /// <summary>One effect as a line: a factor shows its change in percent, an amount its value.</summary>
    internal static string FxLine(Fx fx, float factor, float amount)
    {
        bool ru = Russian;
        string Label(string en, string r) => ru ? r : en;
        string change = Signed(factor - 1f);
        switch (fx)
        {
            case Fx.MeleeStunSeconds: return Label($"+{amount:0.#} s melee stun", $"+{amount:0.#} с оглушения в ближнем бою");
            case Fx.StatusCapSeconds: return Label($"status cap {amount:0.#} s", $"предел статусов {amount:0.#} с");
            case Fx.LuckyLevels: return Label($"+{amount:0.#} Lucky Finder levels", $"+{amount:0.#} ур. «Везунчика»");
            case Fx.StaminaRecharge: return Label($"{Signed(amount)} stamina recharge", $"{Signed(amount)} к восстановлению стамины");
            case Fx.LootValue: return Label($"{Signed(amount)} value of loot you pick up first", $"{Signed(amount)} к цене лута, поднятого вами первым");
            case Fx.LootStrengthLevels: return Label($"+{amount:0.#} Strength with loot", $"+{amount:0.#} силы с лутом");
            case Fx.CritChance: return Label($"{Mathf.RoundToInt(amount * 100)}% chance of a double melee hit", $"шанс {Mathf.RoundToInt(amount * 100)}% двойного удара");
            case Fx.FreeShotChance: return Label($"{Mathf.RoundToInt(amount * 100)}% chance of a free gun shot", $"шанс {Mathf.RoundToInt(amount * 100)}% выстрела без заряда");
            case Fx.FreeCartShotChance: return Label($"{Mathf.RoundToInt(amount * 100)}% chance of a free cart shot", $"шанс {Mathf.RoundToInt(amount * 100)}% выстрела тележки без заряда");
            case Fx.DodgeChance: return Label($"{Mathf.RoundToInt(amount * 100)}% chance to dodge a hit", $"шанс {Mathf.RoundToInt(amount * 100)}% увернуться от удара");
            case Fx.BlockChance: return Label($"{Mathf.RoundToInt(amount * 100)}% chance to take half a hit", $"шанс {Mathf.RoundToInt(amount * 100)}% получить половину урона");
        }
        string what = fx switch
        {
            Fx.GunDamage => Label("gun damage", "урона оружием"),
            Fx.CartDamage => Label("cart weapon damage", "урона тележки"),
            Fx.MeleeDamage => Label("melee damage", "урона в ближнем бою"),
            Fx.GrenadeDamage => Label("grenade damage", "урона гранатами"),
            Fx.TumbleDamage => Label("tumble damage", "урона в кувырке"),
            Fx.DamageDealt => Label("damage", "урона"),
            Fx.DamageTaken => Label("damage taken", "получаемого урона"),
            Fx.LightGunDamage => Label("handgun, revolver, laser gun and crossbow damage", "урона пистолета, револьвера, лазера и арбалета"),
            Fx.ShotgunDamage => Label("shotgun damage", "урона дробовика"),
            Fx.StatusLength => Label("status length", "к длительности статусов"),
            Fx.StunLength => Label("stun length", "к длительности оглушений"),
            Fx.GrabHold => Label("monster hold time", "к удержанию монстров"),
            Fx.GrabStrength => Label("grab strength", "силы захвата"),
            Fx.BatteryItems => Label("item battery drain", "расхода батарей предметов"),
            Fx.BatteryGuns => Label("gun battery drain", "расхода батарей оружия"),
            Fx.BatteryDrones => Label("drone battery drain", "расхода батарей дронов"),
            Fx.BatteryOrbs => Label("orb battery drain", "расхода батарей сфер"),
            Fx.WalkSpeed => Label("walking speed", "скорости ходьбы"),
            Fx.SprintSpeed => Label("sprint speed", "скорости бега"),
            Fx.CrouchSpeed => Label("crouching speed", "скорости в присяде"),
            Fx.SprintStamina => Label("sprint stamina cost", "стамины на бег"),
            Fx.MaxStamina => Label("max stamina", "макс. стамины"),
            Fx.RegenRate => Label("HP regeneration", "к регенерации HP"),
            Fx.SelfHeal => Label("health packs on you", "лечения аптечками"),
            Fx.MedicShare => Label("Field Medic for teammates", "к полевому медику"),
            Fx.FlashWidth => Label("beam width", "ширины луча"),
            Fx.FlashRange => Label("beam reach", "дальности луча"),
            Fx.FlashBright => Label("beam brightness", "яркости луча"),
            Fx.AutoscanReach => Label("Autoscan reach", "радиуса автоскана"),
            Fx.Noise => Label("noise monsters hear", "шума для монстров"),
            Fx.CrystalCharge => Label("crystal charge", "заряда кристаллов"),
            Fx.LootBreakLoss => Label("value lost when loot breaks", "потери цены при поломке лута"),
            Fx.HoldingLootSpeed => Label("speed with loot", "скорости с лутом"),
            Fx.MaxHealth => Label("max HP (next level)", "макс. HP (со след. уровня)"),
            Fx.CourierHealth => Label("courier health", "здоровья курьера"),
            Fx.CourierSpeed => Label("courier speed", "скорости курьера"),
            Fx.CourierLoad => Label("courier load", "груза курьера"),
            _ => fx.ToString(),
        };
        return change + " " + what;
    }

    private static readonly System.Collections.Generic.HashSet<Fx> Additive = new()
    {
        Fx.MeleeStunSeconds, Fx.StatusCapSeconds, Fx.LuckyLevels, Fx.StaminaRecharge, Fx.LootValue, Fx.LootStrengthLevels,
        Fx.CritChance, Fx.FreeShotChance, Fx.FreeCartShotChance, Fx.DodgeChance, Fx.BlockChance,
    };

    /// <summary>A role's upsides at one level (with the duplicate weakening, if any), as one line.</summary>
    internal static string RoleUpsides(Role role, int level, float upScale)
    {
        var parts = new System.Collections.Generic.List<string>();
        foreach (var (fx, _) in role.Up)
        {
            string line = Additive.Contains(fx) ? FxLine(fx, 1f, RoleRules.Sum(role, level, fx, upScale))
                : FxLine(fx, RoleRules.Factor(new Role { Up = role.Up }, level, fx, upScale), 0f);
            if (!parts.Contains(line)) parts.Add(line);
        }
        return string.Join(", ", parts);
    }

    internal static string RoleDownsides(Role role)
    {
        var parts = new System.Collections.Generic.List<string>();
        foreach (var (fx, v) in role.Down) parts.Add(Additive.Contains(fx) ? FxLine(fx, 1f, v) : FxLine(fx, v, 0f));
        return string.Join(", ", parts);
    }

    internal static string RoleAura(Role role, float share)
    {
        var parts = new System.Collections.Generic.List<string>();
        foreach (var (fx, _) in role.Aura) parts.Add(FxLine(fx, RoleRules.AuraFactor(role, share, fx), 0f));
        return string.Join(", ", parts);
    }

    internal static string PageName(SkillPage page) => page switch
    {
        SkillPage.Recon => Russian ? "Разведка" : "Recon",
        SkillPage.Combat => Russian ? "Бой" : "Combat",
        SkillPage.Survival => Russian ? "Выживание" : "Survival",
        SkillPage.Utility => Russian ? "Снаряжение" : "Utility",
        SkillPage.Arsenal => Russian ? "Арсенал" : "Arsenal",
        SkillPage.Contracts => Russian ? "Контракты" : "Contracts",
        SkillPage.Courier => Russian ? "Курьер" : "Courier",
        _ => Russian ? "Роли" : "Roles",
    };

    internal static string Describe(string id)
    {
        if (Russian)
        {
            string ru = DescribeRu(id);
            if (!string.IsNullOrEmpty(ru)) return ru;
        }
        float root = SkillEffects.RootBonus;
        string Weapon(string node, string weapon)
        {
            float max = SkillEffects.WeaponDamageMax(node);
            string perRank = (100f * max / C.Find(node).MaxLevel).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%";
            return $"+{perRank} {weapon} damage per level (+{Pct(max)} at max).";
        }
        var role = RoleRules.Find(id);
        if (role != null)
            return Russian
                ? $"На 5 уровне: {role.Up5Ru}.  <color=#FF8C8C>Минус с 1 уровня: {role.DownRu}.</color>"
                : $"At level 5: {role.Up5}.  <color=#FF8C8C>Downside from level 1: {role.Down5}.</color>";
        var tradeOff = TradeOffRules.Find(id);
        if (tradeOff != null)
            return Russian && tradeOff.UpRu != null
                ? $"{tradeOff.UpRu}.  <color=#FF8C8C>Минус: {tradeOff.DownRu}.</color>"
                : $"{tradeOff.Up}.  <color=#FF8C8C>Downside: {tradeOff.Down}.</color>";
        switch (id)
        {
            case C.MapUplink: return "Every teammate shows on the map with their nickname, even unseen: a white figure while alive, a red death head when dead. The map also counts the living and the dead.";
            case C.ActiveMonsters: return "The map shows how many monsters are active.";
            case C.MapLandmarks: return "The challenge shrine and every battery crystal nobody has taken show on the map, each with its own icon: a gold shrine and green crystals.";
            case C.BetterMap: return "With the map up, press M to open the big map (the spectator map): a large panel you can pan with the arrows and zoom with +/-. M again or lowering the map closes it.";
            case C.RespawnTimers: return "The map lists every monster waiting to respawn and how long until it comes back.";
            case C.MonsterDots: return "Monsters appear as dots on the map.";
            case C.QuotaHeading: return "The map shows which way the quota is.";
            case C.ValuableTracker: return "The map counts valuables found and your haul.";
            case C.MapPings: return "Team pings appear on the map, including your teammates'.";
            case C.ZoomOne: return "Zoom the map out with the zoom keys.";
            case C.ZoomTwo: return "Zoom the map out even further.";
            case C.CosmeticTracker: return "Cosmetic boxes appear on the map.";

            case C.Ping: return "Ping players, monsters, loot and places; the team sees pings through walls.";
            case C.TargetInfo: return "Pings name what they mark: prices, rarity, monster and item names.";
            case C.PingRange: return "Every ping on screen shows how far it is from you, and how high it sits off the floor when it is on a shelf or ledge.";
            case C.PingPath: return "A glowing path on the floor leads you along the walkable route to each ping (the three newest).";
            case C.PingCompass: return "Pings you can't see (off screen or behind you) get an arrow on the edge of the screen pointing the way.";
            case C.EnemyHp: return "Pinged monsters show their health.";
            case C.LootCondition: return "Pinged loot shows how much of its value is left.";
            case C.Weight: return "Pinged objects show their weight.";
            case C.Threat: return "Pinged monsters show their danger tier.";

            case C.FlashTuning: return $"Your flashlight reaches {Pct(ModConfig.SkillFlashRange.Value)} farther.";
            case C.BeamWidth: return $"+{Pct(ModConfig.SkillFlashWidthPerLevel.Value)} wider beam per level.";
            case C.Brightness: return $"+{Pct(ModConfig.SkillFlashBrightnessPerLevel.Value)} brighter beam per level.";
            case C.FlashStun: return $"Needs maxed Brightness. Press [{ModConfig.FlashStunKey.Value}] to flare your flashlight: monsters in the beam are stunned for {ModConfig.FlashStunSeconds.Value:0.#} s. Level 1 stuns tier 1 monsters, level 2 also tier 2, level 3 every tier. {ModConfig.FlashStunCooldown.Value:0} s cooldown.";
            case C.BeamColour: return "Choose a beam colour your team sees too. Click again to change it.";
            case C.WideView: return $"Your camera sees {PerkRules.FovPerRank:0} degrees wider per level (+{PerkRules.FovCap:0} at max). Sprint, map and other zooms still work. Right-click to turn it off or on; only your screen changes.";

            case C.Brawler: return $"+{Pct(root)} melee, grenade and tumble damage.";
            case C.GrenadeDamage: return $"+{Pct(PerLevel(ModConfig.GrenadeDamagePercentPerLevel.Value, ModConfig.GrenadeDamageMaxLevel.Value, id))} grenade damage per level.";
            case C.ExplosiveGrenade:
            case C.ClusterGrenade: return GrenadeSpecialisation(false, false);
            case C.StunGrenade:
            case C.ShockwaveGrenade: return GrenadeSpecialisation(false, true);
            case C.DecoyGrenade: return $"+{Pct(PerkRules.GrenadeRadiusPerRank)} lure radius and +1 s of lure per rank.";
            case C.GunAccuracy: return $"-{Pct(PerkRules.GunAccuracyPerRank)} shot spread and recoil per rank.";
            case C.MeleeAccuracy: return $"Hits follow the swing more closely. Whips gain +{Pct(PerkRules.WhipRadiusPerRank)} catch radius per rank.";
            case C.Vampirism:
            {
                var node = C.Find(id);
                float max = ModConfig.SkillVampireMax.Value;
                return $"Melee hits heal you for {(max * 100f / node.MaxLevel).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}% of the damage dealt per level ({Pct(max)} at max).";
            }
            case C.Adrenaline: return Instinct("A monster hurts you", "+30% speed");
            case C.IronSkin: return Instinct("Your health drops below 35%", "40% less damage taken");
            case C.HotBarrel: return Instinct("You kill a monster with a bullet gun", "+30% bullet gun damage");
            case C.Overheat: return Instinct("You hit a monster with a laser", "+30% laser damage");
            case C.BattleTrance: return Instinct("You land 3 melee hits within 4 s", "+30% melee damage");
            case C.MendingSurge: return "When you kill a monster: heal 5/10/15% of your max health over 5 s (by level). Cooldown 60/45/30 s.";

            case C.CourierAlly: return "Your courier can carry the item in your hands to a teammate. Valuables are not allowed.";
            case C.CourierCart: return "Your courier can tow the nearest free C.A.R.T. to you.";
            case C.CourierHeadTrail: return "Show a path to the nearest fallen teammate's head.";
            case C.CourierHeadFetch: return "Your courier can bring you a fallen teammate's head from up to three rooms away.";
            case C.CourierLoad: return $"Your courier lifts heavier items: +{Courier.CourierRules.LoadPerLevel:0.#} kg per level (base {Courier.CourierRules.BaseLoad:0.#} kg).";
            case C.CourierSpeed: return $"Your courier moves {Pct(Courier.CourierRules.SpeedPerLevel)} faster per level.";
            case C.CourierDash: return $"Unlocks Dash: your courier runs {Pct(Courier.CourierRules.DashFactor - 1f)} faster for {Courier.CourierRules.DashSeconds:0} s. Cooldown {Courier.CourierRules.DashCooldown:0} s.";
            case C.CourierFlight: return "Your courier can fly: it hovers over gaps and obstacles and goes straight where walking has no way through.";
            case C.CourierArmor: return $"Your courier takes {Pct(Courier.CourierRules.ArmorPerLevel)} less damage per level ({Pct(Courier.CourierRules.ArmorPerLevel * C.Find(id).MaxLevel)} at max).";
            case C.CourierHealth: return $"Your courier has {Pct(Courier.CourierRules.HealthPerLevel)} more health per level (double at max).";
            case C.CourierStealth: return $"Monsters notice and go for your courier {Pct(Courier.CourierRules.AggressionPerLevel)} less per level.";
            case C.CourierPack: return $"+1 backpack slot per level: your courier carries up to {Courier.CourierRules.MaxSlots} stashed items (base {Courier.CourierRules.BaseSlots}).";
            case C.CourierSouls: return $"Your courier carries monster souls lying nearby into a Soul C.A.R.T. within {Courier.CourierRules.SoulCartRange:0} m, but only a soul whose whole value still fits under the cart's limit. If monsters knock it out on the way, the soul breaks.";
            case C.CourierRecovery: return $"A knocked-out courier comes back to the truck {Courier.CourierRules.RecoveryPerLevel:0} s sooner per level (base {Courier.CourierRules.RespawnSeconds:0} s).";
            case C.CourierLuck: return $"+{Pct(Courier.CourierRules.LuckPerLevel)} chance per level that your courier finds a random upgrade on a level (base {Pct(Courier.CourierRules.BaseFindChance)}).";
            case C.MeleeDamage: return $"+{Pct(PerLevel(ModConfig.MeleeDamagePercentPerLevel.Value, ModConfig.MeleeDamageMaxLevel.Value, id))} melee damage per level.";
            case C.TumbleDamage:
            {
                float max = Mathf.Pow(1f + Mathf.Max(0f, ModConfig.TumbleDamagePerLevel.Value), ModConfig.TumbleMaxLevel.Value) - 1f;
                return $"Tumble launches hit harder (+{Pct(max)} at max) and hurt you less.";
            }
            case C.Gunsmith: return "Every gun gets one extra level's worth of shots per charge.";
            case C.BulletShots: case C.LaserShots: case C.TranqShots:
            {
                string kind = id == C.BulletShots ? "bullet" : id == C.LaserShots ? "laser" : "tranquilizer";
                float shots = PerLevel(ModConfig.GunExtraBulletsPerLevel.Value, ModConfig.GunExtraBulletsMaxLevel.Value, id);
                return $"More shots per charge for {kind} guns: the Handgun's share is +{shots:0.#} per level; other guns scale by their own ammo.";
            }
            case C.Technician: return "+10% drone battery life.";
            case C.DroneBattery: return $"+{Pct(PerLevel(ModConfig.DroneBatteryPercentPerLevel.Value, Upgrades.BatteryLifeUpgrade.EffectiveMaxLevel(true), id))} drone battery life per level.";
            case C.Overcharge: return "Hold monsters longer before your grab beam overloads; it recovers faster.";

            case C.Survivor: return $"+{ModConfig.SkillSurvivorStamina.Value:0} max stamina.";
            case C.StaminaEfficiency:
            {
                float keep = Mathf.Pow(1f - Mathf.Clamp(ModConfig.StaminaPercentPerLevel.Value, 0f, .5f), ModConfig.StaminaMaxLevel.Value);
                return $"Sprinting uses less stamina (-{Pct(1f - keep)} at max).";
            }
            case C.SecondWind: return $"Stamina recovers {Pct(ModConfig.SkillSecondWindPerLevel.Value)} faster per level.";
            case C.Armor: return $"-{Pct(PerLevel(ModConfig.ArmorPercentPerLevel.Value, ModConfig.ArmorMaxLevel.Value, id))} damage taken per level (up to -{Pct(Upgrades.SurvivalUpgrades.ArmorCap)}).";
            case C.HpRegen: return $"Slowly regain health, up to {Pct(ModConfig.RegenMaxHpFraction.Value)} of max HP; faster per level.";
            case C.FreeBullet: return "Each shot of a bullet gun has a 4% / 8% / 12% chance to cost no charge.";
            case C.FreeLaser: return "Each shot of a laser or energy gun has a 4% / 8% / 12% chance to cost no charge.";
            case C.FreeTranq: return "Each shot of a tranquilizer gun has a 4% / 8% / 12% chance to cost no charge.";
            case C.FreeMelee: return "Each melee hit has a 4% / 8% / 12% chance to cost no durability.";
            case C.DroneThrift: return "Your drones use 5% / 10% / 15% less energy.";
            case C.FreeCartShot: return "Each shot of the C.A.R.T. cannon or C.A.R.T. laser you operate has a 3% / 6% / 9% chance to cost no charge.";
            case C.RegenCap: return $"HP Regeneration fills up to {Pct(Skills.PerkRules.RegenCap(ModConfig.RegenMaxHpFraction.Value, 1))} of max HP, +3% per level ({Pct(Skills.PerkRules.RegenCap(ModConfig.RegenMaxHpFraction.Value, 5))} at max).";

            case C.Desperation: return $"-{Pct(ModConfig.SkillDesperationPerLevel.Value)} damage taken per level while your health is under {Pct(ModConfig.SkillDesperationThreshold.Value)}.";
            case C.HuntedWarning: return "Shows HUNTED on your screen while a monster is chasing you.";
            case C.CrouchSpeed: return $"+{Pct(ModConfig.SkillCrouchSpeedPerLevel.Value)} speed while crouched per level (+{Pct(ModConfig.SkillCrouchSpeedPerLevel.Value * C.Find(id).MaxLevel)} at max).";
            case C.SoulWard: return $"Exploding monster souls hurt you {Pct(SoulPerks.WardPerLevel)} less per level (-{Pct(SoulPerks.WardPerLevel * C.Find(id).MaxLevel)} at max).";
            case C.Toughness: return "Levitation, constriction, petrification and the twins' grip hold you 10 / 20 / 30% shorter.";
            case C.SmokeGrenade: return "Your Smoke Grenades: +10% cloud radius and +2 s of smoke per rank.";
            case C.CryoGrenade: return "Your Cryo Grenades: +10% radius and +0.5 s of freeze per rank.";
            case C.GlueGrenade: return "Your Glue Grenades: +15% radius per rank.";
            case C.SickleThrow: return "+13.3% Boomerang Sickle throw damage per level (+40% at max: 84 instead of 60).";
            case C.CriticalStrike: return "Each melee hit has a 6 / 12 / 18 / 24 / 30% chance to deal double damage (about 1-3 fewer hits per monster at rank 5).";
            case C.Scavenger: return "A skill box you open has a 10 / 20 / 30% chance to also drop an Antidote, Adrenaline Shot, Repair Kit or a Smoke, Cryo or Glue grenade (for this level).";
            case C.Hauler: return "+5 / 10 / 15% walking, sprinting and crouching speed while you hold loot.";
            case C.Hemostasis: return "Bleeding lasts 20 / 35 / 50% less time; ticks keep their full damage.";
            case C.Sapper: return "Your own grenades deal 15 / 25 / 35% less damage to you. Allies and monsters are unaffected.";
            case C.LinkOperator: return "Linked cargo follows 10 / 20 / 30% faster. Clearance and pit checks remain active.";
            case C.LightBasket: return "+10% personal grab force per rank when lifting carts, up to +50%. Does not reduce cargo mass.";
            case C.Grounding: return "The witch's electric hold lasts 20 / 35 / 50% shorter (by level).";
            case C.ThermalProtection: return "Burn damage lasts 20 / 35 / 50% less time. Tick damage is unchanged; the +50% damage-taken window still applies.";
            case C.Antidote: return "Poison and venom last 20 / 40 / 60% shorter (by level).";
            case C.Evasion: return "Break free from a constriction 15 / 30 / 45% faster (by level).";
            case C.DodgeRoll: return $"Press {Monsters.DodgeRoll.KeyName} with A or D for a short sideways dash. Cooldown 22 / 18 / 14 s (by level). Not while held or petrified.";
            case C.GoldenNose: return "A Golden Pig on the level glows for you within 8 / 15 / 25 m (by level).";
            case C.SoulHunter: return "Souls of the new monsters (Golden Pig, Mischief Fairy, Witch, Basilisk, Hansel and Gretel, Gorgon, Naga Queen) are worth 5 / 8 / 10% more (by level). The team's best level counts once; it never adds up between players.";
            case C.SoulKeeper: return $"A monster soul you are holding loses {Pct(SoulPerks.KeeperPerLevel)} less value when it is hit, per level (-{Pct(SoulPerks.KeeperPerLevel * C.Find(id).MaxLevel)} at max).";

            case C.InventorySlot: return "+1 inventory slot per level (keys 4-7).";
            case C.Autoscan: return "Finds nearby valuables for the whole team; reaches farther per level.";
            case C.HeadRecharge: return "While you watch a teammate, your death head's battery refills 50% faster per level (+150% at level 3).";
            case C.HeadLeap: return "A charged death head jump carries 20% further per level, twice as far at level 5.";
            case C.HeadBattery: return "The game's Death Head Battery upgrade: your death head's battery lasts longer.";
            case C.TumbleWings: return "The game's Tumble Wings upgrade: fly longer after a tumble launch.";
            case C.FieldMedic: return $"Health packs you use heal {Pct(PerkRules.MedicRate(ModConfig.SkillMedicPerLevel.Value))} more per level; teammates within {ModConfig.SkillMedicRadius.Value:0} m get {Pct(PerkRules.MedicRate(ModConfig.SkillMedicPerLevel.Value))} of the pack per level.";
            case C.BatterySaver: return $"Orbs, cart cannon, cart laser, flamethrower and other battery items drain {Pct(ModConfig.SkillBatterySaverPerLevel.Value)} slower per level. Handheld guns and drones use their own battery perks.";
            case C.LuckyFinder: return $"Skill boxes give points more often, and battery crystals give you +{ModConfig.SkillLuckyCrystalBonus.Value:0}% more charge per level.";

            case C.Marksman: return $"+{Pct(root)} damage with every gun.";
            case C.HandgunDamage: return Weapon(id, "Handgun");
            case C.RevolverDamage: return Weapon(id, "Revolver");
            case C.ShotgunDamage: return Weapon(id, "Shotgun");
            case C.CartCannonDamage: return Weapon(id, "C.A.R.T. Cannon") + " Counts for whoever operates it.";
            case C.CartLaserDamage: return Weapon(id, "C.A.R.T. Laser") + " Counts for whoever operates it.";
            case C.FlameCartDamage: return Weapon(id, "Flamethrower C.A.R.T.") + " Counts for whoever operates it.";
            case C.LaserGunDamage: return Weapon(id, "handheld laser");
            case C.RapidFire: return "Handheld guns fire 8.3 / 16.7 / 25% faster. At max, the pause between shots is 20% shorter. Beam duration and charge per shot are unchanged.";
            case C.GhostConvoy: return "Cargo linked to you, including the whole connected chain, lets other players pass through. Player contact cannot break it. Walls and floors still stop cargo.";
            case C.StaffDamage: return Weapon(id, "Wizard Staff");
            case C.CrossbowDamage: return Weapon(id, "Poison Crossbow bolt");

            case C.StatusLab: return $"Statuses from your weapons last {Sec(ModConfig.SkillStatusRootSeconds.Value)} longer (8 s max); freeze gains at most 0.25 s, capped at 6 s before trade-offs. Poison runs faster.";
            case C.TranqTime: return "Tranquilizer stuns last longer per level, up to 8 s.";
            case C.NetTime: return $"Nets hold longer per level: {Sec(ModConfig.NetSeconds.Value)} up to 8 s.";
            case C.FreezeTime: return $"Freezes last longer per level: {Sec(ModConfig.IceFreezeSeconds.Value)} up to {Sec(PerkRules.FreezeSeconds(ModConfig.IceFreezeSeconds.Value, 3, true, ModConfig.SkillStatusRootSeconds.Value))} before trade-offs.";
            case C.CartHandling: return $"Push the C.A.R.T. {Pct(ContractPerks.CartPerLevel)} harder per level: full carts climb and turn easier.";
            case C.GentleHands: return $"Loot you carry loses {Pct(ContractPerks.LootPerLevel)} less value per level when it breaks (up to {Pct(ContractPerks.LootPerLevel * 3)}).";
            case C.CalmPresence: return "Monsters chasing you give up sooner once they lose sight of you; more per level.";
            case C.SoftSteps: return $"Your footsteps, landings, voice and the loot you handle alert monsters from {Pct(ContractPerks.NoisePerLevel)} closer per level.";
            case C.HeavyHitter: return $"Your melee hits stun monsters {Sec(ModConfig.SkillHeavyHitterPerLevel.Value)} longer per level (8 s max).";
            case C.PoisonRush: return $"Poison deals the same damage faster per level: {Sec(ModConfig.PoisonSeconds.Value)} down to 8 s.";
        }
        return "";
    }

    private static string InstinctRu(string trigger, string buff) => $"Когда {trigger}: {buff} на 3/4/5 с (по уровню). Перезарядка 60/45/30 с.";

    private static string GrenadeSpecialisation(bool russian, bool utility)
    {
        string radius = Pct(PerkRules.GrenadeRadiusPerRank), damage = Pct(PerkRules.GrenadeDamagePerRank);
        if (russian)
        {
            string text = $"+{radius} к радиусу, +{damage} к урону по монстрам и +{SecRu(PerkRules.GrenadeStunPerRank)} оглушения за ранг.";
            return utility ? text + $" Если у взрыва нет базового урона, он наносит {PerkRules.GrenadeUtilityDamagePerRank} урона за ранг." : text;
        }
        string english = $"+{radius} blast radius, +{damage} monster damage and +{Sec(PerkRules.GrenadeStunPerRank)} of stun per rank.";
        return utility ? english + $" A blast with no base damage deals {PerkRules.GrenadeUtilityDamagePerRank} damage per rank." : english;
    }

    private static string DescribeRu(string id)
    {
        float root = SkillEffects.RootBonus;
        string Weapon(string node, string weapon)
        {
            float max = SkillEffects.WeaponDamageMax(node);
            string perRank = (100f * max / C.Find(node).MaxLevel).ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")) + "%";
            return $"+{perRank} к урону: {weapon}, за уровень (+{Pct(max)} на максимуме).";
        }
        switch (id)
        {
            case C.MapUplink: return "Все напарники видны на карте вместе с никами, даже если их никто не видит: белая фигурка, пока жив, красная мёртвая голова, когда погиб. Карта также считает живых и мёртвых.";
            case C.ActiveMonsters: return "Карта показывает, сколько монстров сейчас активно.";
            case C.MapLandmarks: return "На карте видно святилище испытаний и несобранные энергокристаллы. Святилище отмечено золотым, кристаллы зелёным.";
            case C.BetterMap: return "С поднятой картой нажмите M, чтобы открыть большую карту (как у наблюдателя): стрелки двигают её, +/- меняют масштаб. Повторное M или опущенная карта закрывают её.";
            case C.RespawnTimers: return "Карта показывает список монстров, ждущих возрождения, и сколько осталось до возвращения каждого.";
            case C.MonsterDots: return "Монстры видны на карте, каждый своей иконкой.";
            case C.QuotaHeading: return "Карта показывает, в какой стороне квота и как до неё далеко.";
            case C.ValuableTracker: return "Карта считает найденные ценности и собранную добычу.";
            case C.MapPings: return "На карте видны метки всей команды.";
            case C.ZoomOne: return "Отдаляйте карту клавишами масштаба.";
            case C.ZoomTwo: return "Карта отдаляется ещё сильнее.";
            case C.CosmeticTracker: return "Коробки с косметикой видны на карте.";

            case C.Ping: return "Отмечайте игроков, монстров, добычу и места. Команда видит метки сквозь стены.";
            case C.TargetInfo: return "Метка показывает имя монстра или название предмета, а также цену или редкость, где это уместно.";
            case C.PingRange: return "Метка показывает расстояние до цели и её высоту над полом, если цель на полке или уступе.";
            case C.PingPath: return "Светящиеся дорожки на полу показывают маршруты к трём последним меткам.";
            case C.PingCompass: return "Стрелки у края экрана указывают на метки вне поля зрения.";
            case C.EnemyHp: return "У отмеченных монстров видно здоровье.";
            case C.LootCondition: return "Метка показывает, сколько процентов от исходной стоимости сохранила добыча.";
            case C.Weight: return "У отмеченных предметов виден вес.";
            case C.Threat: return "У отмеченных монстров виден уровень опасности.";

            case C.FlashTuning: return $"Фонарь светит на {Pct(ModConfig.SkillFlashRange.Value)} дальше.";
            case C.BeamWidth: return $"Луч на {Pct(ModConfig.SkillFlashWidthPerLevel.Value)} шире за уровень.";
            case C.Brightness: return $"Луч на {Pct(ModConfig.SkillFlashBrightnessPerLevel.Value)} ярче за уровень.";
            case C.FlashStun: return $"Нужна максимальная яркость. Нажмите [{ModConfig.FlashStunKey.Value}], чтобы фонарь вспыхнул: монстры в луче оглушены на {ModConfig.FlashStunSeconds.Value:0.#} с. 1 уровень оглушает монстров 1-го уровня опасности, 2 — ещё и 2-го, 3 — всех. Перезарядка {ModConfig.FlashStunCooldown.Value:0} с.";
            case C.BeamColour: return "Выберите цвет луча, его видит и команда. Нажмите ещё раз, чтобы сменить.";
            case C.WideView: return $"Обзор камеры шире на {PerkRules.FovPerRank:0} градусов за уровень (+{PerkRules.FovCap:0} на максимуме). Приближение при беге, карте и прочем работает как обычно. Правый клик включает и выключает навык; меняется только ваш экран.";

            case C.Brawler: return $"+{Pct(root)} к урону в ближнем бою, гранатами и кувырком.";
            case C.GrenadeDamage: return $"+{Pct(PerLevel(ModConfig.GrenadeDamagePercentPerLevel.Value, ModConfig.GrenadeDamageMaxLevel.Value, id))} к урону гранат за уровень.";
            case C.ExplosiveGrenade:
            case C.ClusterGrenade: return GrenadeSpecialisation(true, false);
            case C.StunGrenade:
            case C.ShockwaveGrenade: return GrenadeSpecialisation(true, true);
            case C.DecoyGrenade: return $"+{Pct(PerkRules.GrenadeRadiusPerRank)} к радиусу приманки и +1 с действия за ранг.";
            case C.GunAccuracy: return $"-{Pct(PerkRules.GunAccuracyPerRank)} к разбросу и отдаче за ранг.";
            case C.MeleeAccuracy: return $"Зона удара точнее следует за замахом. У хлыста +{Pct(PerkRules.WhipRadiusPerRank)} к радиусу захвата за ранг.";
            case C.Vampirism:
            {
                var node = C.Find(id);
                float max = ModConfig.SkillVampireMax.Value;
                return $"Удары в ближнем бою лечат вас на {(max * 100f / node.MaxLevel).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}% нанесённого урона за уровень ({Pct(max)} на максимуме).";
            }
            case C.Adrenaline: return InstinctRu("вас ранит монстр", "+30% к скорости");
            case C.IronSkin: return InstinctRu("здоровье падает ниже 35%", "на 40% меньше получаемого урона");
            case C.HotBarrel: return InstinctRu("вы убиваете монстра из огнестрельного оружия", "+30% к урону огнестрельного оружия");
            case C.Overheat: return InstinctRu("вы попадаете по монстру лазером", "+30% к урону лазера");
            case C.BattleTrance: return InstinctRu("вы наносите 3 удара в ближнем бою за 4 с", "+30% к урону в ближнем бою");
            case C.MendingSurge: return "Когда вы убиваете монстра: восстанавливаете 5/10/15% максимального здоровья за 5 с (по уровню). Перезарядка 60/45/30 с.";

            case C.CourierAlly: return "Курьер может отнести предмет из ваших рук союзнику. Ценности переносить нельзя.";
            case C.CourierCart: return "Курьер может пригнать к вам ближайшую свободную тележку.";
            case C.CourierHeadTrail: return "Показывает путь к ближайшей голове павшего союзника.";
            case C.CourierHeadFetch: return "Курьер принесёт голову павшего союзника, если до неё не больше трёх комнат.";
            case C.CourierLoad: return $"Курьер поднимает предметы тяжелее: +{Courier.CourierRules.LoadPerLevel:0.#} кг за уровень (база {Courier.CourierRules.BaseLoad:0.#} кг).";
            case C.CourierSpeed: return $"Курьер двигается на {Pct(Courier.CourierRules.SpeedPerLevel)} быстрее за уровень.";
            case C.CourierDash: return $"Открывает рывок: курьер бежит на {Pct(Courier.CourierRules.DashFactor - 1f)} быстрее {Courier.CourierRules.DashSeconds:0} с. Перезарядка {Courier.CourierRules.DashCooldown:0} с.";
            case C.CourierFlight: return "Курьер умеет летать: парит над провалами и препятствиями и летит напрямик, где пешком не пройти.";
            case C.CourierArmor: return $"Курьер получает на {Pct(Courier.CourierRules.ArmorPerLevel)} меньше урона за уровень ({Pct(Courier.CourierRules.ArmorPerLevel * C.Find(id).MaxLevel)} на максимуме).";
            case C.CourierHealth: return $"У курьера на {Pct(Courier.CourierRules.HealthPerLevel)} больше здоровья за уровень (вдвое больше на максимуме).";
            case C.CourierStealth: return $"Монстры замечают курьера и бросаются на него на {Pct(Courier.CourierRules.AggressionPerLevel)} реже за уровень.";
            case C.CourierPack: return $"+1 слот рюкзака за уровень: курьер носит до {Courier.CourierRules.MaxSlots} спрятанных предметов (база {Courier.CourierRules.BaseSlots}).";
            case C.CourierSouls: return $"Курьер сам относит лежащие рядом души монстров в Soul C.A.R.T. в пределах {Courier.CourierRules.SoulCartRange:0} м, но только если душа целиком влезает в лимит тележки. Если монстры выбьют курьера по дороге, душа разобьётся.";
            case C.CourierRecovery: return $"Выбитый курьер возвращается к машине на {Courier.CourierRules.RecoveryPerLevel:0} с раньше за уровень (база {Courier.CourierRules.RespawnSeconds:0} с).";
            case C.CourierLuck: return $"+{Pct(Courier.CourierRules.LuckPerLevel)} к шансу за уровень, что курьер найдёт на уровне случайное улучшение (база {Pct(Courier.CourierRules.BaseFindChance)}).";
            case C.MeleeDamage: return $"+{Pct(PerLevel(ModConfig.MeleeDamagePercentPerLevel.Value, ModConfig.MeleeDamageMaxLevel.Value, id))} к урону в ближнем бою за уровень.";
            case C.TumbleDamage:
            {
                float max = Mathf.Pow(1f + Mathf.Max(0f, ModConfig.TumbleDamagePerLevel.Value), ModConfig.TumbleMaxLevel.Value) - 1f;
                return $"Кувырок бьёт сильнее (+{Pct(max)} на максимуме) и меньше ранит вас самих.";
            }
            case C.Gunsmith: return "Каждое оружие получает заряды ещё одного уровня улучшения.";
            case C.BulletShots: case C.LaserShots: case C.TranqShots:
            {
                string kind = id == C.BulletShots ? "огнестрельного оружия" : id == C.LaserShots ? "лазерного оружия" : "транквилизаторов";
                float shots = PerLevel(ModConfig.GunExtraBulletsPerLevel.Value, ModConfig.GunExtraBulletsMaxLevel.Value, id);
                return $"Больше выстрелов на заряд у {kind}: пистолету +{shots:0.#} за уровень, другому оружию по его боезапасу.";
            }
            case C.Technician: return "+10% к заряду батарей дронов.";
            case C.DroneBattery: return $"+{Pct(PerLevel(ModConfig.DroneBatteryPercentPerLevel.Value, Upgrades.BatteryLifeUpgrade.EffectiveMaxLevel(true), id))} к заряду батарей дронов за уровень.";
            case C.Overcharge: return "Луч захвата дольше держит монстров до перегрузки и быстрее остывает.";

            case C.Survivor: return $"+{ModConfig.SkillSurvivorStamina.Value:0} к максимальной выносливости.";
            case C.StaminaEfficiency:
            {
                float keep = Mathf.Pow(1f - Mathf.Clamp(ModConfig.StaminaPercentPerLevel.Value, 0f, .5f), ModConfig.StaminaMaxLevel.Value);
                return $"Бег тратит меньше выносливости (-{Pct(1f - keep)} на максимуме).";
            }
            case C.SecondWind: return $"Выносливость восстанавливается на {Pct(ModConfig.SkillSecondWindPerLevel.Value)} быстрее за уровень.";
            case C.Armor: return $"-{Pct(PerLevel(ModConfig.ArmorPercentPerLevel.Value, ModConfig.ArmorMaxLevel.Value, id))} получаемого урона за уровень (до -{Pct(Upgrades.SurvivalUpgrades.ArmorCap)}).";
            case C.HpRegen: return $"Здоровье понемногу восстанавливается, до {Pct(ModConfig.RegenMaxHpFraction.Value)} от максимума; с каждым уровнем быстрее.";
            case C.FreeBullet: return "Каждый выстрел из огнестрела с шансом 4% / 8% / 12% не тратит заряд.";
            case C.FreeLaser: return "Каждый выстрел из лазерного или энергетического оружия с шансом 4% / 8% / 12% не тратит заряд.";
            case C.FreeTranq: return "Каждый выстрел из транквилизатора с шансом 4% / 8% / 12% не тратит заряд.";
            case C.FreeMelee: return "Каждый удар оружием ближнего боя с шансом 4% / 8% / 12% не тратит прочность.";
            case C.DroneThrift: return "Ваши дроны тратят на 5% / 10% / 15% меньше энергии.";
            case C.FreeCartShot: return "Каждый выстрел пушки или лазера тележки под вашим управлением с шансом 3% / 6% / 9% не тратит заряд.";
            case C.RegenCap: return $"Регенерация восполняет здоровье до {Pct(Skills.PerkRules.RegenCap(ModConfig.RegenMaxHpFraction.Value, 1))} от максимума, +3% за уровень ({Pct(Skills.PerkRules.RegenCap(ModConfig.RegenMaxHpFraction.Value, 5))} на максимуме).";

            case C.Desperation: return $"-{Pct(ModConfig.SkillDesperationPerLevel.Value)} получаемого урона за уровень, пока здоровья меньше {Pct(ModConfig.SkillDesperationThreshold.Value)}.";
            case C.HuntedWarning: return "Пока за вами гонится монстр, на экране горит надпись ПОГОНЯ.";
            case C.CrouchSpeed: return $"+{Pct(ModConfig.SkillCrouchSpeedPerLevel.Value)} к скорости в приседе за уровень (+{Pct(ModConfig.SkillCrouchSpeedPerLevel.Value * C.Find(id).MaxLevel)} на максимуме).";
            case C.SoulWard: return $"Взрывы душ монстров ранят вас на {Pct(SoulPerks.WardPerLevel)} меньше за уровень (-{Pct(SoulPerks.WardPerLevel * C.Find(id).MaxLevel)} на максимуме).";
            case C.Toughness: return "Левитация, удушение, окаменение и хватка близнецов держат вас на 10 / 20 / 30% меньше.";
            case C.SmokeGrenade: return "Ваши дымовые гранаты: +10% к радиусу облака и +2 с дыма за ранг.";
            case C.CryoGrenade: return "Ваши крио-гранаты: +10% к радиусу и +0,5 с заморозки за ранг.";
            case C.GlueGrenade: return "Ваши клеевые гранаты: +15% к радиусу за ранг.";
            case C.SickleThrow: return "+13,3% к урону брошенного серпа-бумеранга за уровень (+40% на максимуме: 84 вместо 60).";
            case C.CriticalStrike: return "Каждый удар в ближнем бою с шансом 6 / 12 / 18 / 24 / 30% наносит двойной урон (на 5-м уровне примерно на 1-3 удара меньше на монстра).";
            case C.Scavenger: return "Открытый вами ящик навыков с шансом 10 / 20 / 30% также выбрасывает антидот, шприц адреналина, ремкомплект или дымовую, крио- или клеевую гранату (на этот уровень).";
            case C.Hauler: return "+5 / 10 / 15% к скорости ходьбы, бега и приседа, пока вы держите лут.";
            case C.Hemostasis: return "Кровотечение длится на 20 / 35 / 50% меньше; урон тика сохраняется.";
            case C.Sapper: return "Ваши гранаты наносят вам на 15 / 25 / 35% меньше урона. На союзников и монстров не влияет.";
            case C.LinkOperator: return "Связанный груз следует на 10 / 20 / 30% быстрее. Проверки препятствий и ям сохраняются.";
            case C.LightBasket: return "+10% вашей силы захвата при подъёме тележек за уровень, до +50%. Массу груза не уменьшает.";
            case C.Grounding: return "Электрическое удержание ведьмы короче на 20 / 35 / 50% (по уровням).";
            case C.ThermalProtection: return "Урон горения длится на 20 / 35 / 50% меньше. Урон тика не снижается; окно +50% получаемого урона остаётся.";
            case C.Antidote: return "Отравление и змеиный яд короче на 20 / 40 / 60% (по уровням).";
            case C.Evasion: return "Освобождение от обвивания быстрее на 15 / 30 / 45% (по уровням).";
            case C.DodgeRoll: return $"{Monsters.DodgeRoll.KeyName} вместе с A или D — короткий рывок вбок. Перезарядка 22 / 18 / 14 с (по уровням). Не работает в захвате и окаменении.";
            case C.GoldenNose: return "Золотая свинка на уровне подсвечивается для вас в радиусе 8 / 15 / 25 м (по уровням).";
            case C.SoulHunter: return "Души новых монстров (Золотая свинка, Шкодная фея, Ведьма, Василиск, Гензель и Гретель, Горгона, Королева Наг) дороже на 5 / 8 / 10% (по уровням). Считается лучший уровень в команде, один раз; между игроками не суммируется.";
            case C.SoulKeeper: return $"Душа монстра в ваших руках теряет при ударах на {Pct(SoulPerks.KeeperPerLevel)} меньше ценности за уровень (-{Pct(SoulPerks.KeeperPerLevel * C.Find(id).MaxLevel)} на максимуме).";

            case C.InventorySlot: return "+1 ячейка инвентаря за уровень (клавиши 4-7).";
            case C.Autoscan: return "Находит ценности рядом для всей команды; с каждым уровнем дальше.";
            case C.HeadRecharge: return "Пока вы смотрите за напарником, батарея мёртвой головы заряжается на 50% быстрее за уровень (+150% на 3 уровне).";
            case C.HeadLeap: return "Заряженный прыжок мёртвой головы улетает на 20% дальше за уровень, вдвое дальше на 5 уровне.";
            case C.HeadBattery: return "Игровое улучшение «Батарея мёртвой головы»: заряда головы хватает дольше.";
            case C.TumbleWings: return "Игровое улучшение «Крылья кувырка»: после броска кувырком вы летите дольше.";
            case C.FieldMedic: return $"Ваши аптечки лечат на {Pct(PerkRules.MedicRate(ModConfig.SkillMedicPerLevel.Value))} больше за уровень; напарники в {ModConfig.SkillMedicRadius.Value:0} м получают {Pct(PerkRules.MedicRate(ModConfig.SkillMedicPerLevel.Value))} лечения аптечки за уровень.";
            case C.BatterySaver: return $"Сферы, пушка и лазер тележки, огнемёт и другие предметы расходуют на {Pct(ModConfig.SkillBatterySaverPerLevel.Value)} меньше заряда за уровень. Для ручного оружия и дронов действуют их отдельные навыки батарей.";
            case C.LuckyFinder: return $"Ящики навыков чаще дают очки. За каждый уровень навыка энергокристаллы дают на {ModConfig.SkillLuckyCrystalBonus.Value:0}% больше заряда.";

            case C.Marksman: return $"+{Pct(root)} к урону любого оружия.";
            case C.HandgunDamage: return Weapon(id, "пистолет");
            case C.RevolverDamage: return Weapon(id, "револьвер");
            case C.ShotgunDamage: return Weapon(id, "дробовик");
            case C.CartCannonDamage: return Weapon(id, "пушка тележки") + " Считается для того, кто ей управляет.";
            case C.CartLaserDamage: return Weapon(id, "лазер тележки") + " Считается для того, кто им управляет.";
            case C.FlameCartDamage: return Weapon(id, "огнемёт") + " Считается для того, кто им управляет.";
            case C.LaserGunDamage: return Weapon(id, "ручной лазер");
            case C.RapidFire: return "Ручное оружие стреляет на 8,3 / 16,7 / 25% чаще. На максимуме пауза между выстрелами короче на 20%. Длительность луча и заряд за выстрел не меняются.";
            case C.GhostConvoy: return "Другие игроки проходят сквозь привязанный к вам груз и всю цепочку вещей за ним, не повреждая их касанием. Стены и пол останавливают груз.";
            case C.StaffDamage: return Weapon(id, "посох волшебника");
            case C.CrossbowDamage: return Weapon(id, "болт ядовитого арбалета");

            case C.StatusLab: return $"Эффекты вашего оружия длятся на {SecRu(ModConfig.SkillStatusRootSeconds.Value)} дольше (до 8 с); яд действует настолько же быстрее.";
            case C.TranqTime: return "Оглушение транквилизатором длится дольше с каждым уровнем, до 8 с.";
            case C.NetTime: return $"Сети держат дольше с каждым уровнем: от {SecRu(ModConfig.NetSeconds.Value)} до 8 с.";
            case C.FreezeTime: return $"Заморозка длится дольше: от {SecRu(ModConfig.IceFreezeSeconds.Value)} до {SecRu(PerkRules.FreezeSeconds(ModConfig.IceFreezeSeconds.Value, 3, true, ModConfig.SkillStatusRootSeconds.Value))} до специализаций.";
            case C.CartHandling: return $"Вы толкаете тележку на {Pct(ContractPerks.CartPerLevel)} сильнее за уровень: гружёная тележка легче едет в гору и поворачивает.";
            case C.GentleHands: return $"Добыча в ваших руках теряет на {Pct(ContractPerks.LootPerLevel)} меньше стоимости при ударах за уровень (до {Pct(ContractPerks.LootPerLevel * 3)}).";
            case C.CalmPresence: return "Монстры, потерявшие вас из виду, быстрее прекращают погоню; с каждым уровнем сильнее.";
            case C.SoftSteps: return $"Ваши шаги, приземления, голос и добыча в руках слышны монстрам с расстояния на {Pct(ContractPerks.NoisePerLevel)} меньше за уровень.";
            case C.HeavyHitter: return $"Ваши удары в ближнем бою оглушают монстров на {SecRu(ModConfig.SkillHeavyHitterPerLevel.Value)} дольше за уровень (до 8 с).";
            case C.PoisonRush: return $"Яд наносит тот же урон быстрее с каждым уровнем: от {SecRu(ModConfig.PoisonSeconds.Value)} до 8 с.";
        }
        return "";
    }
}
