using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// "Build your loadout": the character's own cards and the colorless ones on the left, the deck being built on the right.
/// It only changes a <see cref="LoadoutDraft"/>, which holds the rules. Relics and potions will be further tabs beside
/// Cards. Of the opponent it shows their character and nothing else.
/// </summary>
internal sealed class DeckBuilder
{
    private const float GridLeft = 322, GridTop = 108, GridWidth = 1154, GridHeight = 956, TabLeft = 330;
    private const int Columns = 5;
    private const float CellWidth = 206, CellHeight = 340, ColumnPitch = 227, RowPitch = 348, GridInsetX = 12, GridInsetY = 8;
    private const float CardTop = 14, PanelLeft = 1492;
    private static readonly float CardScale = CellWidth / NCard.defaultSize.X;

    private sealed class Cell
    {
        public required CardModel Model;
        public required Control Root;
        public required Control Slot;
        public required Button Button;
        public required Label Pill;
        public required Panel PillBack;
        public NCard? Card;
        public string Search = "";
    }

    private sealed record DeckRow(LoadoutCard Card, Button Upgrade, Button Remove);

    public Control Root { get; } = GameUi.Full();
    private readonly CharacterModel _character;
    private readonly LoadoutDraft _draft;
    private CustomDuelRules _rules;
    private CharacterModel? _opponent;

    private readonly List<Cell> _cells = new();
    private List<Cell> _shown = new();
    private readonly ScrollContainer _scroll;
    private readonly Control _content = new() { MouseFilter = Control.MouseFilterEnum.Pass };

    private readonly LineEdit _search;
    private readonly HashSet<bool> _poolFilter = new(); // true: colorless
    private readonly HashSet<CardType> _typeFilter = new();
    private readonly HashSet<CardRarity> _rarityFilter = new();
    private readonly HashSet<string> _costFilter = new();
    private readonly List<Button> _filters = new();

    private readonly Label _against, _againstName, _tabCount, _count, _upgradeCount;
    private readonly ColorRect _fill, _mark;
    private readonly VBoxContainer _warnings = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly VBoxContainer _rowList = new();
    private readonly ScrollContainer _deckScroll;
    private readonly Label _atLeast;
    private readonly List<DeckRow> _rows = new();
    private readonly Button _reset;
    private Control? _tipOwner;
    private NHoverTipSet? _tip;

