using System;
using System.Collections.Generic;
using System.Text;
using IncreaseHardMod.Hud;
using UnityEngine;
using C = IncreaseHardMod.Skills.SkillCatalog;

namespace IncreaseHardMod.Skills;

/// <summary>
/// The skill tree screen: opened with the skill tree key (K) or the Esc menu's SKILL TREE button during a run.
/// Mouse: click a perk to learn a level, click a page tab, refund or close at the bottom. Keys: 1-7 or Q / E for
/// pages, K or Esc to close. Viewing works anywhere; spending only where the host allows it (shop and truck).
/// While open, the cursor is free and the player's movement, aim and Esc menu are held back.
/// </summary>
internal sealed class SkillTreeScreen : MonoBehaviour
{
    private static SkillTreeScreen _instance;
    private static bool _openRequested;

    private static readonly SkillPage[] Pages = { SkillPage.Recon, SkillPage.Combat, SkillPage.Survival, SkillPage.Utility, SkillPage.Arsenal, SkillPage.Contracts, SkillPage.Courier, SkillPage.Roles };
    // " · BONUS +2/5 POWER (3 TO NEXT)": the page's main-stat bonuses from points spent on it (SectionBonusRules).
    private static string PageBonusText(SkillLoadout loadout, SkillPage page)
    {
        var stats = SectionBonusRules.Stats(page);
        if (stats.Length == 0 || !ModConfig.SkillPageBonuses.Value) return "";
        int spent = SkillRules.PageSpent(loadout, page);
        int next = SectionBonusRules.ToNext(page, spent);
        string parts = string.Join(Ru ? " и " : " & ", System.Array.ConvertAll(stats, st =>
            $"+{SectionBonusRules.Levels(st, spent)}/{SectionBonusRules.MaxLevel(st)} {SectionBonusRules.StatName(st, Ru).ToUpperInvariant()}"));
        string tail = next > 0 ? L($" ({next} TO NEXT)", $" (ЕЩЁ {next})") : L(" (MAX)", " (МАКС.)");
        return $" · {L("BONUS", "БОНУС")} {parts}{tail}";
    }

    private static readonly string[] PageNames = { "RECON", "COMBAT", "SURVIVAL", "UTILITY", "ARSENAL", "CONTRACTS", "COURIER", "ROLES" };
    private static readonly string[] PageNamesRu = { "РАЗВЕДКА", "БОЙ", "ВЫЖИВАНИЕ", "СНАРЯЖЕНИЕ", "АРСЕНАЛ", "КОНТРАКТЫ", "КУРЬЕР", "РОЛИ" };
    private static bool Ru => SkillText.Russian;
    private static string L(string en, string ru) => Ru ? ru : en;
    private static readonly string[] TabLabels = { "1", "2", "3", "4", "5", "6", "7", "8" }; // one per page: the Courier page (7) had no tab
    private static readonly Color[] Accents =
    {
        new(.35f, .9f, 1f), new(1f, .42f, .32f), new(.3f, 1f, .78f), new(.82f, .5f, 1f), new(1f, .84f, .3f), new(1f, .62f, .85f),
        new(.62f, 1f, .38f), // Courier: one accent per page, or page 7 threw IndexOutOfRange every frame
        new(1f, .3f, .45f),  // Roles
    };
    private static readonly Dictionary<string, string> GroupNames = new()
    {
        ["Map"] = "MAP", ["Ping"] = "PING", ["Flashlight"] = "FLASHLIGHT", ["Vision"] = "VISION", ["Damage"] = "DAMAGE", ["Guns"] = "GUN CHARGES",
        ["Tech"] = "TECH", ["Survival"] = "SURVIVAL", ["Gear"] = "GEAR", ["Support"] = "SUPPORT", ["Weapons"] = "WEAPONS", ["Status"] = "STATUS EFFECTS", ["Grenades"] = "GRENADES",
        ["Contracts"] = "EARNED FROM SPECIAL CONTRACTS", ["Instincts"] = "INSTINCTS · SHORT BUFFS FROM CONTRACTS",
        ["TradeOffs1"] = "TRADE-OFFS I · PICK ONE", ["TradeOffs2"] = "TRADE-OFFS II · PICK ONE", ["TradeOffs3"] = "TRADE-OFFS III · PICK ONE",
        ["RoleFighters"] = "ROLES · FIGHTERS", ["RoleSupport"] = "ROLES · SUPPORT", ["RoleSurvivors"] = "ROLES · SURVIVORS", ["RoleSpecialists"] = "ROLES · SPECIALISTS",
    };
    private static readonly Dictionary<string, string> GroupNamesRu = new()
    {
        ["Map"] = "КАРТА", ["Ping"] = "ПИНГ", ["Flashlight"] = "ФОНАРЬ", ["Vision"] = "ОБЗОР", ["Damage"] = "УРОН", ["Guns"] = "ЗАРЯДЫ ОРУЖИЯ",
        ["Tech"] = "ТЕХНИКА", ["Survival"] = "ВЫЖИВАНИЕ", ["Gear"] = "СНАРЯЖЕНИЕ", ["Support"] = "ПОДДЕРЖКА", ["Weapons"] = "ОРУЖИЕ", ["Status"] = "ЭФФЕКТЫ", ["Grenades"] = "ГРАНАТЫ",
        ["Contracts"] = "НАГРАДЫ ЗА ОСОБЫЕ КОНТРАКТЫ", ["Instincts"] = "ИНСТИНКТЫ · КОРОТКИЕ БАФФЫ ЗА КОНТРАКТЫ",
        ["TradeOffs1"] = "КОМПРОМИССЫ I · ОДИН НА ВЫБОР", ["TradeOffs2"] = "КОМПРОМИССЫ II · ОДИН НА ВЫБОР", ["TradeOffs3"] = "КОМПРОМИССЫ III · ОДИН НА ВЫБОР",
        ["RoleFighters"] = "РОЛИ · БОЙЦЫ", ["RoleSupport"] = "РОЛИ · ПОДДЕРЖКА", ["RoleSurvivors"] = "РОЛИ · ВЫЖИВАНИЕ", ["RoleSpecialists"] = "РОЛИ · СПЕЦИАЛИСТЫ",
    };

