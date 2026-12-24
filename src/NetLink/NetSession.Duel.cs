using System.Security.Cryptography;
using System.Text;

namespace Sts2Pvp.NetLink;

// One duel: the turns, their timer, and the checks that both games agree.
public sealed partial class NetSession
{
    // duel
    private int _act = -1, _turn;
    private string? _localDuelHash, _remoteDuelHash;
    private List<PlayItem> _plays = new();
    private string? _myJson, _myNonce; // set once we have ended the turn
    private TimeSpan? _revealedAt; // when we sent our plays
    private readonly Dictionary<(int, int), string> _oppCommit = new();
    private readonly Dictionary<(int, int), TurnRevealMsg> _oppReveal = new();
    private readonly Dictionary<(int, int), string> _oppHash = new(), _myHash = new();
    private readonly Dictionary<(int, int), string[]> _oppOrbs = new();
    private readonly HashSet<(int, int)> _oppWatched = new();
    private string? _myResult, _oppResult;
    private bool _opponentResultsCompared;
    private TimeSpan _turnStart;
    private bool _timerFired, _unresponsiveFired;

    public int CurrentAct => _act;
    public int CurrentTurn => _turn;
    public IReadOnlyList<PlayItem> PendingPlays => _plays;

    /// <summary>The opponent's orbs as they were at the start of <paramref name="turn"/> (empty if none were sent).</summary>
    public IReadOnlyList<string> OpponentOrbsAt(int turn) => _oppOrbs.TryGetValue((_act, turn), out var o) ? o : Array.Empty<string>();
    public event Action<int>? OpponentOrbsReceived;

    /// <summary>Tell the opponent which orbs we hold at the start of this turn. Call once per turn.</summary>
    public void SendOrbs(int turn, IEnumerable<string> orbs) => Send(new OrbsMsg(_act, turn, orbs.ToArray()));
    /// <summary>Tell the opponent that we are done watching this turn play out.</summary>
    public void SendWatched(int turn) => Send(new WatchedMsg(_act, turn));
    /// <summary>The opponent is done watching this turn play out.</summary>
    public bool OpponentWatched(int turn) => _oppWatched.Contains((_act, turn));

    /// <summary>The whole turn timer.</summary>
    public TimeSpan TurnTime => _o.TurnTime;

    /// <summary>Time left on the local turn timer, or null outside <see cref="SessionPhase.DuelPlanning"/>.</summary>
    public TimeSpan? TurnTimeRemaining =>
        Phase == SessionPhase.DuelPlanning ? Max(TimeSpan.Zero, _o.TurnTime - (_clock.Now - _turnStart)) : null;

    /// <summary>Both finished the same act. Build initial duel state and call <see cref="BeginDuel"/>.</summary>
    public event Action<int>? DuelReady;
    /// <summary>Initial state hashes agreed. Call <see cref="StartTurn"/>(1).</summary>
    public event Action<int>? DuelBegan;
    /// <summary>Both players ended turn; plays are now visible. Resolve, then <see cref="ReportTurnHash"/>.</summary>
    public event Action<TurnReveal>? TurnRevealed;
    /// <summary>Post-resolution state hashes matched for this turn.</summary>
    public event Action<int>? TurnHashAgreed;
    public event Action<DesyncInfo>? DesyncDetected;
    /// <summary>Local timer hit zero. NetLink auto-ends the turn with <see cref="PendingPlays"/> right after this event.</summary>
    public event Action<int>? TurnTimerExpired;
    /// <summary>TurnTime + TurnGrace passed and the opponent has not ended their turn, or has not sent its plays. Adapter decides.</summary>
    public event Action<int>? OpponentUnresponsive;
    public event Action<int, string>? DuelResultAgreed;
    /// <summary>The opponent has worked out who won the match.</summary>
    public event Action? OpponentDecided;

    // ---- duel ----
    public void BeginDuel(int act, string initialStateHash)
    {
        if (Phase != SessionPhase.DuelStarting || act != _act) throw new InvalidOperationException("Not in DuelStarting for this act.");
        _localDuelHash = initialStateHash;
        Send(new DuelStartMsg(act, initialStateHash));
        CheckDuelStart();
    }

    public void StartTurn(int turn)
    {
        if (Phase is not (SessionPhase.DuelStarting or SessionPhase.DuelResolving)) throw new InvalidOperationException($"Cannot start turn in {Phase}.");
        if (Phase == SessionPhase.DuelStarting && !(_remoteDuelHash != null && _localDuelHash != null)) throw new InvalidOperationException("Duel not agreed yet.");
        if (turn != _turn + 1) throw new ArgumentException($"Expected turn {_turn + 1}.", nameof(turn));
        _turn = turn;
        _plays = new();
        _revealedAt = null;
        _myJson = _myNonce = null;
        _turnStart = _clock.Now;
        _timerFired = _unresponsiveFired = false;
        SetPhase(SessionPhase.DuelPlanning);
    }

    /// <summary>Counts time the player already spent this turn before planning opened (a turn-start card choice) against the timer.</summary>
    public void Charge(TimeSpan spent)
    {
        if (Phase == SessionPhase.DuelPlanning) _turnStart -= spent;
    }

    /// <summary>Replace the pending play list (what will be committed on end turn / timer expiry).</summary>
    public void SetPlays(IEnumerable<PlayItem> plays)
    {
        RequirePhase(SessionPhase.DuelPlanning);
        _plays = plays.ToList();
    }

