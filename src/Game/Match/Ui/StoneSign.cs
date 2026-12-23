using Godot;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// A stone sign hanging from the top bar, with gold banner lettering. Shapes are the design's (docs/duel-turn-sign.md),
/// stretched to the size asked for; the banner font is the installed game's. Nothing on it takes the mouse.
/// It lives among the game's own run UI, under the top bar and everything that opens over it, and slides down to
/// stay clear of a long relic row.
/// </summary>
internal abstract class StoneSign
{
    /// <summary>The size the shapes were drawn at.</summary>
    protected const float DrawnWidth = 540, DrawnHeight = 132;
    private static readonly Color TitleOutline = new("10202B");

    private static readonly Vector2[] Outer = Points(6, 0, 534, 0, 529, 44, 536, 78, 516, 116, 452, 112, 430, 126, 300, 121,
        276, 127, 150, 120, 96, 125, 26, 114, 5, 84, 12, 40);
    private static readonly Vector2[] Inner = Points(20, 0, 519, 0, 515, 45, 521, 74, 508, 102, 449, 98, 427, 112, 301, 107,
        277, 113, 151, 106, 95, 111, 35, 102, 19, 80, 26, 41);

    public Control Root { get; } = new() { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
    protected Control Art { get; } = GameUi.Full();
    private Vector2 _size;

    protected StoneSign(float width, float height)
    {
        Root.AnchorLeft = Root.AnchorRight = 0.5f;
        Resize(width, height);
        Root.AddChild(Art);
        Art.Draw += Draw;
    }

    protected void Resize(float width, float height)
    {
        _size = new Vector2(width, height);
        (Root.OffsetLeft, Root.OffsetRight) = Sides(width);
        Place(Root.Visible ? Root.OffsetTop : UsualTop);
        Art.QueueRedraw();
    }

    /// <summary>The left and right edges, measured from the anchor: the middle of the screen unless a sign says otherwise.</summary>
    protected virtual (float Left, float Right) Sides(float width) => (-width / 2, width / 2);

    /// <summary>Where the sign hangs while no relic reaches it.</summary>
    protected virtual float UsualTop => DuelSignPlace.Top;

    /// <summary>How far below its usual place the sign hangs.</summary>
    public float Drop => Root.OffsetTop - UsualTop;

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
        Place(Math.Max(UsualTop, DuelSignPlace.TopFor(sign.Position.X, sign.End.X, relics)));
    }

    private void Place(float top)
    {
        Root.OffsetTop = top; Root.OffsetBottom = top + _size.Y;
    }

    /// <summary>The map, the deck and the pause menu cover the room: a sign is not left showing through them.</summary>
    public static bool Covered => NMapScreen.Instance?.IsOpen == true || NCapstoneContainer.Instance?.InUse == true;

    /// <summary>A line of the sign's gold banner lettering.</summary>
    protected static Label Banner(int size, bool centered)
    {
        var label = GameUi.Text("", size, color: GameUi.Gold, centered: centered);
        label.AddThemeFontOverride("font", BannerFont());
        label.AddThemeColorOverride("font_outline_color", TitleOutline);
        label.AddThemeConstantOverride("outline_size", 6);
        label.VerticalAlignment = VerticalAlignment.Center;
        return label;
    }

    protected virtual bool DrawnRed => false;

    protected virtual void Draw()
    {
        bool red = DrawnRed;
        Art.DrawColoredPolygon(Stretched(Outer), new Color(red ? "6E2224" : "2B4453"));
        Closed(Stretched(Inner), new Color(red ? "A63A38" : "41616F"), 3);
        Closed(Stretched(Outer), red ? Colors.Black : GameUi.DarkBox, 6);
    }

    private Vector2[] Stretched(Vector2[] drawn) =>
        drawn.Select(p => p * _size / new Vector2(DrawnWidth, DrawnHeight)).ToArray();

    private void Closed(Vector2[] points, Color color, float width) =>
        Art.DrawPolyline(points.Append(points[0]).ToArray(), color, width, true);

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
