using System.Security.Cryptography;
using System.Text;
using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.NetLink;

/// <summary>
/// One 1v1 match link. Single-threaded by design: call <see cref="Pump"/> from the game thread
/// every frame; every event fires on whichever thread calls Pump (or the local API method).
/// Knows nothing about cards or the game: plays are opaque <see cref="PlayItem"/>s and state is an opaque hash string.
/// </summary>
public sealed class NetSession : IDisposable
{
    /// <summary>The Bye reason <see cref="Dispose"/> sends: the player closed the link on purpose.</summary>
    public const string ClosedBye = "closed";

    private readonly ITransport _t;
    private readonly SessionOptions _o;
    private readonly IClock _clock;

    // lobby
    private bool _started, _helloSent, _handshakeDone;
    private bool _awaitingRematch, _released;
    private int _rulesRevision;
    // progress
    private int _localFinishedAct = -1;
    // duel
    private int _act = -1, _turn;
    private string? _localDuelHash, _remoteDuelHash;
    private List<PlayItem> _plays = new();
    private string? _myJson, _myNonce, _myCommit;
    private bool _committed, _revealed;
    private readonly Dictionary<(int, int), string> _oppCommit = new();
    private readonly Dictionary<(int, int), TurnRevealMsg> _oppReveal = new();
    private readonly Dictionary<(int, int), string> _oppHash = new(), _myHash = new();
    private readonly Dictionary<(int, int), string[]> _oppOrbs = new();
    private readonly HashSet<(int, int)> _oppWatched = new();
    private string? _myResult, _oppResult;
    private bool _opponentResultsCompared;
    private TimeSpan _turnStart, _lastRecv, _lastPing;
    private bool _timerFired, _unresponsiveFired;
    private bool _disconnectRaised;

    public NetSession(ITransport transport, bool isHost, SessionOptions? options = null)
    {
        _t = transport;
        IsHost = isHost;
        _o = options ?? new SessionOptions();
        _clock = _o.Clock;
        LocalCharacter = _o.Character;
        _awaitingRematch = _o.Rematch == RematchStart.AskFirst;
        _lastRecv = _lastPing = _clock.Now;
        // The link can close before this session exists. Start in the lobby anyway, so Pump reads what is left of it and reports the end.
        Phase = SessionPhase.Lobby;
        if (isHost) { Seed = _o.Seed; Mode = _o.Mode; Rules = _o.Rules; MatchId = Guid.NewGuid().ToString("N"); }
    }

    // ---- state ----
    public bool IsHost { get; }
    public SessionPhase Phase { get; private set; }
    public string? Seed { get; private set; }
    public string? MatchId { get; private set; }
    /// <summary>The host's choice; on the client, valid once the handshake is done.</summary>
    public MatchMode Mode { get; private set; }
    /// <summary>The host's settings; on the client, valid once the handshake is done.</summary>
    public string? Rules { get; private set; }
    /// <summary>Client: the host changed the rules while we were ready, and we have not readied again.</summary>
    public bool ReadyWithdrawn { get; private set; }
    public string? OpponentName { get; private set; }
    public string? OpponentCharacter { get; private set; }
    /// <summary>This player's character. Final once <see cref="MatchStarted"/> is raised.</summary>
    public string LocalCharacter { get; private set; }
    /// <summary>The pick this player's screen showed when the match started with another one, or null.</summary>
    public string? DroppedCharacter { get; private set; }
    public bool LocalReady { get; private set; }
    public bool OpponentReady { get; private set; }
    public bool HandshakeComplete => _handshakeDone;
    /// <summary>The opponent has gone back to the lobby and is waiting for us there.</summary>
    public bool OpponentWantsRematch { get; private set; }
    /// <summary>The link can still carry another match.</summary>
    public bool CanRematch => _handshakeDone && Phase != SessionPhase.Desynced && IsLinkOpen;
    public int CurrentAct => _act;
    public int CurrentTurn => _turn;
    public OpponentProgress Opponent { get; private set; } = new(0, 0, false, false);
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
    public string? DisconnectReason { get; private set; }

    /// <summary>The whole turn timer.</summary>
    public TimeSpan TurnTime => _o.TurnTime;

    /// <summary>Time left on the local turn timer, or null outside <see cref="SessionPhase.DuelPlanning"/>.</summary>
    public TimeSpan? TurnTimeRemaining =>
        Phase == SessionPhase.DuelPlanning ? Max(TimeSpan.Zero, _o.TurnTime - (_clock.Now - _turnStart)) : null;

