using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// "Opponent played last turn": a stone tablet at the right edge with a line for each card or potion. Hovering a line, or
/// moving to it with a controller, shows the card (<see cref="PlayedHover"/>). It hangs where the signs hang, under the
/// relics and every screen, and lives only as long as the combat room it was made for.
/// </summary>
internal sealed class PlayedTablet : StoneSign
{
    private const float ListLeft = 8, BarX = 153, BarY = 76, BarWidth = 10;
    private const int NameSize = 20, CountSize = 19, SmallestName = 11;

    private readonly ScrollContainer _scroll = new()
    {
        HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        VerticalScrollMode = ScrollContainer.ScrollMode.ShowNever, // the bar is our own, where the design has it
        FollowFocus = true,
    };
    private readonly VBoxContainer _box = new() { MouseFilter = Control.MouseFilterEnum.Pass };
    private readonly VScrollBar _bar = new() { FocusMode = Control.FocusModeEnum.None };
    private readonly List<PlayedRow> _rows = new();
    private readonly PlayedHover _hover = new();
    private readonly NGlobalUi _ui;
    private readonly NCombatRoom _room;
    private readonly SceneTree _tree;
    private PlayedRow? _selected;
    private bool _hidVersion, _blocked, _removed;

    public PlayedTablet(NGlobalUi ui, NCombatRoom room) : base(PlayedList.Width, PlayedList.Height(1))
    {
        _ui = ui;
        _room = room;
        _tree = (SceneTree)Engine.GetMainLoop();
        Root.AnchorLeft = Root.AnchorRight = 1;

        Heading("Opponent played", 21, GameUi.Gold, 12);
        Heading("last turn", 19, GameUi.Cream, 38);
        _box.AddThemeConstantOverride("separation", 0);
        _scroll.AddChild(_box);
        Root.AddChild(_scroll);
        StyleBar();
        Root.AddChild(_bar);
        _bar.ValueChanged += v => _scroll.ScrollVertical = (int)v;
        _scroll.GetVScrollBar().ValueChanged += v => _bar.SetValueNoSignal(v);

        AddTo(ui);
        _hover.AddTo(ui);
        _tree.ProcessFrame += Frame;
    }

    protected override float UsualTop => PlayedList.Top;

    protected override (float Left, float Right) Sides(float width) => (-PlayedList.FromRight, -PlayedList.FromRight + width);

    public bool Alive => GodotObject.IsInstanceValid(Root) && GodotObject.IsInstanceValid(_room) && NCombatRoom.Instance == _room;

    public void Show(IReadOnlyList<PlayedLine> lines)
    {
        bool hadFocus = _rows.Any(r => r.HasFocus()); // the focused line is about to go
        Select(null);
        foreach (var row in _rows) { _box.RemoveChild(row); row.QueueFree(); }
        _rows.Clear();
        bool scrolls = PlayedList.Scrolls(lines.Count);
        float width = (scrolls ? BarX - 3 : PlayedList.Width - ListLeft) - ListLeft;
        foreach (var line in lines)
        {
            var row = Row(line, width);
            _rows.Add(row);
            _box.AddChild(row);
        }
        float height = Math.Min(lines.Count, PlayedList.Shown) * PlayedList.LineHeight;
        Resize(PlayedList.Width, PlayedList.Height(lines.Count));
        _scroll.Position = new Vector2(ListLeft, PlayedList.FirstLine);
        _scroll.Size = new Vector2(width, height);
        _scroll.ScrollVertical = 0;
        _bar.Visible = scrolls;
        _bar.Position = new Vector2(BarX, BarY);
        _bar.Size = new Vector2(BarWidth, height - 4);
        _bar.MaxValue = lines.Count * PlayedList.LineHeight;
        _bar.Page = height;
        _bar.SetValueNoSignal(0);
        if (hadFocus) ActiveScreenContext.Instance.FocusOnDefaultControl();
    }

    public int Count => _rows.Count;
    public int PotionLine => _rows.FindIndex(r => r.Line.Potion);

    /// <summary>TEST-ONLY: moves to a line as a controller would, or off the list with -1.</summary>
    public void FocusLine(int line)
    {
        if (line >= 0) _rows[line].GrabFocus();
        else ActiveScreenContext.Instance.FocusOnDefaultControl();
    }

    /// <summary>Safe to call again: the frame hook removes a tablet whose room is gone, and so does the next duel's reset.</summary>
    public void Remove()
    {
        if (_removed) return;
        _removed = true;
        _tree.ProcessFrame -= Frame;
        RestoreVersion();
        _hover.Free();
        if (GodotObject.IsInstanceValid(Root)) Root.QueueFree();
    }

