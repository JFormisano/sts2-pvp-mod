using System.Text.Json;
using Sts2Pvp.DuelCore;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.GameAdapter;

/// <summary>
/// Runs one match over a <see cref="NetSession"/>. Each side runs its own instance and both reach the same result from the same messages.
/// A link that drops with nobody quitting is no result, unless this side had already worked out who won: a later break,
/// hang or quit does not change that. The session owns the link: disposing it mid-match is quitting.
/// </summary>
public sealed class NetMatchSession : IMatchSession
{
    private const string AbandonedBye = "abandoned";

    private readonly NetSession _net;
    private readonly DuelRules? _rules;
    private readonly Func<string, LoadoutPool?>? _pools;
    private RunProgress _spot;
    private bool _clearedSpot;   // the boss on _spot is beaten, so a death on that same spot counts as passed
    private bool _dead;
    private int _nextDuelAct = 1;
    private int _runHp;
    private DuelLoadout? _loadout;
    private bool _quitting;
    private MatchResult? _called;     // worked out here; waiting to hear that the opponent has it too
    private bool _opponentCalled;

    /// <param name="net">A new session that has not been started. The host's <see cref="SessionOptions.Seed"/> is the match seed.</param>
    /// <param name="pools">What each character (by id) can build from. With it, a custom duel starts only if both loadouts fit <see cref="Rules"/>.</param>
    public NetMatchSession(NetSession net, DuelRules? rules = null, Func<string, LoadoutPool?>? pools = null)
    {
        _pools = pools;
        _net = net;
        _rules = rules;
        _net.MatchStarted += OnMatchStarted;
        _net.OpponentProgressChanged += OnOpponentProgress;
        _net.DuelReady += OnDuelReady;
        _net.DuelResultAgreed += OnDuelResult;
        _net.Rejected += OnRejected;
        _net.Disconnected += OnDisconnected;
        _net.DesyncDetected += OnDesync;
        _net.OpponentUnresponsive += OnUnresponsive;
        _net.OpponentDecided += OnOpponentDecided;
    }

    public MatchPhase Phase { get; private set; } = MatchPhase.NotStarted;
    public string? Seed => _net.Seed;
    public MatchMode Mode => _net.Mode;
    private (string? Text, CustomDuelRules Rules) _decoded = (null, new());
    public CustomDuelRules Rules
    {
        get
        {
            if (_decoded.Text != _net.Rules) _decoded = (_net.Rules, CustomDuelRules.Decode(_net.Rules));
            return _decoded.Rules;
        }
    }
    public bool ReadyWithdrawn => _net.ReadyWithdrawn;
    /// <summary>The act whose duel decides the match. A custom duel has only the one.</summary>
    private int FinalAct => Mode == MatchMode.CustomDuel ? 1 : 3;
    public bool CanReady => Phase == MatchPhase.Lobby && _net.HandshakeComplete;
    public OpponentProgress Opponent => _net.Opponent;
    public string? OpponentName => _net.OpponentName;
    public string? OpponentCharacter => _net.OpponentCharacter;
    public string LocalCharacter => _net.LocalCharacter;
    public string? DroppedCharacter => _net.DroppedCharacter;
    public bool LocalReady => _net.LocalReady;
    public bool OpponentReady => _net.OpponentReady;
    public NetDuelSession? Duel { get; private set; }
    public DuelReport? LastDuel { get; private set; }
    public MatchResult? Result { get; private set; }
    /// <summary>A match that was won, lost or drawn with both players still there can be played again.</summary>
    public bool CanRematch => Result is { Verdict: not MatchVerdict.Abandoned, Reason: not MatchEndReason.Forfeit } && _net.CanRematch;

    public RematchLink? TakeRematchLink() => CanRematch ? _net.ReleaseForRematch() : null;

    public event Action<MatchPhase>? PhaseChanged;
    public event Action<string>? MatchStarted;
    public event Action<OpponentProgress>? OpponentProgressChanged;
    public event Action<DuelSetupInfo>? DuelReady;
    public event Action<DuelReport>? DuelFinished;
    public event Action<int>? RewardEarned;
    public event Action<int>? OpponentUnresponsive;
    public event Action<MatchResult>? MatchEnded;

    // ---------------------------------------------------------------- game hooks

    public void Start()
    {
        Require(MatchPhase.NotStarted);
        SetPhase(MatchPhase.Lobby);
        _net.Start();
    }

    public void PickCharacter(string character)
    {
        if (Phase is MatchPhase.NotStarted or MatchPhase.Lobby) _net.SetCharacter(character);
    }

    public void SetRules(CustomDuelRules rules)
    {
        if (Phase is MatchPhase.NotStarted or MatchPhase.Lobby) _net.SetRules(rules.Encode());
    }

    public void Ready()
    {
        if (Phase == MatchPhase.Over) return;
        Require(MatchPhase.Lobby);
        _net.SetReady();
    }

    public void Unready()
    {
        // The start may have crossed the player's press.
        if (Phase == MatchPhase.Lobby && _net.HandshakeComplete && !_net.OpponentReady) _net.SetReady(false);
    }

