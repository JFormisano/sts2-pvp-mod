using Godot;
using MegaCrit.Sts2.Core.Commands;

namespace Sts2Pvp.Game;

/// <summary>
/// What the builder's three tabs share: search and filters on the left, a scrolling grid in the middle, the stone list of
/// what is picked on the right, and where a controller's directions go between them.
/// </summary>
internal abstract partial class BuilderPage
{
    protected const float GridLeft = 322, GridTop = 108, GridWidth = 1154, GridHeight = 956, PanelLeft = 1492;

    /// <summary>One row of the list: what it stands for, so that focus can follow it, and its buttons left to right.</summary>
    protected sealed record Row(object Key, Button[] Buttons);

    public Control Root { get; } = GameUi.Full();
    public LineEdit Search { get; }
    public Button Bottom { get; }
    protected DeckBuilder Builder { get; }
    protected ScrollContainer Scroll { get; }
    protected Control Content { get; } = new() { MouseFilter = Control.MouseFilterEnum.Pass };
    private readonly Button _tab;
    private readonly List<Button> _filters = new();
    private readonly List<Row> _rows = new();
    private readonly Label _count;
    private readonly ColorRect _fill;
    private readonly VBoxContainer _warnings = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly VBoxContainer _rowList = new() { MouseFilter = Control.MouseFilterEnum.Pass };
    private readonly ScrollContainer _listScroll;

    protected BuilderPage(DeckBuilder builder, Control parent, Button tab, string listTitle, float listTop, string bottomText, Action bottom)
    {
        Builder = builder;
        _tab = tab;
        parent.AddChild(Root);

        GameUi.OnScreen(Root, GameUi.Backed(), 18, 108, 294, 614);
        Search = GameUi.Field("", "Search", _ => Filter());
        Search.FocusMode = Control.FocusModeEnum.Click; // a controller cannot type, so its directions pass the field by
        GameUi.OnScreen(Root, Search, 34, 124, 262, 54);

        Scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        Scroll.AddChild(Content);
        GameUi.OnScreen(Root, Scroll, GridLeft, GridTop, GridWidth, GridHeight);

        GameUi.OnScreen(Root, GameUi.Stone(), PanelLeft, 24, 400, 1032);
        GameUi.OnScreen(Root, GameUi.Text(listTitle, GameUi.TitleSize, bold: true, color: GameUi.Gold), PanelLeft, 52, 400, 46);
        _count = GameUi.OnScreen(Root, GameUi.Text("", 32, bold: true, centered: false), PanelLeft + 34, 104, 180, 42);
        GameUi.OnScreen(Root, GameUi.RoundBox(new Color("0C161D"), 8), PanelLeft + 34, 152, 332, 16);
        _fill = GameUi.OnScreen(Root, GameUi.Box(GameUi.Gold), PanelLeft + 36, 154, 0, 12);

        var list = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        list.AddThemeConstantOverride("separation", 8);
        _warnings.AddThemeConstantOverride("separation", 8);
        _rowList.AddThemeConstantOverride("separation", 0);
        list.AddChild(_warnings);
        list.AddChild(_rowList);
        // The warnings scroll with the rows, so that any number of them leaves the rows usable.
        _listScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        _listScroll.AddChild(list);
        GameUi.OnScreen(Root, _listScroll, PanelLeft + 26, listTop, 354, 940 - listTop);

        Bottom = GameUi.TealButton(bottomText, () => Change(bottom));
        Bottom.AddThemeFontSizeOverride("font_size", GameUi.BodySize);
        Builder.HookShoulders(Bottom);
        GameUi.OnScreen(Root, Bottom, PanelLeft + 80, 976, 240, 54);
    }

    /// <summary>Called once, when the subclass has made its filters and grid.</summary>
    public void Start()
    {
        Refresh();
        Filter();
    }