    private void Frame()
    {
        try
        {
            if (!Alive) { Remove(); return; }
            bool shown = _rows.Count > 0 && !Covered;
            // Read first: Godot drops the focus itself when a line is hidden or stops taking it.
            bool hadFocus = _rows.Any(r => r.HasFocus());
            if (Root.Visible && !shown) Select(null);
            Root.Visible = shown;
            if (shown) Follow(_ui);
            // The version text in the corner would show through the tablet's usual place.
            if (shown && Drop <= 0) HideVersion(); else RestoreVersion();
            // While a card is being aimed, or a turn is being played out (the controller is on Skip then), the tablet takes
            // neither the mouse nor the controller, so it can't get in the way.
            bool blocked = HeldDisplay.Playing || NTargetManager.Instance.IsInSelection || NPlayerHand.Instance?.InCardPlay == true;
            if (blocked != _blocked) { _blocked = blocked; if (blocked) Select(null); }
            foreach (var row in _rows)
            {
                row.MouseFilter = blocked ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Pass;
                row.FocusMode = blocked || !shown ? Control.FocusModeEnum.None : Control.FocusModeEnum.All;
            }
            _scroll.MouseFilter = _bar.MouseFilter = blocked ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Stop;
            _box.MouseFilter = blocked ? Control.MouseFilterEnum.Ignore : Control.MouseFilterEnum.Pass;
            Navigate(shown && !blocked);
            if (hadFocus && (!shown || blocked)) ActiveScreenContext.Instance.FocusOnDefaultControl();
        }
        catch (Exception e)
        {
            ModEntry.Log.Error("[duel] played list: " + e);
            Remove();
        }
    }

