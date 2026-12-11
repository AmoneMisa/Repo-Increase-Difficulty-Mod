using System;
using System.Collections.Generic;
using System.Text;

namespace IncreaseHardMod.Cards;

public enum CardRarity { Common, Rare, Epic, Legendary }

/// <summary>The five card sets; each has its own pack. The order is the album's tab order and is saved by name.</summary>
public enum CardPerk { Stomp, Bubble, Escape }

public enum CardSet { Monsters, Riches, Extractors, Pets, Upgrades }

/// <summary>One collectible card. <see cref="Tile"/> is its picture's place in the set's art atlas.</summary>
public sealed class CardInfo
{
    public readonly string Id, NameEn, NameRu;
    public readonly CardSet Set;
    public readonly CardRarity Rarity;
    public readonly int Number, Tile;
    public CardInfo(string id, CardSet set, CardRarity rarity, string nameEn, string nameRu, int number)
    { Id = id; Set = set; Rarity = rarity; NameEn = nameEn; NameRu = nameRu; Number = number; Tile = number - 1; }
}

/// <summary>
/// The card collection's pure rules (no Unity types, so tests can check them): the cards of every set, how a pack is
/// rolled and how a player's album and unopened packs are written to and read from their config. Cards repeat: a
/// duplicate just raises its count.
/// </summary>
public static class CardRules
{
    /// <summary>The pack valuable's price: exact, never scaled by depth or level economy.</summary>
    public const int PackValue = 100;
    public const int CardsPerPack = 5;
    public const int MaxCount = 999, MaxPacks = 999;
    /// <summary>Picture atlas layout: square tiles, this many to a row.</summary>
    public const int AtlasColumns = 8, AtlasTile = 256;

    // Slots 1-4: Common 70, Rare 22, Epic 7, Legendary 1. The last slot is at least Rare: Rare 75, Epic 20, Legendary 5.
    public static readonly int[] SlotWeights = { 70, 22, 7, 1 };
    public static readonly int[] LastSlotWeights = { 0, 75, 20, 5 };

    public static readonly CardSet[] Sets = { CardSet.Monsters, CardSet.Riches, CardSet.Extractors, CardSet.Pets, CardSet.Upgrades };

    /// <summary>Saved and resource name of a set ("monsters", "riches", ...).</summary>
    public static string Key(CardSet set) => set switch
    {
        CardSet.Riches => "riches",
        CardSet.Extractors => "extractors",
        CardSet.Pets => "pets",
        CardSet.Upgrades => "upgrades",
        _ => "monsters",
    };

    public static bool TryParseSet(string key, out CardSet set)
    {
        foreach (var s in Sets) if (Key(s) == key) { set = s; return true; }
        set = CardSet.Monsters;
        return false;
    }

    private const CardRarity C = CardRarity.Common, R = CardRarity.Rare, E = CardRarity.Epic, L = CardRarity.Legendary;

    // Monsters: the game's names (the album shows the game's own translation when it has one).
    private static readonly (string Id, CardRarity Rarity, string En, string Ru)[] MonsterCards =
    {
        ("gnome", C, "Gnome", "Гном"), ("apex_predator", C, "Apex Predator", "Высший хищник"),
        ("shadow_child", C, "Shadow Child", "Дитя тени"), ("bowtie", C, "Bowtie", "Бабочка"), ("banger", C, "Banger", "Взрывун"),
        ("peeper", C, "Peeper", "Глазун"), ("spewer", C, "Spewer", "Блевун"), ("rugrat", C, "Rugrat", "Карапуз"),
        ("animal", C, "Animal", "Зверь"), ("birthday_boy", C, "Birthday Boy", "Именинник"), ("tick", C, "Tick", "Клещ"),
        ("elsa", C, "Elsa", "Эльза"),
        ("mentalist", R, "Mentalist", "Менталист"), ("upscream", R, "Upscream", "Крикун"), ("chef", R, "Chef", "Шеф"),
        ("bella", R, "Bella", "Белла"), ("oogly", R, "Oogly", "Угли"), ("gambit", R, "Gambit", "Гамбит"),
        ("heart_hugger", R, "Heart Hugger", "Сердцеед"), ("cleanup_crew", R, "Cleanup Crew", "Уборщики"),
        ("snatcher", R, "Snatcher", "Похититель"),
        ("huntsman", E, "Huntsman", "Охотник"), ("clown", E, "Clown", "Клоун"), ("robe", E, "Robe", "Балахон"),
        ("trudge", E, "Trudge", "Топотун"), ("headman", E, "Headman", "Голован"), ("loom", E, "Loom", "Призрак"),
        ("reaper", L, "Reaper", "Жнец"), ("headgrab", L, "Headgrab", "Хвататель голов"),
    };

