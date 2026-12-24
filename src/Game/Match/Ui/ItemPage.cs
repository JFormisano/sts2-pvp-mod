using Godot;
using MegaCrit.Sts2.Core.Models;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// The Relics tab and the Potions tab: tiles grouped by rarity, and what is picked. A relic tile picks and drops, one of
/// each; a potion tile adds another. The starting relic is listed first, is free and can't be removed.
/// </summary>
internal sealed class ItemPage : BuilderPage
{
    private const int Columns = 8;
    private const float Tile = 118, ColumnPitch = 140, RowPitch = 138, InsetX = 14, HeadingHeight = 62, GroupGap = 12;
    /// <summary>The button reaches this far past its tile, so that following focus keeps the badge in view.</summary>
    private const float Rim = 9;

    private sealed class Cell
    {
        public required string Id;
        public required int Group;
        public required bool Own;
        public required string Search;
        public required Control Root;
        public required Button Button;
        public required Panel Back;
        public required Control Badge;
        public required Label BadgeText;
    }

    private readonly bool _relics;
    private readonly LoadoutDraft _draft;
    private readonly string[] _groups;
    private readonly List<Cell> _cells = new();
    private readonly List<(int Group, Label Heading)> _headings = new();
    private readonly Dictionary<string, ItemCatalog.Item> _items = new();
    private List<List<Cell>> _lines = new();
    private readonly HashSet<int> _rarityFilter = new();
    private bool _ownOnly;

    public ItemPage(DeckBuilder builder, Control parent, Button tab, bool relics)
        : base(builder, parent, tab, relics ? "Your relics" : "Your potions", 182, "Remove all",
            () => { if (relics) builder.Draft.ClearRelics(); else builder.Draft.ClearPotions(); })
    {
        _relics = relics;
        _draft = builder.Draft;
        var items = relics ? ItemCatalog.Relics(builder.Character, _draft.Pool) : ItemCatalog.Potions(builder.Character, _draft.Pool);
        _groups = ItemCatalog.Headings(relics);
        for (int g = 0; g < _groups.Length; g++)
        {
            var heading = GameUi.Text(_groups[g], 28, bold: true, color: GameUi.Gold, centered: false);
            heading.Size = new Vector2(400, 34);
            Content.AddChild(heading);
            _headings.Add((g, heading));
        }
        foreach (var item in items.OrderBy(i => i.Group).ThenBy(i => i.Name, StringComparer.CurrentCulture))
        {
            _items[item.Id] = item;
            _cells.Add(AddCell(item));
        }
        AddFilters(items.Select(i => i.Group).ToHashSet());
    }

    // ---------------------------------------------------------------- the grid

    private static TextureRect Picture(Texture2D? texture) => new()
    {
        Texture = texture, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    private static void AddPictures(Control parent, ItemCatalog.Item item, float x, float y, float size)
    {
        var outline = Picture(item.Outline);
        outline.Modulate = item.OutlineColor;
        GameUi.Place(parent, outline, x, y, size, size);
        GameUi.Place(parent, Picture(item.Icon), x, y, size, size);
    }

    private Cell AddCell(ItemCatalog.Item item)
    {
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Pass, Size = new Vector2(Tile, Tile) };
        var back = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        GameUi.Place(root, back, 0, 0, Tile, Tile);
        AddPictures(root, item, 17, 17, 84);
        var badge = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        GameUi.Place(root, badge, Tile - 25, -Rim, 34, 34);
        GameUi.Place(badge, GameUi.RoundBox(GameUi.Gold, 17), 0, 0, 34, 34);
        var text = GameUi.Text("", 21, bold: true, color: new Color("182833"));
        text.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
        text.VerticalAlignment = VerticalAlignment.Center;
        GameUi.Place(badge, text, 0, 0, 34, 32);
        // A relic's badge is a check, which the game's font does not have.
        if (_relics) badge.AddChild(new Line2D { Width = 4, DefaultColor = new Color("182833"), Points = new Vector2[] { new(9, 17), new(15, 23), new(25, 11) } });

        var button = new Button { FocusMode = Control.FocusModeEnum.All, MouseFilter = Control.MouseFilterEnum.Pass };
        var empty = new StyleBoxEmpty();
        foreach (var state in new[] { "normal", "pressed", "disabled" }) button.AddThemeStyleboxOverride(state, empty);
        var lit = Style(Colors.Transparent, GameUi.Cream, 4, 14);
        lit.SetExpandMarginAll(-Rim);
        button.AddThemeStyleboxOverride("hover", lit);
        button.AddThemeStyleboxOverride("focus", lit);
        GameUi.PressOnSelect(button);
        GameUi.Place(root, button, -Rim, -Rim, Tile + 2 * Rim, Tile + 2 * Rim);

        var cell = new Cell
        {
            Id = item.Id, Group = item.Group, Own = item.Own, Search = item.Name + " " + item.Text,
            Root = root, Button = button, Back = back, Badge = badge, BadgeText = text,
        };
        button.Pressed += () => GameUi.Press(() => Change(() =>
        {
            if (_relics) _draft.ToggleRelic(item.Id, Builder.Rules);
            else _draft.AddPotion(item.Id, Builder.Rules);
        }));
        AddTile(root, button, button, () => Tip(cell));
        return cell;
    }

