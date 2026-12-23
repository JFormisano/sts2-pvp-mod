using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

/// <summary>
/// What the duel screen shows while you plan: the opponent stays as they were when the turn started, and your plays are spelled
/// out beside the fighters. Only your own plays go into it, so it says nothing about the other side's turn.
/// </summary>
/// <param name="Damage">What your plays send at the opponent, before their block.</param>
/// <param name="Block">Your block when the attacks start.</param>
/// <param name="Mine">Powers your plays add to you, with the amount added.</param>
/// <param name="Theirs">Powers your plays add to the opponent.</param>
/// <param name="FromTurnStart">The part of <paramref name="Mine"/> that your relics give as the turn starts, which the game may show already.</param>
public sealed record TurnForecast(
    int Damage, int Block,
    IReadOnlyList<(string Power, int Amount)> Mine, IReadOnlyList<(string Power, int Amount)> Theirs,
    IReadOnlyList<(string Power, int Amount)> FromTurnStart)
{
    /// <summary>Null unless <paramref name="me"/> is planning right now.</summary>
    /// <param name="turnEnd">End-of-turn plays the game will add when you end the turn (relics, orbs).</param>
    public static TurnForecast? For(IAdapterSession s, int me, IEnumerable<Play> turnEnd)
    {
        if (s.Phase != AdapterPhase.Planning || s.ActivePlayer != me || s.Preview is not { } preview) return null;
        return new TurnForecast(preview.DamageDealt, preview.BlockWhenAttacksStart(turnEnd),
            DuelReadout.Pending(s.State[me], preview.Self), DuelReadout.Pending(s.State[1 - me], preview.Opponent),
            DuelReadout.FromTurnStart(preview.Plays));
    }
}
