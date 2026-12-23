using Godot;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// The stone sign that hangs from the top bar during a duel, with the turn clock on it. Shapes and sizes are the design's
/// (docs/duel-turn-sign.md); the banner font is the installed game's. Nothing on it takes the mouse.
/// It lives among the game's own run UI, under the top bar and everything that opens over it, and slides down to
/// stay clear of a long relic row.
/// </summary>
internal sealed class DuelSign
{
    private const float Width = 540, Height = 132;
    private static readonly Color Outline = new("10202B"), Red = new("F0705A");

    private static readonly Vector2[] Outer = Points(6, 0, 534, 0, 529, 44, 536, 78, 516, 116, 452, 112, 430, 126, 300, 121,
        276, 127, 150, 120, 96, 125, 26, 114, 5, 84, 12, 40);
    private static readonly Vector2[] Inner = Points(20, 0, 519, 0, 515, 45, 521, 74, 508, 102, 449, 98, 427, 112, 301, 107,
        277, 113, 151, 106, 95, 111, 35, 102, 19, 80, 26, 41);

    public Control Root { get; } = new() { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
    private readonly Control _art = GameUi.Full();
    private readonly Label _title, _line, _clock;
    private DuelSignText _shown;
    private int _ringStep;

    public DuelSign()
    {
        Root.AnchorLeft = Root.AnchorRight = 0.5f;
        Root.OffsetLeft = -Width / 2; Root.OffsetRight = Width / 2;
        Place(DuelSignPlace.Top);
        Root.AddChild(_art);
        _art.Draw += Draw;

        _title = GameUi.Text("", 50, color: GameUi.Gold, centered: false);
        _title.AddThemeFontOverride("font", BannerFont());
        _title.AddThemeColorOverride("font_outline_color", Outline);
        _title.AddThemeConstantOverride("outline_size", 6);
        _line = GameUi.Text("", 28, bold: true, centered: false);
        _clock = GameUi.Text("", 31, bold: true);
        foreach (var label in new[] { _title, _line, _clock }) label.VerticalAlignment = VerticalAlignment.Center;
        GameUi.Place(Root, _title, 172, 4, 356, 56);
        GameUi.Place(Root, _line, 172, 67, 356, 31);
        GameUi.Place(Root, _clock, 60, 8, 94, 94);
    }

    /// <summary>How far below its usual place the sign hangs.</summary>
    public float Drop => Root.OffsetTop - DuelSignPlace.Top;

    /// <summary>Put the sign into the run's UI, drawn before (so under) the top bar, the relics and every screen.</summary>
    public void AddTo(NGlobalUi ui)
    {
        ui.AddChild(Root);
        Node[] above = { ui.TopBar, ui.RelicInventory, ui.Overlays, ui.CapstoneContainer, ui.MapScreen };
        ui.MoveChild(Root, above.Min(node =>
        {
            while (node.GetParent() != ui) node = node.GetParent();
            return node.GetIndex();
        }));
    }

    /// <summary>Slide down just far enough to clear the relics that reach under the sign.</summary>
    public void Follow(NGlobalUi ui)
    {
        var sign = Root.GetGlobalRect();
        var relics = ui.RelicInventory.GetChildren().OfType<Control>().Where(c => c.IsVisibleInTree())
            .Select(c => c.GetGlobalRect())
            .Select(r => (r.Position.X, r.End.X, r.End.Y));
        Place(DuelSignPlace.TopFor(sign.Position.X, sign.End.X, relics));
    }

    private void Place(float top)
    {
        Root.OffsetTop = top; Root.OffsetBottom = top + Height;
    }

    /// <summary>The map, the deck and the pause menu cover the fight: the sign is not left showing through them.</summary>
    public static bool Covered => NMapScreen.Instance?.IsOpen == true || NCapstoneContainer.Instance?.InUse == true;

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
        _art.QueueRedraw();
    }

    private void Draw()
    {
        bool red = _shown.SuddenDeath;
        _art.DrawColoredPolygon(Outer, new Color(red ? "6E2224" : "2B4453"));
        Closed(Inner, new Color(red ? "A63A38" : "41616F"), 3);
        Closed(Outer, red ? Colors.Black : GameUi.DarkBox, 6);

        var centre = new Vector2(107, 55);
        _art.DrawCircle(centre, 47, GameUi.DarkBox, true, -1, true);
        _art.DrawArc(centre, 45, 0, Mathf.Tau, 72, Colors.Black, 4, true);
        float left = _ringStep / 360f;
        if (left > 0) _art.DrawArc(centre, 38, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * left, 72, _shown.RingRed ? Red : GameUi.Gold, 8, true);
    }

    private void Closed(Vector2[] points, Color color, float width) =>
        _art.DrawPolyline(points.Append(points[0]).ToArray(), color, width, true);

    private static Vector2[] Points(params float[] xy) =>
        Enumerable.Range(0, xy.Length / 2).Select(i => new Vector2(xy[2 * i], xy[2 * i + 1])).ToArray();

    /// <summary>The font of the game's own "Player Turn" banner, read off its scene.</summary>
    private static Font BannerFont()
    {
        try
        {
            var banner = GameUi.Scene("combat/player_turn_banner").Instantiate();
            var font = banner.GetNode<Label>("Label").GetThemeFont("font");
            banner.Free();
            ModEntry.Log.Info("[match] duel sign font: " + font.ResourcePath);
            return font;
        }
        catch (Exception e)
        {
            ModEntry.Log.Error("[match] duel sign font: " + e);
            return GameUi.Kreon(bold: true);
        }
    }
}
