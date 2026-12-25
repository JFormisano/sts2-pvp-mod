using Godot;

namespace Sts2Pvp.Game;

/// <summary>Where a controller's directions go on a builder page.</summary>
internal abstract partial class BuilderPage
{
    /// <summary>Where each direction goes, so that a controller never lands on something scrolled out of sight by luck.</summary>
    protected void LinkFocus()
    {
        if (_filters.Count == 0) return;
        var lines = GridLines;
        var toList = _rows.Count > 0 ? (Control)_rows[0].Buttons[0] : Bottom;
        var toGridBack = lines.Count > 0 ? (Control)lines[0][^1] : _filters[0];
        var boxes = _warnings.GetChildren().OfType<Control>().ToList();
        var aboveRows = boxes.Count > 0 ? boxes[^1] : (Control)_tab;
        Builder.LinkTabsDown(FirstControl);

        for (int i = 0; i < boxes.Count; i++)
            Link(boxes[i], toGridBack, i > 0 ? boxes[i - 1] : _tab, boxes[i], i + 1 < boxes.Count ? boxes[i + 1] : toList);

        for (int l = 0; l < lines.Count; l++)
            for (int i = 0; i < lines[l].Count; i++)
            {
                var from = lines[l][i];
                Link(from,
                    i > 0 ? lines[l][i - 1] : _filters[0],
                    l > 0 ? lines[l - 1][Math.Min(i, lines[l - 1].Count - 1)] : _tab,
                    i + 1 < lines[l].Count ? lines[l][i + 1] : toList,
                    l + 1 < lines.Count ? lines[l + 1][Math.Min(i, lines[l + 1].Count - 1)] : from);
            }

        var filterLines = FilterLines;
        var grid = lines.Count > 0 ? lines[0][0] : toList;
        for (int line = 0; line < filterLines.Length; line++)
            for (int i = 0; i < filterLines[line].Length; i++)
            {
                Control Near(int other)
                {
                    if (other < 0) return _tab;
                    if (other >= filterLines.Length) return _filters[filterLines[line][i]];
                    // The five costs are narrower than the columns above them.
                    int at = filterLines[line].Length > 2 ? (i < 2 ? 0 : 1) : i;
                    return _filters[filterLines[other][Math.Min(at, filterLines[other].Length - 1)]];
                }
                var from = _filters[filterLines[line][i]];
                Link(from,
                    i > 0 ? _filters[filterLines[line][i - 1]] : from,
                    Near(line - 1),
                    i + 1 < filterLines[line].Length ? _filters[filterLines[line][i + 1]] : grid,
                    Near(line + 1));
            }

        for (int r = 0; r < _rows.Count; r++)
        {
            var buttons = _rows[r].Buttons;
            for (int c = 0; c < buttons.Length; c++)
                Link(buttons[c],
                    c > 0 ? buttons[c - 1] : toGridBack,
                    r > 0 ? _rows[r - 1].Buttons[c] : aboveRows,
                    c + 1 < buttons.Length ? buttons[c + 1] : buttons[c],
                    r + 1 < _rows.Count ? _rows[r + 1].Buttons[c] : Bottom);
        }
        Link(Bottom, toGridBack, _rows.Count > 0 ? _rows[^1].Buttons[0] : aboveRows, Bottom, Bottom);
    }

    private static void Link(Control from, Control left, Control top, Control right, Control bottom)
    {
        from.FocusNeighborLeft = from.GetPathTo(left);
        from.FocusNeighborTop = from.GetPathTo(top);
        from.FocusNeighborRight = from.GetPathTo(right);
        from.FocusNeighborBottom = from.GetPathTo(bottom);
    }

    /// <summary>Following focus alone would cut off what hangs outside the button, such as a card's pill. Only for a
    /// controller: a mouse click also focuses, and must not move what was clicked.</summary>
    protected void KeepInView(Control button, Control whole) => button.FocusEntered += () => Callable.From(() =>
    {
        if (!GameUi.UsingController || !GodotObject.IsInstanceValid(whole) || !whole.IsInsideTree()) return;
        if (GridLines.Count > 0 && GridLines[0].Contains(button)) Scroll.ScrollVertical = 0;
        else Scroll.EnsureControlVisible(whole);
    }).CallDeferred();

    /// <summary>What sits above the first row of the list, such as the starting relic, takes no focus, so following focus
    /// alone leaves it scrolled off. Not where many warnings would then push that first row out of sight.</summary>
    private void ShowListTop(Button first) => first.FocusEntered += () => Callable.From(() =>
    {
        if (!GameUi.UsingController || !GodotObject.IsInstanceValid(first) || !first.IsInsideTree()) return;
        float end = first.GetGlobalRect().End.Y - _listScroll.GetChild<Control>(0).GlobalPosition.Y;
        if (end <= _listScroll.Size.Y) _listScroll.ScrollVertical = 0;
    }).CallDeferred();
}
