using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

public enum AdapterPhase
{
    NotStarted,
    /// <summary>The active player is planning. Only their own plays are visible.</summary>
    Planning,
    /// <summary>Hot-seat only: screen is hidden until the next player confirms they have the seat.</summary>
    Handoff,
    /// <summary>Net only: local plays are committed, waiting for the opponent's (hidden until both end).</summary>
    WaitingForOpponent,
    /// <summary>Both turns resolved; <see cref="IAdapterSession.LastResult"/> holds the events. Call <see cref="IAdapterSession.Continue"/> to start the next turn.</summary>
    TurnResolved,
    Over,
}

/// <summary>
/// The in-game duel flow, independent of the game and of where the opponent's plays come from.
/// Hot-seat (<see cref="HotSeatSession"/>) and networked (<see cref="NetDuelSession"/>) sessions both implement it,
/// so the Harmony layer and the UI only ever talk to this interface.
/// </summary>
public interface IAdapterSession
{
    AdapterPhase Phase { get; }
    /// <summary>Whose plays are being planned right now (hot-seat), or the local player (net).</summary>
    int ActivePlayer { get; }
    int Turn { get; }
    DuelState State { get; }
    DuelOutcome Outcome { get; }
    TurnResult? LastResult { get; }
    /// <summary>What happened at the start of the current turn (the Poison tick and per-turn powers), or null before the first one.</summary>
    TurnResult? LastTurnStart { get; }
    /// <summary>Time left to plan this turn (counts down from <see cref="DuelRules.TurnTimerSeconds"/>); zero outside planning.</summary>
    TimeSpan TimeRemaining { get; }

    /// <summary>Plays queued so far by <paramref name="viewer"/>. Empty unless the viewer is the active planner: nobody sees the other side's plays.</summary>
    IReadOnlyList<Play> PendingPlays(int viewer);
    /// <summary>The preview opponent for the active player (their own queued plays applied to the start-of-turn state), or null outside planning.</summary>
    OpponentPreview? Preview { get; }

    /// <summary>
    /// The opponent's orbs as they were at the START of this turn (ids in queue order), or empty. Changes made during the turn stay hidden
    /// until the next turn's snapshot, i.e. until the turn has resolved.
    /// </summary>
    IReadOnlyList<string> OpponentOrbs { get; }
    /// <summary>Publish <paramref name="player"/>'s orbs at the start of the current turn. A networked session sends only the local player's.</summary>
    void PublishOrbs(int player, IReadOnlyList<string> orbs);

    /// <summary>
    /// The cards and potions the opponent played in the last resolved turn (with their extra turns, if they took any since you planned),
    /// or null before the first one. Never the turn being planned: plays stay hidden until both players have ended it.
    /// </summary>
    IReadOnlyList<Play>? OpponentLastPlayed => null;
    /// <summary>
    /// <see cref="OpponentLastPlayed"/> for a screen that always belongs to <paramref name="viewer"/>. A bot duel needs it: its hot-seat
    /// session leaves the bot as the active player while a turn resolves.
    /// </summary>
    IReadOnlyList<Play>? LastPlayedAgainst(int viewer) => OpponentLastPlayed;

    /// <summary>This player has watched (or skipped) the resolved turn play out.</summary>
    void ReportWatched() { }
    /// <summary>The other player has too, so the next turn and its timer can start. True where nobody else watches.</summary>
    bool OpponentWatched => true;

    void Start();
    void AddPlay(Play play);
    bool UndoLast();
    /// <summary>Active player is done planning (also called automatically when the timer expires).</summary>
    void EndPlanning();
    /// <summary>Hot-seat: next player has taken the seat; reveals their planning screen.</summary>
    void ConfirmHandoff();
    /// <summary>After <see cref="AdapterPhase.TurnResolved"/>: begin the next turn.</summary>
    void Continue();
    /// <summary>Advance timers by <paramref name="elapsed"/> (and pump the network, for net sessions). Call once per frame.</summary>
    void Tick(TimeSpan elapsed);
    /// <summary>Takes time the player already spent this turn before planning opened off the planning timer.</summary>
    void Charge(TimeSpan spent) { }

    event Action<AdapterPhase>? PhaseChanged;
    event Action<TurnResult>? TurnResolved;
    event Action<DuelOutcome>? DuelEnded;
}