    // Riches: the mod's own valuables.
    private static readonly (string Id, CardRarity Rarity, string En, string Ru)[] RichesCards =
    {
        ("gold_ingot", C, "Gold Ingot", "Золотой слиток"), ("plush_corgi", C, "Plush Corgi", "Плюшевый корги"),
        ("whiskey", C, "Whiskey Bottle", "Бутылка виски"), ("graphics_card", C, "Graphics Card", "Видеокарта"),
        ("robot_vacuum", C, "Robot Vacuum", "Робот-пылесос"), ("rgb_keyboard", C, "RGB Keyboard", "RGB-клавиатура"),
        ("crystal_skull", R, "Crystal Skull", "Хрустальный череп"), ("maneki_neko", R, "Maneki-neko", "Манэки-нэко"),
        ("centrifuge", R, "Centrifuge", "Центрифуга"), ("cannon", R, "Antique Cannon", "Старинная пушка"),
        ("bomb", R, "Iron Bomb", "Чугунная бомба"),
        ("quantum", E, "Quantum Computer", "Квантовый компьютер"), ("portrait", E, "Living Portrait", "Живой портрет"),
        ("coffin", E, "Crystal Coffin", "Хрустальный гроб"), ("golden_egg", E, "Golden Egg", "Золотое яйцо"),
        ("eternal_sun", L, "Eternal Sun", "Вечное солнце"),
    };

    private static readonly (string Id, CardRarity Rarity, string En, string Ru)[] ExtractorCards =
    {
        ("manor", C, "Manor Extractor", "Экстрактор поместья"), ("arctic", C, "Arctic Extractor", "Арктический экстрактор"),
        ("academy", C, "Academy Extractor", "Экстрактор академии"), ("museum", C, "Museum Extractor", "Экстрактор музея"),
        ("desert", C, "Desert Extractor", "Пустынный экстрактор"),
        ("fable", R, "Fable Extractor", "Сказочный экстрактор"), ("overloaded", R, "Overloaded", "Перегруз"),
        ("tax_return", R, "Tax Return", "Возврат налога"), ("broken", R, "Broken Extractor", "Сломанный экстрактор"),
        ("pumpkin_tower", E, "Pumpkin Tower", "Тыквенная башня"), ("last_call", E, "Last Call", "Последний вызов"),
        ("golden", L, "Golden Extractor", "Золотой экстрактор"),
    };

    // Pets: the courier animals, in CourierLook order; rarity follows the courier gacha's weights.
    private static readonly (string Id, CardRarity Rarity, string En, string Ru)[] PetCards =
    {
        ("penguin", C, "Penguin", "Пингвин"), ("chicken", C, "Chicken", "Курочка"), ("cat", C, "Cat", "Котик"),
        ("owl", R, "Owl", "Сова"), ("beaver", C, "Beaver", "Бобёр"), ("sheep", C, "Sheep", "Овечка"), ("cow", C, "Cow", "Коровка"),
        ("dog", C, "Dog", "Собачка"), ("fairy", R, "Fairy", "Фея"), ("devil", R, "Little Devil", "Чертёнок"),
        ("angel", R, "Little Angel", "Ангелочек"), ("dragon", E, "Dragon", "Дракончик"), ("mermaid", R, "Little Mermaid", "Русалочка"),
        ("skeleton", R, "Skeleton", "Скелет"), ("elemental", E, "Elemental", "Элементаль"), ("phoenix", L, "Phoenix", "Феникс"),
    };

    private static readonly (string Id, CardRarity Rarity, string En, string Ru)[] UpgradeCards =
    {
        ("health", C, "Health", "Здоровье"), ("stamina", C, "Stamina", "Выносливость"), ("strength", C, "Strength", "Сила"),
        ("sprint", C, "Sprint Speed", "Скорость бега"), ("range", C, "Grab Range", "Дальность захвата"),
        ("extra_jump", C, "Extra Jump", "Доп. прыжок"),
        ("crouch_rest", R, "Crouch Rest", "Отдых сидя"), ("tumble_launch", R, "Tumble Launch", "Бросок кувырком"),
        ("map_count", R, "Map Player Count", "Игроки на карте"), ("armor", R, "Armor", "Броня"),
        ("inventory_slot", R, "Inventory Slot", "Слот инвентаря"),
        ("tumble_wings", E, "Tumble Wings", "Крылья кувырка"), ("regen", E, "Health Regen", "Регенерация"),
        ("autoscan", E, "Autoscan", "Автосканер"), ("head_battery", E, "Death Head Battery", "Батарея головы"),
        ("death_protection", L, "Death Protection", "Защита от смерти"),
    };

    private static CardInfo[] _all;
    private static Dictionary<string, CardInfo> _byId;

