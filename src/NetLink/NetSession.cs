using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.NetLink;

/// <summary>
/// One 1v1 match link. Single-threaded by design: call <see cref="Pump"/> from the game thread
/// every frame; every event fires on whichever thread calls Pump (or the local API method).
/// Knows nothing about cards or the game: plays are opaque <see cref="PlayItem"/>s and state is an opaque hash string.
/// The lobby and run are in NetSession.Lobby.cs, the duel in NetSession.Duel.cs, and the link itself here.
/// </summary>
public sealed partial class NetSession : IDisposable
{
    /// <summary>The Bye reason <see cref="Dispose"/> sends: the player closed the link on purpose.</summary>
    public const string ClosedBye = "closed";

    private readonly ITransport _t;
    private readonly SessionOptions _o;
    private readonly IClock _clock;
    private TimeSpan _lastRecv, _lastPing;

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
    public OpponentProgress Opponent { get; private set; } = new(0, 0, false, false);
    public string? DisconnectReason { get; private set; }

    // ---- events ----
    public event Action<SessionPhase>? PhaseChanged;
    public event Action<string>? Disconnected;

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

        CheckTurnTimers(now);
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
            case WelcomeMsg w when !IsHost: OnWelcome(w); break;
            case RejectMsg r when !IsHost: Rejected?.Invoke(r.Reason); Fail("rejected: " + r.Reason); break;
            case PickMsg p when _handshakeDone && Phase == SessionPhase.Lobby: OpponentCharacter = p.Character; break;
            case ReadyMsg r when Phase == SessionPhase.Lobby: OnReady(r); break;
            case RulesMsg r when !IsHost && _handshakeDone && Phase == SessionPhase.Lobby: OnRules(r); break;
            case StartMsg s when !IsHost && _handshakeDone && Phase == SessionPhase.Lobby: OnStart(s); break;
            case ProgressMsg p: OnProgress(p); break;
            case ActFinishedMsg a: OnActFinished(a); break;
            case PlayerDiedMsg d: OnPlayerDied(d); break;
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

    // ---- helpers ----
    private void Desync(int act, int turn, string local, string remote, string what)
    {
        SetPhase(SessionPhase.Desynced);
        DesyncDetected?.Invoke(new DesyncInfo(act, turn, local, remote, what));
    }

    private void Fail(string reason)
    {
        if (DisconnectReason != null) return; // already reported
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

    /// <summary>False if the message can no longer reach the opponent.</summary>
    private bool Send(Msg m) => !_released && _t.Send(Codec.Encode(m));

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