    // ---- events ----
    public event Action<SessionPhase>? PhaseChanged;
    /// <summary>Handshake accepted (client: Seed/MatchId now valid). Both sides raise it.</summary>
    public event Action? HandshakeCompleted;
    /// <summary>Client only: host refused us (version mismatch etc).</summary>
    public event Action<string>? Rejected;
    /// <summary>Both players pressed ready; start your runs using <see cref="Seed"/>.</summary>
    public event Action? MatchStarted;
    public event Action<OpponentProgress>? OpponentProgressChanged;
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
    /// <summary>We ended turn but opponent hasn't, TurnTime + TurnGrace passed. Adapter decides (e.g. forfeit).</summary>
    public event Action<int>? OpponentUnresponsive;
    public event Action<int, string>? DuelResultAgreed;
    public event Action<string>? Disconnected;
    /// <summary>The opponent has worked out who won the match.</summary>
    public event Action? OpponentDecided;

    // ---- lobby ----
    /// <summary>Client: send hello to the host. Host: no-op (it answers the client's hello). Safe to call once connected.
    /// A rematch first says so, and greets only once the opponent has asked too.</summary>
    public void Start()
    {
        if (_started) return;
        _started = true;
        if (_o.Rematch != RematchStart.None) Send(new RematchMsg());
        if (!_awaitingRematch) Greet();
    }

    private void Greet()
    {
        if (_helloSent) return;
        _helloSent = true;
        if (!IsHost) Send(new HelloMsg(SessionOptions.ProtocolVersion, _o.GameVersion, _o.ModVersion, _o.PlayerName, LocalCharacter));
    }

    /// <summary>Change this player's character. Does nothing while ready or once the match has started.</summary>
    public void SetCharacter(string character)
    {
        if (LocalReady || Phase is not (SessionPhase.Lobby or SessionPhase.Disconnected) || character == LocalCharacter) return;
        LocalCharacter = character;
        // Before the guest's hello or the host's welcome has gone out, that message carries it.
        if (IsHost ? _handshakeDone : _helloSent) Send(new PickMsg(character));
    }

    /// <summary>
    /// Ready up, or take it back. The host starts the match as soon as it knows both are ready, so the guest's
    /// taking it back can arrive too late, and <see cref="MatchStarted"/> then follows.
    /// </summary>
    public void SetReady(bool ready = true)
    {
        if (!_handshakeDone) throw new InvalidOperationException("Handshake not complete.");
        if (Phase != SessionPhase.Lobby || LocalReady == ready) return;
        LocalReady = ready;
        ReadyWithdrawn = false;
        Send(new ReadyMsg(ready, _rulesRevision));
        TryStartMatch();
    }

    /// <summary>
    /// Host only, in the lobby: change the match's settings. The guest's Ready no longer counts, including one still on
    /// its way, so the match never starts on settings they had not seen.
    /// </summary>
    public void SetRules(string rules)
    {
        if (!IsHost || Phase != SessionPhase.Lobby || rules == Rules) return;
        Rules = rules;
        _rulesRevision++;
        OpponentReady = false;
        if (_handshakeDone) Send(new RulesMsg(rules, _rulesRevision));
    }

    // ---- run progress ----
    public void ReportProgress(int act, int floor) => Send(new ProgressMsg(act, floor));

    /// <summary>Local player beat the act boss. Moves to WaitingForOpponentAct until the opponent finishes the same act.</summary>
    public void FinishAct(int act, int floor, string? loadout = null)
    {
        RequirePhase(SessionPhase.Running);
        _localFinishedAct = act;
        Send(new ActFinishedMsg(act, floor, loadout));
        if (Opponent.ActFinished && Opponent.Act == act) StartDuelHandshake(act);
        else SetPhase(SessionPhase.WaitingForOpponentAct);
    }

    public void ReportDeath(int act, int floor) => Send(new PlayerDiedMsg(act, floor));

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
        _committed = _revealed = false;
        _myJson = _myNonce = _myCommit = null;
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
        _myCommit = Commit(_act, _turn, _myNonce, _myJson);
        _committed = true;
        Send(new TurnCommitMsg(_act, _turn, _myCommit));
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
        if (_t.Send(Codec.Encode(new DuelResultMsg(_act, result)))) CheckResult();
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