    public DeckBuilder(Node layer, CharacterModel character, LoadoutDraft draft, CustomDuelRules rules, Action back)
    {
        _character = character;
        _draft = draft;
        _rules = rules;
        Root.MouseFilter = Control.MouseFilterEnum.Stop;
        layer.AddChild(Root);
        GameUi.DropFocus();
        AddBackground();

        GameUi.OnScreen(Root, GameUi.Text(character.Title.GetFormattedText(), 27, bold: true, color: GameUi.Gold, centered: false), 34, 22, 290, 34);
        _against = GameUi.OnScreen(Root, GameUi.Text("against", GameUi.SmallSize, color: GameUi.Quiet, centered: false), 34, 58, 80, 30);
        _againstName = GameUi.OnScreen(Root, GameUi.Text("", GameUi.SmallSize, color: GameUi.Rival, centered: false), 114, 58, 210, 30);
        _against.Visible = false;

        var tab = GameUi.RoundBox(new Color("2B4453"), 12);
        tab.AddThemeStyleboxOverride("panel", Style(new Color("2B4453"), GameUi.Gold, 4, 12));
        GameUi.OnScreen(Root, tab, TabLeft, 24, 300, 72);
        GameUi.OnScreen(Root, GameUi.Text("Cards", GameUi.ButtonSize, bold: true, color: GameUi.Gold, centered: false), TabLeft + 66, 40, 100, 40);
        _tabCount = GameUi.OnScreen(Root, GameUi.Text("", GameUi.BodySize, bold: true, centered: false), TabLeft + 162, 43, 130, 36);

        GameUi.OnScreen(Root, GameUi.Backed(), 18, 108, 294, 614);
        _search = GameUi.Field("", "Search", _ => Filter());
        _search.FocusMode = Control.FocusModeEnum.Click; // a controller cannot type, so its directions pass the field by
        GameUi.OnScreen(Root, _search, 34, 124, 262, 54);
        AddFilters();

        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        _scroll.AddChild(_content);
        GameUi.OnScreen(Root, _scroll, GridLeft, GridTop, GridWidth, GridHeight);
        _scroll.GetVScrollBar().ValueChanged += _ => GameUi.Press(ShowCardsInView);
        foreach (var model in GameLoadouts.Cards(character, draft.Pool)) _cells.Add(AddCell(model));

        GameUi.AddBackRibbon(Root, back);
        var kept = GameUi.Text("Back to the lobby.\nYour loadout is kept.", GameUi.SmallSize, color: GameUi.Quiet, centered: false);
        GameUi.OnScreen(Root, kept, 34, 846, 280, 60);

        GameUi.OnScreen(Root, GameUi.Stone(), PanelLeft, 24, 400, 1032);
        GameUi.OnScreen(Root, GameUi.Text("Your deck", GameUi.TitleSize, bold: true, color: GameUi.Gold), PanelLeft, 52, 400, 46);
        _count = GameUi.OnScreen(Root, GameUi.Text("", 32, bold: true, centered: false), PanelLeft + 34, 104, 180, 42);
        _atLeast = GameUi.OnScreen(Root, GameUi.Text("", GameUi.SmallSize, color: GameUi.Quiet, centered: false), PanelLeft + 200, 114, 166, 28);
        _atLeast.HorizontalAlignment = HorizontalAlignment.Right;
        GameUi.OnScreen(Root, GameUi.RoundBox(new Color("0C161D"), 8), PanelLeft + 34, 152, 332, 16);
        _fill = GameUi.OnScreen(Root, GameUi.Box(GameUi.Gold), PanelLeft + 36, 154, 0, 12);
        _mark = GameUi.OnScreen(Root, GameUi.Box(GameUi.Cream), PanelLeft + 36, 148, 4, 24);
        GameUi.OnScreen(Root, GameUi.Text("Upgraded cards", GameUi.SmallSize, centered: false), PanelLeft + 34, 180, 220, 30);
        _upgradeCount = GameUi.OnScreen(Root, GameUi.Text("", GameUi.SmallSize, bold: true, centered: false), PanelLeft + 266, 180, 100, 30);
        _upgradeCount.HorizontalAlignment = HorizontalAlignment.Right;

        var list = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        list.AddThemeConstantOverride("separation", 8);
        _warnings.AddThemeConstantOverride("separation", 8);
        _rowList.AddThemeConstantOverride("separation", 0);
        list.AddChild(_warnings);
        list.AddChild(_rowList);
        // The warnings scroll with the rows, so that any number of them leaves the rows usable.
        _deckScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        _deckScroll.AddChild(list);
        GameUi.OnScreen(Root, _deckScroll, PanelLeft + 26, 220, 354, 720);

        _reset = GameUi.TealButton("Reset to starter", () => { _draft.Reset(); Refresh(); });
        _reset.AddThemeFontSizeOverride("font_size", GameUi.BodySize);
        GameUi.OnScreen(Root, _reset, PanelLeft + 80, 976, 240, 54);

        Refresh();
        Filter();
        if (GameUi.UsingController) Callable.From(FocusFirst).CallDeferred();
    }

    /// <summary>Every frame: the host may change a limit, and the opponent may arrive or pick someone else.</summary>
    public void Show(CustomDuelRules rules, CharacterModel? opponent)
    {
        if (opponent?.Id != _opponent?.Id)
        {
            _opponent = opponent;
            _against.Visible = opponent != null;
            _againstName.Text = opponent?.Title.GetFormattedText() ?? "";
        }
        if (rules == _rules) return;
        _rules = rules;
        Refresh();
    }

    public void FocusForPad()
    {
        var focused = Root.GetViewport().GuiGetFocusOwner();
        if (focused == null || !Root.IsAncestorOf(focused)) FocusFirst();
    }

    private void FocusFirst()
    {
        if (!GodotObject.IsInstanceValid(Root)) return;
        if (_shown.Count > 0) _shown[0].Button.GrabFocus();
        else _reset.GrabFocus();
    }

    public void Close()
    {
        ClearTip();
        if (!GodotObject.IsInstanceValid(Root)) return;
        foreach (var cell in _cells) Release(cell); // cards are pooled: hand them back before the screen goes
        Root.QueueFree();
    }

    // ---------------------------------------------------------------- the grid

