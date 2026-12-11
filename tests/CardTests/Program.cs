using IncreaseHardMod.Cards;

int checks = 0;
void Check(bool ok, string label) { if (!ok) throw new Exception("FAIL: " + label); checks++; Console.WriteLine("PASS: " + label); }

var all = CardRules.All;
var sizes = new Dictionary<CardSet, int> { [CardSet.Monsters] = 29, [CardSet.Riches] = 16, [CardSet.Extractors] = 12, [CardSet.Pets] = 16, [CardSet.Upgrades] = 16 };
foreach (var (set, n) in sizes) Check(CardRules.Total(set) == n, $"{set}: {n} cards");
Check(all.Count == 89, "89 cards in all");
Check(all.Select(c => c.Id).Distinct().Count() == all.Count, "Card ids are unique");
Check(all.All(c => !c.Id.Contains(';') && !c.Id.Contains('=') && !c.Id.Contains(' ')), "Ids are safe to save");
Check(all.All(c => c.NameEn.Length > 0 && c.NameRu.Length > 0), "Every card has an English and a Russian name");
foreach (var set in CardRules.Sets)
{
    var cards = CardRules.Of(set);
    Check(cards.Select(c => c.Tile).SequenceEqual(Enumerable.Range(0, cards.Count)), $"{set}: tiles 0..{cards.Count - 1} in order");
    foreach (CardRarity r in Enum.GetValues(typeof(CardRarity))) Check(CardRules.Of(set, r).Count > 0, $"{set} has {r} cards");
    Check(CardRules.TryParseSet(CardRules.Key(set), out var back) && back == set, $"{set} key round trip");
}
Check(CardRules.Of(CardSet.Pets).Count == 16 && CardRules.Find("p.phoenix").Tile == 15, "Pets follow the courier animal order");

string icons = Path.Combine(AppContext.BaseDirectory, "../../../../../src/MonsterIcons");
foreach (var c in CardRules.Of(CardSet.Monsters))
    Check(File.Exists(Path.Combine(icons, c.NameEn + ".png")), "Silhouette fallback exists: " + c.NameEn);

Check(CardRules.RollRarity(0, false) == CardRarity.Common, "Lowest roll gives a Common");
Check(CardRules.RollRarity(.9999, false) == CardRarity.Legendary, "Top roll gives a Legendary");
Check(CardRules.RollRarity(0, true) == CardRarity.Rare, "Last slot is never Common");
Check(CardRules.RollRarity(1.5, true) == CardRarity.Legendary && CardRules.RollRarity(-1, false) == CardRarity.Common, "Out-of-range rolls are clamped");
Check(CardRules.RollSet(0) == CardSet.Monsters && CardRules.RollSet(.999) == CardSet.Upgrades && CardRules.RollSet(.5) == CardSet.Extractors, "Set roll covers all five");
Check(CardRules.PacksForLevel(0, 1, 2) == 1 && CardRules.PacksForLevel(.99, 1, 2) == 2 && CardRules.PacksForLevel(.5, 3, 1) == 3 && CardRules.PacksForLevel(.5, 0, 0) == 0, "Packs per level stay in range");

var rng = new Random(7);
foreach (var set in CardRules.Sets)
{
    var counts = new Dictionary<CardRarity, int>();
    var seen = new HashSet<string>();
    for (int i = 0; i < 20000; i++)
    {
        var pack = CardRules.OpenPack(set, rng.NextDouble);
        if (pack.Count != CardRules.CardsPerPack || pack.Any(c => c.Set != set)) throw new Exception("pack");
        if (pack[^1].Rarity < CardRarity.Rare) throw new Exception("last card not rare+");
        for (int k = 1; k < pack.Count; k++) if (pack[k].Rarity < pack[k - 1].Rarity) throw new Exception("order");
        foreach (var c in pack) { counts[c.Rarity] = counts.GetValueOrDefault(c.Rarity) + 1; seen.Add(c.Id); }
    }
    double total = counts.Values.Sum();
    Check(Math.Abs(counts[CardRarity.Legendary] / total - .018) < .004 && seen.Count == CardRules.Total(set),
        $"{set}: 20000 packs of its own cards, rarest last, legendary {counts[CardRarity.Legendary] / total:P1}, every card seen");
    var r2 = new Random(1); var have = new HashSet<string>(); int packs = 0;
    while (have.Count < CardRules.Total(set)) { packs++; foreach (var c in CardRules.OpenPack(set, r2.NextDouble)) have.Add(c.Id); }
    Console.WriteLine($"  {set}: a sample album completes after {packs} packs");
}

