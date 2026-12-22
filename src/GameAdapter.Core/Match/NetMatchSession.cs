using System.Text.Json;
using Sts2Pvp.DuelCore;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.GameAdapter;

/// <summary>
/// Runs one match over a <see cref="NetSession"/>. Each side runs its own instance and both reach the same result from the same messages.
/// A link that drops with nobody quitting is no result. The session owns the link: disposing it mid-match is quitting.
/// </summary>
public sealed class NetMatchSession : IMatchSession
{
    public const int FinalAct = 3;
    private const string AbandonedBye = "abandoned";

    private readonly NetSession _net;
    private readonly DuelRules? _rules;
    private RunProgress _spot;
    private bool _clearedSpot;   // the boss on _spot is beaten, so a death on that same spot counts as passed
    private bool _dead;
    private int _nextDuelAct = 1;
    private int _runHp;
    private DuelLoadout? _loadout;
    private bool _quitting;

    /// <param name="net">A new session that has not been started. The host's <see cref="SessionOptions.Seed"/> is the match seed.</param>
    public NetMatchSession(NetSession net, DuelRules? rules = null)
    {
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
    }

    public MatchPhase Phase { get; private set; } = MatchPhase.NotStarted;
    public string? Seed => _net.Seed;
    public bool CanReady => Phase == MatchPhase.Lobby && _net.HandshakeComplete;
    public OpponentProgress Opponent => _net.Opponent;
    public string? OpponentName => _net.OpponentName;
    public string? OpponentCharacter => _net.OpponentCharacter;
    public NetDuelSession? Duel { get; private set; }
    public DuelReport? LastDuel { get; private set; }
    public MatchResult? Result { get; private set; }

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

    public void Ready()
    {
        if (Phase == MatchPhase.Over) return;
        Require(MatchPhase.Lobby);
        _net.SetReady();
    }

    public void FloorEntered(int act, int floor)
    {
        if (Phase == MatchPhase.Over) return; // the run may carry on after the match is decided
        Require(MatchPhase.InRun);
        Advance(new RunProgress(act, floor), cleared: false);
        _net.ReportProgress(act, floor);
        if (_net.IsLinkOpen) CheckDeathRule(); // else Tick reports the lost link
    }

    public void BossDefeated(int act, int floor, DuelLoadout loadout, int runHp)
    {
        if (Phase == MatchPhase.Over) return;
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
                End(MatchVerdict.Win, MatchEndReason.RunDeath);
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
        if (Phase == MatchPhase.Over) return;
        Require(MatchPhase.InRun);
        Advance(new RunProgress(act, floor), cleared: false);
        _dead = true;
        _net.ReportDeath(act, floor);
        SetPhase(MatchPhase.Spectating);
        if (_net.IsLinkOpen) CheckDeathRule(); // else Tick reports the lost link
    }

    public void StartDuel()
    {
        if (Phase == MatchPhase.Over) return;
        Require(MatchPhase.DuelStarting);
        SetPhase(MatchPhase.Dueling);
        Duel!.Start();
    }

    public void Continue()
    {
        if (Phase == MatchPhase.Over) { DropDuel(); return; }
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
        var (host, client) = _net.IsHost ? (mine, theirs) : (theirs, mine);
        bool final = act == FinalAct;
        Duel = new NetDuelSession(_net, act, host.ToFighter(), client.ToFighter(), _rules, tiebreakOnDraw: final);
        SetPhase(MatchPhase.DuelStarting);
        DuelReady?.Invoke(new DuelSetupInfo(act, final, mine, theirs));
    }

    private void OnDuelResult(int act, string result)
    {
        if (Phase == MatchPhase.Over) return;
        var mine = NetDuelSession.ResultString(_net.IsHost ? DuelOutcome.Player0Wins : DuelOutcome.Player1Wins);
        var verdict = result == "draw" ? MatchVerdict.Draw : result == mine ? MatchVerdict.Win : MatchVerdict.Loss;
        bool final = act == FinalAct;
        bool tiebreak = Duel?.IsTiebreaker ?? false;
        LastDuel = new DuelReport(act, verdict, final, tiebreak, RewardEarned: !final && verdict == MatchVerdict.Win, _runHp);
        _nextDuelAct = act + 1;

        // The final duel is decided here, so a disconnect right after it cannot change the winner.
        if (final) Result = new MatchResult(verdict, tiebreak ? MatchEndReason.Tiebreaker : MatchEndReason.FinalDuel);
        SetPhase(final ? MatchPhase.Over : MatchPhase.DuelFinished);
        DuelFinished?.Invoke(LastDuel);
        if (final) MatchEnded?.Invoke(Result!);
    }

    private void OnRejected(string reason) => End(MatchVerdict.Abandoned, MatchEndReason.NotStarted, reason);

    private void OnDisconnected(string reason)
    {
        if (Phase is MatchPhase.NotStarted or MatchPhase.Lobby) End(MatchVerdict.Abandoned, MatchEndReason.NotStarted, reason);
        // Only a goodbye from the opponent's own quit counts against them.
        // If we are quitting too, each quitter takes a loss.
        else if (reason == "opponent left: " + NetSession.ClosedBye) End(_quitting ? MatchVerdict.Loss : MatchVerdict.Win, MatchEndReason.Forfeit, reason);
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
        if (Phase == MatchPhase.Over) return;
        var opp = _net.Opponent;
        if (_dead && opp.Dead)
        {
            var o = MatchRules.BothDied(_spot, OpponentSpot);
            End(o == DuelOutcome.Draw ? MatchVerdict.Draw : o == DuelOutcome.Player0Wins ? MatchVerdict.Win : MatchVerdict.Loss, MatchEndReason.RunDeath);
        }
        else if (_dead)
        {
            if (Passed(_spot, OpponentSpot, opp.ActFinished)) End(MatchVerdict.Loss, MatchEndReason.RunDeath);
        }
        else if (opp.Dead && Passed(OpponentSpot, _spot, _clearedSpot)) End(MatchVerdict.Win, MatchEndReason.RunDeath);
    }

    private void Advance(RunProgress to, bool cleared)
    {
        if (to.CompareTo(_spot) < 0) throw new ArgumentException($"Run progress went backwards: {to} after {_spot}.");
        _clearedSpot = cleared || (_clearedSpot && to.CompareTo(_spot) == 0);
        _spot = to;
    }

    private void End(MatchVerdict verdict, MatchEndReason reason, string? detail = null)
    {
        if (Result != null) return;
        Result = new MatchResult(verdict, reason, detail);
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
