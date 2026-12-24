namespace Sts2Pvp.NetLink;

// The lobby, the rematch and each player's own run, up to the point where both are ready to duel.
public sealed partial class NetSession
{
    // lobby
    private bool _started, _helloSent, _handshakeDone;
    private bool _awaitingRematch, _released;
    private int _rulesRevision;
    // run progress
    private int _localFinishedAct = -1;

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

    /// <summary>Handshake accepted (client: Seed/MatchId now valid). Both sides raise it.</summary>
    public event Action? HandshakeCompleted;
    /// <summary>Client only: host refused us (version mismatch etc).</summary>
    public event Action<string>? Rejected;
    /// <summary>Both players pressed ready; start your runs using <see cref="Seed"/>.</summary>
    public event Action? MatchStarted;
    public event Action<OpponentProgress>? OpponentProgressChanged;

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

    private void OnWelcome(WelcomeMsg w)
    {
        Seed = w.Seed;
        MatchId = w.MatchId;
        OpponentName = w.HostName;
        OpponentCharacter = w.Character;
        Mode = w.Mode;
        Rules = w.Rules;
        _rulesRevision = w.RulesRevision;
        CompleteHandshake();
    }

    private void OnReady(ReadyMsg r)
    {
        if (IsHost && r.Ready && r.RulesRevision != _rulesRevision) return; // readied before seeing the latest rules
        OpponentReady = r.Ready;
        TryStartMatch();
    }

    private void OnRules(RulesMsg r)
    {
        Rules = r.Rules;
        _rulesRevision = r.Revision;
        if (LocalReady) { LocalReady = false; ReadyWithdrawn = true; }
    }

    private void OnStart(StartMsg s)
    {
        // The host's word on both picks: ours may have changed since the host saw us ready.
        if (s.GuestCharacter != LocalCharacter) DroppedCharacter = LocalCharacter;
        LocalCharacter = s.GuestCharacter;
        OpponentCharacter = s.HostCharacter;
        StartMatch();
    }

    private void OnProgress(ProgressMsg p)
    {
        // "Act finished" belongs to one act: progress in another act means that boss is not beaten yet.
        SetOpponent(Opponent with { Act = p.Act, Floor = p.Floor, ActFinished = Opponent.ActFinished && p.Act == Opponent.Act });
    }

    private void OnActFinished(ActFinishedMsg a)
    {
        SetOpponent(new OpponentProgress(a.Act, a.Floor, true, Opponent.Dead) { Loadout = a.Loadout });
        if (_localFinishedAct == a.Act && Phase == SessionPhase.WaitingForOpponentAct) StartDuelHandshake(a.Act);
    }

    private void OnPlayerDied(PlayerDiedMsg d) => SetOpponent(new OpponentProgress(d.Act, d.Floor, false, true));

    private void SetOpponent(OpponentProgress p)
    {
        Opponent = p;
        OpponentProgressChanged?.Invoke(p);
    }
}