    /// <summary>How many are picked, how many may be, and whether that number is wrong.</summary>
    protected abstract (int Have, int Limit, bool Wrong) Count { get; }
    protected abstract IReadOnlyList<string> Problems();
    /// <summary>Redraw what the grid says about the draft.</summary>
    protected abstract void ShadeGrid();
    /// <summary>Fill the list, calling <see cref="AddRow"/> for every row that has buttons.</summary>
    protected abstract void FillRows(VBoxContainer list);
    /// <summary>The grid's buttons, one list to a line on screen.</summary>
    protected abstract IReadOnlyList<IReadOnlyList<Button>> GridLines { get; }
    /// <summary>The filters as they sit on screen, by the order they were added, one array to a line.</summary>
    protected abstract int[][] FilterLines { get; }
    /// <summary>Show what the search and filters let through.</summary>
    protected abstract void ShowMatches(string search);
    public abstract string RowNames { get; }
    public virtual void Release() { }

    protected void Filter()
    {
        Builder.ClearTip();
        ShowMatches(Search.Text.Trim());
        Scroll.ScrollVertical = 0;
        LinkFocus();
    }

    protected void Change(Action change)
    {
        SfxCmd.Play("event:/sfx/ui/clicks/ui_click");
        change();
        Builder.Refresh();
    }

    public virtual void Refresh()
    {
        ShadeGrid();
        var (have, limit, wrong) = Count;
        _count.Text = $"{have} / {limit}";
        _count.AddThemeColorOverride("font_color", wrong ? GameUi.Rival : GameUi.Cream);
        _fill.Color = wrong ? GameUi.Rival : GameUi.Gold;
        _fill.OffsetRight = _fill.OffsetLeft + (limit == 0 ? have > 0 ? 328 : 0 : 328 * Math.Min(1f, (float)have / limit));
        ShowWarnings(Problems());
        ShowRows();
        LinkFocus();
    }

    public void FocusFirst() => FirstControl.GrabFocus();
    public Control FirstControl => GridLines.Count > 0 ? GridLines[0][0] : _filters[0];

