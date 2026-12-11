using System.Collections.Generic;
using UnityEngine;

namespace IncreaseHardMod.Cards;

/// <summary>
/// Card pictures: one JPEG atlas per set (src/Cards/Art/cards_&lt;set&gt;.jpg, square tiles, CardRules.AtlasColumns to
/// a row, made by tools/build_card_art.py) and the pack cover per set (cover_&lt;set&gt;.jpg) for the back of an
/// unturned card. Pictures carry no lettering; names come from the HUD's own font. Should an atlas be missing, monsters
/// fall back to their silhouette and pets to their courier portrait.
/// </summary>
internal static class CardArt
{
    private const string ResourcePrefix = "DeepRunOverhaul.Cards.";
    private static readonly Dictionary<string, Texture2D> Textures = new();
    private static readonly Dictionary<string, Sprite> Sprites = new();

    private static Texture2D Load(string file)
    {
        if (Textures.TryGetValue(file, out var cached)) return cached;
        Texture2D texture = null;
        try
        {
            using var stream = typeof(CardArt).Assembly.GetManifestResourceStream(ResourcePrefix + file);
            if (stream != null)
            {
                using var ms = new System.IO.MemoryStream();
                stream.CopyTo(ms);
                texture = new Texture2D(2, 2, TextureFormat.RGB24, true) { name = "IHM " + file };
                if (!texture.LoadImage(ms.ToArray(), true)) { Object.Destroy(texture); texture = null; }
                else { texture.filterMode = FilterMode.Trilinear; texture.wrapMode = TextureWrapMode.Clamp; }
            }
        }
        catch (System.Exception e) { Plugin.Log.LogWarning($"[Cards] {file}: {e.Message}"); texture = null; }
        return Textures[file] = texture;
    }

    internal static Sprite Get(CardInfo card, out bool silhouette)
    {
        silhouette = false;
        var atlas = Load("cards_" + CardRules.Key(card.Set) + ".jpg");
        if (atlas != null)
        {
            if (Sprites.TryGetValue(card.Id, out var sprite)) return sprite;
            int tile = atlas.width / CardRules.AtlasColumns;
            int row = card.Tile / CardRules.AtlasColumns, col = card.Tile % CardRules.AtlasColumns;
            float y = atlas.height - (row + 1) * tile;
            if (y < 0) return null;
            sprite = Sprite.Create(atlas, new Rect(col * tile, y, tile, tile), new Vector2(.5f, .5f), 100f);
            sprite.name = "IHM card " + card.Id;
            return Sprites[card.Id] = sprite;
        }
        if (card.Set == CardSet.Pets) return Courier.CourierPortraits.Get(card.Tile);
        if (card.Set != CardSet.Monsters) return null;
        silhouette = true;
        if (Sprites.TryGetValue(card.Id, out var shape)) return shape;
        var icon = Visuals.MonsterIcons.GetPrepared(card.NameEn);
        shape = icon != null ? Sprite.Create(icon, new Rect(0, 0, icon.width, icon.height), new Vector2(.5f, .5f), 100f) : null;
        return Sprites[card.Id] = shape;
    }

    /// <summary>The common card back (card_back.jpg), or null without one.</summary>
    internal static Sprite Back()
    {
        const string key = "back";
        if (Sprites.TryGetValue(key, out var sprite)) return sprite;
        var texture = Load("card_back.jpg");
        sprite = texture != null ? Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100f) : null;
        return Sprites[key] = sprite;
    }

    internal static Sprite Cover(CardSet set)
    {
        string key = "cover:" + CardRules.Key(set);
        if (Sprites.TryGetValue(key, out var sprite)) return sprite;
        var texture = Load("cover_" + CardRules.Key(set) + ".jpg");
        sprite = texture != null ? Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100f) : null;
        return Sprites[key] = sprite;
    }
}
