using System.Text.Json;
using Sts2Pvp.DuelCore;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.GameAdapter;

/// <summary>
/// Runs one match over a <see cref="NetSession"/>. Each side runs its own instance and both reach the same result from the same messages.
/// A link that drops with nobody quitting is no result, unless this side had already worked out who won: a later break,
/// hang or quit does not change that. The session owns the link: disposing it mid-match is quitting.
/// </summary>
public sealed partial class NetMatchSession : IMatchSession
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
}
