using System.Text.Json;
using Sts2Pvp.DuelCore;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.GameAdapter;

public sealed partial class NetMatchSession
{
    // ---------------------------------------------------------------- link events

    private void OnMatchStarted()
    {
        if (Phase == MatchPhase.Over) return;
        SetPhase(MatchPhase.InRun);
        MatchStarted?.Invoke(_net.Seed ?? "");
    }

    private void OnOpponentProgress(OpponentProgress p)
    {
        OpponentProgressChanged?.Invoke(p);
        CheckDeathRule();
    }

    private void OnDuelReady(int act)
    {
        if (Phase == MatchPhase.Over) return;
        DuelLoadout? theirs = null;
        try { theirs = JsonSerializer.Deserialize<DuelLoadout>(_net.Opponent.Loadout ?? ""); }
        catch (JsonException) { }
        if (theirs == null || theirs.MaxHp <= 0) { Abandon(MatchEndReason.Desync, "opponent sent no usable duel loadout"); return; }

        var mine = _loadout!;
        if (Mode == MatchMode.CustomDuel && _pools != null
            && (Refusal("Your", LocalCharacter, mine.Build) ?? Refusal("Your opponent's", OpponentCharacter, theirs.Build)) is { } refusal)
        {
            Abandon(MatchEndReason.BadLoadout, refusal);
            return;
        }
        // The host's starting health replaces each character's own, the same way on both sides. Relic bonuses go on top.
        if (Mode == MatchMode.CustomDuel && Rules.StartingHealth is { } health)
            (mine, theirs) = (WithHealth(mine, health), WithHealth(theirs, health));
        var (host, client) = _net.IsHost ? (mine, theirs) : (theirs, mine);
        bool final = act == FinalAct;
        Duel = new NetDuelSession(_net, act, host.ToFighter(), client.ToFighter(), _rules, tiebreakOnDraw: final);
        if (final) Duel.DuelEnded += OnFinalDuelResolved;
        SetPhase(MatchPhase.DuelStarting);
        DuelReady?.Invoke(new DuelSetupInfo(act, final, mine, theirs));
    }

    private static DuelLoadout WithHealth(DuelLoadout l, int health) =>
        l with { MaxHp = (int)Math.Clamp((long)health + l.MaxHpBonus, 1, 9999) };

    private string? Refusal(string whose, string? character, CustomLoadout? build)
    {
        if (_pools!(character ?? "") is not { } pool) return $"{whose} character has no cards to check against: {character}";
        var problems = LoadoutCheck.Problems(build, pool, Rules);
        return problems.Count == 0 ? null : $"{whose} loadout doesn't fit the rules. {string.Join(" ", problems)}";
    }

    private void OnDuelResult(int act, string result)
    {
        if (Phase == MatchPhase.Over) return;
        var mine = NetDuelSession.ResultString(_net.IsHost ? DuelOutcome.Player0Wins : DuelOutcome.Player1Wins);
        var verdict = result == "draw" ? MatchVerdict.Draw : result == mine ? MatchVerdict.Win : MatchVerdict.Loss;
        bool tiebreak = Duel?.IsTiebreaker ?? false;
        _nextDuelAct = act + 1;
        if (act == FinalAct) { Settle(FinalResult(verdict, tiebreak)); return; }
        LastDuel = new DuelReport(act, verdict, false, tiebreak, RewardEarned: verdict == MatchVerdict.Win, _runHp);
        SetPhase(MatchPhase.DuelFinished);
        DuelFinished?.Invoke(LastDuel);
    }

    private void OnFinalDuelResolved(DuelOutcome outcome)
    {
        // Already over if the opponent's result was in first, or after a desync.
        if (FinalDuelResult() is { } result) Call(result);
    }
}
