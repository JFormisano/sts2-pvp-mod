using Godot;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

namespace Sts2Pvp.Game;

/// <summary>
/// Outside duels: one line saying how far the opponent has climbed, on the duel sign's stone and in its lettering.
/// It stays up on the map, under the deck, the pause menu and the game's card screens.
/// </summary>
internal sealed class OpponentSign : StoneSign
{
    private const int FontSize = 40;
    private const float Height = 72, Padding = 40;

    private readonly Label _text = Banner(FontSize, centered: true);

    public OpponentSign() : base(DrawnWidth, Height) => GameUi.Place(Root, _text, 0, 2, DrawnWidth, 58);

    public void Show(string text)
    {
        if (text == _text.Text) return;
        _text.Text = text;
        float width = Mathf.Ceil(_text.GetThemeFont("font").GetStringSize(text, HorizontalAlignment.Left, -1, FontSize).X) + 2 * Padding;
        Resize(width, Height);
        _text.Size = new Vector2(width, 58);
    }

    /// <summary>Over the map while it is open, which is otherwise drawn over the sign; else back under everything.</summary>
    public void FollowMap(NGlobalUi ui)
    {
        int at = Root.GetIndex();
        if (NMapScreen.Instance?.IsOpen == true)
        {
            if (at < IndexIn(ui, ui.MapScreen)) ui.MoveChild(Root, IndexIn(ui, ui.CapstoneContainer) - 1);
        }
        else if (at > IndexIn(ui, ui.Overlays)) ui.MoveChild(Root, IndexIn(ui, ui.Overlays));
    }
}