    public void FloorEntered(int act, int floor)
    {
        NoticeClosedLink();
        if (Decided) return; // the run may carry on after the match is decided
        Require(MatchPhase.InRun);
        Advance(new RunProgress(act, floor), cleared: false);
        _net.ReportProgress(act, floor);
        if (_net.IsLinkOpen) CheckDeathRule(); // else Tick reports the lost link
    }

    public void BossDefeated(int act, int floor, DuelLoadout loadout, int runHp)
    {
        NoticeClosedLink();
        if (Decided) return;
        Require(MatchPhase.InRun);
        if (act != _nextDuelAct || act > FinalAct) throw new ArgumentException($"Expected the boss of act {_nextDuelAct}.", nameof(act));
        if (loadout.MaxHp <= 0) throw new ArgumentException("Max HP must be positive.", nameof(loadout));
        Advance(new RunProgress(act, floor), cleared: true);
        _loadout = loadout;
        _runHp = runHp;
        var encoded = JsonSerializer.Serialize(loadout);

        if (_net.Opponent.Dead)
        {
            // No one to duel. Past their spot: we win, and they need to hear it. Short of it: carry on with the run.
            if (_net.IsLinkOpen && Passed(OpponentSpot, _spot, _clearedSpot))
            {
                _net.FinishAct(act, floor, encoded);
                SetPhase(MatchPhase.WaitingAtBoss); // the game holds here until the opponent confirms
                CheckDeathRule();
            }
            else
            {
                _nextDuelAct++;
                _net.ReportProgress(act, floor);
            }
            return;
        }

        SetPhase(MatchPhase.WaitingAtBoss);
        _net.FinishAct(act, floor, encoded); // raises DuelReady at once if the opponent is already waiting
    }

    public void PlayerDied(int act, int floor)
    {
        NoticeClosedLink();
        if (Decided) return;
        Require(MatchPhase.InRun);
        Advance(new RunProgress(act, floor), cleared: false);
        _dead = true;
        _net.ReportDeath(act, floor);
        SetPhase(MatchPhase.Spectating);
        if (_net.IsLinkOpen) CheckDeathRule(); // else Tick reports the lost link
    }

    /// <summary>A link that closed since the last <see cref="Tick"/> is settled first: a move the opponent can no longer hear of must not decide anything.</summary>
    private void NoticeClosedLink()
    {
        if (!_net.IsLinkOpen) _net.Pump();
    }

    public void StartDuel()
    {
        if (Decided) return;
        Require(MatchPhase.DuelStarting);
        SetPhase(MatchPhase.Dueling);
        Duel!.Start();
    }

    public void Continue()
    {
        if (Phase == MatchPhase.Over) { DropDuel(); return; }
        if (_called != null) return;
        Require(MatchPhase.DuelFinished);
        _net.EndDuel();
        DropDuel();
        var report = LastDuel!;
        SetPhase(MatchPhase.InRun);
        if (report.RewardEarned) RewardEarned?.Invoke(report.Act);
        CheckDeathRule();
    }

    public void Forfeit()
    {
        // A link that is already closed (a hung game resuming) happened before this quit: let Pump settle it first.
        _quitting = true;
        if (!_net.IsLinkOpen) _net.Pump();
        if (Phase == MatchPhase.Over) return;
        if (Phase is MatchPhase.NotStarted or MatchPhase.Lobby) Abandon(MatchEndReason.NotStarted);
        else if (Worked() is { } result)
        {
            // Too late to lose by quitting. Say we have the result before the goodbye, so the opponent keeps it too.
            _net.ReportDecided();
            _net.Dispose();
            Settle(result);
        }
        else
        {
            _net.Dispose();
            End(MatchVerdict.Loss, MatchEndReason.Forfeit);
        }
    }

    public void Abort(string detail)
    {
        if (!_net.IsLinkOpen) _net.Pump(); // a link that already closed settles the match first
        if (Phase == MatchPhase.Over) return;
        if ((_called ?? (OpponentHasResult ? Worked() : null)) is { } result)
        {
            _net.ReportDecided();
            _net.Leave(AbandonedBye);
            Settle(result);
            return;
        }
        Abandon(Phase is MatchPhase.NotStarted or MatchPhase.Lobby ? MatchEndReason.NotStarted : MatchEndReason.Error, detail);
    }

    public void Tick() => _net.Pump();

    public void Dispose()
    {
        if (Phase is not (MatchPhase.NotStarted or MatchPhase.Over)) Forfeit();
        _net.MatchStarted -= OnMatchStarted;
        _net.OpponentProgressChanged -= OnOpponentProgress;
        _net.DuelReady -= OnDuelReady;
        _net.DuelResultAgreed -= OnDuelResult;
        _net.Rejected -= OnRejected;
        _net.Disconnected -= OnDisconnected;
        _net.DesyncDetected -= OnDesync;
        _net.OpponentUnresponsive -= OnUnresponsive;
        _net.OpponentDecided -= OnOpponentDecided;
        DropDuel();
        if (Result?.Verdict == MatchVerdict.Abandoned) _net.Leave(AbandonedBye);
        else _net.Dispose();
    }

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