    private void Tip(Cell cell)
    {
        int column = _lines.Select(l => l.IndexOf(cell)).FirstOrDefault(i => i >= 0);
        Builder.Tip(cell.Button, _items[cell.Id].Tips(), column < Columns / 2);
    }

    private int Picked(string id) => (_relics ? _draft.Relics : _draft.Potions).Count(p => p == id);

    protected override void ShadeGrid()
    {
        foreach (var cell in _cells)
        {
            int have = Picked(cell.Id);
            var style = Style(new Color(new Color("0C161D"), 0.55f), have > 0 ? GameUi.Gold : new Color("2B4453"), 3, 14);
            if (have > 0) { style.ShadowColor = new Color(GameUi.Gold, 0.4f); style.ShadowSize = 8; }
            cell.Back.AddThemeStyleboxOverride("panel", style);
            cell.Badge.Visible = have > 0;
            cell.BadgeText.Text = _relics ? "" : have.ToString();
        }
    }

    protected override void ShowMatches(string text)
    {
        var shown = _cells.Where(c =>
            (text.Length == 0 || c.Search.Contains(text, StringComparison.CurrentCultureIgnoreCase))
            && (_rarityFilter.Count == 0 || _rarityFilter.Contains(c.Group))
            && (!_ownOnly || c.Own)).ToList();
        foreach (var cell in _cells) cell.Root.Visible = false;
        _lines = new();
        float y = 0;
        foreach (var (group, heading) in _headings)
        {
            var cells = shown.Where(c => c.Group == group).ToList();
            heading.Visible = cells.Count > 0;
            if (cells.Count == 0) continue;
            heading.Position = new Vector2(12, y + 14);
            y += HeadingHeight;
            foreach (var line in cells.Chunk(Columns))
            {
                for (int i = 0; i < line.Length; i++)
                {
                    line[i].Root.Position = new Vector2(InsetX + i * ColumnPitch, y + Rim);
                    line[i].Root.Visible = true;
                }
                _lines.Add(line.ToList());
                y += RowPitch;
            }
            y += GroupGap;
        }
        Content.CustomMinimumSize = new Vector2(GridWidth - 16, y);
    }

    protected override IReadOnlyList<IReadOnlyList<Button>> GridLines =>
        _lines.Select(l => (IReadOnlyList<Button>)l.Select(c => c.Button).ToList()).ToList();

    // ---------------------------------------------------------------- what is picked

    private int Limit => _relics ? Builder.Rules.MaxRelics : Builder.Rules.MaxPotions;
    private IReadOnlyList<string> Chosen => _relics ? _draft.Relics : _draft.Potions;

    protected override (int, int, bool) Count => (Chosen.Count, Limit, Chosen.Count > Limit);

    protected override IReadOnlyList<string> Problems() => _relics
        ? _draft.RelicProblems(Builder.Rules, GameLoadouts.Name)
        : _draft.PotionProblems(Builder.Rules, GameLoadouts.Name);

    public override string RowNames => string.Join(", ", Chosen.Select(GameLoadouts.Name));

