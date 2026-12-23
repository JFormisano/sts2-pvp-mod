using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace Sts2Pvp.Game;

/// <summary>
/// The pieces the PVP screens are built from, after docs/pvp-menu-design.md. Scenes, textures and fonts are the installed
/// game's own, loaded at run time; only what the game has no piece for (teal buttons, fields, dark backings) is drawn here.
/// </summary>
internal static class GameUi
{
    public static readonly Color Gold = new("EFC851"), Cream = new("FFF6E2"), Quiet = new("A9BBB8"), Rival = new("F0705A"),
        Dim = new("0C161DB8"), Backing = new("05080B8C"), DarkBox = new("182833"), ReadyGreen = new("8CC265");

    public const int TitleSize = 36, ButtonSize = 30, BodySize = 26, SmallSize = 22;

    public static PackedScene Scene(string path) => PreloadManager.Cache.GetScene("res://scenes/" + path + ".tscn");

    public static Font Kreon(bool bold) => ResourceLoader.Load<Font>($"res://themes/kreon_{(bold ? "bold" : "regular")}_shared.tres");

    public static void Press(Action action)
    {
        try { action(); }
        catch (Exception e) { ModEntry.Log.Error("[match] button: " + e); }
    }

    public static bool UsingController => NControllerManager.Instance?.IsUsingDirectionalNavigation == true;

    /// <summary>For a popup or the lobby: Enter must not press a button left focused underneath.</summary>
    public static void DropFocus() => ((SceneTree)Engine.GetMainLoop()).Root.GuiReleaseFocus();

    // ---------------------------------------------------------------- text