    // ---- pump ----
    public void Pump()
    {
        if (_released || Phase is SessionPhase.Disconnected) return;
        // Asked before reading: the link can close while we read, and what came just before the close must still be read, next time.
        bool connected = _t.IsConnected;
        while (_t.TryReceive(out var frame))
        {
            _lastRecv = _clock.Now;
            var m = Codec.Decode(frame);
            if (m == null) { Fail("malformed frame"); return; }
            Handle(m);
            if (_released || Phase == SessionPhase.Disconnected) return; // an event may have handed the link on
        }
        var now = _clock.Now;
        if (!connected) { Fail("connection closed"); return; }
        if (now - _lastRecv > _o.LinkTimeout) { Fail("link timeout"); return; }
        if (now - _lastPing >= _o.PingInterval) { _lastPing = now; Send(new PingMsg(now.Ticks)); }

        if (Phase == SessionPhase.DuelPlanning && !_timerFired && now - _turnStart >= _o.TurnTime)
        {
            _timerFired = true;
            int t = _turn;
            TurnTimerExpired?.Invoke(t);
            if (Phase == SessionPhase.DuelPlanning && _turn == t) EndTurn();
        }
        if (Phase == SessionPhase.DuelWaitingForOpponent && !_unresponsiveFired && !_oppCommit.ContainsKey((_act, _turn))
            && now - _turnStart >= _o.TurnTime + _o.TurnGrace)
        {
            _unresponsiveFired = true;
            OpponentUnresponsive?.Invoke(_turn);
        }
    }

    // ---- inbound ----
    private void Handle(Msg m)
    {
        if (Phase == SessionPhase.Desynced) return;
        if (_awaitingRematch && m is not (RematchMsg or ByeMsg or PingMsg)) return; // left over from the last match
        switch (m)
        {
            case PingMsg: break;
            case ByeMsg b: Fail("opponent left: " + b.Reason); break;
            case HelloMsg h when IsHost: OnHello(h); break;
            case WelcomeMsg w when !IsHost: Seed = w.Seed; MatchId = w.MatchId; OpponentName = w.HostName; OpponentCharacter = w.Character; Mode = w.Mode; Rules = w.Rules; _rulesRevision = w.RulesRevision; CompleteHandshake(); break;
            case RejectMsg r when !IsHost: Rejected?.Invoke(r.Reason); Fail("rejected: " + r.Reason); break;
            case PickMsg p when _handshakeDone && Phase == SessionPhase.Lobby: OpponentCharacter = p.Character; break;
            case ReadyMsg r when Phase == SessionPhase.Lobby:
                if (IsHost && r.Ready && r.RulesRevision != _rulesRevision) break; // readied before seeing the latest rules
                OpponentReady = r.Ready; TryStartMatch(); break;
            case RulesMsg r when !IsHost && _handshakeDone && Phase == SessionPhase.Lobby:
                Rules = r.Rules;
                _rulesRevision = r.Revision;
                if (LocalReady) { LocalReady = false; ReadyWithdrawn = true; }
                break;
            case StartMsg s when !IsHost && _handshakeDone && Phase == SessionPhase.Lobby:
                // The host's word on both picks: ours may have changed since the host saw us ready.
                if (s.GuestCharacter != LocalCharacter) DroppedCharacter = LocalCharacter;
                LocalCharacter = s.GuestCharacter;
                OpponentCharacter = s.HostCharacter;
                StartMatch();
                break;
            case ProgressMsg p:
                // "Act finished" belongs to one act: progress in another act means that boss is not beaten yet.
                Opponent = Opponent with { Act = p.Act, Floor = p.Floor, ActFinished = Opponent.ActFinished && p.Act == Opponent.Act };
                OpponentProgressChanged?.Invoke(Opponent); break;
            case ActFinishedMsg a:
                Opponent = new OpponentProgress(a.Act, a.Floor, true, Opponent.Dead) { Loadout = a.Loadout };
                OpponentProgressChanged?.Invoke(Opponent);
                if (_localFinishedAct == a.Act && Phase == SessionPhase.WaitingForOpponentAct) StartDuelHandshake(a.Act);
                break;
            case PlayerDiedMsg d:
                Opponent = new OpponentProgress(d.Act, d.Floor, false, true);
                OpponentProgressChanged?.Invoke(Opponent); break;
            case DuelStartMsg ds:
                if (ds.Act != _act) { Desync(ds.Act, 0, "", ds.StateHash, "duel start for unexpected act"); break; }
                _remoteDuelHash = ds.StateHash; CheckDuelStart(); break;
            case TurnCommitMsg c: _oppCommit.TryAdd((c.Act, c.Turn), c.Commitment); AdvanceTurn(); break; // the first one binds
            case TurnRevealMsg r: _oppReveal[(r.Act, r.Turn)] = r; AdvanceTurn(); break;
            case OrbsMsg ob: _oppOrbs[(ob.Act, ob.Turn)] = ob.Orbs; OpponentOrbsReceived?.Invoke(ob.Turn); break;
            case WatchedMsg w: _oppWatched.Add((w.Act, w.Turn)); break;
            case TurnHashMsg th: _oppHash[(th.Act, th.Turn)] = th.StateHash; CheckTurnHash(th.Act, th.Turn); break;
            case DuelResultMsg dr: _oppResult = dr.Result; CheckResult(); break;
            case DecidedMsg: OpponentDecided?.Invoke(); break;
            case RematchMsg when _awaitingRematch: _awaitingRematch = false; Greet(); break;
            case RematchMsg: OpponentWantsRematch = true; break;
        }
    }