var saved = new Dictionary<string, int> { ["m.gnome"] = 3, ["p.15"] = 1, ["x.future"] = 2 };
string text = CardRules.Write(saved);
Check(text == "m.gnome=3;p.15=1;x.future=2", "Collection is written sorted: " + text);
var back2 = CardRules.Parse(text);
Check(back2.Count == 3 && back2["m.gnome"] == 3 && back2["x.future"] == 2, "Round trip keeps counts and unknown ids");
Check(CardRules.Parse(null).Count == 0 && CardRules.Parse("").Count == 0, "Empty save is an empty album");
var bad = CardRules.Parse("m.gnome=2;=4;junk;c.1=-3;c.2=abc;m.gnome=1;c.3=99999");
Check(bad.Count == 2 && bad["m.gnome"] == 3 && bad["c.3"] == CardRules.MaxCount, "Bad entries skipped, repeats summed, counts capped");
Check(CardRules.Distinct(new() { ["m.gnome"] = 1, ["r.bomb"] = 2, ["x.future"] = 1 }) == 2, "Distinct ignores unknown ids");
Check(CardRules.Distinct(new() { ["m.gnome"] = 1, ["r.bomb"] = 2 }, CardSet.Riches) == 1, "Distinct by set");
Check(CardRules.Find("m.apex_predator")?.NameEn == "Apex Predator" && CardRules.Find("nope") == null, "Find by id");
var packsSaved = CardRules.Parse("monsters=2;pets=1");
Check(packsSaved["monsters"] == 2 && CardRules.Write(packsSaved) == "monsters=2;pets=1", "Unopened packs by set round trip");

Check(CardRules.PerkLevel(0, 29) == 0 && CardRules.PerkLevel(7, 29) == 0 && CardRules.PerkLevel(8, 29) == 1 && CardRules.PerkLevel(15, 29) == 2 &&
      CardRules.PerkLevel(22, 29) == 3 && CardRules.PerkLevel(28, 29) == 3 && CardRules.PerkLevel(29, 29) == 4 && CardRules.PerkLevel(0, 0) == 0, "Perk level per full quarter");
foreach (var perk in CardRules.Perks)
    for (int l = 1; l <= 4; l++)
        Check(CardRules.PerkLevel(CardRules.CardsForLevel(perk, l), CardRules.Total(CardRules.PerkSets(perk)[0]) * 0 + CardRules.PerkSets(perk).Sum(s => CardRules.Total(s))) == l &&
              CardRules.PerkLevel(CardRules.CardsForLevel(perk, l) - 1, CardRules.PerkSets(perk).Sum(s => CardRules.Total(s))) == l - 1, $"{perk}: level {l} needs exactly {CardRules.CardsForLevel(perk, l)} cards");
Check(CardRules.Sets.All(s => CardRules.PerkSets(CardRules.PerkOf(s)).Contains(s)) && CardRules.Perks.SelectMany(CardRules.PerkSets).Distinct().Count() == 5, "Every set feeds exactly one perk");
var mixed = new Dictionary<string, int>();
foreach (var c in CardRules.Of(CardSet.Riches)) mixed[c.Id] = 1;
Check(CardRules.PerkLevel(mixed, CardPerk.Bubble) == 2 && CardRules.PerkLevel(mixed, CardPerk.Stomp) == 0, "Riches alone are half the Bubble cards");
Check(CardRules.Chance(CardPerk.Bubble, 1) == .05 && CardRules.Chance(CardPerk.Bubble, 4) == .18 && CardRules.BubbleAbsorb(3) == 75 && CardRules.Uses(CardPerk.Bubble, 2) == 2 && CardRules.Uses(CardPerk.Bubble, 4) == 3, "Bubble values");
Check(CardRules.Chance(CardPerk.Stomp, 4) == .095 && CardRules.StompStun(1) == 1.5f && CardRules.StompStun(3) == 3.2f, "Stomp values");
Check(CardRules.Chance(CardPerk.Escape, 2) == .045 && CardRules.Chance(CardPerk.Escape, 4) == .062 && CardRules.Uses(CardPerk.Escape, 1) == 1 && CardRules.Uses(CardPerk.Escape, 3) == 2, "Escape values");
Check(CardRules.Chance(CardPerk.Escape, 0) == 0 && CardRules.Uses(CardPerk.Stomp, 0) == 0 && CardRules.Chance(CardPerk.Stomp, 9) == .095, "Level 0 does nothing, levels are capped");
int left = 50;
Check(CardRules.Absorb(30, ref left) == 0 && left == 20 && CardRules.Absorb(45, ref left) == 25 && left == 0 && CardRules.Absorb(10, ref left) == 10, "Bubble soaks damage until it is used up");

Console.WriteLine("CARD_TESTS_PASS: " + checks);