    private static (string Id, CardRarity Rarity, string En, string Ru)[] Source(CardSet set) => set switch
    {
        CardSet.Riches => RichesCards,
        CardSet.Extractors => ExtractorCards,
        CardSet.Pets => PetCards,
        CardSet.Upgrades => UpgradeCards,
        _ => MonsterCards,
    };

    private static string Prefix(CardSet set) => set switch
    {
        CardSet.Riches => "r.", CardSet.Extractors => "e.", CardSet.Pets => "p.", CardSet.Upgrades => "u.", _ => "m.",
    };

    /// <summary>Every card in album order, set by set. Ids never change (they are saved).</summary>
    public static IReadOnlyList<CardInfo> All
    {
        get
        {
            if (_all != null) return _all;
            var list = new List<CardInfo>();
            foreach (var set in Sets)
            {
                var cards = Source(set);
                for (int i = 0; i < cards.Length; i++)
                    list.Add(new CardInfo(Prefix(set) + cards[i].Id, set, cards[i].Rarity, cards[i].En, cards[i].Ru, i + 1));
            }
            _all = list.ToArray();
            _byId = new Dictionary<string, CardInfo>(StringComparer.Ordinal);
            foreach (var card in _all) _byId[card.Id] = card;
            return _all;
        }
    }

    public static CardInfo Find(string id)
    {
        _ = All;
        return id != null && _byId.TryGetValue(id, out var card) ? card : null;
    }

    public static List<CardInfo> Of(CardSet set, CardRarity? rarity = null)
    {
        var list = new List<CardInfo>();
        foreach (var card in All) if (card.Set == set && (rarity == null || card.Rarity == rarity)) list.Add(card);
        return list;
    }

    /// <summary>The rarity a slot gives for a roll in [0, 1).</summary>
    public static CardRarity RollRarity(double roll, bool lastSlot)
    {
        var weights = lastSlot ? LastSlotWeights : SlotWeights;
        int total = 0; foreach (int w in weights) total += w;
        double r = Math.Max(0, Math.Min(.999999, roll)) * total;
        for (int i = 0; i < weights.Length; i++) { r -= weights[i]; if (r < 0) return (CardRarity)i; }
        return CardRarity.Legendary;
    }

    /// <summary>One pack of a set: <see cref="CardsPerPack"/> cards, the last at least Rare, rarest shown last.
    /// <paramref name="next"/> gives rolls in [0, 1).</summary>
    public static List<CardInfo> OpenPack(CardSet set, Func<double> next)
    {
        var cards = new List<CardInfo>(CardsPerPack);
        for (int slot = 0; slot < CardsPerPack; slot++)
        {
            var pool = Of(set, RollRarity(next(), slot == CardsPerPack - 1));
            int at = Math.Min(pool.Count - 1, (int)(Math.Max(0, Math.Min(.999999, next())) * pool.Count));
            cards.Add(pool[at]);
        }
        cards.Sort((a, b) => a.Rarity.CompareTo(b.Rarity));
        return cards;
    }

    /// <summary>Which set a found pack belongs to, for a roll in [0, 1): every set equally often.</summary>
    public static CardSet RollSet(double roll) => Sets[Math.Min(Sets.Length - 1, (int)(Math.Max(0, Math.Min(.999999, roll)) * Sets.Length))];

    /// <summary>How many packs a level gets, for a roll in [0, 1), between min and max inclusive.</summary>
    public static int PacksForLevel(double roll, int min, int max)
    {
        min = Math.Max(0, min); max = Math.Max(min, max);
        return min + Math.Min(max - min, (int)(Math.Max(0, Math.Min(.999999, roll)) * (max - min + 1)));
    }

