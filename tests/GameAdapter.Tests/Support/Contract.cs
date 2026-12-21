using Sts2Pvp.DuelCore;

namespace GameAdapter.Tests.Support;

// ============================================================================================
// The seam between these tests and the GameAdapter. Written from the agreed rules (bible +
// build plan, milestone M2), NOT from the implementation. The adapter's game-free logic must
// satisfy these two interfaces; the Harmony patches are only thin wrappers around them.
//
//   ICommandMapper   game commands a card issues  ->  DuelCore Play (what resolves later / now)
//   IAdapterSession  the same-screen (hot-seat) duel: hidden planning, handoff, timer, preview,
//                    resolution, end of duel
//
// AdapterBinding.Create() picks the implementation. Until the real adapter is bound it returns
// ReferenceAdapter (built on DuelCore) so the suite itself can be checked.
// ============================================================================================

/// <summary>Who a game command is aimed at, from the acting player's point of view.</summary>
public enum CmdTarget { Self, Opponent, OpponentOsty, OpponentAndOsty }

/// <summary>A command a card issues in the base game (DamageCmd, CreatureCmd.GainBlock, PowerCmd.Apply...). Game-free mirror.</summary>
public abstract record GameCommand;
public sealed record DamageCmd(CmdTarget Target, int Amount, int Hits = 1, bool Unblockable = false, bool AmountIsOwnBlock = false) : GameCommand;
public sealed record BlockCmd(int Amount) : GameCommand;
public sealed record PowerCmd(CmdTarget Target, string PowerType, int Amount) : GameCommand;   // e.g. "StrengthPower"
public sealed record SummonOstyCmd(int Hp) : GameCommand;
public sealed record DrawCmd(int Count) : GameCommand;        // "now" effects
public sealed record EnergyCmd(int Amount) : GameCommand;
public sealed record DiscardCmd(int Count) : GameCommand;
public sealed record UnknownCmd(string Name) : GameCommand;   // anything the adapter does not understand

public abstract record MapResult
{
    public sealed record Mapped(Play Play) : MapResult;
    public sealed record Rejected(string Reason) : MapResult;
}

public interface ICommandMapper
{
    /// <summary>Translate one card's (or potion's) commands, in the order the card issues them.</summary>
    MapResult Map(string cardName, IReadOnlyList<GameCommand> commands);
}

public enum PlayerClass { Ironclad, Silent, Necrobinder }

public sealed record SessionSetup(
    int MaxHp0 = 80, int MaxHp1 = 80,
    int RunHp0 = 40, int RunHp1 = 40,
    PlayerClass Class0 = PlayerClass.Ironclad, PlayerClass Class1 = PlayerClass.Ironclad,
    int Seed = 1234);

/// <summary>What is on screen. Planning shows one seat's hand; Handoff is the "pass the keyboard" cover; Over shows the result.</summary>
public enum Screen { Planning, Handoff, Resolution, Over }

public sealed record FighterView(int Hp, int MaxHp, int Block, int? OstyHp, IReadOnlyDictionary<string, int> Powers);

public sealed record SeatView(
    Screen Screen,
    IReadOnlyList<string> Hand,                 // empty unless this seat is the one planning
    int Energy,
    FighterView Self,                           // LIVE state: board effects played this turn are not in it yet
    FighterView SelfPreview,                    // after this seat's own queued plays
    FighterView OpponentPreview,                // after this seat's own queued plays only; never the opponent's plays
    IReadOnlyList<string> OwnQueuedPlays,       // empty unless this seat is the one planning
    IReadOnlyList<string> OpponentPlaysVisible, // must always be empty while planning or on handoff
    bool OpponentIntendsToAttack);

public sealed record PlayAttempt(bool Accepted, string? Reason = null);

public sealed record ResolutionLog(int Turn, IReadOnlyList<DuelEvent> Events, string StateHash);

public enum DuelResult { Ongoing, Seat0Wins, Seat1Wins, Draw }

public interface IAdapterSession
{
    ICommandMapper Mapper { get; }

    void Start(SessionSetup setup);

    Screen Screen { get; }
    /// <summary>Seat whose planning screen is up, or the seat the keyboard is being handed to. -1 during resolution and when over.</summary>
    int ActiveSeat { get; }
    int Turn { get; }
    DuelResult Result { get; }
    double TimeLeft { get; }                       // seconds left of the active seat's planning window (120 at its start)

    SeatView View(int seat);
    PlayAttempt Play(int seat, string card);       // card by name, from the hand
    PlayAttempt UsePotion(int seat, string potion);
    bool UndoLastPlay(int seat);                   // not required by the rules; returns false if unsupported
    void EndTurn(int seat);
    void ConfirmHandoff();                         // the next player took the keyboard
    void AdvanceClock(double seconds);             // drives the 120s timer

    ResolutionLog? LastResolution { get; }
    /// <summary>After the duel ends, the HP each player's run goes back to. Duel damage must not carry back.</summary>
    int RunHpAfterDuel(int seat);
    /// <summary>The hash both views would compare; stable for equal states.</summary>
    string StateHash();

    // ---- debug hooks the adapter needs for in-game testing too (a debug menu would expose them) ----
    void DebugSetHand(int seat, params string[] cards);
    void DebugSetHp(int seat, int hp);
    void DebugSetTurn(int turn);
    void DebugSetPower(int seat, string power, int stacks);
    void DebugSetOsty(int seat, int hp);
    void DebugSetEnergy(int seat, int energy);
}
