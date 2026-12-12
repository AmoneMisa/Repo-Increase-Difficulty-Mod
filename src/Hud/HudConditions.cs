using System.Collections.Generic;
using IncreaseHardMod.Patches.Effects;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IncreaseHardMod.Hud;

/// <summary>A status the local player can be under; each has its own screen frame and card.</summary>
internal enum PlayerCondition { Frozen, Poisoned, Sedated, Netted, Shocked, Burning, Electrified, Constricted, Petrified, Bleeding, Venom, Slowed, Dragged, Seized, Snowed }

/// <summary>
/// The local player's conditions on screen: a themed frame around the screen edges (frost, toxic haze, rope
/// net, sleepy haze) and a status card at the left (icon, name, time bar, what it does), stacked through
/// <see cref="HudStack"/> so several conditions never overlap. Local only: call it from the affected player's
/// own client.
/// <code>
/// HudConditions.Refresh(PlayerCondition.Frozen, remaining);   // every frame while it lasts, or
/// HudConditions.Start(PlayerCondition.Poisoned, 4f);          // once, for a fixed time
/// </code>
/// </summary>
internal static class HudConditions
{
    private sealed class Look
    {
        public string Title, TitleRu;
        public string[] Lines, LinesRu;
        public Color Color;
    }

    private static readonly Dictionary<PlayerCondition, Look> Looks = new()
    {
        [PlayerCondition.Frozen] = new Look { Title = "FROZEN", TitleRu = "ЗАМОРОЖЕН", Color = new Color(.55f, .85f, 1f),
            Lines = new[] { "MOVEMENT FROZEN", "THAWING OUT" }, LinesRu = new[] { "ВЫ НЕ МОЖЕТЕ ДВИГАТЬСЯ", "ОТТАИВАЕТЕ" } },
        [PlayerCondition.Poisoned] = new Look { Title = "POISONED", TitleRu = "ОТРАВЛЕН", Color = new Color(.66f, 1f, .16f),
            Lines = new[] { "TOXIC BOLT HIT" }, LinesRu = new[] { "ПОПАДАНИЕ ЯДОВИТОГО БОЛТА" } },
        [PlayerCondition.Sedated] = new Look { Title = "SEDATED", TitleRu = "УСЫПЛЁН", Color = new Color(.7f, .62f, 1f),
            Lines = new[] { "KNOCKED OUT", "WAKING UP SOON" }, LinesRu = new[] { "ВЫ БЕЗ СОЗНАНИЯ", "СКОРО ОЧНЁТЕСЬ" } },
        [PlayerCondition.Netted] = new Look { Title = "NETTED", TitleRu = "В СЕТИ", Color = new Color(1f, .6f, .2f),
            Lines = new[] { "CAN'T WALK OR JUMP", "STRUGGLE TO BREAK FREE" }, LinesRu = new[] { "НЕЛЬЗЯ ХОДИТЬ И ПРЫГАТЬ", "ВЫРЫВАЙТЕСЬ НА СВОБОДУ" } },
        [PlayerCondition.Shocked] = new Look { Title = "SHOCKED", TitleRu = "ШОК", Color = new Color(.55f, .82f, 1f),
            Lines = new[] { "50% SLOWER", "STAMINA RECOVERS HALF AS FAST" }, LinesRu = new[] { "НА 50% МЕДЛЕННЕЕ", "ВЫНОСЛИВОСТЬ ВОССТАНАВЛИВАЕТСЯ ВДВОЕ МЕДЛЕННЕЕ" } },
        // Monster afflictions (0.10.0). Warning colours: fire orange, electric violet, coils green, stone grey, blood red.
        [PlayerCondition.Burning] = new Look { Title = "BURNING", TitleRu = "ГОРЕНИЕ", Color = new Color(1f, .55f, .15f),
            Lines = new[] { "+25% DAMAGE TAKEN", "2 HP/S; RESISTANCE SHORTENS DURATION" }, LinesRu = new[] { "+25% ПОЛУЧАЕМОГО УРОНА", "2 HP/С; СОПРОТИВЛЕНИЕ СОКРАЩАЕТ ВРЕМЯ" } },
        [PlayerCondition.Electrified] = new Look { Title = "ELECTRIC HOLD", TitleRu = "ЭЛЕКТРОЗАХВАТ", Color = new Color(.72f, .6f, 1f),
            Lines = new[] { "LIFTED: CAN'T MOVE", "3 HP/S", "BREAK HER LINE OF SIGHT" }, LinesRu = new[] { "ВЫ В ВОЗДУХЕ: НЕЛЬЗЯ ДВИГАТЬСЯ", "3 HP/С", "РАЗОРВИТЕ ЛИНИЮ ЗРЕНИЯ ВЕДЬМЫ" } },
        [PlayerCondition.Constricted] = new Look { Title = "CONSTRICTED", TitleRu = "УДУШЕНИЕ", Color = new Color(.5f, .85f, .3f),
            Lines = new[] { "CAN'T MOVE - 5 HP/S", "STRUGGLE: WASD / SPACE", "A TEAMMATE CAN HIT THE SNAKE" }, LinesRu = new[] { "НЕЛЬЗЯ ДВИГАТЬСЯ - 5 HP/С", "ВЫРЫВАЙТЕСЬ: WASD / ПРОБЕЛ", "ТОВАРИЩ МОЖЕТ УДАРИТЬ ЗМЕЮ" } },
        [PlayerCondition.Petrified] = new Look { Title = "PETRIFIED", TitleRu = "ОКАМЕНЕНИЕ", Color = new Color(.78f, .76f, .7f),
            Lines = new[] { "CAN'T MOVE OR USE ITEMS" }, LinesRu = new[] { "НЕЛЬЗЯ ДВИГАТЬСЯ И ИСПОЛЬЗОВАТЬ ПРЕДМЕТЫ" } },
        [PlayerCondition.Bleeding] = new Look { Title = "BLEEDING", TitleRu = "КРОВОТЕЧЕНИЕ", Color = new Color(1f, .25f, .25f),
            Lines = new[] { "2 HP/S" }, LinesRu = new[] { "2 HP/С" } },
        [PlayerCondition.Venom] = new Look { Title = "VENOM", TitleRu = "ЗМЕИНЫЙ ЯД", Color = new Color(.66f, 1f, .16f),
            Lines = new[] { "BASILISK BITE", "4 HP/S" }, LinesRu = new[] { "УКУС ВАСИЛИСКА", "4 HP/С" } },
        [PlayerCondition.Slowed] = new Look { Title = "DEATH STARE", TitleRu = "СМЕРТЕЛЬНЫЙ ВЗГЛЯД", Color = new Color(1f, .78f, .35f),
            Lines = new[] { "HEAVILY SLOWED" }, LinesRu = new[] { "СИЛЬНОЕ ЗАМЕДЛЕНИЕ" } },
        [PlayerCondition.Dragged] = new Look { Title = "ON THE HORNS", TitleRu = "НА РОГАХ", Color = new Color(1f, .45f, .3f),
            Lines = new[] { "DRAGGED BY THE GORGON", "A WALL HURTS: 55" }, LinesRu = new[] { "ГОРГОНА ТАЩИТ ВАС", "УДАР О СТЕНУ: 55" } },
        [PlayerCondition.Seized] = new Look { Title = "SEIZED", TitleRu = "СХВАЧЕН", Color = new Color(1f, .62f, .7f),
            Lines = new[] { "THE TWINS HOLD YOU", "THROWN: PIT EDGE, MONSTER OR WALL", "A TEAMMATE'S HIT FREES YOU" }, LinesRu = new[] { "БЛИЗНЕЦЫ ДЕРЖАТ ВАС", "БРОСОК: К ЯМЕ, В МОНСТРА ИЛИ В СТЕНУ", "УДАР ТОВАРИЩА ОСВОБОДИТ" } },
        // New Year event: a teammate's snowball. No damage, only snow on the screen and a moment of slowdown.
        [PlayerCondition.Snowed] = new Look { Title = "SNOWBALLED", TitleRu = "В СНЕГУ", Color = new Color(.85f, .94f, 1f),
            Lines = new[] { "HIT BY A SNOWBALL", "NO DAMAGE" }, LinesRu = new[] { "ПОПАЛИ СНЕЖКОМ", "БЕЗ УРОНА" } },
    };