    // Russian plural: 1 очко, 2 очка, 5 очков.
    private static string Points(int n, bool upper = false)
    {
        string word;
        if (!Ru) word = n == 1 ? "point" : "points";
        else
        {
            int m10 = Math.Abs(n) % 10, m100 = Math.Abs(n) % 100;
            word = m10 == 1 && m100 != 11 ? "очко" : m10 >= 2 && m10 <= 4 && (m100 < 12 || m100 > 14) ? "очка" : "очков";
        }
        return upper ? word.ToUpperInvariant() : word;
    }

    private readonly HudTreeView _view = new("IHM Skill Tree");
    private bool _open;
    private int _page, _builtPage = -1;
    private float _refundArmedUntil, _tradeArmedUntil;
    private bool _hinted;
    private string _hintLevel;

    internal static bool IsOpen => _instance != null && _instance._open;

    /// <summary>Open from elsewhere (the Esc menu button). Applied on the next frame, after that menu has closed.</summary>
    internal static void Open() => _openRequested = true;

    private void Awake() => _instance = this;
    private void OnDestroy() { _view.Destroy(); if (_instance == this) _instance = null; }

    private static bool CanOpen()
    {
        if (!ModConfig.PlayerUpgradesEnabled.Value || SemiFunc.PlayerAvatarLocal() == null) return false;
        if (!SemiFunc.RunIsLevel() && !SemiFunc.RunIsShop() && !SemiFunc.RunIsLobby()) return false;
        if (ChatManager.instance != null && ChatManager.instance.chatActive) return false;
        return true;
    }

    private static bool MenuOpen => MenuManager.instance != null && MenuManager.instance.currentMenuPage != null;

    private void Update()
    {
        Hint();
        bool toggle = Input.GetKeyDown(ModConfig.SkillTreeKey.Value);
        if (!_open)
        {
            if ((_openRequested || toggle && !MenuOpen) && CanOpen()) SetOpen(true);
            _openRequested = false;
            return;
        }
        _openRequested = false;
        // Not closed by an open menu page: when opened from the Esc menu, that page is still closing for a moment,
        // and while the tree is open the pause menu is held back anyway.
        if (!CanOpen() || toggle || Input.GetKeyDown(KeyCode.Escape)) { SetOpen(false); return; }

        HoldPlayer();
        for (int i = 0; i < Pages.Length; i++)
            if (Input.GetKeyDown(KeyCode.Alpha1 + i)) _page = i;
        _page = Mathf.Clamp(_page, 0, Pages.Length - 1);
        if (Input.GetKeyDown(KeyCode.Q)) _page = (_page + Pages.Length - 1) % Pages.Length;
        if (Input.GetKeyDown(KeyCode.E)) _page = (_page + 1) % Pages.Length;

        _view.Tick(Input.mousePosition);
        if (Input.GetMouseButtonDown(0)) Click();
        if (Input.GetMouseButtonDown(1) && _view.HoveredNode == C.WideView) WideView.Toggle();
        Draw();
    }

