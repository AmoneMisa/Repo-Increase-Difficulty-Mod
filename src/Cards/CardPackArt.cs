using IncreaseHardMod.Valuables;

namespace IncreaseHardMod.Cards;

/// <summary>
/// The card pack valuables: a sealed foil pouch (about 16 x 23 cm) per set, modelled in Blender
/// (tools/build_card_packs.py, src/Art/v11_card_pack_&lt;set&gt;.mesh.json) with the set's foil texture and cover picture
/// (tools/build_card_pack_textures.py, src/Art/card_pack_&lt;set&gt;.png).
/// </summary>
internal static class CardPackArt
{
    internal const string Prefix = "card_pack_";
    internal static string Key(CardSet set) => Prefix + CardRules.Key(set);
    internal static bool Is(string key) => key != null && key.StartsWith(Prefix, System.StringComparison.Ordinal);
    internal static CardSet SetOf(string key) => CardRules.TryParseSet(key.Substring(Prefix.Length), out var set) ? set : CardSet.Monsters;

    // Mass: PhysAttribute Light (0.5 kg), the game's lightest step, as for the Goblet and the Frog. Placed by the host
    // (CardPacks), so no map pool.
    internal static CollectionEntry Entry(CardSet set) => new(Key(set), LootMap.None, .5f, CardRules.PackValue, CardRules.PackValue, LootFragility.Reinforced);
}
