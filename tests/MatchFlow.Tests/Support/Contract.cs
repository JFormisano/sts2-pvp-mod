namespace MatchFlow.Tests.Support;

// The test side's own view of the match flow. The tests only use these types, so binding the
// builder's code means writing one adapter and switching MatchFactory.Create.

public enum Seat { Host = 0, Client = 1 }

/// <summary>Where one peer is in the match.</summary>
public enum Stage { Running, WaitingAtBoss, Duel, Tiebreaker, Over }

/// <summary>NoResult: the match is over and nobody won.</summary>
public enum MatchResult { Ongoing, HostWins, ClientWins, Draw, NoResult }

public enum EndReason { None, FinalDuel, Tiebreaker, Death, Forfeit, ConnectionLost }

/// <summary>The duel as one peer sees it. Index 0 is the host.</summary>
public sealed record DuelView(int Act, int Turn, int[] Hp, int[] MaxHp);

public interface IMatchPeer
{
    string Seed { get; }
    Stage Stage { get; }
    MatchResult Result { get; }
    EndReason Reason { get; }
    /// <summary>The running duel or tiebreaker, else null.</summary>
    DuelView? Duel { get; }
    /// <summary>Acts for which this player was granted the elite-style reward, one entry per grant.</summary>
    IReadOnlyList<int> Rewards { get; }
    int RunHp { get; }
    int RunMaxHp { get; }

    void SetRunHp(int hp, int maxHp);
    /// <summary>The player entered this floor of their run.</summary>
    void ReachFloor(int act, int floor);
    /// <summary>The player beat the act boss on this floor.</summary>
    void BeatBoss(int act, int floor);
    void Die(int act, int floor);
    /// <summary>End the duel turn (or the tiebreaker turn) with these plays.</summary>
    void EndTurn(params Play[] plays);
    /// <summary>Leave the match (quit, crash with a closed socket).</summary>
    void Quit();
}

public interface IMatchPair
{
    IMatchPeer Host { get; }
    IMatchPeer Client { get; }
    /// <summary>Deliver everything in flight.</summary>
    void Pump();
    /// <summary>Advance the shared clock in one-second steps, pumping every peer that is not frozen.</summary>
    void Advance(TimeSpan time);
    /// <summary>The peer's process hangs: it stops pumping, with the socket still open.</summary>
    void Freeze(Seat seat);
    void Thaw(Seat seat);
    /// <summary>The network fails: nothing arrives either way and neither player quit.</summary>
    void CutLink();
}