    private void SetOpen(bool open)
    {
        _open = open;
        if (open)
        {
            _builtPage = -1;
            _view.Show();
            Draw();
        }
        else
        {
            _view.Hide();
            HoldEsc(); // the Esc that closed us must not also open the pause menu
        }
    }

    // Free cursor (the game's own menu cursor) and no walking, looking, grabbing or pause menu while open.
    private static void HoldPlayer()
    {
        SemiFunc.CursorUnlock(.1f);
        if (MenuCursor.instance != null) MenuCursor.instance.OverrideHide(); // the tree draws its own pointer on top
        if (InputManager.instance != null)
        {
            InputManager.instance.DisableMovement(.1f);
            InputManager.instance.DisableAiming(.1f);
        }
        if (PlayerController.instance != null) PlayerController.instance.InputDisable(.1f);
        HoldEsc();
    }

    private static void HoldEsc()
    {
        if (GameDirector.instance != null) GameDirector.instance.disableEscMenuTimer = Mathf.Max(GameDirector.instance.disableEscMenuTimer, .25f);
    }

    // ------------------------------------------------------------------ input

    private void Click()
    {
        if (_view.HoveredTab >= 0) { _page = _view.HoveredTab; return; }
        if (_view.HoveredButton == 0) { Refund(); return; }
        if (_view.HoveredButton == 1) { ResetTradeOffs(); return; }
        if (_view.HoveredButton == 2) { SetOpen(false); return; }
        var id = _view.HoveredNode;
        if (id == null) return;
        if (id == C.BeamColour && SkillEffects.LocalHas(C.BeamColour))
        {
            int next = (SkillEffects.BeamColourIndex(SemiFunc.PlayerAvatarLocal()) + 1) % SkillEffects.BeamColours.Length;
            SkillEffects.ChooseBeamColour(next);
            return;
        }
        // Wide View at max: a left click switches it too (right-click works at any learned level).
        if (id == C.WideView && SkillEffects.LocalLevel(id) >= C.Find(id).MaxLevel)
        {
            WideView.Toggle();
            return;
        }
        SkillStore.RequestBuy(id);
    }

    private void Refund()
    {
        if (Time.unscaledTime > _refundArmedUntil) { _refundArmedUntil = Time.unscaledTime + 3f; return; } // click again to confirm
        _refundArmedUntil = 0f;
        SkillStore.RequestRespec();
    }

    private void ResetTradeOffs()
    {
        if (Time.unscaledTime > _tradeArmedUntil) { _tradeArmedUntil = Time.unscaledTime + 3f; return; } // click again to confirm
        _tradeArmedUntil = 0f;
        SkillStore.RequestTradeOffReset();
    }

    // ------------------------------------------------------------------ drawing