    private void OnHello(HelloMsg h)
    {
        string? why = null;
        // Both players read this sentence as it is, so it names the two sides instead of saying "you".
        if (h.GameVersion != _o.GameVersion)
            why = $"Your game versions don't match. The host has {_o.GameVersion} and the guest has {h.GameVersion}. Both need the same version of Slay the Spire 2.";
        else if (h.ProtocolVersion != SessionOptions.ProtocolVersion || h.ModVersion != _o.ModVersion)
            why = $"Your mod builds don't match. The host has build {_o.ModVersion} and the guest has build {h.ModVersion}. Both need to install the same zip.";
        else if (_handshakeDone) why = "already connected";
        if (why != null) { Send(new RejectMsg(why)); Fail(why); return; }
        OpponentName = h.PlayerName;
        OpponentCharacter = h.Character;
        Send(new WelcomeMsg(_o.PlayerName, Seed ?? "", MatchId ?? "", LocalCharacter, Mode, Rules, _rulesRevision));
        CompleteHandshake();
    }

    private void CompleteHandshake() { _handshakeDone = true; HandshakeCompleted?.Invoke(); }

    private void TryStartMatch()
    {
        if (!IsHost || !LocalReady || !OpponentReady || Phase != SessionPhase.Lobby) return;
        Send(new StartMsg(LocalCharacter, OpponentCharacter ?? ""));
        StartMatch();
    }

    private void StartMatch()
    {
        SetPhase(SessionPhase.Running);
        MatchStarted?.Invoke();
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
        if (!_committed) return;
        if (!_revealed && _oppCommit.ContainsKey(key))
        {
            _revealed = true;
            Send(new TurnRevealMsg(_act, _turn, _myJson!, _myNonce!));
        }
        if (_revealed && _oppReveal.TryGetValue(key, out var rv) && Phase == SessionPhase.DuelWaitingForOpponent)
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

    // ---- helpers ----
    private void ResetDuel()
    {
        _turn = 0; _localDuelHash = _remoteDuelHash = null;
        _plays = new(); _committed = _revealed = false; _myJson = _myNonce = _myCommit = null;
        _oppCommit.Clear(); _oppReveal.Clear(); _oppHash.Clear(); _myHash.Clear(); _oppWatched.Clear();
        _myResult = _oppResult = null; _opponentResultsCompared = false;
    }

    private void Desync(int act, int turn, string local, string remote, string what)
    {
        SetPhase(SessionPhase.Desynced);
        DesyncDetected?.Invoke(new DesyncInfo(act, turn, local, remote, what));
    }

    private void Fail(string reason)
    {
        if (_disconnectRaised) return;
        _disconnectRaised = true;
        DisconnectReason = reason;
        _t.Close();
        SetPhase(SessionPhase.Disconnected);
        Disconnected?.Invoke(reason);
    }

    private void SetPhase(SessionPhase p)
    {
        if (Phase == p) return;
        Phase = p;
        PhaseChanged?.Invoke(p);
    }

    private void RequirePhase(SessionPhase p)
    {
        if (Phase != p) throw new InvalidOperationException($"Expected phase {p} but was {Phase}.");
    }

    private void Send(Msg m) { if (!_released) _t.Send(Codec.Encode(m)); }

    private static string Commit(int act, int turn, string nonce, string playsJson) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{act}|{turn}|{nonce}|{playsJson}")));

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;

    /// <summary>False once either end has closed the transport, possibly before <see cref="Pump"/> has noticed.</summary>
    public bool IsLinkOpen => !_released && _t.IsConnected;

    /// <summary>Hand the open link to the next match. This session neither reads, writes nor closes it again.</summary>
    public RematchLink? ReleaseForRematch()
    {
        if (!CanRematch) return null;
        _released = true;
        return new RematchLink(_t, OpponentWantsRematch ? RematchStart.OpponentAsked : RematchStart.AskFirst);
    }

    /// <summary>Say goodbye with a reason and close. The opponent sees <c>Disconnected("opponent left: reason")</c>.</summary>
    public void Leave(string reason)
    {
        if (_released) return;
        if (_t.IsConnected) Send(new ByeMsg(reason));
        _t.Close();
    }

    public void Dispose() => Leave(ClosedBye);
}
