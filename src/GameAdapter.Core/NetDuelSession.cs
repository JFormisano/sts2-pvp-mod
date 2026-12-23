using Sts2Pvp.DuelCore;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.GameAdapter;

/// <summary>
/// Drives a duel over a <see cref="NetSession"/>. Player 0 is the host, player 1 the client. Both sides build the same initial fighters
/// (the initial state hash is exchanged and compared by NetLink) and resolve each revealed turn locally with DuelCore.
/// The session must already be in <see cref="SessionPhase.DuelStarting"/> (both players finished the act) when <see cref="Start"/> is called.
/// </summary>
public sealed class NetDuelSession : IAdapterSession
{
    private readonly NetSession _net;
    private readonly Duel _duel;
    private readonly int _act;
    private readonly int _me;
    private readonly List<Play> _plays = new();
    private OpponentPreview? _preview;
    private bool _begun;
    private readonly bool _tiebreakOnDraw;
    private readonly Fighter _start0, _start1;
    private DuelState? _tiebreak;
    private bool _tiebreakWaiting;

    /// <param name="tiebreakOnDraw">Act 3 rule: a drawn duel is followed by one more turn at max HP (<see cref="Duel.RunTiebreaker"/>).
    /// Both sides must pass the same value.</param>
    public NetDuelSession(NetSession net, int act, Fighter hostFighter, Fighter clientFighter, DuelRules? rules = null, bool tiebreakOnDraw = false)
    {
        _net = net; _act = act; _me = net.IsHost ? 0 : 1;
        _tiebreakOnDraw = tiebreakOnDraw;
        _start0 = hostFighter.Clone(); _start1 = clientFighter.Clone();
        _duel = new Duel(hostFighter, clientFighter, rules);
        _net.DuelBegan += OnDuelBegan;
        _net.TurnRevealed += OnRevealed;
        _net.DesyncDetected += OnDesync;
        _net.Disconnected += OnDisconnected;
        _net.OpponentUnresponsive += OnUnresponsive;
        _net.PhaseChanged += OnNetPhase;
    }

    /// <summary>Stop listening to the NetSession. Call when the duel is finished, before the next act's duel is created on the same link.</summary>
    public void Detach()
    {
        _net.DuelBegan -= OnDuelBegan;
        _net.TurnRevealed -= OnRevealed;
        _net.DesyncDetected -= OnDesync;
        _net.Disconnected -= OnDisconnected;
        _net.OpponentUnresponsive -= OnUnresponsive;
        _net.PhaseChanged -= OnNetPhase;
    }

    private void OnDesync(DesyncInfo d) => Faulted?.Invoke($"Desync at act {d.Act} turn {d.Turn}: {d.What}");
    private void OnDisconnected(string r) => Faulted?.Invoke("Disconnected: " + r);
    private void OnUnresponsive(int t) => Faulted?.Invoke($"Opponent unresponsive on turn {t}");

    /// <summary>True during and after the tiebreaker turn. The game deals <see cref="TiebreakerHand"/> while this is set.</summary>
    public bool IsTiebreaker => _tiebreak != null;
    public DuelRules Rules => _duel.Rules;
    public TimeSpan TurnTime => _net.TurnTime;
    /// <summary>The duel was drawn and <see cref="Continue"/> will start the tiebreaker turn.</summary>
    public bool TiebreakerPending => _tiebreakOnDraw && _tiebreak == null && _duel.Outcome == DuelOutcome.Draw;
    /// <summary>Both died as the other side's extra turn started: this side has no turn to play it in yet, so it opens on the next <see cref="Continue"/>.</summary>
    public bool TiebreakerWaiting => _tiebreakWaiting;