    private void Draw()
    {
        var local = SemiFunc.PlayerAvatarLocal();
        var loadout = SkillStore.LoadoutOf(local != null ? local.steamID : null);
        var accent = Accents[_page];
        var page = Pages[_page];

        if (_builtPage != _page)
        {
            var items = new List<HudTreeItem>();
            foreach (var node in C.All)
                if (node.Page == page) items.Add(new HudTreeItem(node.Id, node.Requires.Length > 0 ? node.Requires[0] : null, node.Branch));
            var groups = Ru ? GroupNamesRu : GroupNames;
            _view.BuildPage(items, g => groups.TryGetValue(g, out var name) ? name : g.ToUpperInvariant(), accent);
            _builtPage = _page;
        }

        bool canSpend = SkillStore.SpendAllowedHere();
        string where = canSpend ? L("CLICK A PERK TO LEARN IT", "НАЖМИТЕ НА НАВЫК, ЧТОБЫ ИЗУЧИТЬ")
            : L("VIEW ONLY: SPEND POINTS IN THE SHOP OR TRUCK", "ТОЛЬКО ПРОСМОТР: ОЧКИ ТРАТЯТСЯ В МАГАЗИНЕ ИЛИ ГРУЗОВИКЕ");
        _view.SetHeader(L("SKILL TREE", "ДЕРЕВО НАВЫКОВ"), $"{L("PAGE", "СТРАНИЦА")} {_page + 1}/{Pages.Length} · {(Ru ? PageNamesRu : PageNames)[_page]}{PageBonusText(loadout, page)}   ·   {where}",
            $"{loadout.Available} {Points(loadout.Available, true)}  <size=70%><color=#BBBBBB>({L("EARNED", "ПОЛУЧЕНО")} {loadout.Earned})</color></size>");
        _view.SetTabs(TabLabels, _page, accent);

        float pulse = .75f + .25f * Mathf.Sin(Time.unscaledTime * 5f);
        foreach (var node in C.All)
        {
            if (node.Page != page) continue;
            int level = loadout.Level(node.Id);
            var block = SkillRules.CanBuy(loadout, node.Id);
            bool locked = block is BuyBlock.MissingPrerequisite or BuyBlock.GateNotMet or BuyBlock.NeedLowerTier or BuyBlock.TierTaken or BuyBlock.RoleTaken,
                maxed = level >= node.MaxLevel, affordable = block == BuyBlock.None;
            bool hover = _view.HoveredNode == node.Id;
            string value = node.Id == C.BeamColour && level > 0 ? SkillEffects.BeamColourNames[SkillEffects.BeamColourIndex(local)].ToUpperInvariant()
                : $"[{level}/{node.MaxLevel}]";
            bool wideOff = node.Id == C.WideView && level > 0 && !WideView.Enabled;
            if (wideOff) value += L(" OFF", " ВЫКЛ");
            // A trade-off still behind its page gate shows how far along the page is.
            if (node.Tier > 0 && level == 0 && block == BuyBlock.GateNotMet)
                value = $"{SkillRules.PageSpent(loadout, node.Page)}/{TradeOffRules.Gate(node.Page, node.Tier)}";
            // A role waiting on a run level shows the level it needs.
            if (node.Role && block == BuyBlock.NeedMapLevel)
                value = $"[{level}/{node.MaxLevel}] {L("LV", "УР.")} {RoleRules.MapLevelFor(level + 1)}";
            var look = new HudTreeLook { Name = SkillText.Name(node), Value = value, Linked = level > 0 };
            if (maxed) { look.Edge = accent; look.Fill = accent * new Color(.38f, .38f, .38f, .95f); look.Text = Color.white; look.ValueColour = HudStyle.Title; }
            else if (level > 0) { look.Edge = accent; look.Fill = accent * new Color(.2f, .2f, .2f, .95f); look.Text = Color.white; look.ValueColour = Color.white; }
            else if (locked) { look.Edge = new Color(.35f, .35f, .35f, .9f); look.Fill = new Color(.05f, .05f, .05f, .95f); look.Text = new Color(.5f, .5f, .5f); look.ValueColour = look.Text; }
            else { look.Edge = accent * new Color(.7f, .7f, .7f, 1f); look.Fill = new Color(.06f, .06f, .07f, .95f); look.Text = new Color(.85f, .85f, .85f); look.ValueColour = look.Text; }
            if (wideOff) look.ValueColour = new Color(.6f, .6f, .6f);
            if (affordable && canSpend && !maxed) look.Edge = Color.Lerp(look.Edge, Color.white, .35f * pulse);
            if (hover) { look.Edge = Color.white; look.Fill = Color.Lerp(look.Fill, accent, .25f); }
            _view.SetNode(node.Id, look);
        }

        _view.SetTooltip(Tooltip(loadout, canSpend));
        bool armed = Time.unscaledTime < _refundArmedUntil, tradeArmed = Time.unscaledTime < _tradeArmedUntil;
        int fee = Mathf.Max(0, ModConfig.SkillRespecCost.Value), tradeFee = Mathf.Max(0, ModConfig.SkillTradeOffResetCost.Value);
        _view.SetButtons(new[]
            {
                armed ? L("CLICK AGAIN TO REFUND", "НАЖМИТЕ ЕЩЁ РАЗ ДЛЯ СБРОСА") : fee > 0 ? $"{L("REFUND ALL", "СБРОСИТЬ ВСЁ")} (${fee}K)" : L("REFUND ALL", "СБРОСИТЬ ВСЁ"),
                tradeArmed ? L("CLICK AGAIN TO RESET", "НАЖМИТЕ ЕЩЁ РАЗ ДЛЯ СБРОСА") : tradeFee > 0 ? $"{L("RESET TRADE-OFFS & ROLE", "СБРОСИТЬ КОМПРОМИССЫ И РОЛЬ")} (${tradeFee}K)" : L("RESET TRADE-OFFS & ROLE", "СБРОСИТЬ КОМПРОМИССЫ И РОЛЬ"),
                L("CLOSE  [K]", "ЗАКРЫТЬ  [K]"),
            },
            new[] { armed ? HudStyle.Bad : HudStyle.Caution, tradeArmed ? HudStyle.Bad : HudStyle.Caution, new Color(.8f, .8f, .8f) });
    }

