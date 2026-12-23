using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Events;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// Outside duels: one line saying how far the opponent has climbed, on the duel sign's stone and in its lettering.
/// Like the duel sign it is not shown over the map, the deck or the pause menu.
/// </summary>
internal sealed class OpponentSign : StoneSign
{
    private const int FontSize = 40;
    private const float Height = 72, Padding = 40;

    private readonly Label _text = Banner(FontSize, centered: true);

    /// <summary>
    /// Pushed down by relics, it would be over what this room offers. Ancients and fights keep that space free.
    /// </summary>
    public bool InTheWay => DuelSignPlace.CoversChoices(Root.OffsetBottom) && NRun.Instance is { } run
        && !CombatManager.Instance.IsInProgress
        && (run.RestSiteRoom != null
            || run.EventRoom is { } room && room.Layout is not NAncientEventLayout
            || run.MerchantRoom?.Inventory.IsOpen == true);

    public OpponentSign() : base(DrawnWidth, Height) => GameUi.Place(Root, _text, 0, 2, DrawnWidth, 58);

    public void Show(string text)
    {
        if (text == _text.Text) return;
        _text.Text = text;
        float width = Mathf.Ceil(_text.GetThemeFont("font").GetStringSize(text, HorizontalAlignment.Left, -1, FontSize).X) + 2 * Padding;
        Resize(width, Height);
        _text.Size = new Vector2(width, 58);
    }
}