    private sealed class View
    {
        public readonly HudConditionTimer Timer = new();
        public NativeHudPanel Frame, Card;
        public RawImage FrameImage;
        public Image Icon, Accent, Backplate;
        public TextMeshProUGUI Title, Seconds;
        public readonly List<TextMeshProUGUI> Lines = new();
        public readonly List<Image> Segments = new();
        public readonly List<(TextMeshProUGUI label, Vector2 home, float phase)> Zs = new();
        public int ShownTenths = -1;
    }

    private static readonly Dictionary<PlayerCondition, View> Views = new();
    private const int SegmentCount = 10;
    // Compact cards (playtest: the status screens were far too intrusive): about two thirds of the old size.
    private const float CardWidth = 290f;
    // Overall opacity of every status card and edge frame.
    private const float Opacity = .7f;

    private static View For(PlayerCondition condition)
    {
        if (!Views.TryGetValue(condition, out var view)) Views[condition] = view = new View();
        return view;
    }

    private static bool Enabled => ModConfig.ScreenEffectsEnabled.Value;

    /// <summary>The condition has <paramref name="remaining"/> seconds left; call every frame while it lasts.</summary>
    internal static void Refresh(PlayerCondition condition, float remaining)
    {
        if (Enabled) For(condition).Timer.Refresh(remaining, Time.unscaledTime);
    }