    // ---------------------------------------------------------------- the list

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
            Builder.HookShoulders(box);
            _warnings.AddChild(box);
        }
    }

    private void ShowRows()
    {
        var focused = Root.IsInsideTree() ? Root.GetViewport().GuiGetFocusOwner() : null;
        int was = _rows.FindIndex(r => r.Buttons.Contains(focused));
        var wasKey = was >= 0 ? _rows[was].Key : null;
        int column = was >= 0 ? Array.IndexOf(_rows[was].Buttons, focused) : 0;
        foreach (var old in _rowList.GetChildren()) { _rowList.RemoveChild(old); old.QueueFree(); }
        _rows.Clear();
        FillRows(_rowList);

        if (was < 0) return;
        int now = _rows.FindIndex(r => r.Key.Equals(wasKey));
        if (now < 0) now = Math.Min(was, _rows.Count - 1);
        var button = now < 0 ? Bottom : _rows[now].Buttons[Math.Min(column, _rows[now].Buttons.Length - 1)];
        Callable.From(() => { if (GodotObject.IsInstanceValid(button) && button.IsInsideTree()) button.GrabFocus(); }).CallDeferred();
    }

    protected void AddRow(object key, params Button[] buttons)
    {
        foreach (var button in buttons)
        {
            Builder.HookShoulders(button);
            if (_rows.Count == 0) ShowListTop(button);
        }
        _rows.Add(new Row(key, buttons));
    }

    protected Button? RowButton(object key, int column) => _rows.FirstOrDefault(r => r.Key.Equals(key))?.Buttons[column];

    // ---------------------------------------------------------------- the grid's buttons

    /// <summary>Puts a tile in the grid. Its button shows a tip while the mouse or a controller is on it.</summary>
    /// <param name="whole">What has to be in view when the button is focused.</param>
    protected void AddTile(Control tile, Button button, Control whole, Action tip)
    {
        button.FocusEntered += () => GameUi.Press(tip);
        button.MouseEntered += () => GameUi.Press(tip);
        button.FocusExited += () => GameUi.Press(() => Builder.ClearTip(button));
        button.MouseExited += () => GameUi.Press(() => Builder.ClearTip(button));
        KeepInView(button, whole);
        Builder.HookShoulders(button);
        Content.AddChild(tile);
    }

    // ---------------------------------------------------------------- filters

    protected void AddFilter(Button b)
    {
        Builder.HookShoulders(b);
        _filters.Add(b);
    }

    protected void Heading(string text, float y) =>
        GameUi.OnScreen(Root, GameUi.Text(text, 24, bold: true, color: GameUi.Gold, centered: false), 34, y, 250, 32);

    protected Button Check(string text, float x, float y, float width, bool on, Action<bool> toggled)
    {
        var b = Clear(new Button { ToggleMode = true, ButtonPressed = on }, GameUi.Cream);
        var box = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        void Draw(bool lit) => box.AddThemeStyleboxOverride("panel",
            lit ? Style(GameUi.Gold, new Color("8A6A1E"), 3, 5) : Style(new Color("0C161D"), new Color("41616F"), 3, 5));
        Draw(on);
        GameUi.Place(b, box, 2, 5, 26, 26);
        GameUi.Place(b, GameUi.Text(text, width < 200 ? 20 : GameUi.SmallSize, centered: false), 36, 4, width - 40, 30);
        b.Toggled += Draw;
        MakeToggle(b, toggled);
        GameUi.OnScreen(Root, b, x - 2, y, width, 36);
        return b;
    }

    protected Button Check<T>(string text, HashSet<T> set, T value, float x, float y, float width) =>
        Check(text, x, y, width, false, on =>
        {
            if (on) set.Add(value);
            else set.Remove(value);
            Filter();
        });

    protected void MakeToggle(Button b, Action<bool> toggled)
    {
        b.Toggled += on => GameUi.Press(() => toggled(on));
        // A toggle does not raise Pressed by itself for a controller's select, so flip it there. A button in a group
        // stays down when it is selected again.
        GameUi.PressOnSelect(b);
        b.Pressed += () => { if (GameUi.UsingController) b.ButtonPressed = b.ButtonGroup != null || !b.ButtonPressed; };
        AddFilter(b);
    }

    // ---------------------------------------------------------------- pieces

    public static StyleBoxFlat Style(Color fill, Color edge, int border, int radius)
    {
        var s = new StyleBoxFlat { BgColor = fill, BorderColor = edge, DrawCenter = fill.A > 0 };
        s.SetBorderWidthAll(border);
        s.SetCornerRadiusAll(radius);
        return s;
    }

    /// <summary>A button that is only an outline, drawn while it is hovered or focused.</summary>
    public static Button Clear(Button b, Color outline)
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

    protected static Button SmallButton(Color fill, Action pressed)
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

    protected Button MinusButton(Action remove)
    {
        var b = SmallButton(new Color("A63A38"), () => Change(remove));
        GameUi.Place(b, GameUi.Box(GameUi.Cream), 10, 16, 16, 4);
        return b;
    }

    // ---------------------------------------------------------------- for the test driver

    public int RowCount => _rows.Count;
    public Button? FilterAt(int index) => index < _filters.Count ? _filters[index] : null;
    public void ScrollTo(int y) => Scroll.ScrollVertical = y;
    public IEnumerable<Control> Buttons =>
        GridLines.SelectMany(l => l).Cast<Control>().Concat(_filters).Concat(_warnings.GetChildren().OfType<Control>())
            .Concat(_rows.SelectMany(r => r.Buttons)).Append(Bottom);
    public string Warnings => $"{_warnings.GetChildCount()} boxes, list shows {(int)_listScroll.Size.Y} of {(int)_listScroll.GetChild<Control>(0).Size.Y}, scrolled {_listScroll.ScrollVertical}";
    public void FocusLastRow() => (_rows.Count > 0 ? _rows[^1].Buttons[^1] : Bottom).GrabFocus();
}