    /// <summary>A controller moves up from a fighter into the list, line by line, and leaves it downwards or to the left.</summary>
    private void Navigate(bool open)
    {
        var first = open ? _rows[0].GetPath() : null;
        NodePath? back = null;
        foreach (var creature in _room.CreatureNodes)
        {
            var hitbox = creature.Hitbox;
            var top = hitbox.FocusNeighborTop;
            // Only where nothing else is above: orbs and the game's own links stay.
            bool free = top == null || top.IsEmpty || top == hitbox.GetPath() || _rows.Any(r => r.GetPath() == top);
            if (free) hitbox.FocusNeighborTop = first ?? hitbox.GetPath();
            if (back == null || creature.Entity == DuelBridge.Opponent) back = hitbox.GetPath();
        }
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            row.FocusNeighborTop = i == 0 ? row.GetPath() : _rows[i - 1].GetPath();
            row.FocusNeighborBottom = i < _rows.Count - 1 ? _rows[i + 1].GetPath() : back ?? row.GetPath();
            row.FocusNeighborLeft = back ?? row.GetPath();
            row.FocusNeighborRight = row.GetPath();
        }
    }

    private void Select(PlayedRow? row)
    {
        if (row == _selected) return;
        if (_selected != null && GodotObject.IsInstanceValid(_selected)) _selected.Selected = false;
        _selected = row;
        _hover.Clear();
        if (row == null || _blocked) return;
        row.Selected = true;
        _hover.Show(row.Line, Root.GetGlobalRect().Position.X, row.GetGlobalRect().Position.Y);
    }

    private PlayedRow Row(PlayedLine line, float width)
    {
        var row = new PlayedRow(line)
        {
            CustomMinimumSize = new Vector2(width, PlayedList.LineHeight),
            MouseFilter = Control.MouseFilterEnum.Pass, // the wheel goes on to the list
            FocusMode = Control.FocusModeEnum.All,
        };
        row.MouseEntered += () => Select(row);
        row.MouseExited += () => { if (_selected == row) Select(null); };
        row.FocusEntered += () => Select(row);
        row.FocusExited += () => { if (_selected == row) Select(null); };

        float left = 6 + (line.Potion ? 18 : 0), right = 4;
        if (line.Count > 1)
        {
            var count = GameUi.Text($"x{line.Count}", CountSize, bold: true, color: GameUi.Gold, centered: false);
            count.HorizontalAlignment = HorizontalAlignment.Right;
            count.VerticalAlignment = VerticalAlignment.Center;
            float wide = TextWidth(count, count.Text, CountSize);
            GameUi.Place(row, count, width - right - wide, 0, wide, PlayedList.LineHeight);
            right += wide + 4;
        }
        var name = GameUi.Text(PlayName(line.Play), NameSize, bold: true, color: line.Upgraded ? StsColors.green : GameUi.Cream, centered: false);
        float room = width - left - right;
        int size = NameSize;
        while (size > SmallestName && TextWidth(name, name.Text, size) > room) size--;
        name.AddThemeFontSizeOverride("font_size", size);
        name.ClipText = true;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        name.VerticalAlignment = VerticalAlignment.Center;
        GameUi.Place(row, name, left, 0, room, PlayedList.LineHeight);
        return row;
    }

    private static float TextWidth(Label label, string text, int size) =>
        Mathf.Ceil(label.GetThemeFont("font").GetStringSize(text, HorizontalAlignment.Left, -1, size).X);

    /// <summary>The card's or potion's title in this player's language.</summary>
    internal static string PlayName(Play p)
    {
        if (!p.Has(PlayTraits.Potion)) return p.Label;
        return ModelDb.AllPotions.FirstOrDefault(m => m.Id.Entry == p.Label)?.Title.GetFormattedText() ?? p.Label;
    }

    private void Heading(string text, int size, Color color, float y)
    {
        var label = GameUi.Text(text, size, bold: true, color: color);
        GameUi.Place(Root, label, 0, y, PlayedList.Width, size + 6);
    }

    private void HideVersion()
    {
        if (_hidVersion || !GodotObject.IsInstanceValid(_ui) || !_ui.DebugInfo.Visible) return;
        _ui.DebugInfo.Visible = false;
        _hidVersion = true;
    }

    private void RestoreVersion()
    {
        if (!_hidVersion) return;
        _hidVersion = false;
        if (GodotObject.IsInstanceValid(_ui)) _ui.DebugInfo.Visible = true;
    }

    private void StyleBar()
    {
        var track = new StyleBoxFlat { BgColor = GameUi.DarkBox, ContentMarginLeft = BarWidth / 2, ContentMarginRight = BarWidth / 2 };
        var thumb = new StyleBoxFlat { BgColor = GameUi.Gold };
        track.SetCornerRadiusAll(4);
        thumb.SetCornerRadiusAll(4);
        _bar.AddThemeStyleboxOverride("scroll", track);
        _bar.AddThemeStyleboxOverride("scroll_focus", track);
        foreach (var name in new[] { "grabber", "grabber_highlight", "grabber_pressed" }) _bar.AddThemeStyleboxOverride(name, thumb);
    }

    protected override void Draw()
    {
        float w = Root.Size.X, h = Root.Size.Y;
        Vector2[] outer =
        {
            new(6, 0), new(w - 6, 0), new(w - 2, h * 0.3f), new(w, h * 0.62f), new(w - 4, h - 5), new(w * 0.7f, h - 2),
            new(w * 0.45f, h), new(w * 0.2f, h - 3), new(3, h - 6), new(0, h * 0.55f), new(3, h * 0.24f),
        };
        Vector2[] inner =
        {
            new(12, 6), new(w - 12, 6), new(w - 8, h * 0.3f), new(w - 6, h * 0.62f), new(w - 10, h - 11), new(w * 0.7f, h - 8),
            new(w * 0.45f, h - 6), new(w * 0.2f, h - 9), new(9, h - 12), new(6, h * 0.55f), new(9, h * 0.24f),
        };
        Art.DrawColoredPolygon(outer, new Color("2B4453"));
        Art.DrawPolyline(inner.Append(inner[0]).ToArray(), new Color("41616F"), 3, true);
        Art.DrawPolyline(outer.Append(outer[0]).ToArray(), GameUi.DarkBox, 6, true);
        // The carved line under the heading.
        Art.DrawLine(new Vector2(14, 69), new Vector2(w - 14, 69), GameUi.DarkBox, 3, true);
        Art.DrawLine(new Vector2(14, 71.5f), new Vector2(w - 14, 71.5f), new Color("41616F"), 2, true);
    }

    /// <summary>One line: its highlight, and the flask that marks a potion.</summary>
    private sealed class PlayedRow : Control
    {
        public PlayedLine Line { get; }
        private bool _selected;

        public PlayedRow(PlayedLine line)
        {
            Line = line;
            Draw += DrawRow;
        }

        public bool Selected
        {
            set { _selected = value; QueueRedraw(); }
        }

        private void DrawRow()
        {
            if (_selected)
            {
                var box = new Rect2(1, 1, Size.X - 2, Size.Y - 2);
                DrawRect(box, new Color("41616F"));
                DrawRect(box, GameUi.Gold, filled: false, width: 2);
            }
            if (!Line.Potion) return;
            Vector2[] flask = { new(11, 9), new(17, 9), new(17, 15), new(22, 25), new(20, 27), new(8, 27), new(6, 25), new(11, 15) };
            DrawColoredPolygon(flask, GameUi.Gold);
            DrawLine(new Vector2(9, 8), new Vector2(19, 8), GameUi.Gold, 2);
        }
    }
}