    private string Tooltip(SkillLoadout loadout, bool canSpend)
    {
        var node = C.Find(_view.HoveredNode);
        if (node == null)
            return Ru
                ? "<color=#BBBBBB>Наведите на навык, чтобы узнать, что он делает. Очки дают «Очко навыка» в магазине и выполненные задания. " +
                  "1-7 / Q / E меняют страницу.</color>"
                : "<color=#BBBBBB>Hover a perk to see what it does. Points come from the shop's Skill Point and from finished quests. " +
                  "1-7 / Q / E change page.</color>";
        int level = loadout.Level(node.Id);
        var text = new StringBuilder();
        text.Append("<color=#FFD966>").Append(SkillText.Name(node).ToUpperInvariant()).Append("</color>  [").Append(level).Append('/').Append(node.MaxLevel).Append("]   ");
        text.Append(SkillText.Describe(node.Id)).Append('\n');
        if (node.QuestOnly) text.Append(L("<color=#BBBBBB>Not for points: each finished special contract gives one level",
            "<color=#BBBBBB>Не за очки: каждый выполненный особый контракт даёт один уровень"));
        else if (node.Role) AppendRoleNeeds(text, loadout, node, level);
        else if (node.Tier > 0 && SkillText.Russian)
            text.Append("<color=#BBBBBB>Компромисс, уровень ").Append(node.Tier).Append(": ").Append(node.Cost).Append(' ').Append(Points(node.Cost))
                .Append(", один выбор на уровень. Нужно ").Append(TradeOffRules.Gate(node.Page, node.Tier)).Append(" очков в навыках страницы")
                .Append(node.Tier > 1 ? " и выбор уровня " + (node.Tier - 1) : "");
        else if (node.Tier > 0)
            text.Append("<color=#BBBBBB>Trade-off tier ").Append(node.Tier).Append(": ").Append(node.Cost).Append(node.Cost == 1 ? " point" : " points")
                .Append(", one pick per tier. Needs ").Append(TradeOffRules.Gate(node.Page, node.Tier)).Append(" points in this page's perks")
                .Append(node.Tier > 1 ? " and a tier " + (node.Tier - 1) + " pick" : "");
        else text.Append(L("<color=#BBBBBB>Cost: ", "<color=#BBBBBB>Цена: ")).Append(node.Cost).Append(' ').Append(Points(node.Cost))
            .Append(node.MaxLevel > 1 ? L(" per level", " за уровень") : "");
        foreach (var need in node.Requires)
        {
            var required = C.Find(need);
            text.Append(L("   ·   Needs: ", "   ·   Нужно: ")).Append(required != null ? SkillText.Name(required) : need);
        }
        text.Append("</color>   ");
        if (node.Id == C.WideView && level > 0)
            text.Append(WideView.Enabled ? L("<color=#80E6FF>On: right-click to turn off</color>   ", "<color=#80E6FF>Включено: правый клик выключает</color>   ")
                : L("<color=#BBBBBB>Off: right-click to turn on</color>   ", "<color=#BBBBBB>Выключено: правый клик включает</color>   "));
        string state = SkillRules.CanBuy(loadout, node.Id) switch
        {
            BuyBlock.None => canSpend ? L("<color=#80FF80>Click to learn</color>", "<color=#80FF80>Нажмите, чтобы изучить</color>")
                : L("<color=#FFCC4D>Learn it in the shop or truck</color>", "<color=#FFCC4D>Изучается в магазине или грузовике</color>"),
            BuyBlock.Maxed => node.Id == C.BeamColour ? L("<color=#80E6FF>Click to change colour</color>", "<color=#80E6FF>Нажмите, чтобы сменить цвет</color>")
                : node.Id == C.WideView ? L("<color=#FFD966>Maxed: click to switch</color>", "<color=#FFD966>Максимум: нажмите, чтобы переключить</color>")
                : L("<color=#FFD966>Maxed</color>", "<color=#FFD966>Максимум</color>"),
            BuyBlock.MissingPrerequisite => L("<color=#FF7373>Locked: learn the perk before it first</color>", "<color=#FF7373>Закрыто: сначала изучите предыдущий навык</color>"),
            BuyBlock.NotEnoughPoints => L("<color=#FF7373>Not enough points</color>", "<color=#FF7373>Не хватает очков</color>"),
            BuyBlock.QuestOnly => L("<color=#FF9ED8>Finish a special CONTRACT quest to earn a level</color>", "<color=#FF9ED8>Выполните особый КОНТРАКТ, чтобы получить уровень</color>"),
            BuyBlock.GateNotMet when node.Role => L("<color=#FF7373>Locked: not enough points on the pages this role builds on</color>",
                "<color=#FF7373>Закрыто: мало очков на страницах, на которых строится роль</color>"),
            BuyBlock.GateNotMet => L($"<color=#FF7373>Locked: {SkillRules.PageSpent(loadout, node.Page)}/{TradeOffRules.Gate(node.Page, node.Tier)} points in this page</color>",
                $"<color=#FF7373>Закрыто: {SkillRules.PageSpent(loadout, node.Page)}/{TradeOffRules.Gate(node.Page, node.Tier)} очков на этой странице</color>"),
            BuyBlock.NeedLowerTier => L("<color=#FF7373>Locked: pick a trade-off from the tier below first</color>", "<color=#FF7373>Закрыто: сначала выберите компромисс уровнем ниже</color>"),
            BuyBlock.RoleTaken => L("<color=#FFCC4D>You already hold a role: roles don't mix. RESET TRADE-OFFS & ROLE to swap</color>",
                "<color=#FFCC4D>Роль уже выбрана, роли не сочетаются. СБРОСИТЬ КОМПРОМИССЫ И РОЛЬ, чтобы поменять</color>"),
            BuyBlock.NeedMapLevel => L($"<color=#FF7373>Locked: level {level + 1} opens after {RoleRules.MapLevelFor(level + 1)} levels completed (now {Mathf.Max(0, loadout.RunLevel)})</color>",
                $"<color=#FF7373>Закрыто: уровень {level + 1} откроется после {RoleRules.MapLevelFor(level + 1)} пройденных уровней (сейчас {Mathf.Max(0, loadout.RunLevel)})</color>"),
            BuyBlock.TierTaken => L("<color=#FFCC4D>You hold another trade-off on this tier: RESET TRADE-OFFS to swap</color>",
                "<color=#FFCC4D>На этом уровне уже выбран другой компромисс: СБРОСИТЬ КОМПРОМИССЫ, чтобы поменять</color>"),
            _ => "",
        };
        return text.Append(state).ToString();
    }