    /// <summary>Show the condition for a fixed time from now (a repeat hit restarts it).</summary>
    internal static void Start(PlayerCondition condition, float seconds)
    {
        if (Enabled) For(condition).Timer.Start(seconds, Time.unscaledTime);
    }

    internal static void End(PlayerCondition condition) => For(condition).Timer.End(Time.unscaledTime);

    /// <summary>Driven by <see cref="HudRuntime"/> once per frame (LateUpdate).</summary>
    internal static void Tick()
    {
        float now = Time.unscaledTime;
        bool blocked = LevelInfoHud.MenuOpen;
        int order = 0;
        foreach (var pair in Views)
        {
            var view = pair.Value;
            float alpha = (blocked ? 0f : view.Timer.Alpha(now)) * Opacity;
            if (alpha <= 0f) { Hide(pair.Key, view); continue; }
            if (!Ensure(pair.Key, view)) continue;
            Draw(pair.Key, view, alpha, now, order++);
        }
    }

    internal static void ClearAll()
    {
        foreach (var pair in Views)
        {
            if (pair.Value.Frame != null) Object.Destroy(pair.Value.Frame.gameObject);
            if (pair.Value.Card != null) Object.Destroy(pair.Value.Card.gameObject);
            HudStack.Release(CardId(pair.Key));
        }
        Views.Clear();
    }

    private static string CardId(PlayerCondition condition) => "condition." + condition;

    private static void Hide(PlayerCondition condition, View view)
    {
        if (view.Frame != null && view.Frame.gameObject.activeSelf) view.Frame.gameObject.SetActive(false);
        if (view.Card != null && view.Card.gameObject.activeSelf) view.Card.gameObject.SetActive(false);
        HudStack.Release(CardId(condition));
    }

    private static void Draw(PlayerCondition condition, View view, float alpha, float now, int order)
    {
        var look = Looks[condition];
        // Edge frame: a gentle pulse, faster for poison, slow breathing for sleep, none for ice.
        float pulse = condition switch
        {
            PlayerCondition.Poisoned => .9f + .1f * Mathf.Sin(now * 5f),
            PlayerCondition.Sedated => .85f + .15f * Mathf.Sin(now * 1.6f),
            // Electric flicker: mostly lit, with quick irregular dips.
            PlayerCondition.Shocked or PlayerCondition.Electrified => .72f + .28f * Mathf.Abs(Mathf.Sin(now * 23f) * Mathf.Sin(now * 7.3f + 1f)),
            PlayerCondition.Burning => .78f + .22f * Mathf.PerlinNoise(now * 6f, 0f),
            // A heartbeat for blood, a slower throb for venom, the snake's squeeze, a heavy stare.
            PlayerCondition.Bleeding => .8f + .2f * Mathf.Pow(Mathf.Abs(Mathf.Sin(now * 3.4f)), 6f),
            PlayerCondition.Venom => .86f + .14f * Mathf.Sin(now * 3f),
            PlayerCondition.Constricted => .88f + .12f * Mathf.Sin(now * 6f),
            PlayerCondition.Slowed => .85f + .15f * Mathf.Sin(now * 1.8f),
            PlayerCondition.Seized => .85f + .15f * Mathf.Sin(now * 15.7f),
            _ => 1f,
        };
        view.Frame.gameObject.SetActive(true);
        view.FrameImage.color = new Color(1f, 1f, 1f, (alpha * pulse) * FrameStrength(condition));
        // The frame itself moves for three of them: flames flicker upwards, the coils tighten, the drag rattles.
        var frameRect = view.FrameImage.rectTransform;
        switch (condition)
        {
            case PlayerCondition.Burning: frameRect.localScale = new Vector3(1f, 1f + .05f * Mathf.PerlinNoise(now * 5f, 3f), 1f); break;
            case PlayerCondition.Constricted: frameRect.localScale = Vector3.one * (1.05f - .04f * (.5f + .5f * Mathf.Sin(now * 6f))); break;
            case PlayerCondition.Dragged: frameRect.anchoredPosition = new Vector2(Mathf.Sin(now * 41f) * 5f, Mathf.Sin(now * 29f) * 2f); break;
            // Swung from side to side in the twins' grip.
            case PlayerCondition.Seized: frameRect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(now * 15.7f) * 1.2f); frameRect.localScale = Vector3.one * 1.04f; break;
        }
        foreach (var (label, home, phase) in view.Zs)
        {
            float t = Mathf.Repeat(now * .35f + phase, 1f);
            label.rectTransform.anchoredPosition = home + new Vector2(8f * Mathf.Sin(t * 6.28f), 46f * t);
            label.alpha = alpha * Mathf.Sin(t * Mathf.PI);
        }

