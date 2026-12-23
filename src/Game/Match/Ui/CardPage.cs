using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>The Cards tab: the character's own cards and the colorless ones, and the deck being built.</summary>
internal sealed class CardPage : BuilderPage
{
    private const int Columns = 5;
    private const float CellWidth = 206, CellHeight = 340, ColumnPitch = 227, RowPitch = 348, GridInsetX = 12, GridInsetY = 8;
    private const float CardTop = 14;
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

    private readonly LoadoutDraft _draft;
    private readonly List<Cell> _cells = new();
    private List<Cell> _shown = new();
    private readonly HashSet<bool> _poolFilter = new(); // true: colorless
    private readonly HashSet<CardType> _typeFilter = new();
    private readonly HashSet<CardRarity> _rarityFilter = new();
    private readonly HashSet<string> _costFilter = new();
    private readonly List<Button> _costs = new();
    private readonly Label _atLeast, _upgradeCount;
    private readonly ColorRect _mark;

    public CardPage(DeckBuilder builder, Control parent, Button tab)
        : base(builder, parent, tab, "Your deck", 220, "Reset to starter", () => builder.Draft.Reset())
    {
        _draft = builder.Draft;
        _atLeast = GameUi.OnScreen(Root, GameUi.Text("", GameUi.SmallSize, color: GameUi.Quiet, centered: false), PanelLeft + 200, 114, 166, 28);
        _atLeast.HorizontalAlignment = HorizontalAlignment.Right;
        _mark = GameUi.OnScreen(Root, GameUi.Box(GameUi.Cream), PanelLeft + 36, 148, 4, 24);
        GameUi.OnScreen(Root, GameUi.Text("Upgraded cards", GameUi.SmallSize, centered: false), PanelLeft + 34, 180, 220, 30);
        _upgradeCount = GameUi.OnScreen(Root, GameUi.Text("", GameUi.SmallSize, bold: true, centered: false), PanelLeft + 266, 180, 100, 30);
        _upgradeCount.HorizontalAlignment = HorizontalAlignment.Right;
        AddFilters();
        Scroll.GetVScrollBar().ValueChanged += _ => GameUi.Press(ShowCardsInView);
        foreach (var model in GameLoadouts.Cards(builder.Character, _draft.Pool)) _cells.Add(AddCell(model));
    }

    public override void Release()
    {
        foreach (var cell in _cells) Release(cell); // cards are pooled: hand them back before the screen goes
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
        button.Pressed += () => GameUi.Press(() => Change(() => _draft.Add(model.Id.Entry, Builder.Rules)));
        button.FocusEntered += () => GameUi.Press(() => Tip(cell));
        button.MouseEntered += () => GameUi.Press(() => Tip(cell));
        button.FocusExited += () => GameUi.Press(() => Builder.ClearTip(cell.Button));
        button.MouseExited += () => GameUi.Press(() => Builder.ClearTip(cell.Button));
        KeepInView(button, root);
        Builder.HookShoulders(button);
        Content.AddChild(root);
        return cell;
    }

    private void Tip(Cell cell) => Builder.Tip(cell.Button, cell.Model.HoverTips, _shown.IndexOf(cell) % Columns < 3);

    protected override void ShowMatches(string text)
    {
        _shown = _cells.Where(c =>
            (text.Length == 0 || c.Search.Contains(text, StringComparison.CurrentCultureIgnoreCase))
            && (_poolFilter.Count == 0 || _poolFilter.Contains(c.Model.Pool.Id != Builder.Character.CardPool.Id))
            && (_typeFilter.Count == 0 || _typeFilter.Contains(c.Model.Type))
            && (_rarityFilter.Count == 0 || _rarityFilter.Contains(c.Model.Rarity))
            && (_costFilter.Count == 0 || _costFilter.Contains(CostGroup(c.Model)))).ToList();
        foreach (var cell in _cells) cell.Root.Visible = false;
        for (int i = 0; i < _shown.Count; i++)
        {
            _shown[i].Root.Position = new Vector2(GridInsetX + i % Columns * ColumnPitch, GridInsetY + i / Columns * RowPitch);
            _shown[i].Root.Visible = true;
        }
        Content.CustomMinimumSize = new Vector2(GridWidth - 16, GridInsetY + (_shown.Count + Columns - 1) / Columns * RowPitch);
        Scroll.ScrollVertical = 0;
        ShowCardsInView();
    }

    protected override IReadOnlyList<IReadOnlyList<Button>> GridLines =>
        _shown.Select(c => c.Button).Chunk(Columns).ToList();

    private static string CostGroup(CardModel c) =>
        c.EnergyCost.CostsX ? "X" : c.EnergyCost.Canonical >= 3 ? "3+" : Math.Max(0, c.EnergyCost.Canonical).ToString();