    public AdapterPhase Phase { get; private set; } = AdapterPhase.NotStarted;
    public int ActivePlayer => _me;
    public int Turn => State.Turn;
    public DuelState State => _tiebreak ?? _duel.State;
    public DuelOutcome Outcome => TiebreakerPending ? DuelOutcome.Ongoing : State.Outcome;
    /// <summary>The result as far as this side can already work it out: <see cref="Outcome"/>, or the death that the next turn
    /// start is sure to bring (Poison) while the turn just resolved is still on screen. <see cref="DuelOutcome.Ongoing"/> otherwise.</summary>
    public DuelOutcome DecidedOutcome
    {
        get
        {
            if (Outcome != DuelOutcome.Ongoing || Phase != AdapterPhase.TurnResolved || TiebreakerPending || IsTiebreaker) return Outcome;
            var next = new Duel(_duel.State.Clone(), _duel.Rules).BeginTurn().Outcome;
            return next == DuelOutcome.Draw && _tiebreakOnDraw ? DuelOutcome.Ongoing : next;
        }
    }
    public TurnResult? LastResult { get; private set; }
    public IReadOnlyList<Play>? OpponentLastPlayed { get; private set; }
    public TurnResult? LastTurnStart { get; private set; }
    public TimeSpan TimeRemaining => Phase == AdapterPhase.Planning ? _net.TurnTimeRemaining ?? TimeSpan.Zero : TimeSpan.Zero;
    public OpponentPreview? Preview => Phase == AdapterPhase.Planning ? _preview : null;
    /// <summary>Raised for a desync, disconnect or unresponsive opponent. The duel cannot continue; the caller decides (forfeit, abandon).</summary>
    public event Action<string>? Faulted;

    public event Action<AdapterPhase>? PhaseChanged;
    public event Action<TurnResult>? TurnResolved;
    public event Action<DuelOutcome>? DuelEnded;

    public IReadOnlyList<Play> PendingPlays(int viewer) =>
        Phase == AdapterPhase.Planning && viewer == _me ? _plays.ToArray() : Array.Empty<Play>();

    private IReadOnlyList<string> _myOrbs = Array.Empty<string>();
    private int _orbsPublishedTurn = -1;
    // Keyed by the NETWORK turn, which keeps counting through the Act 3 tiebreaker (the duel's own turn number restarts there).
    public IReadOnlyList<string> OpponentOrbs => Phase == AdapterPhase.Planning || Phase == AdapterPhase.WaitingForOpponent ? _net.OpponentOrbsAt(_net.CurrentTurn) : Array.Empty<string>();
    /// <summary>Publishes the start-of-turn snapshot once per turn; a second call in the same turn is ignored so mid-turn orbs never leak.</summary>
    public void PublishOrbs(int player, IReadOnlyList<string> orbs)
    {
        if (player != _me || _orbsPublishedTurn == _net.CurrentTurn) return;
        _orbsPublishedTurn = _net.CurrentTurn;
        _myOrbs = orbs.ToArray();
        _net.SendOrbs(_net.CurrentTurn, _myOrbs);
    }

    public void Start()
    {
        if (Phase != AdapterPhase.NotStarted) throw new InvalidOperationException("Already started");
        _net.BeginDuel(_act, _duel.StateHash);
    }

    public void AddPlay(Play play)
    {
        RequirePlanning();
        play = Formulas.Fix(play, _preview!.Self, _preview.Opponent);
        _plays.Add(play); _preview!.Add(play); _net.SetPlays(_plays.Select(p => PlayCodec.ToItem(p)));
    }

    public bool UndoLast()
    {
        RequirePlanning();
        if (_plays.Count == 0) return false;
        _plays.RemoveAt(_plays.Count - 1); _preview!.RemoveLast(); _net.SetPlays(_plays.Select(p => PlayCodec.ToItem(p)));
        return true;
    }

    public void EndPlanning()
    {
        RequirePlanning();
        _net.EndTurn(_plays.Select(p => PlayCodec.ToItem(p)));
        // PhaseChanged from NetLink moves us to WaitingForOpponent.
    }

    public void ConfirmHandoff() => throw new InvalidOperationException("No handoff in a networked duel");

    public void Continue()
    {
        if (Phase != AdapterPhase.TurnResolved) throw new InvalidOperationException("Turn is not resolved");
        if (_net.Phase is SessionPhase.Disconnected or SessionPhase.Desynced) return; // nothing left to play against
        if (_tiebreakWaiting) OpenTiebreaker();
        else if (TiebreakerPending) BeginTiebreaker(open: true);
        else BeginTurn();
    }

    public void Tick(TimeSpan elapsed) => _net.Pump();
    // By the network turn, which keeps counting through the tiebreaker.
    public void ReportWatched() => _net.SendWatched(_net.CurrentTurn);
    public bool OpponentWatched => _net.OpponentWatched(_net.CurrentTurn);
    public void Charge(TimeSpan spent) => _net.Charge(spent);

    private void OnDuelBegan(int act) { if (act == _act && !_begun) { _begun = true; BeginTurn(); } }

    private void OnNetPhase(SessionPhase p)
    {
        if (p == SessionPhase.DuelWaitingForOpponent && Phase == AdapterPhase.Planning) { _preview = null; SetPhase(AdapterPhase.WaitingForOpponent); }
    }