    private Cell AddCell(CardModel model)
    {
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Pass, Size = new Vector2(CellWidth, CellHeight) };
        var slot = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        root.AddChild(slot);
        var pillBack = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        GameUi.Place(root, pillBack, 43, 306, 120, 34);
        var pill = GameUi.Text("", 21, bold: true);
        pill.VerticalAlignment = VerticalAlignment.Center;
        GameUi.Place(root, pill, 43, 305, 120, 34);
        var button = Clear(new Button(), GameUi.Gold);
        button.MouseFilter = Control.MouseFilterEnum.Pass; // the wheel goes on to the scroll
        GameUi.Place(root, button, 0, CardTop - 2, CellWidth, 296);
        var cell = new Cell
        {
            Model = model, Root = root, Slot = slot, Button = button, Pill = pill, PillBack = pillBack,
            Search = model.Title + " " + model.GetDescriptionForPile(PileType.None).StripBbCode(),
        };
        button.Pressed += () => GameUi.Press(() => Change(() => _draft.Add(model.Id.Entry, _rules)));
        button.FocusEntered += () => GameUi.Press(() => Tip(cell));
        button.MouseEntered += () => GameUi.Press(() => Tip(cell));
        button.FocusExited += () => GameUi.Press(() => ClearTip(cell.Button));
        button.MouseExited += () => GameUi.Press(() => ClearTip(cell.Button));
        _content.AddChild(root);
        return cell;
    }

    private void Filter()
    {
        var text = _search.Text.Trim();
        _shown = _cells.Where(c =>
            (text.Length == 0 || c.Search.Contains(text, StringComparison.CurrentCultureIgnoreCase))
            && (_poolFilter.Count == 0 || _poolFilter.Contains(c.Model.Pool.Id != _character.CardPool.Id))
            && (_typeFilter.Count == 0 || _typeFilter.Contains(c.Model.Type))
            && (_rarityFilter.Count == 0 || _rarityFilter.Contains(c.Model.Rarity))
            && (_costFilter.Count == 0 || _costFilter.Contains(CostGroup(c.Model)))).ToList();
        ClearTip();
        foreach (var cell in _cells) cell.Root.Visible = false;
        for (int i = 0; i < _shown.Count; i++)
        {
            _shown[i].Root.Position = new Vector2(GridInsetX + i % Columns * ColumnPitch, GridInsetY + i / Columns * RowPitch);
            _shown[i].Root.Visible = true;
        }
        _content.CustomMinimumSize = new Vector2(GridWidth - 16, GridInsetY + (_shown.Count + Columns - 1) / Columns * RowPitch);
        _scroll.ScrollVertical = 0;
        ShowCardsInView();
        LinkFocus();
    }

    private static string CostGroup(CardModel c) =>
        c.EnergyCost.CostsX ? "X" : c.EnergyCost.Canonical >= 3 ? "3+" : Math.Max(0, c.EnergyCost.Canonical).ToString();

    /// <summary>A card node is heavy, so only the rows on screen, and one beyond each edge, have one.</summary>
    private void ShowCardsInView()
    {
        float top = _scroll.ScrollVertical - RowPitch, bottom = _scroll.ScrollVertical + GridHeight + RowPitch;
        var near = _shown.Where((_, i) => i / Columns * RowPitch is var y && y + RowPitch > top && y < bottom).ToHashSet();
        foreach (var cell in _cells.Where(c => c.Card != null && !near.Contains(c))) Release(cell);
        foreach (var cell in near.Where(c => c.Card == null))
        {
            if (NCard.Create(cell.Model) is not { } card) continue;
            cell.Card = card;
            card.Scale = Vector2.One * CardScale;
            card.Position = new Vector2(CellWidth / 2, CardTop + NCard.defaultSize.Y * CardScale / 2); // a card sits on its middle
            cell.Slot.AddChild(card);
            card.UpdateVisuals(PileType.None, CardPreviewMode.Normal);
            Shade(cell);
        }
    }

    private static void Release(Cell cell)
    {
        if (cell.Card is not { } card) return;
        cell.Card = null;
        card.Scale = Vector2.One;
        card.Modulate = Colors.White; // the pool hands this node to the game next
        card.QueueFreeSafely();
    }

    private void Shade(Cell cell)
    {
        var id = cell.Model.Id.Entry;
        int have = _draft.Copies(id), allowed = _draft.Pool.CopyLimit(id, _rules);
        bool full = have >= allowed;
        cell.Pill.Text = OfLimit(have, allowed);
        cell.Pill.AddThemeColorOverride("font_color", full ? new Color("182833") : have > 0 ? GameUi.Cream : GameUi.Quiet);
        cell.Pill.AddThemeColorOverride("font_shadow_color", full ? Colors.Transparent : new Color(0, 0, 0, 0.85f));
        cell.PillBack.AddThemeStyleboxOverride("panel", Style(full ? GameUi.Gold : new Color("0C161D"),
            full ? new Color("8A6A1E") : have > 0 ? GameUi.Gold : new Color("41616F"), 3, 17));
        if (cell.Card != null) cell.Card.Modulate = full ? new Color(0.42f, 0.42f, 0.42f) : Colors.White;
    }

    private void Tip(Cell cell)
    {
        ClearTip();
        var tips = cell.Model.HoverTips.ToList();
        if (tips.Count == 0) return;
        int column = _shown.IndexOf(cell) % Columns;
        var set = NHoverTipSet.CreateAndShow(cell.Button, tips, column < 3 ? HoverTipAlignment.Right : HoverTipAlignment.Left);
        if (set == null) return;
        _tipOwner = cell.Button;
        _tip = set;
        set.Reparent(Root); // the game puts tips under its own screens, which this one covers
    }

    private void ClearTip(Control? of = null)
    {
        if (_tipOwner == null || of != null && of != _tipOwner) return;
        if (GodotObject.IsInstanceValid(_tipOwner)) NHoverTipSet.Remove(_tipOwner);
        if (_tip != null && GodotObject.IsInstanceValid(_tip)) _tip.QueueFree();
        _tipOwner = null;
        _tip = null;
    }

    // ---------------------------------------------------------------- the deck

    private void Change(Action change)
    {
        SfxCmd.Play("event:/sfx/ui/clicks/ui_click");
        change();
        Refresh();
    }

    private void Refresh()
    {
        foreach (var cell in _cells) Shade(cell);
        var problems = _draft.Problems(_rules, GameLoadouts.CardName);
        int count = _draft.Cards.Count;
        _tabCount.Text = $"{count} / {_rules.MaxDeck}";
        _tabCount.AddThemeColorOverride("font_color", problems.Count > 0 ? new Color("FF8069") : GameUi.Cream);
        bool wrongSize = count < _rules.MinDeck || count > _rules.MaxDeck;
        _count.Text = $"{count} / {_rules.MaxDeck}";
        _count.AddThemeColorOverride("font_color", wrongSize ? GameUi.Rival : GameUi.Cream);
        _atLeast.Text = $"at least {_rules.MinDeck}";
        _fill.Color = wrongSize ? GameUi.Rival : GameUi.Gold;
        _fill.OffsetRight = _fill.OffsetLeft + 328 * Math.Min(1f, (float)count / _rules.MaxDeck);
        _mark.Visible = _rules.MinDeck < _rules.MaxDeck;
        _mark.OffsetLeft = PanelLeft + 36 + 328f * _rules.MinDeck / _rules.MaxDeck - 960;
        _mark.OffsetRight = _mark.OffsetLeft + 4;
        _upgradeCount.Text = OfLimit(_draft.Upgrades, _rules.MaxUpgrades);
        _upgradeCount.AddThemeColorOverride("font_color", _draft.Upgrades > _rules.MaxUpgrades ? GameUi.Rival : new Color("8CF04A"));
        ShowWarnings(problems);
        ShowRows();
        LinkFocus();
    }

    private void ShowWarnings(IReadOnlyList<string> problems)
    {
        foreach (var old in _warnings.GetChildren()) { _warnings.RemoveChild(old); old.QueueFree(); }
        foreach (var problem in problems)
        {
            var box = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            var style = Style(new Color("5A1212"), GameUi.Rival, 3, 8);
            style.ContentMarginLeft = style.ContentMarginRight = 14;
            style.ContentMarginTop = style.ContentMarginBottom = 8;
            box.AddThemeStyleboxOverride("panel", style);
            var text = GameUi.Problem(GameUi.SmallSize, 310);
            text.Text = GameUi.ProblemMarkup(problem);
            box.AddChild(text);
            // A controller reaches each box from the rows, which scrolls it into view.
            box.FocusMode = Control.FocusModeEnum.All;
            var lit = (StyleBoxFlat)style.Duplicate();
            lit.BorderColor = GameUi.Cream;
            box.FocusEntered += () => box.AddThemeStyleboxOverride("panel", lit);
            box.FocusExited += () => box.AddThemeStyleboxOverride("panel", style);
            _warnings.AddChild(box);
        }
    }

    private void ShowRows()
    {
        var focused = Root.IsInsideTree() ? Root.GetViewport().GuiGetFocusOwner() : null;
        int was = _rows.FindIndex(r => r.Upgrade == focused || r.Remove == focused);
        var wasCard = was >= 0 ? _rows[was].Card : null;
        bool wasUpgrade = was >= 0 && _rows[was].Upgrade == focused;
        foreach (var old in _rowList.GetChildren()) { _rowList.RemoveChild(old); old.QueueFree(); }
        _rows.Clear();

        var order = _cells.Select((c, i) => (c.Model.Id.Entry, i)).ToDictionary(x => x.Entry, x => x.i);
        // The starter deck reads Strike, Defend, then the character's own; added cards follow as the grid lists them.
        int Rank(string id) =>
            !_draft.Pool.StarterDeck.Contains(id) ? 3
            : GameLoadouts.Card(id)?.Tags is not { } tags ? 2
            : tags.Contains(CardTag.Strike) ? 0 : tags.Contains(CardTag.Defend) ? 1 : 2;
        var cards = _draft.Cards.Distinct()
            .OrderBy(c => Rank(c.Id)).ThenBy(c => order.GetValueOrDefault(c.Id, int.MaxValue)).ThenBy(c => c.Upgraded).ToList();
        for (int i = 0; i < cards.Count; i++) AddRow(cards[i], i);

        if (was < 0) return;
        int now = _rows.FindIndex(r => r.Card == wasCard);
        if (now < 0) now = Math.Min(was, _rows.Count - 1);
        var button = now < 0 ? _reset : wasUpgrade ? _rows[now].Upgrade : _rows[now].Remove;
        Callable.From(() => { if (GodotObject.IsInstanceValid(button) && button.IsInsideTree()) button.GrabFocus(); }).CallDeferred();
    }

    private void AddRow(LoadoutCard card, int index)
    {
        var row = new Control { CustomMinimumSize = new Vector2(354, 46), MouseFilter = Control.MouseFilterEnum.Pass };
        _rowList.AddChild(row);
        if (index % 2 == 0) GameUi.Place(row, GameUi.RoundBox(new Color(new Color("0C161D"), 0.32f), 6), 0, 0, 350, 46);
        var model = GameLoadouts.Card(card.Id);
        if (model != null)
        {
            GameUi.Place(row, new TextureRect
            {
                Texture = model.EnergyIcon, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore,
            }, 4, 5, 36, 36);
            var cost = model.EnergyCost.CostsX ? "X" : Math.Max(0, model.EnergyCost.Canonical).ToString();
            GameUi.Place(row, GameUi.Text(cost, GameUi.SmallSize, bold: true), 4, 8, 36, 30);
        }
        var name = GameUi.Text(GameLoadouts.CardName(card.Id) + (card.Upgraded ? "+" : ""), GameUi.SmallSize, bold: true,
            color: card.Upgraded ? new Color("8CF04A") : GameUi.Cream, centered: false);
        name.ClipText = true;
        GameUi.Place(row, name, 49, 8, 168, 30);
        int copies = _draft.Copies(card);
        if (copies > 1) GameUi.Place(row, GameUi.Text("x" + copies, GameUi.SmallSize, bold: true, color: GameUi.Gold), 218, 8, 46, 30);

        var upgrade = SmallButton(new Color("3E7F2B"), () => Change(() =>
        {
            if (card.Upgraded) _draft.UndoUpgrade(card.Id);
            else _draft.Upgrade(card.Id, _rules);
        }));
        upgrade.Disabled = !card.Upgraded && !_draft.CanUpgrade(card.Id, _rules);
        if (card.Upgraded) DrawUndo(upgrade);
        else DrawUp(upgrade);
        if (upgrade.Disabled) upgrade.Modulate = new Color(1, 1, 1, 0.35f);
        GameUi.Place(row, upgrade, 270, 5, 36, 36);
        var remove = SmallButton(new Color("A63A38"), () => Change(() => _draft.Remove(card)));
        GameUi.Place(remove, GameUi.Box(GameUi.Cream), 10, 16, 16, 4);
        GameUi.Place(row, remove, 311, 5, 36, 36);
        _rows.Add(new DeckRow(card, upgrade, remove));
    }

    private static Button SmallButton(Color fill, Action pressed)
    {
        var b = new Button { FocusMode = Control.FocusModeEnum.All, MouseFilter = Control.MouseFilterEnum.Pass };
        var edge = new Color("182833");
        b.AddThemeStyleboxOverride("normal", Style(fill, edge, 3, 7));
        b.AddThemeStyleboxOverride("disabled", Style(fill, edge, 3, 7));
        b.AddThemeStyleboxOverride("hover", Style(fill.Lightened(0.15f), GameUi.Gold, 3, 7));
        b.AddThemeStyleboxOverride("pressed", Style(fill.Darkened(0.15f), GameUi.Gold, 3, 7));
        b.AddThemeStyleboxOverride("focus", Style(Colors.Transparent, GameUi.Gold, 3, 7));
        b.Pressed += () => GameUi.Press(pressed);
        GameUi.PressOnSelect(b);
        return b;
    }

    // The game's font has no arrows, so the two are drawn.
    private static void DrawUp(Button b) =>
        b.AddChild(new Polygon2D { Color = GameUi.Cream, Polygon = new Vector2[] { new(18, 9), new(28, 26), new(8, 26) } });

    private static void DrawUndo(Button b)
    {
        var arc = new Line2D { Width = 4, DefaultColor = GameUi.Cream };
        for (int i = 0; i <= 16; i++) arc.AddPoint(new Vector2(18, 19) + Vector2.FromAngle(Mathf.DegToRad(-90 + i * 17)) * 8);
        b.AddChild(arc);
        b.AddChild(new Polygon2D { Color = GameUi.Cream, Polygon = new Vector2[] { new(10, 11), new(19, 5), new(19, 17) } });
    }

    // ---------------------------------------------------------------- filters

    private void AddFilters()
    {
        Heading("Cards", 196);
        Check(_character.Title.GetFormattedText().Replace("The ", ""), _poolFilter, false, 34, 234, 250);
        Check("Colorless", _poolFilter, true, 34, 270, 250);
        Heading("Type", 325);
        Check("Attack", _typeFilter, CardType.Attack, 34, 363, 250);
        Check("Skill", _typeFilter, CardType.Skill, 34, 399, 250);
        Check("Power", _typeFilter, CardType.Power, 34, 435, 250);
        Heading("Rarity", 490);
        Check("Common", _rarityFilter, CardRarity.Common, 34, 528, 122);
        Check("Uncommon", _rarityFilter, CardRarity.Uncommon, 165, 528, 140);
        Check("Rare", _rarityFilter, CardRarity.Rare, 34, 564, 122);
        Check("Ancient", _rarityFilter, CardRarity.Ancient, 165, 564, 140);
        Heading("Cost", 618);
        var costs = new[] { "0", "1", "2", "3+", "X" };
        for (int i = 0; i < costs.Length; i++)
        {
            var cost = costs[i];
            var b = new Button { Text = cost, ToggleMode = true, FocusMode = Control.FocusModeEnum.All };
            b.AddThemeFontOverride("font", GameUi.Kreon(bold: true));
            b.AddThemeFontSizeOverride("font_size", GameUi.BodySize);
            foreach (var state in new[] { "font_pressed_color", "font_hover_pressed_color" }) b.AddThemeColorOverride(state, GameUi.Gold);
            var fill = new Color("0C161D");
            b.AddThemeStyleboxOverride("normal", Style(fill, new Color("41616F"), 3, 8));
            b.AddThemeStyleboxOverride("hover", Style(fill, GameUi.Cream, 3, 8));
            b.AddThemeStyleboxOverride("pressed", Style(fill, GameUi.Gold, 3, 8));
            b.AddThemeStyleboxOverride("hover_pressed", Style(fill, GameUi.Gold, 3, 8));
            b.AddThemeStyleboxOverride("focus", Style(Colors.Transparent, GameUi.Cream, 3, 8));
            AddToggle(b, _costFilter, cost);
            GameUi.OnScreen(Root, b, 34 + i * 54, 656, 46, 46);
        }
    }

    private void Heading(string text, float y) =>
        GameUi.OnScreen(Root, GameUi.Text(text, 24, bold: true, color: GameUi.Gold, centered: false), 34, y, 250, 32);

    private void Check<T>(string text, HashSet<T> set, T value, float x, float y, float width)
    {
        var b = Clear(new Button { ToggleMode = true }, GameUi.Cream);
        var box = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        void Draw(bool on) => box.AddThemeStyleboxOverride("panel",
            on ? Style(GameUi.Gold, new Color("8A6A1E"), 3, 5) : Style(new Color("0C161D"), new Color("41616F"), 3, 5));
        Draw(false);
        GameUi.Place(b, box, 2, 5, 26, 26);
        GameUi.Place(b, GameUi.Text(text, width < 200 ? 20 : GameUi.SmallSize, centered: false), 36, 4, width - 40, 30);
        b.Toggled += on => Draw(on);
        AddToggle(b, set, value);
        GameUi.OnScreen(Root, b, x - 2, y, width, 36);
    }

    private void AddToggle<T>(Button b, HashSet<T> set, T value)
    {
        b.Toggled += on => GameUi.Press(() =>
        {
            if (on) set.Add(value);
            else set.Remove(value);
            Filter();
        });
        // A toggle does not raise Pressed by itself for a controller's select, so flip it there.
        GameUi.PressOnSelect(b);
        b.Pressed += () => { if (GameUi.UsingController) b.ButtonPressed = !b.ButtonPressed; };
        _filters.Add(b);
    }

    // ---------------------------------------------------------------- controller

    /// <summary>Where each direction goes, so that a controller never lands on something scrolled out of sight by luck.</summary>
    private void LinkFocus()
    {
        if (_filters.Count == 0) return;
        var toDeck = _rows.Count > 0 ? _rows[0].Upgrade : _reset;
        var boxes = _warnings.GetChildren().OfType<Control>().ToList();
        var firstRow = _rows.Count > 0 ? (Control)_rows[0].Upgrade : _reset;
        for (int i = 0; i < boxes.Count; i++)
        {
            var box = boxes[i];
            box.FocusNeighborLeft = box.GetPathTo(_shown.Count > 0 ? _shown[Math.Min(Columns, _shown.Count) - 1].Button : _filters[0]);
            box.FocusNeighborRight = box.GetPathTo(box);
            box.FocusNeighborTop = box.GetPathTo(i > 0 ? boxes[i - 1] : box);
            box.FocusNeighborBottom = box.GetPathTo(i + 1 < boxes.Count ? boxes[i + 1] : firstRow);
        }
        for (int i = 0; i < _shown.Count; i++)
        {
            var from = _shown[i].Button;
            int column = i % Columns, lastRow = (_shown.Count - 1) / Columns;
            from.FocusNeighborLeft = from.GetPathTo(column > 0 ? _shown[i - 1].Button : _filters[0]);
            from.FocusNeighborRight = from.GetPathTo(column < Columns - 1 && i + 1 < _shown.Count ? _shown[i + 1].Button : toDeck);
            from.FocusNeighborTop = from.GetPathTo(i >= Columns ? _shown[i - Columns].Button : from);
            from.FocusNeighborBottom = from.GetPathTo(i / Columns < lastRow ? _shown[Math.Min(i + Columns, _shown.Count - 1)].Button : from);
        }
        LinkFilters(_shown.Count > 0 ? _shown[0].Button : toDeck);
        var toGridBack = _shown.Count > 0 ? _shown[Math.Min(Columns, _shown.Count) - 1].Button : _filters[0];
        for (int i = 0; i < _rows.Count; i++)
        {
            var (_, up, remove) = _rows[i];
            up.FocusNeighborLeft = up.GetPathTo(toGridBack);
            up.FocusNeighborRight = up.GetPathTo(remove);
            remove.FocusNeighborLeft = remove.GetPathTo(up);
            remove.FocusNeighborRight = remove.GetPathTo(remove);
            up.FocusNeighborTop = up.GetPathTo(i > 0 ? _rows[i - 1].Upgrade : boxes.Count > 0 ? boxes[^1] : up);
            remove.FocusNeighborTop = remove.GetPathTo(i > 0 ? _rows[i - 1].Remove : boxes.Count > 0 ? boxes[^1] : remove);
            up.FocusNeighborBottom = up.GetPathTo(i + 1 < _rows.Count ? _rows[i + 1].Upgrade : _reset);
            remove.FocusNeighborBottom = remove.GetPathTo(i + 1 < _rows.Count ? _rows[i + 1].Remove : _reset);
        }
        _reset.FocusNeighborTop = _reset.GetPathTo(_rows.Count > 0 ? _rows[^1].Upgrade : _reset);
        _reset.FocusNeighborLeft = _reset.GetPathTo(toGridBack);
    }

    /// <summary>The filters as they sit on screen, one array to a line. Right of a line's last filter is the grid.</summary>
    private void LinkFilters(Control grid)
    {
        int[][] lines = { new[] { 0 }, new[] { 1 }, new[] { 2 }, new[] { 3 }, new[] { 4 },
                          new[] { 5, 6 }, new[] { 7, 8 }, new[] { 9, 10, 11, 12, 13 } };
        for (int line = 0; line < lines.Length; line++)
            for (int i = 0; i < lines[line].Length; i++)
            {
                var from = _filters[lines[line][i]];
                Button Near(int other)
                {
                    if (other < 0 || other >= lines.Length) return from;
                    // The five costs are narrower than the columns above them.
                    int at = lines[line].Length > 2 ? (i < 2 ? 0 : 1) : i;
                    return _filters[lines[other][Math.Min(at, lines[other].Length - 1)]];
                }
                from.FocusNeighborTop = from.GetPathTo(Near(line - 1));
                from.FocusNeighborBottom = from.GetPathTo(Near(line + 1));
                from.FocusNeighborLeft = from.GetPathTo(i > 0 ? _filters[lines[line][i - 1]] : from);
                from.FocusNeighborRight = from.GetPathTo(i + 1 < lines[line].Length ? _filters[lines[line][i + 1]] : grid);
            }
    }

    // ---------------------------------------------------------------- pieces

    private static StyleBoxFlat Style(Color fill, Color edge, int border, int radius)
    {
        var s = new StyleBoxFlat { BgColor = fill, BorderColor = edge, DrawCenter = fill.A > 0 };
        s.SetBorderWidthAll(border);
        s.SetCornerRadiusAll(radius);
        return s;
    }

    /// <summary>A button that is only an outline, drawn while it is hovered or focused.</summary>
    private static Button Clear(Button b, Color outline)
    {
        b.FocusMode = Control.FocusModeEnum.All;
        var empty = new StyleBoxEmpty();
        foreach (var state in new[] { "normal", "pressed", "disabled", "hover_pressed" }) b.AddThemeStyleboxOverride(state, empty);
        var lit = Style(Colors.Transparent, outline, 4, 12);
        b.AddThemeStyleboxOverride("hover", lit);
        b.AddThemeStyleboxOverride("focus", lit);
        if (!b.ToggleMode) GameUi.PressOnSelect(b);
        return b;
    }

    /// <summary>The menu behind, blurred and dimmed.</summary>
    private void AddBackground()
    {
        var shader = new Shader
        {
            Code = "shader_type canvas_item;\n"
                 + "uniform sampler2D screen : hint_screen_texture, filter_linear_mipmap;\n"
                 + "void fragment() { COLOR = vec4(mix(textureLod(screen, SCREEN_UV, 3.5).rgb, vec3(0.047, 0.086, 0.114), 0.72), 1.0); }\n",
        };
        var back = GameUi.Box(Colors.White);
        back.Material = new ShaderMaterial { Shader = shader };
        back.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Root.AddChild(back);
    }

    // ---------------------------------------------------------------- for the test driver

    public string RowNames => string.Join(", ", _rows.Select(r => GameLoadouts.CardName(r.Card.Id) + (r.Card.Upgraded ? "+" : "")));
    public IReadOnlyList<string> ShownCards => _shown.Select(c => c.Model.Id.Entry).ToList();
    public Button? CardButton(string id) => _shown.FirstOrDefault(c => c.Model.Id.Entry == id)?.Button;
    public Button? UpgradeButton(string id, bool upgraded = false) => _rows.FirstOrDefault(r => r.Card == new LoadoutCard(id, upgraded))?.Upgrade;
    public Button? RemoveButton(string id, bool upgraded = false) => _rows.FirstOrDefault(r => r.Card == new LoadoutCard(id, upgraded))?.Remove;
    public Button ResetButton => _reset;
    public LineEdit Search => _search;
    public Button CostFilter(int index) => _filters[^5..][index];
    public int DrawnCards => _cells.Count(c => c.Card != null);
    /// <summary>"3 / 5", or just "3" where the host set no limit.</summary>
    private static string OfLimit(int have, int limit) => limit == CustomDuelRules.Unlimited ? have.ToString() : $"{have} / {limit}";

    public string Counts => $"deck {_draft.Cards.Count}/{_rules.MaxDeck}, upgraded {_draft.Upgrades}/{_rules.MaxUpgrades}, rows {_rows.Count}";
    public void ScrollTo(int y) => _scroll.ScrollVertical = y;
    public IEnumerable<Control> Buttons =>
        _shown.Select(c => (Control)c.Button).Concat(_filters).Concat(_warnings.GetChildren().OfType<Control>())
            .Concat(_rows.SelectMany(r => new[] { r.Upgrade, r.Remove })).Append(_reset);
    public string Warnings => $"{_warnings.GetChildCount()} boxes, list shows {(int)_deckScroll.Size.Y} of {(int)_deckScroll.GetChild<Control>(0).Size.Y}, scrolled {_deckScroll.ScrollVertical}";
    public void FocusLastRow() => (_rows.Count > 0 ? _rows[^1].Remove : _reset).GrabFocus();
}
