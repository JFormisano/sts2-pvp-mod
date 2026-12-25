using Sts2Pvp.DuelCore;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.GameAdapter;

public sealed partial class NetMatchSession
{
    // ---------------------------------------------------------------- working out the result
    //
    // A side holds its result for one exchange before showing it, so that it can still hear that the two games disagree,
    // or that the opponent quit before they had it (their loss). If nothing more is heard, the result stands.

    private bool Decided => Phase == MatchPhase.Over || _called != null;

    private bool OpponentHasResult => _opponentCalled || (Duel != null && _nextDuelAct == FinalAct && _net.OpponentReportedResult);

    /// <summary>The result this side has everything it needs for, or null.</summary>
    private MatchResult? Worked() => _called ?? FinalDuelResult() ?? DeathResult();

    private MatchResult? FinalDuelResult()
    {
        if (Phase != MatchPhase.Dueling || _nextDuelAct != FinalAct) return null;
        var outcome = Duel!.DecidedOutcome;
        if (outcome == DuelOutcome.Ongoing) return null;
        return FinalResult(VerdictFor(outcome), Duel.IsTiebreaker);
    }

    private static MatchResult FinalResult(MatchVerdict verdict, bool tiebreak) =>
        new(verdict, tiebreak ? MatchEndReason.Tiebreaker : MatchEndReason.FinalDuel);

    /// <summary>For a duel, where player 0 is the host.</summary>
    private MatchVerdict VerdictFor(DuelOutcome o) =>
        o == DuelOutcome.Draw ? MatchVerdict.Draw : (o == DuelOutcome.Player0Wins) == _net.IsHost ? MatchVerdict.Win : MatchVerdict.Loss;

    private void Call(MatchResult result)
    {
        if (Decided) return;
        _called = result;
        _net.ReportDecided();
        if (OpponentHasResult) Settle(result);
    }

    private void Settle(MatchResult result)
    {
        if (Result != null) return;
        if (result.Reason is not (MatchEndReason.FinalDuel or MatchEndReason.Tiebreaker)) { End(result); return; }
        LastDuel = new DuelReport(FinalAct, result.Verdict, true, result.Reason == MatchEndReason.Tiebreaker, RewardEarned: false, _runHp);
        Result = result; // before PhaseChanged, which may look at it
        SetPhase(MatchPhase.Over);
        DuelFinished?.Invoke(LastDuel);
        MatchEnded?.Invoke(result);
    }

    private void OnOpponentDecided()
    {
        _opponentCalled = true;
        if (_called != null) Settle(_called);
    }

    private void OnRejected(string reason) => End(MatchVerdict.Abandoned, MatchEndReason.NotStarted, reason);

    private void OnDisconnected(string reason)
    {
        if (Phase is MatchPhase.NotStarted or MatchPhase.Lobby) { End(MatchVerdict.Abandoned, MatchEndReason.NotStarted, reason); return; }
        if (Phase == MatchPhase.Over) return;
        var worked = Worked();
        // Only a goodbye from the opponent's own quit counts against them. It does so even if we have worked out a result,
        // unless they had it too. If we are quitting as well, each side keeps what it had, or takes a loss.
        if (reason == "opponent left: " + NetSession.ClosedBye)
        {
            if (worked != null && (_quitting || OpponentHasResult)) Settle(worked);
            else End(_quitting ? MatchVerdict.Loss : MatchVerdict.Win, MatchEndReason.Forfeit, reason);
        }
        // Their game broke before they had a result, so there is none for either side.
        else if (reason == "opponent left: " + AbandonedBye && !OpponentHasResult) End(MatchVerdict.Abandoned, MatchEndReason.ConnectionLost, reason);
        // Silence: what we worked out stands.
        else if (worked != null) Settle(worked);
        else End(MatchVerdict.Abandoned, MatchEndReason.ConnectionLost, reason);
    }

    private void OnDesync(DesyncInfo d) => Abandon(MatchEndReason.Desync, $"act {d.Act} turn {d.Turn}: {d.What}");

    /// <summary>End with no winner and tell the opponent, so that they do not take our leaving for quitting.</summary>
    private void Abandon(MatchEndReason reason, string? detail = null)
    {
        End(MatchVerdict.Abandoned, reason, detail);
        _net.Leave(AbandonedBye);
    }

    private void OnUnresponsive(int turn)
    {
        if (Phase != MatchPhase.Over) OpponentUnresponsive?.Invoke(turn);
    }

    // ---------------------------------------------------------------- rules

    private RunProgress OpponentSpot => new(_net.Opponent.Act, _net.Opponent.Floor);

    /// <summary>A survivor passes a death spot by getting further, or by beating the boss on that very floor.</summary>
    private static bool Passed(RunProgress death, RunProgress survivor, bool survivorClearedIt) =>
        MatchRules.SurvivorHasWon(death, survivor) || (survivorClearedIt && survivor.CompareTo(death) == 0);

    private void CheckDeathRule()
    {
        if (!Decided && DeathResult() is { } result) Call(result);
    }

    private MatchResult? DeathResult()
    {
        var opp = _net.Opponent;
        MatchVerdict? verdict = null;
        if (_dead && opp.Dead)
        {
            var o = MatchRules.BothDied(_spot, OpponentSpot); // player 0 is us here
            verdict = o == DuelOutcome.Draw ? MatchVerdict.Draw : o == DuelOutcome.Player0Wins ? MatchVerdict.Win : MatchVerdict.Loss;
        }
        else if (_dead)
        {
            if (Passed(_spot, OpponentSpot, opp.ActFinished)) verdict = MatchVerdict.Loss;
        }
        else if (opp.Dead && Passed(OpponentSpot, _spot, _clearedSpot)) verdict = MatchVerdict.Win;
        return verdict is { } v ? new MatchResult(v, MatchEndReason.RunDeath) : null;
    }

    private void Advance(RunProgress to, bool cleared)
    {
        if (to.CompareTo(_spot) < 0) throw new ArgumentException($"Run progress went backwards: {to} after {_spot}.");
        _clearedSpot = cleared || (_clearedSpot && to.CompareTo(_spot) == 0);
        _spot = to;
    }

    private void End(MatchVerdict verdict, MatchEndReason reason, string? detail = null) => End(new MatchResult(verdict, reason, detail));

    private void End(MatchResult result)
    {
        if (Result != null) return;
        Result = result;
        SetPhase(MatchPhase.Over);
        MatchEnded?.Invoke(Result);
    }

    private void DropDuel()
    {
        Duel?.Detach();
        Duel = null;
    }

    private void SetPhase(MatchPhase p)
    {
        if (Phase == p) return;
        Phase = p;
        PhaseChanged?.Invoke(p);
    }

    private void Require(MatchPhase p)
    {
        if (Phase != p) throw new InvalidOperationException($"Expected phase {p} but was {Phase}.");
    }
}