        // Card: icon, title, time bar, effect lines.
        view.Card.gameObject.SetActive(true);
        float fraction = view.Timer.Fraction(now);
        int filled = Mathf.CeilToInt(fraction * SegmentCount);
        for (int i = 0; i < view.Segments.Count; i++)
            view.Segments[i].color = i < filled ? WithAlpha(look.Color, alpha) : new Color(look.Color.r * .3f, look.Color.g * .3f, look.Color.b * .3f, .55f * alpha);
        view.Title.alpha = alpha;
        float seconds = view.Timer.RemainingSeconds(now);
        // Tenths only change ten times a second: rebuild the string only then.
        int tenths = Mathf.CeilToInt(seconds * 10f);
        if (tenths != view.ShownTenths) { view.ShownTenths = tenths; view.Seconds.text = tenths > 0 ? (tenths / 10f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + (Localization.GameLanguage.Russian ? " с" : "s") : ""; }
        view.Seconds.alpha = alpha;
        foreach (var line in view.Lines) line.alpha = alpha * .9f;
        view.Icon.color = view.Accent.color = WithAlpha(look.Color, alpha);
        view.Backplate.color = new Color(.02f, .03f, .05f, .3f * alpha);
        HudStack.Place(view.Card, HudCorner.TopLeft, CardId(condition), 10 + order);
    }

    // Monster afflictions keep only a faint edge: the native red hurt flash and the health number must stay readable,
    // so players can see how much damage they just took. The card at the left still says what is going on.
    private static float FrameStrength(PlayerCondition condition) => condition switch
    {
        PlayerCondition.Bleeding or PlayerCondition.Burning or PlayerCondition.Venom => .14f,
        PlayerCondition.Electrified or PlayerCondition.Constricted or PlayerCondition.Petrified or
            PlayerCondition.Slowed or PlayerCondition.Dragged or PlayerCondition.Seized => .18f,
        _ => .45f,
    };

    private static Color WithAlpha(Color color, float alpha) { color.a = alpha; return color; }

    private static readonly Vector2 FrameOverhang = new(230f, 140f);