    /// <summary>Reads "key=count;key=count" (album cards or packs by set). Unknown keys are kept; bad entries are skipped.</summary>
    public static Dictionary<string, int> Parse(string text)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(text)) return counts;
        foreach (string entry in text.Split(';'))
        {
            int eq = entry.IndexOf('=');
            if (eq <= 0) continue;
            string id = entry.Substring(0, eq).Trim();
            if (id.Length == 0) continue;
            if (!int.TryParse(entry.Substring(eq + 1).Trim(), System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out int n) || n <= 0) continue;
            counts[id] = Math.Min(MaxCount, counts.TryGetValue(id, out int had) ? had + n : n);
        }
        return counts;
    }

    /// <summary>Writes counts in a fixed order (keys sorted), so the saved text only changes when the counts do.</summary>
    public static string Write(Dictionary<string, int> counts)
    {
        var ids = new List<string>(counts.Keys);
        ids.Sort(StringComparer.Ordinal);
        var sb = new StringBuilder();
        foreach (string id in ids)
        {
            int n = Math.Min(MaxCount, counts[id]);
            if (n <= 0) continue;
            if (sb.Length > 0) sb.Append(';');
            sb.Append(id).Append('=').Append(n.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    /// <summary>How many different cards (optionally of one set) the album has.</summary>
    public static int Distinct(Dictionary<string, int> counts, CardSet? set = null)
    {
        int n = 0;
        foreach (var card in All)
            if ((set == null || card.Set == set) && counts.TryGetValue(card.Id, out int c) && c > 0) n++;
        return n;
    }

    public static int Total(CardSet? set = null)
    {
        int n = 0;
        foreach (var card in All) if (set == null || card.Set == set) n++;
        return n;
    }

    // ---- collection perks -----------------------------------------------------------------------------------
    // Chance perks instead of flat stats. Each perk grows with a part of the album: every quarter collected is a
    // level (25% / 50% / 75% / 100% of its cards). Uses are per level of the run.

    public static readonly CardPerk[] Perks = { CardPerk.Stomp, CardPerk.Bubble, CardPerk.Escape };

    /// <summary>The sets whose cards level a perk.</summary>
    public static CardSet[] PerkSets(CardPerk perk) => perk switch
    {
        CardPerk.Stomp => new[] { CardSet.Monsters },
        CardPerk.Bubble => new[] { CardSet.Riches, CardSet.Upgrades },
        _ => new[] { CardSet.Extractors, CardSet.Pets },
    };

    public static CardPerk PerkOf(CardSet set) => set switch
    {
        CardSet.Monsters => CardPerk.Stomp,
        CardSet.Riches or CardSet.Upgrades => CardPerk.Bubble,
        _ => CardPerk.Escape,
    };

    public const int MaxPerkLevel = 4;

    /// <summary>0-4: one level for every full quarter of the cards collected.</summary>
    public static int PerkLevel(int distinct, int total) =>
        total <= 0 ? 0 : Math.Max(0, Math.Min(MaxPerkLevel, distinct * MaxPerkLevel / total));

    public static int PerkLevel(Dictionary<string, int> counts, CardPerk perk)
    {
        int have = 0, total = 0;
        foreach (var set in PerkSets(perk)) { have += Distinct(counts, set); total += Total(set); }
        return PerkLevel(have, total);
    }

    /// <summary>Cards a perk needs for a level (the quarter, rounded up).</summary>
    public static int CardsForLevel(CardPerk perk, int level)
    {
        int total = 0;
        foreach (var set in PerkSets(perk)) total += Total(set);
        return (Math.Max(0, Math.Min(MaxPerkLevel, level)) * total + MaxPerkLevel - 1) / MaxPerkLevel;
    }

    private static readonly double[] BubbleChances = { 0, .05, .10, .15, .18 };
    private static readonly int[] BubbleAbsorbs = { 0, 25, 50, 75, 100 };
    private static readonly int[] BubbleUsesPerLevel = { 0, 1, 2, 3, 3 };
    private static readonly double[] StompChances = { 0, .02, .04, .06, .095 };
    private static readonly float[] StompStuns = { 0f, 1.5f, 2.5f, 3.2f, 4f };
    private static readonly double[] EscapeChances = { 0, .03, .045, .057, .062 };
    private static readonly int[] EscapeUsesPerLevel = { 0, 1, 1, 2, 2 };

    public const float BubbleSeconds = 5f, EscapeBlindSeconds = 6f, EscapeBurstSeconds = 3f, EscapeBurstSpeed = 1.6f;

    private static int Lv(int level) => level < 0 ? 0 : level > MaxPerkLevel ? MaxPerkLevel : level;

    /// <summary>Chance per try: a hit taken (Bubble), a landing on a monster (Stomp), a chase (Escape).</summary>
    public static double Chance(CardPerk perk, int level) => perk switch
    {
        CardPerk.Bubble => BubbleChances[Lv(level)],
        CardPerk.Stomp => StompChances[Lv(level)],
        _ => EscapeChances[Lv(level)],
    };

    /// <summary>Uses per level of the run; Stomp has no limit.</summary>
    public static int Uses(CardPerk perk, int level) => perk switch
    {
        CardPerk.Bubble => BubbleUsesPerLevel[Lv(level)],
        CardPerk.Escape => EscapeUsesPerLevel[Lv(level)],
        _ => Lv(level) > 0 ? int.MaxValue : 0,
    };

    public static int BubbleAbsorb(int level) => BubbleAbsorbs[Lv(level)];
    public static float StompStun(int level) => StompStuns[Lv(level)];

    /// <summary>A hit against a bubble: what gets through and what the bubble has left.</summary>
    public static int Absorb(int damage, ref int bubbleLeft)
    {
        if (damage <= 0 || bubbleLeft <= 0) return Math.Max(0, damage);
        int taken = Math.Min(damage, bubbleLeft);
        bubbleLeft -= taken;
        return damage - taken;
    }
}