    public void EndTurn(IEnumerable<PlayItem>? finalPlays = null)
    {
        RequirePhase(SessionPhase.DuelPlanning);
        if (finalPlays != null) _plays = finalPlays.ToList();
        _myJson = Codec.EncodePlays(_plays);
        _myNonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        Send(new TurnCommitMsg(_act, _turn, Commit(_act, _turn, _myNonce, _myJson)));
        SetPhase(SessionPhase.DuelWaitingForOpponent);
        AdvanceTurn();
    }

    /// <summary>After resolving the revealed plays, report the resulting state hash for desync detection.</summary>
    public void ReportTurnHash(string stateHash)
    {
        RequirePhase(SessionPhase.DuelResolving);
        _myHash[(_act, _turn)] = stateHash;
        Send(new TurnHashMsg(_act, _turn, stateHash));
        CheckTurnHash(_act, _turn);
    }

    /// <summary>Duel finished (someone died / draw / tiebreak). Result string must match on both sides (e.g. "win:A", "draw").</summary>
    public void ReportDuelResult(string result)
    {
        if (Phase is not (SessionPhase.DuelResolving or SessionPhase.DuelOver)) throw new InvalidOperationException($"Cannot report result in {Phase}.");
        _myResult = result;
        // A result the opponent can no longer hear must not count here either.
        if (Send(new DuelResultMsg(_act, result))) CheckResult();
    }

    /// <summary>Tell the opponent that we have worked out who won the match.</summary>
    public void ReportDecided() => Send(new DecidedMsg());

    /// <summary>The opponent's result for the current duel has arrived, whether or not ours is in yet.</summary>
    public bool OpponentReportedResult => _oppResult != null;

    /// <summary>Leave duel state and return to Running (next act).</summary>
    public void EndDuel()
    {
        RequirePhase(SessionPhase.DuelOver);
        ResetDuel();
        SetPhase(SessionPhase.Running);
    }

    private void CheckTurnTimers(TimeSpan now)
    {
        if (Phase == SessionPhase.DuelPlanning && !_timerFired && now - _turnStart >= _o.TurnTime)
        {
            _timerFired = true;
            int t = _turn;
            TurnTimerExpired?.Invoke(t);
            if (Phase == SessionPhase.DuelPlanning && _turn == t) EndTurn();
        }
        // Still waiting means that the opponent's commitment or plays are missing. Plays are due once ours have gone out,
        // so an opponent who ended at the last moment gets the grace to send them.
        if (Phase == SessionPhase.DuelWaitingForOpponent && !_unresponsiveFired && now - _turnStart >= _o.TurnTime + _o.TurnGrace
            && (_revealedAt is not { } revealedAt || now - revealedAt >= _o.TurnGrace))
        {
            _unresponsiveFired = true;
            OpponentUnresponsive?.Invoke(_turn);
        }
    }

    private void StartDuelHandshake(int act)
    {
        ResetDuel();
        _act = act;
        SetPhase(SessionPhase.DuelStarting);
        DuelReady?.Invoke(act);
    }

    private void CheckDuelStart()
    {
        if (_localDuelHash == null || _remoteDuelHash == null || Phase != SessionPhase.DuelStarting) return;
        if (_localDuelHash != _remoteDuelHash) { Desync(_act, 0, _localDuelHash, _remoteDuelHash, "initial duel state differs"); return; }
        DuelBegan?.Invoke(_act);
    }

    private void AdvanceTurn()
    {
        var key = (_act, _turn);
        if (_myJson == null) return;
        if (_revealedAt == null && _oppCommit.ContainsKey(key))
        {
            _revealedAt = _clock.Now;
            Send(new TurnRevealMsg(_act, _turn, _myJson, _myNonce!));
        }
        if (_revealedAt != null && _oppReveal.TryGetValue(key, out var rv) && Phase == SessionPhase.DuelWaitingForOpponent)
        {
            if (Commit(rv.Act, rv.Turn, rv.Nonce, rv.PlaysJson) != _oppCommit[key]) { Desync(_act, _turn, "", "", "opponent reveal does not match commitment"); return; }
            var theirs = Codec.DecodePlays(rv.PlaysJson);
            if (theirs == null) { Desync(_act, _turn, "", "", "opponent plays malformed"); return; }
            SetPhase(SessionPhase.DuelResolving);
            TurnRevealed?.Invoke(new TurnReveal(_act, _turn, _plays.ToList(), theirs));
        }
    }

    /// <summary>Compares the turn the hash belongs to, which may no longer be the current one.</summary>
    private void CheckTurnHash(int act, int turn)
    {
        var key = (act, turn);
        if (!_myHash.TryGetValue(key, out var mine) || !_oppHash.TryGetValue(key, out var theirs)) return;
        if (mine != theirs) { Desync(act, turn, mine, theirs, "post-turn state hash mismatch"); return; }
        TurnHashAgreed?.Invoke(turn);
    }

    private void CheckResult()
    {
        if (_myResult == null || _oppResult == null || _opponentResultsCompared) return;
        _opponentResultsCompared = true;
        if (_myResult != _oppResult) { Desync(_act, _turn, _myResult, _oppResult, "duel result mismatch"); return; }
        SetPhase(SessionPhase.DuelOver);
        DuelResultAgreed?.Invoke(_act, _myResult);
    }

    private void ResetDuel()
    {
        _turn = 0; _localDuelHash = _remoteDuelHash = null;
        _plays = new(); _revealedAt = null; _myJson = _myNonce = null;
        _oppCommit.Clear(); _oppReveal.Clear(); _oppHash.Clear(); _myHash.Clear(); _oppWatched.Clear();
        _myResult = _oppResult = null; _opponentResultsCompared = false;
    }

    private static string Commit(int act, int turn, string nonce, string playsJson) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{act}|{turn}|{nonce}|{playsJson}")));

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
}