    /// <summary>A card node is heavy, so only the rows on screen, and one beyond each edge, have one.</summary>
    private void ShowCardsInView()
    {
        float top = Scroll.ScrollVertical - RowPitch, bottom = Scroll.ScrollVertical + GridHeight + RowPitch;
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

    protected override void ShadeGrid()
    {
        foreach (var cell in _cells) Shade(cell);
    }

    private void Shade(Cell cell)
    {
        var id = cell.Model.Id.Entry;
        int have = _draft.Copies(id), allowed = _draft.Pool.CopyLimit(id, Builder.Rules);
        bool full = have >= allowed;
        cell.Pill.Text = OfLimit(have, allowed);
        cell.Pill.AddThemeColorOverride("font_color", full ? new Color("182833") : have > 0 ? GameUi.Cream : GameUi.Quiet);
        cell.Pill.AddThemeColorOverride("font_shadow_color", full ? Colors.Transparent : new Color(0, 0, 0, 0.85f));
        cell.PillBack.AddThemeStyleboxOverride("panel", Style(full ? GameUi.Gold : new Color("0C161D"),
            full ? new Color("8A6A1E") : have > 0 ? GameUi.Gold : new Color("41616F"), 3, 17));
        if (cell.Card != null) cell.Card.Modulate = full ? new Color(0.42f, 0.42f, 0.42f) : Colors.White;
    }

    // ---------------------------------------------------------------- the deck

    protected override (int, int, bool) Count
    {
        get
        {
            int count = _draft.Cards.Count;
            return (count, Builder.Rules.MaxDeck, count < Builder.Rules.MinDeck || count > Builder.Rules.MaxDeck);
        }
    }

    protected override IReadOnlyList<string> Problems() => _draft.CardProblems(Builder.Rules, GameLoadouts.CardName);

    public override void Refresh()
    {
        base.Refresh();
        var rules = Builder.Rules;
        _atLeast.Text = $"at least {rules.MinDeck}";
        _mark.Visible = rules.MinDeck < rules.MaxDeck;
        _mark.OffsetLeft = PanelLeft + 36 + 328f * rules.MinDeck / rules.MaxDeck - 960;
        _mark.OffsetRight = _mark.OffsetLeft + 4;
        _upgradeCount.Text = OfLimit(_draft.Upgrades, rules.MaxUpgrades);
        _upgradeCount.AddThemeColorOverride("font_color", _draft.Upgrades > rules.MaxUpgrades ? GameUi.Rival : new Color("8CF04A"));
    }

    /// <summary>"3 / 5", or just "3" where the host set no limit.</summary>
    private static string OfLimit(int have, int limit) => limit == CustomDuelRules.Unlimited ? have.ToString() : $"{have} / {limit}";

    private IEnumerable<LoadoutCard> Listed
    {
        get
        {
            var order = _cells.Select((c, i) => (c.Model.Id.Entry, i)).ToDictionary(x => x.Entry, x => x.i);
            // The starter deck reads Strike, Defend, then the character's own; added cards follow as the grid lists them.
            int Rank(string id) =>
                !_draft.Pool.StarterDeck.Contains(id) ? 3
                : GameLoadouts.Card(id)?.Tags is not { } tags ? 2
                : tags.Contains(CardTag.Strike) ? 0 : tags.Contains(CardTag.Defend) ? 1 : 2;
            return _draft.Cards.Distinct()
                .OrderBy(c => Rank(c.Id)).ThenBy(c => order.GetValueOrDefault(c.Id, int.MaxValue)).ThenBy(c => c.Upgraded);
        }
    }

    public override string RowNames => string.Join(", ", Listed.Select(c => GameLoadouts.CardName(c.Id) + (c.Upgraded ? "+" : "")));

    protected override void FillRows(VBoxContainer list)
    {
        int index = 0;
        foreach (var card in Listed) AddCardRow(list, card, index++);
    }

    private void AddCardRow(VBoxContainer list, LoadoutCard card, int index)
    {
        var row = new Control { CustomMinimumSize = new Vector2(354, 46), MouseFilter = Control.MouseFilterEnum.Pass };
        list.AddChild(row);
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
            else _draft.Upgrade(card.Id, Builder.Rules);
        }));
        upgrade.Disabled = !card.Upgraded && !_draft.CanUpgrade(card.Id, Builder.Rules);
        if (card.Upgraded) DrawUndo(upgrade);
        else DrawUp(upgrade);
        if (upgrade.Disabled) upgrade.Modulate = new Color(1, 1, 1, 0.35f);
        GameUi.Place(row, upgrade, 270, 5, 36, 36);
        var remove = MinusButton(() => _draft.Remove(card));
        GameUi.Place(row, remove, 311, 5, 36, 36);
        AddRow(card, upgrade, remove);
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
        Check(Builder.Character.Title.GetFormattedText().Replace("The ", ""), _poolFilter, false, 34, 234, 250);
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
            MakeToggle(b, on =>
            {
                if (on) _costFilter.Add(cost);
                else _costFilter.Remove(cost);
                Filter();
            });
            _costs.Add(b);
            GameUi.OnScreen(Root, b, 34 + i * 54, 656, 46, 46);
        }
    }

    protected override int[][] FilterLines =>
        new[] { new[] { 0 }, new[] { 1 }, new[] { 2 }, new[] { 3 }, new[] { 4 }, new[] { 5, 6 }, new[] { 7, 8 }, new[] { 9, 10, 11, 12, 13 } };

    // ---------------------------------------------------------------- for the test driver

    public IReadOnlyList<string> ShownCards => _shown.Select(c => c.Model.Id.Entry).ToList();
    public Button? CardButton(string id) => _shown.FirstOrDefault(c => c.Model.Id.Entry == id)?.Button;
    public Button? UpgradeButton(string id, bool upgraded) => RowButton(new LoadoutCard(id, upgraded), 0);
    public Button? RemoveButton(string id, bool upgraded) => RowButton(new LoadoutCard(id, upgraded), 1);
    public Button CostFilter(int index) => _costs[index];
    public int DrawnCards => _cells.Count(c => c.Card != null);
}
