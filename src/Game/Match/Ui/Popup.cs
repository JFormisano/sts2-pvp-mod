using Godot;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace Sts2Pvp.Game;

/// <summary>
/// The game's stone popup with our words in it: a red button on the left and a green one on the right, or one in the middle.
/// It sits on the mod's own layer rather than in the game's modal container, so nothing the game opens or clears can take
/// away a popup the match is waiting on.
/// </summary>
internal sealed class Popup
{
    /// <param name="Hotkey">False for a button that must be clicked on purpose.</param>
    public record struct Choice(string Text, Action Run, bool Hotkey = true);

    private const string BodyNode = "Description";

    public Control Root { get; }
    private readonly NVerticalPopup _stone;
    private string _body = "";

    /// <summary>The green button, else the red one: what a test presses.</summary>
    public NPopupYesNoButton? Primary { get; }
    public NPopupYesNoButton? Red { get; }

    private NPopupYesNoButton? _padButton;

    public Popup(Node layer, string title, string body, Choice? red = null, Choice? green = null)
    {
        Root = GameUi.Box(GameUi.Dim);
        Root.MouseFilter = Control.MouseFilterEnum.Stop;
        Root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(Root);
        GameUi.DropFocus();
        var holder = GameUi.StonePopup();
        Root.AddChild(holder);
        _stone = holder.GetNode<NVerticalPopup>("VerticalPopup");
        _stone.SetText(title, body);
        _body = body;

        var yes = _stone.YesButton;
        var no = _stone.NoButton;
        yes.Visible = green != null;
        no.Visible = red != null;
        if (green is { } g) { Wire(yes, g, isYes: true); Primary = yes; }
        else yes.DisconnectHotkeys();
        if (red is { } r) { Wire(no, r, isYes: false); Red = no; Primary ??= no; }
        else no.DisconnectHotkeys();
        if ((red == null) != (green == null)) Centre(red != null ? no : yes);
    }

    /// <summary>
    /// For a button that no key presses. It cannot take focus until <see cref="FocusPadButton"/>, so neither opening the
    /// popup nor a click leaves it where a confirm would press it.
    /// </summary>
    public void LetControllerFocus(NPopupYesNoButton button)
    {
        _padButton = button;
        button.FocusMode = Control.FocusModeEnum.None;
        button.FocusExited += () => button.SetDeferred(Control.PropertyName.FocusMode, (int)Control.FocusModeEnum.None);
    }

    /// <summary>A direction was pressed on a controller.</summary>
    public void FocusPadButton()
    {
        if (_padButton == null || !GodotObject.IsInstanceValid(_padButton)) return;
        _padButton.FocusMode = Control.FocusModeEnum.All;
        _padButton.GrabFocus();
    }

    private static void Wire(NPopupYesNoButton button, Choice choice, bool isYes)
    {
        if (choice.Hotkey) button.IsYes = isYes;
        else button.DisconnectHotkeys();
        button.SetText(choice.Text);
        button.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(_ => GameUi.Press(choice.Run)));
    }

    private static void Centre(Control button)
    {
        float top = button.OffsetTop, bottom = button.OffsetBottom;
        button.AnchorLeft = button.AnchorRight = 0.5f;
        button.OffsetLeft = -90; button.OffsetRight = 90;
        button.OffsetTop = top; button.OffsetBottom = bottom;
    }

    /// <summary>For text that changes while the popup is open.</summary>
    public void SetBody(string body)
    {
        if (body == _body) return;
        _body = body;
        GameUi.Rich(_stone, BodyNode).SetTextAutoSize(body);
    }

    /// <summary>Two dark boxes under a shorter body text, for comparing what each side has.</summary>
    public void Compare(string leftName, string leftValue, string rightName, string rightValue)
    {
        var body = GameUi.Rich(_stone, BodyNode);
        body.OffsetBottom = -_stone.Size.Y + 210;
        float width = (_stone.Size.X - 130) / 2;
        for (int i = 0; i < 2; i++)
        {
            var box = GameUi.Place(_stone, GameUi.RoundBox(GameUi.DarkBox, 8), 55 + i * (width + 20), 230, width, 170);
            GameUi.TextAt(box, 0, 30, width, i == 0 ? leftName : rightName, GameUi.ButtonSize, bold: true, color: i == 0 ? GameUi.Gold : GameUi.Rival);
            GameUi.TextAt(box, 4, 80, width - 8, i == 0 ? leftValue : rightValue, GameUi.SmallSize, bold: true);
        }
    }

    public void Close()
    {
        if (GodotObject.IsInstanceValid(Root)) Root.QueueFree();
    }
}
