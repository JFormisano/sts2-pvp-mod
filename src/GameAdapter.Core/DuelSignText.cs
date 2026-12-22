using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

/// <summary>What the Duel Turn sign says and shows. The rules are in docs/duel-turn-sign.md.</summary>
/// <param name="Line">The second line, or empty for none.</param>
/// <param name="Clock">The text in the clock, or empty.</param>
/// <param name="Ring">How much of the ring is left, 0 to 1. 0 draws no ring.</param>
/// <param name="Urgent">Under ten seconds: the second line and the time are red.</param>
/// <param name="SuddenDeath">The whole sign is red.</param>
public readonly record struct DuelSignText(string Title, string Line, string Clock, float Ring, bool Urgent, bool SuddenDeath)
{
    public const int UrgentBelowSeconds = 10;

    public bool RingRed => Urgent || SuddenDeath;

    public static DuelSignText For(IAdapterSession d, bool tiebreaker, DuelRules rules, TimeSpan turnTime) =>
        For(d.Phase, d.State.Turn, d.State.ClockTurn, tiebreaker, d.TimeRemaining, turnTime, rules);

    /// <param name="turn">The turn number shown.</param>
    /// <param name="clockTurn">The turn sudden death counts by: extra turns do not move it.</param>
    public static DuelSignText For(AdapterPhase phase, int turn, int clockTurn, bool tiebreaker, TimeSpan remaining,
        TimeSpan turnTime, DuelRules rules)
    {
        var title = tiebreaker ? "Tiebreaker" : turn < 1 ? "Duel" : $"Duel Turn {turn}";
        bool sudden = !tiebreaker && rules.IsSuddenDeath(clockTurn);
        switch (phase)
        {
            case AdapterPhase.Planning:
                int seconds = (int)Math.Ceiling(Math.Max(0, remaining.TotalSeconds));
                bool urgent = seconds < UrgentBelowSeconds;
                var line = urgent ? "Hurry!" : sudden ? "Sudden Death" : tiebreaker ? "One turn decides it" : "Play your cards";
                var ring = (float)Math.Clamp(remaining / turnTime, 0, 1);
                return new(title, line, $"{seconds / 60}:{seconds % 60:00}", ring, urgent, sudden);
            case AdapterPhase.NotStarted:
            case AdapterPhase.WaitingForOpponent:
                return new(title, "Waiting for your opponent", "\u2026", 0, false, sudden);
            default: // the turn is resolving: no timer
                return new(title, "", "", 0, false, sudden);
        }
    }
}
