using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

/// <summary>Two players share one screen: player 0 plans, hands off (screen hidden), player 1 plans, then both turns resolve together.</summary>
public sealed class HotSeatSession : IAdapterSession
{
    private readonly Duel _duel;
    private readonly List<Play>[] _plays = { new(), new() };
    private OpponentPreview? _preview;
    private TimeSpan _remaining;

    public HotSeatSession(Fighter player0, Fighter player1, DuelRules? rules = null) { _duel = new Duel(player0, player1, rules); }

    public AdapterPhase Phase { get; private set; } = AdapterPhase.NotStarted;
    private readonly IReadOnlyList<Play>?[] _lastPlayed = new IReadOnlyList<Play>?[2];
    public IReadOnlyList<Play>? OpponentLastPlayed => LastPlayedAgainst(ActivePlayer);
    public IReadOnlyList<Play>? LastPlayedAgainst(int viewer) => _lastPlayed[1 - viewer];
    public int ActivePlayer { get; private set; }
    public int Turn => _duel.State.Turn;
    public DuelState State => _duel.State;
    public DuelOutcome Outcome => _duel.Outcome;
    public TurnResult? LastResult { get; private set; }
    public TurnResult? LastTurnStart { get; private set; }
    public TimeSpan TimeRemaining => Phase == AdapterPhase.Planning ? _remaining : TimeSpan.Zero;
    public OpponentPreview? Preview => Phase == AdapterPhase.Planning ? _preview : null;

    public event Action<AdapterPhase>? PhaseChanged;
    public event Action<TurnResult>? TurnResolved;
    public event Action<DuelOutcome>? DuelEnded;

    public IReadOnlyList<Play> PendingPlays(int viewer) =>
        Phase == AdapterPhase.Planning && viewer == ActivePlayer ? _plays[viewer].ToArray() : Array.Empty<Play>();

    private readonly IReadOnlyList<string>[] _orbs = { Array.Empty<string>(), Array.Empty<string>() };
    private readonly int[] _orbsTurn = { -1, -1 };
    /// <summary>The other player's start-of-turn orbs, only if they published for THIS turn (never an older turn's).</summary>
    public IReadOnlyList<string> OpponentOrbs => Phase == AdapterPhase.Planning && _orbsTurn[1 - ActivePlayer] == Turn ? _orbs[1 - ActivePlayer] : Array.Empty<string>();
    /// <summary>Once per player per turn: a second call in the same turn is ignored, so the first snapshot stands.</summary>
    public void PublishOrbs(int player, IReadOnlyList<string> orbs)
    {
        if (_orbsTurn[player] == Turn) return;
        _orbsTurn[player] = Turn; _orbs[player] = orbs.ToArray();
    }

    public void Start()
    {
        if (Phase != AdapterPhase.NotStarted) throw new InvalidOperationException("Already started");
        BeginTurn(handoffFirst: false);
    }

    public void AddPlay(Play play)
    {
        RequirePlanning();
        play = Formulas.Fix(play, _preview!.Self, _preview.Opponent);
        _plays[ActivePlayer].Add(play);
        _preview!.Add(play);
    }

    public bool UndoLast()
    {
        RequirePlanning();
        if (_plays[ActivePlayer].Count == 0) return false;
        _plays[ActivePlayer].RemoveAt(_plays[ActivePlayer].Count - 1);
        _preview!.RemoveLast();
        return true;
    }

    public void EndPlanning()
    {
        RequirePlanning();
        if (ActivePlayer == 0 && _duel.State.Takes(1)) { ActivePlayer = 1; _preview = null; SetPhase(AdapterPhase.Handoff); return; }
        Resolve();
    }

    public void ConfirmHandoff()
    {
        if (Phase != AdapterPhase.Handoff) throw new InvalidOperationException("Not in handoff");
        BeginPlanning();
    }

    public void Continue()
    {
        if (Phase != AdapterPhase.TurnResolved) throw new InvalidOperationException("Turn is not resolved");
        BeginTurn(handoffFirst: true); // player 1 holds the seat after resolving: cover the screen before player 0 plans
    }

    public void Tick(TimeSpan elapsed)
    {
        if (Phase != AdapterPhase.Planning) return;
        _remaining -= elapsed;
        if (_remaining <= TimeSpan.Zero) { _remaining = TimeSpan.Zero; EndPlanning(); }
    }

    private void BeginTurn(bool handoffFirst)
    {
        var r = _duel.BeginTurn();
        LastTurnStart = r;
        _plays[0].Clear(); _plays[1].Clear();
        if (r.Outcome != DuelOutcome.Ongoing) { LastResult = r; Finish(r); return; }
        ActivePlayer = _duel.State.Takes(0) ? 0 : 1; // an extra turn may be one player's alone
        if (handoffFirst) SetPhase(AdapterPhase.Handoff);
        else BeginPlanning();
    }

    private void BeginPlanning()
    {
        _remaining = TimeSpan.FromSeconds(DuelRules.TurnTimerSeconds);
        _preview = new OpponentPreview(_duel.State, ActivePlayer, _duel.Rules);
        SetPhase(AdapterPhase.Planning);
    }

    public void Charge(TimeSpan spent)
    {
        if (Phase == AdapterPhase.Planning) _remaining -= spent; // the next Tick ends planning if nothing is left
    }

    private void Resolve()
    {
        _preview = null;
        var r = _duel.ResolveTurn(_plays[0], _plays[1]);
        LastResult = r;
        for (int p = 0; p < 2; p++)
        {
            var played = DuelReadout.Played(_plays[p]);
            _lastPlayed[p] = _duel.State.Takes(1 - p) ? played : (_lastPlayed[p] ?? Array.Empty<Play>()).Concat(played).ToList();
        }
        TurnResolved?.Invoke(r);
        if (r.Outcome != DuelOutcome.Ongoing) Finish(r);
        else SetPhase(AdapterPhase.TurnResolved);
    }

    private void Finish(TurnResult r)
    {
        SetPhase(AdapterPhase.Over);
        DuelEnded?.Invoke(r.Outcome);
    }

    private void RequirePlanning()
    {
        if (Phase != AdapterPhase.Planning) throw new InvalidOperationException($"Not planning (phase {Phase})");
    }

    private void SetPhase(AdapterPhase p) { Phase = p; PhaseChanged?.Invoke(p); }
}