    private void BeginTurn()
    {
        var r = _duel.BeginTurn();
        LastTurnStart = r;
        _plays.Clear();
        if (r.Outcome == DuelOutcome.Draw && _tiebreakOnDraw) { LastResult = r; BeginTiebreaker(open: _duel.State.Takes(_me)); return; }
        if (r.Outcome != DuelOutcome.Ongoing) { LastResult = r; Finish(r.Outcome); return; }
        _net.StartTurn(_duel.State.Turn);
        _preview = new OpponentPreview(_duel.State, _me, _duel.Rules);
        SetPhase(AdapterPhase.Planning);
        if (!_duel.State.Takes(_me)) EndPlanning(); // the opponent's extra turn: we have nothing to plan
    }

    private void BeginTiebreaker(bool open)
    {
        // One more turn on the same link: the network turn number carries on, the duel state starts over at max HP.
        _tiebreak = new DuelState(Fresh(Start(0)), Fresh(Start(1))) { Turn = 1 };
        _plays.Clear();
        if (open) OpenTiebreaker();
        else _tiebreakWaiting = true;
    }

    private void OpenTiebreaker()
    {
        _tiebreakWaiting = false;
        _net.StartTurn(_net.CurrentTurn + 1);
        _preview = new OpponentPreview(_tiebreak!, _me, _duel.Rules);
        SetPhase(AdapterPhase.Planning);
    }

    /// <summary>A side as it entered the duel, with any max HP a kill has earned since (both died, so there is a tiebreaker).</summary>
    private Fighter Start(int player)
    {
        var f = (player == 0 ? _start0 : _start1).Clone();
        f.MaxHp = _duel.State[player].MaxHp;
        return f;
    }

    private static Fighter Fresh(Fighter f) => new(f.MaxHp, f.OstyHp);

    private TurnResult ResolveTiebreaker(IReadOnlyList<Play> plays0, IReadOnlyList<Play> plays1)
    {
        var r = Duel.RunTiebreaker(Start(0), Start(1), plays0, plays1, _duel.Rules);
        var s = _tiebreak!;
        var start = s.Clone();
        s[0].Hp = r.Hp0; s[1].Hp = r.Hp1; s.Outcome = r.Outcome;
        return new TurnResult(r.Events, r.Outcome, s.ComputeHash()) { Start = start, Plays = new[] { plays0, plays1 } };
    }

    private void OnRevealed(TurnReveal reveal)
    {
        if (reveal.Act != _act || Phase == AdapterPhase.Over) return; // a later act's duel on the same link
        var mine = reveal.LocalPlays.Select(PlayCodec.FromItem).ToList();
        var theirs = reveal.OpponentPlays.Select(PlayCodec.FromItem).ToList();
        var (p0, p1) = _me == 0 ? (mine, theirs) : (theirs, mine);
        var r = IsTiebreaker ? ResolveTiebreaker(p0, p1) : _duel.ResolveTurn(p0, p1);
        LastResult = r;
        var played = DuelReadout.Played(theirs);
        // Their extra turn, which we sat out, adds to the list of the turn before it.
        OpponentLastPlayed = State.Takes(_me) ? played : (OpponentLastPlayed ?? Array.Empty<Play>()).Concat(played).ToList();
        _net.ReportTurnHash(r.StateHash);
        TurnResolved?.Invoke(r);
        if (r.Outcome != DuelOutcome.Ongoing && !TiebreakerPending) Finish(r.Outcome);
        else SetPhase(AdapterPhase.TurnResolved);
    }

    /// <summary>Result string reported to NetLink so both sides compare it: "win:0", "win:1" or "draw".</summary>
    public static string ResultString(DuelOutcome o) => o switch
    {
        DuelOutcome.Player0Wins => "win:0", DuelOutcome.Player1Wins => "win:1", DuelOutcome.Draw => "draw", _ => "ongoing",
    };

    private void Finish(DuelOutcome o)
    {
        // After a desync or a lost link there is nobody to agree the result with.
        if (_net.Phase is not (SessionPhase.Desynced or SessionPhase.Disconnected)) _net.ReportDuelResult(ResultString(o));
        SetPhase(AdapterPhase.Over);
        DuelEnded?.Invoke(o);
    }

    private void RequirePlanning()
    {
        if (Phase != AdapterPhase.Planning) throw new InvalidOperationException($"Not planning (phase {Phase})");
    }

    private void SetPhase(AdapterPhase p) { Phase = p; PhaseChanged?.Invoke(p); }
}