    private static bool Ensure(PlayerCondition condition, View view)
    {
        if (view.Frame != null && !view.Frame.HasCurrentOwner) { Object.Destroy(view.Frame.gameObject); view.Frame = null; }
        if (view.Card != null && !view.Card.HasCurrentOwner) { Object.Destroy(view.Card.gameObject); view.Card = null; }
        var look = Looks[condition];
        if (view.Frame == null)
        {
            var frame = NativeHudPanel.Create("IHM_ConditionFrame_" + condition, new Vector2(1920f, 1080f), Vector2.one * .5f, Vector2.zero, 0f);
            if (frame == null) return false;
            frame.GetComponent<Canvas>().sortingOrder = 30; // under the mod's panels (40), over the world
            var panel = frame.Panel;
            panel.anchorMin = Vector2.zero; panel.anchorMax = Vector2.one; panel.offsetMin = panel.offsetMax = Vector2.zero;
            panel.GetComponent<Image>().color = Color.clear;
            var imageObject = new GameObject("Edge", typeof(RectTransform), typeof(RawImage));
            imageObject.transform.SetParent(panel, false);
            var rect = (RectTransform)imageObject.transform;
            // Overhang the screen so only the outer part of the border shows: a much thinner edge.
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(-FrameOverhang.x, -FrameOverhang.y); rect.offsetMax = FrameOverhang;
            view.FrameImage = imageObject.GetComponent<RawImage>();
            view.FrameImage.texture = HudScreenArt.Frame(condition);
            view.FrameImage.raycastTarget = false;
            view.Zs.Clear();
            if (condition == PlayerCondition.Sedated)
                foreach (var (anchor, home, phase, size) in new[]
                         {
                             (new Vector2(1f, 1f), new Vector2(-140f, -150f), 0f, 46f), (new Vector2(1f, 0f), new Vector2(-150f, 220f), .4f, 38f),
                             (new Vector2(0f, 0f), new Vector2(130f, 150f), .7f, 34f),
                         })
                {
                    var z = frame.Label("Zzz", size, TextAlignmentOptions.Center);
                    z.text = "Z<size=75%>z<size=60%>z";
                    z.color = new Color(.78f, .72f, 1f);
                    var rt = z.rectTransform;
                    rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
                    rt.sizeDelta = new Vector2(160f, 80f);
                    view.Zs.Add((z, home, phase));
                }
            view.Frame = frame;
        }
        if (view.Card == null)
        {
            int lines = look.Lines.Length;
            float height = 62f + lines * 22f + 8f;
            var card = NativeHudPanel.Create("IHM_ConditionCard_" + condition, new Vector2(CardWidth, height), new Vector2(0f, 1f), Vector2.zero, .5f);
            if (card == null) return false;
            card.Panel.name = "Panel";
            view.Backplate = card.Panel.GetComponent<Image>();
            view.Accent = AddImage(card.Panel, "Accent", null, new Vector2(0f, 0f), new Vector2(3f, height), stretchHeight: true);
            view.Icon = AddImage(card.Panel, "Icon", HudScreenArt.Icon(condition), new Vector2(10f, -8f), new Vector2(44f, 44f));
            view.ShownTenths = -1;
            view.Title = card.Label("Title", HudStyle.Heading, TextAlignmentOptions.TopLeft);
            bool ru = Localization.GameLanguage.Russian;
            view.Title.text = ru ? look.TitleRu : look.Title;
            view.Title.color = look.Color;
            Place(view.Title, 62f, 4f, CardWidth - 70f, 32f);
            view.Seconds = card.Label("Seconds", HudStyle.Small, TextAlignmentOptions.TopLeft);
            view.Seconds.color = Color.white;
            Place(view.Seconds, 62f + SegmentCount * 15f + 4f, 34f, 60f, 22f);
            view.Segments.Clear();
            for (int i = 0; i < SegmentCount; i++)
                view.Segments.Add(AddImage(card.Panel, "Segment", null, new Vector2(62f + i * 15f, -40f), new Vector2(12f, 7f)));
            view.Lines.Clear();
            for (int i = 0; i < lines; i++)
            {
                var line = card.Label("Line", HudStyle.Small * .85f, TextAlignmentOptions.TopLeft);
                line.text = ru && look.LinesRu != null && i < look.LinesRu.Length ? look.LinesRu[i] : look.Lines[i];
                line.color = new Color(.9f, .92f, .95f);
                Place(line, 12f, 62f + i * 22f, CardWidth - 20f, 22f);
                view.Lines.Add(line);
            }
            view.Card = card;
        }
        return true;
    }

    private static Image AddImage(RectTransform parent, string name, Sprite sprite, Vector2 position, Vector2 size, bool stretchHeight = false)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        if (stretchHeight)
        {
            rt.anchorMin = new Vector2(0f, 0f); rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, .5f);
            rt.anchoredPosition = Vector2.zero; rt.sizeDelta = new Vector2(size.x, 0f);
        }
        else
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = position; rt.sizeDelta = size;
        }
        var image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.preserveAspect = sprite != null;
        image.raycastTarget = false;
        return image;
    }

    private static void Place(TextMeshProUGUI label, float x, float y, float width, float height)
    {
        var rt = label.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(width, height);
    }
}
