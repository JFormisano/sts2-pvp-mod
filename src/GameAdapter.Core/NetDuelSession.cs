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

    public NetDuelSession(NetSession net, int act, Fighter hostFighter, Fighter clientFighter, DuelRules? rules = null)
    {
        _net = net; _act = act; _me = net.IsHost ? 0 : 1;
        _duel = new Duel(hostFighter, clientFighter, rules);
        _net.DuelBegan += OnDuelBegan;
        _net.TurnRevealed += OnRevealed;
        _net.DesyncDetected += d => Faulted?.Invoke($"Desync at act {d.Act} turn {d.Turn}: {d.What}");
        _net.Disconnected += r => Faulted?.Invoke("Disconnected: " + r);
        _net.OpponentUnresponsive += t => Faulted?.Invoke($"Opponent unresponsive on turn {t}");
        _net.PhaseChanged += OnNetPhase;
    }

    public AdapterPhase Phase { get; private set; } = AdapterPhase.NotStarted;
    public int ActivePlayer => _me;
    public int Turn => _duel.State.Turn;
    public DuelState State => _duel.State;
    public DuelOutcome Outcome => _duel.Outcome;
    public TurnResult? LastResult { get; private set; }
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
    public IReadOnlyList<string> OpponentOrbs => Phase == AdapterPhase.Planning || Phase == AdapterPhase.WaitingForOpponent ? _net.OpponentOrbsAt(_duel.State.Turn) : Array.Empty<string>();
    public void PublishOrbs(int player, IReadOnlyList<string> orbs)
    {
        if (player != _me) return;
        _myOrbs = orbs.ToArray();
        _net.SendOrbs(_duel.State.Turn, _myOrbs);
    }

    public void Start()
    {
        if (Phase != AdapterPhase.NotStarted) throw new InvalidOperationException("Already started");
        _net.BeginDuel(_act, _duel.StateHash);
    }

    public void AddPlay(Play play)
    {
        RequirePlanning();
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
        BeginTurn();
    }

    public void Tick(TimeSpan elapsed) => _net.Pump();

    private void OnDuelBegan(int act) { if (act == _act && !_begun) { _begun = true; BeginTurn(); } }

    private void OnNetPhase(SessionPhase p)
    {
        if (p == SessionPhase.DuelWaitingForOpponent && Phase == AdapterPhase.Planning) { _preview = null; SetPhase(AdapterPhase.WaitingForOpponent); }
    }

    private void BeginTurn()
    {
        var r = _duel.BeginTurn();
        _plays.Clear();
        if (r.Outcome != DuelOutcome.Ongoing) { LastResult = r; Finish(r.Outcome); return; }
        _net.StartTurn(_duel.State.Turn);
        _preview = new OpponentPreview(_duel.State, _me, _duel.Rules);
        SetPhase(AdapterPhase.Planning);
    }

    private void OnRevealed(TurnReveal reveal)
    {
        var mine = reveal.LocalPlays.Select(PlayCodec.FromItem).ToList();
        var theirs = reveal.OpponentPlays.Select(PlayCodec.FromItem).ToList();
        var r = _me == 0 ? _duel.ResolveTurn(mine, theirs) : _duel.ResolveTurn(theirs, mine);
        LastResult = r;
        _net.ReportTurnHash(r.StateHash);
        TurnResolved?.Invoke(r);
        if (r.Outcome != DuelOutcome.Ongoing) Finish(r.Outcome);
        else SetPhase(AdapterPhase.TurnResolved);
    }

    /// <summary>Result string reported to NetLink so both sides compare it: "win:0", "win:1" or "draw".</summary>
    public static string ResultString(DuelOutcome o) => o switch
    {
        DuelOutcome.Player0Wins => "win:0", DuelOutcome.Player1Wins => "win:1", DuelOutcome.Draw => "draw", _ => "ongoing",
    };

    private void Finish(DuelOutcome o)
    {
        _net.ReportDuelResult(ResultString(o));
        SetPhase(AdapterPhase.Over);
        DuelEnded?.Invoke(o);
    }

    private void RequirePlanning()
    {
        if (Phase != AdapterPhase.Planning) throw new InvalidOperationException($"Not planning (phase {Phase})");
    }

    private void SetPhase(AdapterPhase p) { Phase = p; PhaseChanged?.Invoke(p); }
}