    // "Role: 6 points a level, one role only. Needs 25/25 Combat; next level after 20 levels completed."
    private static void AppendRoleNeeds(StringBuilder text, SkillLoadout loadout, SkillNode node, int level)
    {
        var role = RoleRules.Find(node.Id);
        text.Append(L("<color=#BBBBBB>Role: ", "<color=#BBBBBB>Роль: ")).Append(node.Cost).Append(' ').Append(Points(node.Cost))
            .Append(L(" per level, one role per player. Needs ", " за уровень, одна роль на игрока. Нужно "));
        if (role != null)
            for (int i = 0; i < role.Needs.Length; i++)
            {
                var (page, points) = role.Needs[i];
                int spent = SkillRules.PageSpent(loadout, page);
                if (i > 0) text.Append(", ");
                text.Append(spent >= points ? "<color=#80FF80>" : "<color=#FF7373>").Append(System.Math.Min(spent, points)).Append('/').Append(points)
                    .Append(' ').Append(SkillText.PageName(page)).Append("</color><color=#BBBBBB>");
            }
        if (level < node.MaxLevel)
            text.Append(L("; level ", "; уровень ")).Append(level + 1).Append(L(" after ", " после ")).Append(RoleRules.MapLevelFor(level + 1))
                .Append(L(" levels completed", " пройденных уровней"));
        if (role == null) return;
        // The numbers of the level held and of the next one, then the team make-up.
        string mine = SkillRules.HeldRole(loadout);
        int holders = Roles.HoldersOf(node.Id) + (mine == node.Id ? 0 : 1);
        float scale = RoleRules.UpScale(holders);
        text.Append("</color>\n");
        if (level > 0) text.Append("<color=#80FF80>").Append(L("Now", "Сейчас")).Append($" ({level}): ").Append(SkillText.RoleUpsides(role, level, scale)).Append("</color>   ");
        if (level < node.MaxLevel) text.Append("<color=#FFD966>").Append(L("Level", "Уровень")).Append($" {level + 1}: ").Append(SkillText.RoleUpsides(role, level + 1, scale)).Append("</color>   ");
        text.Append("<color=#FF8C8C>").Append(L("Always: ", "Всегда: ")).Append(SkillText.RoleDownsides(role)).Append("</color>");
        if (node.Id == C.Beastmaster)
        {
            int bite = System.Math.Max(level, Courier.CourierRules.BiteRoleLevel);
            text.Append("\n<color=").Append(level >= Courier.CourierRules.BiteRoleLevel ? "#80FF80>" : "#BBBBBB>")
                .Append(L($"Attack (level {Courier.CourierRules.BiteRoleLevel}+, [{ModConfig.CourierAttackKey.Value}] or the courier menu): the courier goes for the monster you aim at, {Courier.CourierRules.BiteDamage(bite)} damage a bite",
                    $"Атака (с {Courier.CourierRules.BiteRoleLevel} уровня, [{ModConfig.CourierAttackKey.Value}] или меню курьера): курьер бросается на монстра под прицелом, {Courier.CourierRules.BiteDamage(bite)} урона за укус"))
                .Append(level < 5 ? L("; level 5: 35 and a short stun", "; на 5 уровне 35 и короткое оглушение") : L(" and a short stun", " и короткое оглушение")).Append("</color>");
        }
        if (role.Aura.Length > 0)
            text.Append("\n<color=#80E6FF>").Append(L("Aura at level ", "Аура на уровне ")).Append(System.Math.Max(1, level)).Append(": ")
                .Append(SkillText.RoleAura(role, System.Math.Max(1, level) / (float)RoleRules.MaxLevel)).Append("</color>");
        var (dealt, taken) = RoleRules.TeamBonus(Roles.DistinctRoles);
        text.Append("\n<color=#BBBBBB>").Append(L($"Team: {Roles.DistinctRoles} different role(s) in the game, role holders deal {SkillText.FxLine(Fx.DamageDealt, dealt, 0f)}, take {SkillText.FxLine(Fx.DamageTaken, taken, 0f)} (+3% / -3% per extra role, up to 4)",
            $"Команда: ролей в игре — {Roles.DistinctRoles}; у всех с ролью {SkillText.FxLine(Fx.DamageDealt, dealt, 0f)} и {SkillText.FxLine(Fx.DamageTaken, taken, 0f)} (по 3% за каждую следующую роль, до 4)"));
        if (holders > 1) text.Append(L(". Another player holds this role: upsides 30% weaker for both", ". Эту роль уже взял другой игрок: плюсы у обоих на 30% слабее"));
    }

