using Godot;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// The sign that hangs during a duel, with the turn clock on it. Shapes and sizes are the design's
/// (docs/duel-turn-sign.md).
/// </summary>
internal sealed class DuelSign : StoneSign
{
    private static readonly Color Red = new("F0705A");

    private readonly Label _title, _line, _clock;
    private DuelSignText _shown;
    private int _ringStep;

    public DuelSign() : base(DrawnWidth, DrawnHeight)
    {
        _title = Banner(50, centered: false);
        _line = GameUi.Text("", 28, bold: true, centered: false);
        _clock = GameUi.Text("", 31, bold: true);
        foreach (var label in new[] { _line, _clock }) label.VerticalAlignment = VerticalAlignment.Center;
        GameUi.Place(Root, _title, 172, 4, 356, 56);
        GameUi.Place(Root, _line, 172, 67, 356, 31);
        GameUi.Place(Root, _clock, 60, 8, 94, 94);
    }

    /// <summary>The map, the deck and the pause menu cover the fight: the sign is not left showing through them.</summary>
    public static bool Covered => NMapScreen.Instance?.IsOpen == true || UnderCapstone;

    public void Show(DuelSignText now)
    {
        int ringStep = (int)(now.Ring * 360); // redraw once a degree, not every frame
        if (now with { Ring = 0 } == _shown with { Ring = 0 } && ringStep == _ringStep) return;
        _shown = now; _ringStep = ringStep;
        _title.Text = now.Title;
        _line.Text = now.Line;
        _clock.Text = now.Clock;
        _line.AddThemeColorOverride("font_color", now.Urgent ? Red : GameUi.Cream);
        _clock.AddThemeColorOverride("font_color", now.Urgent ? Red : GameUi.Cream);
        Art.QueueRedraw();
    }

    protected override bool DrawnRed => _shown.SuddenDeath;

    protected override void Draw()
    {
        base.Draw();
        var centre = new Vector2(107, 55);
        Art.DrawCircle(centre, 47, GameUi.DarkBox, true, -1, true);
        Art.DrawArc(centre, 45, 0, Mathf.Tau, 72, Colors.Black, 4, true);
        float left = _ringStep / 360f;
        if (left > 0) Art.DrawArc(centre, 38, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * left, 72, _shown.RingRed ? Red : GameUi.Gold, 8, true);
    }
}
