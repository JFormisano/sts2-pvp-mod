using Sts2Pvp.DuelCore;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.GameAdapter;

public enum MatchPhase
{
    NotStarted,
    /// <summary>Handshake and ready-up.</summary>
    Lobby,
    /// <summary>Playing your own run.</summary>
    InRun,
    /// <summary>Act boss beaten, waiting for the opponent to beat theirs.</summary>
    WaitingAtBoss,
    /// <summary>Both bosses beaten: set up the duel combat, then call <see cref="IMatchSession.StartDuel"/>.</summary>
    DuelStarting,
    /// <summary>Duel in progress; drive it through <see cref="IMatchSession.Duel"/>.</summary>
    Dueling,
    /// <summary>Act 1 or 2 duel finished: show the result, then call <see cref="IMatchSession.Continue"/>.</summary>
    DuelFinished,
    /// <summary>You died in your run; the opponent is still playing and the match is not decided yet.</summary>
    Spectating,
    Over,
}

/// <summary>A result from the local player's point of view.</summary>
public enum MatchVerdict { Win, Loss, Draw, Abandoned }

public enum MatchEndReason
{
    FinalDuel,
    Tiebreaker,
    /// <summary>Decided by the death and floor rule.</summary>
    RunDeath,
    /// <summary>A player quit on purpose.</summary>
    Forfeit,
    /// <summary>The link dropped, or a game hung or crashed, with nobody quitting. No winner.</summary>
    ConnectionLost,
    /// <summary>The handshake failed, or the link closed before the match started. No winner.</summary>
    NotStarted,
    /// <summary>The two games disagree. No winner.</summary>
    Desync,
    /// <summary>A custom duel loadout breaks the host's limits. No winner.</summary>
    BadLoadout,
    /// <summary>This side's game or mod broke (<see cref="IMatchSession.Abort"/>). No winner; the opponent sees <see cref="ConnectionLost"/>.</summary>
    Error,
}

public sealed record MatchResult(MatchVerdict Verdict, MatchEndReason Reason, string? Detail = null);

/// <summary>What a player's run brings into a duel. HP in a duel is always <see cref="MaxHp"/>.</summary>
/// <param name="Build">What a custom duel player built, for both games to check; null is the starter deck. It is what
/// they chose, not what its relics then added.</param>
/// <param name="MaxHpBonus">Custom duel: the max HP the relics' pick-up effects added (or took). It goes on top of the
/// host's starting health; <see cref="MaxHp"/> already includes it.</param>
public sealed record DuelLoadout(int MaxHp, int? OstyHp = null, CustomLoadout? Build = null, int MaxHpBonus = 0, int OstyEachTurn = 0)
{
    public Fighter ToFighter() => new(MaxHp, OstyHp, OstyEachTurn);
}

/// <summary>Handed to the game when both bosses are down.</summary>
public sealed record DuelSetupInfo(int Act, bool IsFinal, DuelLoadout Local, DuelLoadout Opponent);

/// <summary>A finished duel. <see cref="RunHp"/> is the HP to put the run back to: duel damage never carries over.</summary>
public sealed record DuelReport(int Act, MatchVerdict Verdict, bool IsFinal, bool WasTiebreaker, bool RewardEarned, int RunHp);

/// <summary>
/// The whole match as the game hooks see it. Single-threaded: call everything, including <see cref="Tick"/> every frame,
/// from the game thread. Acts are numbered from 1.
/// </summary>
public interface IMatchSession : IDisposable
{
    MatchPhase Phase { get; }
    /// <summary>Seed both runs use. Set on the host from the start, on the client after the handshake.</summary>
    string? Seed { get; }
    /// <summary>What the host is hosting. On the client, valid after the handshake. A custom duel is played by calling
    /// <see cref="BossDefeated"/> for act 1 as soon as the run is loaded: its duel is the whole match.</summary>
    MatchMode Mode { get; }
    /// <summary>The host's limits for a custom duel. On the client, valid after the handshake.</summary>
    CustomDuelRules Rules { get; }
    /// <summary>Guest: the host changed the rules while we were ready, so we are not any more.</summary>
    bool ReadyWithdrawn { get; }
    bool CanReady { get; }
    OpponentProgress Opponent { get; }
    /// <summary>The other player's name and character id as their game sent them; null before the handshake.</summary>
    string? OpponentName { get; }
    string? OpponentCharacter { get; }
    /// <summary>This player's character id. Both characters are final once <see cref="MatchStarted"/> is raised.</summary>
    string LocalCharacter { get; }
    /// <summary>A guest's late pick that lost to the host's start (the match has <see cref="LocalCharacter"/>), or null.</summary>
    string? DroppedCharacter { get; }
    bool LocalReady { get; }
    bool OpponentReady { get; }
    /// <summary>The current duel, from <see cref="MatchPhase.DuelStarting"/> until <see cref="Continue"/>; otherwise null.</summary>
    NetDuelSession? Duel { get; }
    DuelReport? LastDuel { get; }
    MatchResult? Result { get; }
    bool CanRematch { get; }
    /// <summary>Take the link out of this finished match for the next one, or null if there can be none.</summary>
    RematchLink? TakeRematchLink();

    void Start();
    /// <summary>Change character in the lobby. Does nothing while ready.</summary>
    void PickCharacter(string character);
    /// <summary>Host, in the lobby: change the limits. Takes the guest's Ready back.</summary>
    void SetRules(CustomDuelRules rules);
    void Ready();
    /// <summary>Take Ready back. Does nothing once the other player is ready too.</summary>
    void Unready();
    /// <summary>The local player entered a floor. Floors must use the same numbering on both sides.</summary>
    void FloorEntered(int act, int floor);
    /// <summary>The local player beat the last boss of an act. <paramref name="runHp"/> is the run's current HP, returned after the duel.</summary>
    void BossDefeated(int act, int floor, DuelLoadout loadout, int runHp);
    /// <summary>The local player died in their own run (not in a duel).</summary>
    void PlayerDied(int act, int floor);
    void StartDuel();
    /// <summary>Leave the finished duel and go back to the run.</summary>
    void Continue();
    void Forfeit();
    /// <summary>Something broke on this side and the match cannot go on: no result for either player.</summary>
    void Abort(string detail);
    void Tick();

    event Action<MatchPhase>? PhaseChanged;
    /// <summary>Both players are ready: start the run with this seed.</summary>
    event Action<string>? MatchStarted;
    event Action<OpponentProgress>? OpponentProgressChanged;
    event Action<DuelSetupInfo>? DuelReady;
    event Action<DuelReport>? DuelFinished;
    /// <summary>The local player won the Act 1 or 2 duel of this act: grant the full elite reward (gold, a relic and a card choice). Raised by <see cref="Continue"/>.</summary>
    event Action<int>? RewardEarned;
    /// <summary>The opponent's link is alive but they have not ended their turn. The match goes on; the player may wait or quit.</summary>
    event Action<int>? OpponentUnresponsive;
    event Action<MatchResult>? MatchEnded;
}
