using System.Collections.Generic;
using IncreaseHardMod.Hud;
using IncreaseHardMod.Patches.Effects;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IncreaseHardMod.Cards;

/// <summary>
/// The card album, a full-screen menu in the shop (like the Black Market; the game's own HUD font and material for
/// every word). The album key opens and closes it. One page per set (Q / E, like the skill tree's pages): every card
/// of the set with its picture, rarity frame and how many the player has; cards not found yet are dark. Enter opens a
/// pack of the page's set: its five cards turn over one by one, the rarest last, new ones marked.
/// </summary>
internal sealed class CardAlbumHud : MonoBehaviour
{
    private const float AreaW = 1440f, AreaH = 640f, Gap = 14f, BigW = 236f, BigGap = 34f, Aspect = 1.36f;
    private const float FirstReveal = .45f, RevealStep = .55f, FlipSeconds = .3f;
    private static readonly Color Dark = new(.05f, .05f, .075f, .97f), Hidden = new(.2f, .2f, .24f), Back = new(.3f, .12f, .52f);

    private sealed class CardView
    {
        public RectTransform Root;
        public Image Highlight, Frame, Fill, Art;
        public TextMeshProUGUI Name, Count, Number, Tag;
    }

    private NativeHudPanel _surface;
    private RectTransform _albumRoot, _revealRoot, _grid;
    private TextMeshProUGUI _title, _stats, _tabs, _detail, _bonus, _hint, _packTitle, _packHint;
    private readonly List<CardView> _album = new();
    private readonly List<CardView> _reveal = new();
    private CardSet? _gridSet;
    private Dictionary<string, string> _localNames;

    private bool _open, _wasShop;
    private int _page, _cursor;
    private List<(CardInfo Card, bool New)> _opened;
    private CardSet _openedSet;
    private float _openedAt;
    private int _played;

    private static string T(string en, string ru) => CardCollection.T(en, ru);
    private CardSet Set => CardRules.Sets[_page];