    // In the shop or truck with points to spend: say once per visit how to open the tree.
    private void Hint()
    {
        if (!ModConfig.PlayerUpgradesEnabled.Value || _open) return;
        string key = null;
        try { if (SemiFunc.RunIsShop() || SemiFunc.RunIsLobby()) key = RunManager.instance != null && RunManager.instance.levelCurrent != null ? RunManager.instance.levelCurrent.name + RunManager.instance.levelsCompleted : null; }
        catch { }
        if (key != _hintLevel) { _hintLevel = key; _hinted = false; }
        if (key == null || _hinted || !SkillStore.Ready || !LevelInfoHud_Ready()) return;
        var local = SemiFunc.PlayerAvatarLocal();
        int points = local != null ? SkillStore.LoadoutOf(local.steamID).Available : 0;
        _hinted = true;
        if (points > 0)
            HudNotify.Toast(Ru ? $"Можно потратить {points} {Points(points)} навыков: нажмите {ModConfig.SkillTreeKey.Value}"
                : $"{points} skill point{(points == 1 ? "" : "s")} to spend: press {ModConfig.SkillTreeKey.Value}", HudStyle.Good, 5f, "skills.hint");
    }

    private static bool LevelInfoHud_Ready() => Patches.Effects.LevelInfoHud.GameplayReady;
}