    public static Label Text(string text, int size = BodySize, bool bold = false, Color? color = null, bool centered = true)
    {
        var l = new Label
        {
            Text = text,
            HorizontalAlignment = centered ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        l.AddThemeFontOverride("font", Kreon(bold));
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", color ?? Cream);
        l.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.85f));
        l.AddThemeConstantOverride("shadow_offset_x", 0);
        l.AddThemeConstantOverride("shadow_offset_y", 3);
        l.AddThemeConstantOverride("shadow_outline_size", 3);
        return l;
    }

    /// <summary>A line of text across <paramref name="width"/>, wrapped, at a place on the 1920 x 1080 screen (or inside a parent).</summary>
    public static Label TextAt(Control parent, float x, float y, float width, string text, int size = BodySize,
        bool bold = false, Color? color = null, bool centered = true)
    {
        var l = Text(text, size, bold, color, centered);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.CustomMinimumSize = new Vector2(width, 0);
        Place(parent, l, x, y, width, 0);
        return l;
    }

    /// <summary>A loadout problem: what to do in red, then why. Sizes itself to its text.</summary>
    public static RichTextLabel Problem(int size, float width)
    {
        var l = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(width, 0),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        l.AddThemeFontOverride("normal_font", Kreon(bold: false));
        l.AddThemeFontOverride("bold_font", Kreon(bold: true));
        l.AddThemeFontSizeOverride("normal_font_size", size);
        l.AddThemeFontSizeOverride("bold_font_size", size);
        l.AddThemeColorOverride("default_color", Cream);
        return l;
    }

    public static string ProblemMarkup(string problem)
    {
        int end = problem.IndexOf(". ", StringComparison.Ordinal);
        var (what, why) = end < 0 ? (problem, "") : (problem[..(end + 1)], problem[(end + 1)..]);
        return $"[center][b][color=#{Rival.ToHtml(false)}]{what}[/color][/b]{why}[/center]";
    }

    // ---------------------------------------------------------------- layout

    /// <summary>
    /// Puts a control where the design has it. The design is drawn on 1920 x 1080; on a wider or taller window everything
    /// stays around the middle of the screen.
    /// </summary>
    public static T OnScreen<T>(Control parent, T child, float x, float y, float width, float height) where T : Control
    {
        child.AnchorLeft = child.AnchorRight = child.AnchorTop = child.AnchorBottom = 0.5f;
        child.OffsetLeft = x - 960; child.OffsetTop = y - 540;
        child.OffsetRight = x - 960 + width; child.OffsetBottom = y - 540 + height;
        parent.AddChild(child);
        return child;
    }

    public static T Place<T>(Control parent, T child, float x, float y, float width, float height) where T : Control
    {
        child.Position = new Vector2(x, y);
        child.Size = new Vector2(width, height);
        parent.AddChild(child);
        return child;
    }

    /// <summary>A control covering the whole of its parent that lets the mouse through.</summary>
    public static Control Full()
    {
        var c = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        c.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return c;
    }

    public static ColorRect Box(Color color) => new() { Color = color, MouseFilter = Control.MouseFilterEnum.Ignore };

    private static StyleBoxFlat Flat(Color fill, Color edge, int border, int radius)
    {
        var s = new StyleBoxFlat { BgColor = fill, BorderColor = edge };
        s.SetBorderWidthAll(border);
        s.SetCornerRadiusAll(radius);
        return s;
    }

    public static Panel Backed(float radius = 10) => RoundBox(Backing, (int)radius);

    public static Panel RoundBox(Color color, int radius)
    {
        var p = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        p.AddThemeStyleboxOverride("panel", Flat(color, color, 0, radius));
        return p;
    }

    // ---------------------------------------------------------------- controls

    /// <summary>
    /// A controller's A, and Space in the game's keyboard-only mode, reach a button as the game's select action. The game
    /// leaves Godot's own ui_accept with no keys, so a Godot button takes neither for a press. Like the game's own buttons,
    /// this one acts on release.
    /// </summary>
    internal static void PressOnSelect(Button b)
    {
        bool down = false;
        b.FocusExited += () => down = false;
        b.GuiInput += e =>
        {
            if (b.Disabled || e is not InputEventAction || !UsingController) return;
            if (e.IsActionPressed(MegaInput.select)) down = true;
            else if (down && e.IsActionReleased(MegaInput.select))
            {
                down = false;
                b.EmitSignal(BaseButton.SignalName.Pressed);
            }
        };
    }

    public static Button TealButton(string text, Action onPressed)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.All };
        b.AddThemeFontOverride("font", Kreon(bold: true));
        b.AddThemeFontSizeOverride("font_size", ButtonSize);
        foreach (var name in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" })
            b.AddThemeColorOverride(name, Cream);
        b.AddThemeColorOverride("font_disabled_color", new Color(Cream, 0.4f));
        var normal = Flat(new("2A7472"), new("174746"), 5, 8);
        var hover = Flat(new("338A87"), Gold, 5, 8);
        hover.ShadowColor = new Color(Gold, 0.7f); hover.ShadowSize = 13;
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", Flat(new("21605E"), Gold, 5, 8));
        var focus = Flat(Colors.Transparent, Gold, 5, 8);
        focus.DrawCenter = false; // drawn over the other styles: a controller has to see where it is
        b.AddThemeStyleboxOverride("focus", focus);
        b.AddThemeStyleboxOverride("disabled", Flat(new(new Color("2A7472"), 0.4f), new(new Color("174746"), 0.4f), 5, 8));
        b.MouseEntered += () => SfxCmd.Play("event:/sfx/ui/clicks/ui_hover");
        b.Pressed += () => { SfxCmd.Play("event:/sfx/ui/clicks/ui_click"); Press(onPressed); };
        PressOnSelect(b);
        return b;
    }

    public static LineEdit Field(string text, string placeholder, Action<string> changed)
    {
        var e = new LineEdit { Text = text, PlaceholderText = placeholder };
        e.AddThemeFontOverride("font", Kreon(bold: false));
        e.AddThemeFontSizeOverride("font_size", BodySize);
        e.AddThemeColorOverride("font_color", Cream);
        var style = Flat(new("0C161D"), Colors.Black, 3, 6);
        style.ContentMarginLeft = style.ContentMarginRight = 18;
        e.AddThemeStyleboxOverride("normal", style);
        e.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        e.TextChanged += t => changed(t);
        return e;
    }

    // ---------------------------------------------------------------- the game's own pieces

    /// <summary>The co-op stone popup, without its script driving it. Add it to the tree before using its parts.</summary>
    public static Control StonePopup() => Scene("ui/generic_popup").Instantiate<Control>();

    /// <summary>The stone of the game's popup, stretched to any size.</summary>
    public static TextureRect Stone()
    {
        var popup = Scene("ui/vertical_popup").Instantiate<Control>(); // its script's class is not a TextureRect
        var stone = new TextureRect
        {
            Texture = popup.Get(TextureRect.PropertyName.Texture).As<Texture2D>(),
            Material = popup.Material,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
        };
        popup.Free();
        return stone;
    }

    /// <summary>The game's red ribbon. It slides in once it is in the tree.</summary>
    public static NBackButton AddBackRibbon(Control parent, Action onPressed)
    {
        var back = Scene("ui/back_button").Instantiate<NBackButton>();
        parent.AddChild(back);
        back.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(_ => Press(onPressed)));
        back.Enable();
        return back;
    }

    /// <summary>The game's confirm ribbon. It starts off screen; Enable() brings it in.</summary>
    public static NConfirmButton ConfirmRibbon(Control parent, Action onPressed)
    {
        var confirm = Scene("ui/confirm_button").Instantiate<NConfirmButton>();
        parent.AddChild(confirm);
        confirm.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(_ => Press(onPressed)));
        return confirm;
    }

    /// <summary>The confirm ribbon's picture, darkened, where the ribbon rests once enabled. It is only a picture: it takes
    /// no click, no focus and no key. Starts hidden.</summary>
    public static Control DimmedConfirmRibbon(Control parent)
    {
        var ribbon = Scene("ui/confirm_button").Instantiate<Control>();
        var dimmed = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, Modulate = new Color(0.4f, 0.4f, 0.4f),
            AnchorLeft = 1, AnchorTop = 1, AnchorRight = 1, AnchorBottom = 1,
        };
        // NConfirmButton rests at the window's size less (its right offset + 120, 110 - its bottom offset).
        dimmed.OffsetLeft = -(ribbon.OffsetRight + 120);
        dimmed.OffsetTop = ribbon.OffsetBottom - 110;
        dimmed.OffsetRight = dimmed.OffsetLeft + ribbon.OffsetRight - ribbon.OffsetLeft;
        dimmed.OffsetBottom = dimmed.OffsetTop + ribbon.OffsetBottom - ribbon.OffsetTop;
        // The real button hides its key hint while disabled; the picture has none to hide, so drop it.
        foreach (var hint in ribbon.FindChildren("*", "", true, false).OfType<NHotkeyIcon>().ToList())
        {
            hint.GetParent().RemoveChild(hint);
            hint.Free();
        }
        foreach (var child in ribbon.GetChildren().Where(c => c.Name != "Outline").ToList())
        {
            var parts = child.FindChildren("*", "", true, false).Prepend(child).ToList();
            ribbon.RemoveChild(child);
            foreach (var part in parts)
            {
                part.Owner = null;
                if (part is Control control)
                {
                    control.MouseFilter = Control.MouseFilterEnum.Ignore;
                    control.FocusMode = Control.FocusModeEnum.None;
                }
            }
            dimmed.AddChild(child);
        }
        ribbon.Free();
        parent.AddChild(dimmed);
        return dimmed;
    }

    public static MegaLabel Label(Node root, string path) => root.GetNode<MegaLabel>(path);
    public static MegaRichTextLabel Rich(Node root, string path) => root.GetNode<MegaRichTextLabel>(path);
}