    protected override void FillRows(VBoxContainer list)
    {
        int shade = 0;
        Control NewRow(float height)
        {
            var row = new Control { CustomMinimumSize = new Vector2(354, height), MouseFilter = Control.MouseFilterEnum.Pass };
            list.AddChild(row);
            if (shade++ % 2 == 0) GameUi.Place(row, GameUi.RoundBox(new Color(new Color("0C161D"), 0.32f), 6), 0, 0, 350, height);
            return row;
        }

        if (_relics)
            foreach (var relic in _draft.Pool.StartingRelics.Select(GameLoadouts.Relic).OfType<RelicModel>())
            {
                var row = NewRow(74);
                GameUi.Place(row, Picture(relic.Icon), 6, 11, 52, 52);
                GameUi.Place(row, Name(relic.Title.GetFormattedText(), 270), 70, 8, 270, 30);
                GameUi.Place(row, GameUi.Text("Starting relic, free", 20, color: GameUi.Quiet, centered: false), 70, 38, 270, 28);
            }

        for (int i = 0; i < Chosen.Count; i++)
        {
            var id = Chosen[i];
            var row = NewRow(64);
            if (_items.TryGetValue(id, out var item)) AddPictures(row, item, 4, 7, 50);
            GameUi.Place(row, Name(GameLoadouts.Name(id), 236), 66, 17, 236, 30);
            int at = i;
            var remove = MinusButton(_relics ? () => _draft.ToggleRelic(id, Builder.Rules) : () => _draft.RemovePotionAt(at));
            GameUi.Place(row, remove, 309, 14, 36, 36);
            AddRow(_relics ? id : at, remove);
        }

        for (int i = Chosen.Count; i < Limit; i++) list.AddChild(EmptySlot());
    }

    private static Label Name(string text, float width)
    {
        var name = GameUi.Text(text, GameUi.SmallSize, bold: true, centered: false);
        name.ClipText = true;
        name.Size = new Vector2(width, 30);
        return name;
    }

    private static Control EmptySlot()
    {
        var slot = new Control { CustomMinimumSize = new Vector2(354, 70), MouseFilter = Control.MouseFilterEnum.Pass };
        slot.Draw += () =>
        {
            var edge = new Color("41616F");
            var corners = new Vector2[] { new(2, 8), new(348, 8), new(348, 68), new(2, 68) };
            for (int i = 0; i < corners.Length; i++) slot.DrawDashedLine(corners[i], corners[(i + 1) % corners.Length], edge, 3, 9);
        };
        GameUi.Place(slot, GameUi.Text("Empty", GameUi.SmallSize, color: GameUi.Quiet, centered: false), 16, 23, 200, 30);
        return slot;
    }

    // ---------------------------------------------------------------- filters

    private void AddFilters(HashSet<int> there)
    {
        Heading("Rarity", 196);
        float y = 234;
        for (int g = 0; g < _groups.Length; g++)
        {
            if (!there.Contains(g)) continue;
            Check(_groups[g], _rarityFilter, g, 34, y, 250);
            y += 36;
        }
        Heading("From", y + 20);
        y += 58;
        // One of the two is always on.
        var group = new ButtonGroup();
        var all = Check("Every character", 34, y, 250, true, on => { if (on) SetOwn(false); });
        var own = Check(Builder.Character.Title.GetFormattedText(), 34, y + 36, 250, false, on => { if (on) SetOwn(true); });
        all.ButtonGroup = own.ButtonGroup = group;
    }

    private void SetOwn(bool own)
    {
        _ownOnly = own;
        Filter();
    }

    protected override int[][] FilterLines
    {
        get
        {
            var lines = new List<int[]>();
            for (int i = 0; FilterAt(i) != null; i++) lines.Add(new[] { i });
            return lines.ToArray();
        }
    }

    // ---------------------------------------------------------------- for the test driver

    public IReadOnlyList<string> ShownItems => _lines.SelectMany(l => l).Select(c => c.Id).ToList();
    public Button? ItemButton(string id) => _lines.SelectMany(l => l).FirstOrDefault(c => c.Id == id)?.Button;
    public Button? RemoveButton(string id) => RowButton(_relics ? id : _draft.Potions.ToList().IndexOf(id), 0);
}
