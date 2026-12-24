using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.Game;

internal static partial class MatchUi
{
    /// <summary>The duel sign in a duel, the opponent's progress the rest of the run; never both.</summary>
    private static void ShowSigns(IMatchSession match, NetDuelSession? duel, bool shown)
    {
        var ui = NRun.Instance?.GlobalUi;
        _duelSign = Hang(_duelSign, ui, shown && duel != null);
        // Not over the duel's last turn, which is still on screen when the match has already moved on.
        _opponentSign = Hang(_opponentSign, ui, shown && duel == null && !MatchFlow.InDuel && match.Mode == MatchMode.Full); // a custom duel has no climb to report
        StoneSign? up = _duelSign?.Root.Visible == true ? _duelSign : _opponentSign?.Root.Visible == true ? _opponentSign : null;
        _noticeAt!.OffsetTop = _noticeAt.OffsetBottom = up != null ? up.Root.OffsetBottom - 98 : 0; // clear of the sign
        if (shown && duel != null) _duelSign?.Show(DuelSignText.For(duel, duel.IsTiebreaker, duel.Rules, duel.TurnTime));
        else if (shown) _opponentSign?.Show(Opponent(match));
    }

    /// <summary>Makes the sign the first time it is wanted in a run, and shows or hides it.</summary>
    private static T? Hang<T>(T? sign, NGlobalUi? ui, bool wanted) where T : StoneSign, new()
    {
        // A run that is over, or that a rematch replaced, takes its sign with it.
        if (sign != null && (!GodotObject.IsInstanceValid(sign.Root) || ui != null && sign.Root.GetParent() != ui)) sign = null;
        if (sign == null && wanted && ui != null)
        {
            sign = new T();
            sign.AddTo(ui); // the mod's own popups and notices are on a layer above the whole game
        }
        if (sign == null) return null;
        bool visible = wanted && !StoneSign.Covered;
        if (visible && ui != null) sign.Follow(ui);
        // Set once: showing and then hiding it again would redraw it every frame.
        sign.Root.Visible = visible && !(sign is OpponentSign { InTheWay: true });
        return sign;
    }

    private static void HideSigns()
    {
        foreach (var sign in new StoneSign?[] { _duelSign, _opponentSign })
            if (sign != null && GodotObject.IsInstanceValid(sign.Root)) sign.Root.Visible = false;
        if (_noticeAt != null && GodotObject.IsInstanceValid(_noticeAt)) _noticeAt.OffsetTop = _noticeAt.OffsetBottom = 0;
    }
}