    private void Update()
    {
        bool shop = false;
        try { shop = SemiFunc.RunIsShop(); } catch { }
        if (shop && !_wasShop) EnteredShop();
        _wasShop = shop;
        if (!shop) { Close(); return; }

        bool chat = ChatManager.instance != null && ChatManager.instance.chatActive;
        if (!chat && Input.GetKeyDown(ModConfig.CardAlbumKey.Value))
        {
            if (_open) Close();
            else { _open = true; _opened = null; _page = FirstPageWithPacks(); _cursor = 0; }
        }
        if (!_open) return;
        if (!Ensure()) return;
        _surface.gameObject.SetActive(true);

        bool enter = !chat && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space));
        if (_opened != null) Reveal(chat, enter);
        else Album(chat, enter);
    }

    private static int FirstPageWithPacks()
    {
        for (int i = 0; i < CardRules.Sets.Length; i++) if (CardCollection.Packs(CardRules.Sets[i]) > 0) return i;
        return 0;
    }

    private void EnteredShop()
    {
        var test = Testing.TestShortcuts.CardPacks;
        if (test != null && test.Value > 0)
        {
            for (int i = 0; i < test.Value; i++) CardCollection.AddPacks(CardRules.Sets[i % CardRules.Sets.Length], 1);
            Plugin.Log.LogInfo($"[Cards] Testing: added {test.Value} card pack(s).");
            test.Value = 0;
        }
        int packs = CardCollection.AllPacks;
        if (packs > 0)
            HudNotify.Toast(T($"UNOPENED CARD PACKS: {packs}  PRESS [{ModConfig.CardAlbumKey.Value}] TO OPEN THEM",
                $"НЕОТКРЫТЫХ ПАКЕТОВ КАРТОЧЕК: {packs}  НАЖМИТЕ [{ModConfig.CardAlbumKey.Value}], ЧТОБЫ ОТКРЫТЬ"), HudStyle.Title, 6f, "card_pack");
    }

    private void Close()
    {
        _open = false;
        _opened = null;
        if (_surface != null) _surface.gameObject.SetActive(false);
    }

    // ---- album page ---------------------------------------------------------------------------------------

    private void Album(bool chat, bool enter)
    {
        var cards = CardRules.Of(Set);
        if (!chat)
        {
            if (Input.GetKeyDown(KeyCode.Escape)) { Close(); return; }
            if (Input.GetKeyDown(KeyCode.E)) { _page = (_page + 1) % CardRules.Sets.Length; _cursor = 0; cards = CardRules.Of(Set); }
            else if (Input.GetKeyDown(KeyCode.Q)) { _page = (_page + CardRules.Sets.Length - 1) % CardRules.Sets.Length; _cursor = 0; cards = CardRules.Of(Set); }
            int cols = Columns(cards.Count);
            if (Input.GetKeyDown(KeyCode.RightArrow)) _cursor = (_cursor + 1) % cards.Count;
            else if (Input.GetKeyDown(KeyCode.LeftArrow)) _cursor = (_cursor + cards.Count - 1) % cards.Count;
            else if (Input.GetKeyDown(KeyCode.DownArrow)) _cursor = _cursor + cols < cards.Count ? _cursor + cols : _cursor % cols;
            else if (Input.GetKeyDown(KeyCode.UpArrow))
            {
                if (_cursor - cols >= 0) _cursor -= cols;
                else { int last = (cards.Count - 1) / cols * cols + _cursor % cols; _cursor = last < cards.Count ? last : last - cols; }
            }
            if (enter) { OpenNext(Set); if (_opened != null) return; }
        }
        _cursor = Mathf.Clamp(_cursor, 0, cards.Count - 1);
        _albumRoot.gameObject.SetActive(true);
        _revealRoot.gameObject.SetActive(false);
        if (_gridSet != Set) BuildGrid(cards);

        var counts = CardCollection.Counts;
        int packs = CardCollection.Packs(Set);
        _title.text = T("CARD ALBUM", "АЛЬБОМ КАРТОЧЕК");
        _stats.text = T("COLLECTED: ", "СОБРАНО: ") + CardRules.Distinct(counts) + " / " + CardRules.Total();
        var tabs = new System.Text.StringBuilder();
        for (int i = 0; i < CardRules.Sets.Length; i++)
        {
            var s = CardRules.Sets[i];
            int p = CardCollection.Packs(s);
            string label = CardCollection.SetName(s).ToUpperInvariant() + $" {CardRules.Distinct(counts, s)}/{CardRules.Total(s)}" +
                           (p > 0 ? $" <color={HudStyle.Hex(HudStyle.Good)}>+{p}</color>" : "");
            tabs.Append(i == _page ? $"<color={HudStyle.Hex(HudStyle.Title)}>[ {label} ]</color>" : $"<color=#9A9AA2>{label}</color>");
            if (i < CardRules.Sets.Length - 1) tabs.Append("     ");
        }
        _tabs.text = tabs.ToString();

        for (int i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            int n = CardCollection.Count(card.Id);
            var view = _album[i];
            Paint(view, card, n > 0, i == _cursor);
            view.Count.text = n > 1 ? "x" + n : "";
            view.Tag.text = "";
        }

        var current = cards[_cursor];
        int have = CardCollection.Count(current.Id);
        _detail.text = have > 0
            ? $"<color={HudStyle.Hex(RarityColor(current.Rarity))}>{Name(current).ToUpperInvariant()}</color>   {RarityName(current.Rarity)}   " +
              $"<color=#AAAAAA>#{current.Number:00}</color>   " + T("OWNED: ", "ЕСТЬ: ") + have
            : $"<color=#777777>???   {RarityName(current.Rarity)}   #{current.Number:00}   " + T("NOT FOUND YET", "ЕЩЁ НЕ НАЙДЕНА") + "</color>";
        var perk = CardRules.PerkOf(Set);
        int level = CardRules.PerkLevel(counts, perk), perkCards = 0;
        var sets = new List<string>();
        foreach (var s in CardRules.PerkSets(perk)) { perkCards += CardRules.Distinct(counts, s); sets.Add(CardCollection.SetName(s).ToUpperInvariant()); }
        string now = level > 0
            ? $"<color={HudStyle.Hex(HudStyle.Good)}>{T("LEVEL", "УРОВЕНЬ")} {level}/{CardRules.MaxPerkLevel}: {CardPerks.Describe(perk, level).ToUpperInvariant()}</color>"
            : $"<color=#777777>{T("NOT ACTIVE", "НЕ АКТИВЕН")}</color>";
        string next = level < CardRules.MaxPerkLevel
            ? $"   <color=#888888>{T("NEXT", "ДАЛЕЕ")} {perkCards}/{CardRules.CardsForLevel(perk, level + 1)}: {CardPerks.Describe(perk, level + 1).ToUpperInvariant()}</color>" : "";
        _bonus.text = $"<color={HudStyle.Hex(HudStyle.Title)}>{CardPerks.Name(perk)}</color> <color=#888888>({string.Join(" + ", sets)})</color>   " + now + next;
        _hint.text = "<color=#888888>" + (packs > 0 ? T($"ENTER - OPEN A PACK ({packs})   ", $"ENTER - ОТКРЫТЬ ПАКЕТ ({packs})   ")
                         : T("NO PACKS OF THIS SET: FIND THEM ON LEVELS AND EXTRACT THEM   ", "ПАКЕТОВ ЭТОГО НАБОРА НЕТ: НАХОДИТЕ И СДАВАЙТЕ ИХ   ")) +
                     T("Q / E - SET   ARROWS - BROWSE   ", "Q / E - НАБОР   СТРЕЛКИ - ЛИСТАТЬ   ") + ModConfig.CardAlbumKey.Value + T(" - CLOSE", " - ЗАКРЫТЬ") + "</color>";
    }

    private static int Columns(int count) => count > 16 ? 10 : 8;

    private void BuildGrid(List<CardInfo> cards)
    {
        foreach (var view in _album) if (view.Root != null) Destroy(view.Root.gameObject);
        _album.Clear();
        _gridSet = Set;
        int cols = Columns(cards.Count), rows = (cards.Count + cols - 1) / cols;
        float w = Mathf.Min((AreaW - (cols - 1) * Gap) / cols, (AreaH - (rows - 1) * Gap) / rows / Aspect);
        float h = w * Aspect;
        float left = -(cols * w + (cols - 1) * Gap) * .5f;
        for (int i = 0; i < cards.Count; i++)
        {
            int row = i / cols, col = i % cols;
            _album.Add(MakeCard(_grid, new Vector2(left + col * (w + Gap) + w * .5f, -row * (h + Gap) - h * .5f), new Vector2(w, h)));
        }
    }

    // ---- opening a pack -----------------------------------------------------------------------------------

    private void OpenNext(CardSet set)
    {
        var cards = CardCollection.OpenPack(set);
        if (cards == null) return;
        _opened = cards;
        _openedSet = set;
        _openedAt = Time.unscaledTime;
        _played = 0;
        Sound("valuable_paper", .4f);
    }

    private float RevealAt(int i) => _openedAt + FirstReveal + i * RevealStep;

    private void Reveal(bool chat, bool enter)
    {
        float now = Time.unscaledTime;
        bool done = now >= RevealAt(_opened.Count - 1) + FlipSeconds;
        if (!chat)
        {
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Backspace))
            {
                if (done) { _opened = null; return; }
                _openedAt = now - 100f; // show everything at once first
            }
            else if (enter)
            {
                if (!done) _openedAt = now - 100f;
                else if (CardCollection.Packs(_openedSet) > 0) OpenNext(_openedSet);
                else { _opened = null; return; }
            }
        }
        _albumRoot.gameObject.SetActive(false);
        _revealRoot.gameObject.SetActive(true);
        now = Time.unscaledTime;
        done = now >= RevealAt(_opened.Count - 1) + FlipSeconds;

        _packTitle.text = T("CARD PACK: ", "ПАКЕТ: ") + CardCollection.SetName(_openedSet).ToUpperInvariant();
        for (int i = 0; i < _reveal.Count; i++)
        {
            var view = _reveal[i];
            bool used = i < _opened.Count;
            view.Root.gameObject.SetActive(used);
            if (!used) continue;
            var (card, isNew) = _opened[i];
            float p = Mathf.Clamp01((now - RevealAt(i)) / FlipSeconds);
            view.Root.localScale = new Vector3(Mathf.Max(.02f, Mathf.Abs(Mathf.Cos(p * Mathf.PI))), 1f, 1f);
            if (p >= .5f)
            {
                Paint(view, card, true, false);
                int n = CardCollection.Count(card.Id);
                view.Count.text = n > 1 ? "x" + n : "";
                view.Tag.text = isNew ? T("NEW!", "НОВАЯ!") : "";
                view.Tag.color = HudStyle.Good;
                if (i >= _played)
                {
                    _played = i + 1;
                    if (card.Set == CardSet.Pets) Sound("courier_" + Courier.CourierLook.Voice(card.Tile) + "_happy1", .35f);
                    if (card.Rarity >= CardRarity.Epic || isNew) Sound("courier_find", card.Rarity == CardRarity.Legendary ? .6f : .35f);
                }
            }
            else PaintBack(view, _openedSet);
        }
        string line = "";
        if (done)
        {
            int fresh = 0;
            foreach (var c in _opened) if (c.New) fresh++;
            line = fresh > 0 ? T($"NEW CARDS: {fresh}", $"НОВЫХ КАРТ: {fresh}") : T("NO NEW CARDS THIS TIME", "НОВЫХ КАРТ НЕТ");
            line = $"<color={HudStyle.Hex(fresh > 0 ? HudStyle.Good : HudStyle.Text)}>{line}</color>\n";
        }
        int left = CardCollection.Packs(_openedSet);
        _packHint.text = line + "<color=#888888>" + (!done ? T("ENTER - SHOW ALL", "ENTER - ПОКАЗАТЬ ВСЕ")
            : left > 0 ? T($"ENTER - NEXT PACK ({left} LEFT)   BACKSPACE - ALBUM", $"ENTER - СЛЕДУЮЩИЙ ПАКЕТ (ОСТАЛОСЬ {left})   BACKSPACE - АЛЬБОМ")
            : T("ENTER - BACK TO THE ALBUM", "ENTER - В АЛЬБОМ")) + "</color>";
    }

    private static void Sound(string key, float volume)
    {
        try
        {
            var me = PlayerAvatar.instance;
            if (me != null) Visuals.ItemAudio.Cue(key, volume).Play(me.transform.position);
        }
        catch { }
    }

    // ---- drawing ------------------------------------------------------------------------------------------

    private void Paint(CardView view, CardInfo card, bool owned, bool selected)
    {
        var rarity = RarityColor(card.Rarity);
        if (card.Rarity == CardRarity.Legendary && owned)
            rarity = Color.Lerp(rarity, Color.white, .25f + .25f * Mathf.Sin(Time.unscaledTime * 4f));
        view.Highlight.enabled = selected;
        view.Frame.color = owned ? rarity : Hidden;
        view.Fill.sprite = null;
        view.Fill.color = Dark;
        var art = CardArt.Get(card, out bool silhouette);
        view.Art.sprite = art;
        view.Art.enabled = art != null;
        view.Art.color = owned ? (silhouette ? Color.Lerp(RarityColor(card.Rarity), Color.white, .45f) : Color.white)
            : (silhouette ? new Color(.13f, .13f, .16f) : new Color(.1f, .1f, .12f));
        view.Name.text = owned ? Name(card).ToUpperInvariant() : "???";
        view.Name.color = owned ? Color.white : new Color(.45f, .45f, .5f);
        view.Number.text = "#" + card.Number.ToString("00");
        view.Number.color = owned ? new Color(1f, 1f, 1f, .6f) : new Color(.4f, .4f, .45f);
    }

    private static void PaintBack(CardView view, CardSet set)
    {
        view.Highlight.enabled = false;
        view.Frame.color = new Color(.85f, .7f, .3f);
        var back = CardArt.Back();
        view.Fill.sprite = back;
        view.Fill.color = back != null ? Color.white : Back;
        var cover = CardArt.Cover(set);
        view.Art.sprite = cover;
        view.Art.enabled = cover != null;
        view.Art.color = Color.white;
        view.Name.text = "";
        view.Count.text = "";
        view.Number.text = "";
        view.Tag.text = cover == null ? "<size=150%>?</size>" : "";
        view.Tag.color = new Color(1f, .85f, .45f);
    }

    private string Name(CardInfo card)
    {
        if (!Localization.GameLanguage.Russian) return card.NameEn;
        if (card.Set != CardSet.Monsters) return card.NameRu;
        _localNames ??= LocalNames();
        return _localNames.TryGetValue(card.NameEn, out string local) ? local : card.NameRu;
    }

    /// <summary>The game's own localized monster names, read from the enemy director's monster list.</summary>
    private static Dictionary<string, string> LocalNames()
    {
        var names = new Dictionary<string, string>(System.StringComparer.Ordinal);
        var director = EnemyDirector.instance;
        if (director == null) return names;
        try
        {
            foreach (var list in new[] { director.enemiesDifficulty1, director.enemiesDifficulty2, director.enemiesDifficulty3 })
            {
                if (list == null) continue;
                foreach (var setup in list)
                {
                    if (setup == null || setup.spawnObjects == null) continue;
                    foreach (var prefab in setup.spawnObjects)
                    {
                        var go = prefab != null ? prefab.Prefab : null;
                        var enemy = go != null ? go.GetComponentInChildren<EnemyParent>(true) : null;
                        if (enemy == null || string.IsNullOrEmpty(enemy.enemyName) || names.ContainsKey(enemy.enemyName)) continue;
                        string local = enemy.enemyNameLocalized?.GetLocalizedString();
                        if (!string.IsNullOrWhiteSpace(local)) names[enemy.enemyName] = local;
                    }
                }
            }
        }
        catch (System.Exception e) { Plugin.Log.LogWarning("[Cards] Couldn't read localized monster names: " + e.Message); }
        return names;
    }

    internal static Color RarityColor(CardRarity rarity) => rarity switch
    {
        CardRarity.Rare => new Color(.3f, .62f, 1f),
        CardRarity.Epic => new Color(.74f, .4f, 1f),
        CardRarity.Legendary => new Color(1f, .74f, .22f),
        _ => new Color(.72f, .75f, .8f),
    };

    private static string RarityName(CardRarity rarity) => $"<color={HudStyle.Hex(RarityColor(rarity))}>" + rarity switch
    {
        CardRarity.Rare => T("RARE", "РЕДКАЯ"),
        CardRarity.Epic => T("EPIC", "ЭПИЧЕСКАЯ"),
        CardRarity.Legendary => T("LEGENDARY", "ЛЕГЕНДАРНАЯ"),
        _ => T("COMMON", "ОБЫЧНАЯ"),
    } + "</color>";

    // ---- building the UI ----------------------------------------------------------------------------------

    private bool Ensure()
    {
        if (_surface != null && _surface.HasCurrentOwner) return true;
        if (_surface != null) Destroy(_surface.gameObject);
        _album.Clear(); _reveal.Clear(); _gridSet = null;
        _surface = NativeHudPanel.Fullscreen("IHM_CardAlbum");
        if (_surface == null) return false;

        _title = Text("Title", 52f, TextAlignmentOptions.TopLeft, new Vector2(-720f, -40f), new Vector2(700f, 64f));
        _title.color = HudStyle.Title;
        _stats = Text("Stats", HudStyle.Heading, TextAlignmentOptions.TopRight, new Vector2(20f, -56f), new Vector2(700f, 40f));

        _albumRoot = Group("Album", _surface.Panel, 0f);
        _tabs = Text("Tabs", HudStyle.Heading, TextAlignmentOptions.Top, new Vector2(-720f, -122f), new Vector2(1440f, 40f), _albumRoot);
        _grid = Group("Grid", _albumRoot, -182f);
        _detail = Text("Detail", HudStyle.Heading, TextAlignmentOptions.Top, new Vector2(-720f, -182f - AreaH - 22f), new Vector2(1440f, 36f), _albumRoot);
        _bonus = Text("Bonus", HudStyle.Body, TextAlignmentOptions.Top, new Vector2(-720f, -182f - AreaH - 60f), new Vector2(1440f, 32f), _albumRoot);
        _hint = Text("Hint", HudStyle.Small, TextAlignmentOptions.Top, new Vector2(-720f, -182f - AreaH - 96f), new Vector2(1440f, 30f), _albumRoot);

        _revealRoot = Group("Pack", _surface.Panel, 0f);
        _packTitle = Text("PackTitle", 40f, TextAlignmentOptions.Top, new Vector2(-500f, -190f), new Vector2(1000f, 56f), _revealRoot);
        _packTitle.color = HudStyle.Title;
        float span = CardRules.CardsPerPack * BigW + (CardRules.CardsPerPack - 1) * BigGap, bigH = BigW * Aspect;
        for (int i = 0; i < CardRules.CardsPerPack; i++)
            _reveal.Add(MakeCard(_revealRoot, new Vector2(-span * .5f + i * (BigW + BigGap) + BigW * .5f, -280f - bigH * .5f), new Vector2(BigW, bigH)));
        _packHint = Text("PackHint", HudStyle.Heading, TextAlignmentOptions.Top, new Vector2(-720f, -320f - bigH), new Vector2(1440f, 90f), _revealRoot);
        _packHint.textWrappingMode = TextWrappingModes.Normal;
        return true;
    }

    private static RectTransform Group(string name, RectTransform parent, float top)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(.5f, 1f);
        rt.pivot = new Vector2(.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, top);
        rt.sizeDelta = Vector2.zero;
        return rt;
    }

    /// <summary>A label at a top-centre anchored position (x from the screen centre, y down from the top).</summary>
    private TextMeshProUGUI Text(string name, float size, TextAlignmentOptions alignment, Vector2 topLeft, Vector2 box, RectTransform parent = null)
    {
        var label = _surface.Label(name, size, alignment);
        var rt = label.rectTransform;
        if (parent != null) rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(.5f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = topLeft;
        rt.sizeDelta = box;
        return label;
    }

    /// <summary>A card: rarity frame, dark face, the square picture, its number and count on top and its name below.</summary>
    private CardView MakeCard(RectTransform parent, Vector2 centre, Vector2 size)
    {
        float k = size.x / 150f;
        var view = new CardView();
        var root = new GameObject("Card", typeof(RectTransform));
        root.transform.SetParent(parent, false);
        view.Root = (RectTransform)root.transform;
        view.Root.anchorMin = view.Root.anchorMax = new Vector2(.5f, 1f);
        view.Root.pivot = new Vector2(.5f, .5f);
        view.Root.anchoredPosition = centre;
        view.Root.sizeDelta = size;
        view.Highlight = Box(view.Root, "Highlight", Vector2.zero, size + Vector2.one * 10f * k);
        view.Highlight.color = Color.white;
        view.Frame = Box(view.Root, "Frame", Vector2.zero, size);
        view.Fill = Box(view.Root, "Fill", Vector2.zero, size - Vector2.one * 8f * k);
        float art = size.x - 16f * k;
        view.Art = Box(view.Root, "Art", new Vector2(0f, size.y * .5f - 8f * k - art * .5f), new Vector2(art, art));
        view.Art.preserveAspect = true;
        float strip = size.y - art - 16f * k;
        view.Name = CardText(view.Root, "Name", Mathf.Max(HudStyle.Small, 20f * k), TextAlignmentOptions.Center,
            new Vector2(0f, -size.y * .5f + 4f * k + strip * .5f), new Vector2(size.x - 10f * k, strip));
        view.Count = CardText(view.Root, "Count", HudStyle.Body * Mathf.Max(1f, k), TextAlignmentOptions.TopRight,
            new Vector2(0f, size.y * .5f - 22f * k), new Vector2(size.x - 22f * k, 30f * k));
        view.Count.color = HudStyle.Title;
        view.Number = CardText(view.Root, "Number", HudStyle.Small * Mathf.Max(1f, k), TextAlignmentOptions.TopLeft,
            new Vector2(0f, size.y * .5f - 22f * k), new Vector2(size.x - 22f * k, 30f * k));
        view.Tag = CardText(view.Root, "Tag", HudStyle.Heading * Mathf.Max(1f, k), TextAlignmentOptions.Center,
            new Vector2(0f, -size.y * .5f + strip + 26f * k), new Vector2(size.x, 36f * k));
        return view;
    }

    private static Image Box(RectTransform parent, string name, Vector2 centre, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f, .5f);
        rt.anchoredPosition = centre;
        rt.sizeDelta = size;
        var image = go.GetComponent<Image>();
        image.raycastTarget = false;
        return image;
    }

    private TextMeshProUGUI CardText(RectTransform parent, string name, float size, TextAlignmentOptions alignment, Vector2 centre, Vector2 box)
    {
        var label = _surface.Label(name, size, alignment);
        var rt = label.rectTransform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(.5f, .5f);
        rt.anchoredPosition = centre;
        rt.sizeDelta = box;
        label.fontSizeMin = size * .6f;
        return label;
    }

    private void OnDestroy()
    {
        if (_surface != null) Destroy(_surface.gameObject);
    }
}
