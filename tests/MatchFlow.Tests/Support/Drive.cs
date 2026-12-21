namespace MatchFlow.Tests.Support;

/// <summary>Scenario shorthands shared by the unit, end-to-end and Gherkin tests.</summary>
public static class Drive
{
    public const int BossFloor = 17;

    public static Play Kill => new("Kill", new Damage(999));
    public static Play Hit(int n) => new($"Hit{n}", new Damage(n));

    public static IMatchPeer Peer(this IMatchPair m, Seat s) => s == Seat.Host ? m.Host : m.Client;

    public static void Boss(this IMatchPair m, Seat s, int act) { m.Peer(s).BeatBoss(act, BossFloor); m.Pump(); }

    public static void BothBoss(this IMatchPair m, int act) { m.Boss(Seat.Host, act); m.Boss(Seat.Client, act); }

    public static void Floor(this IMatchPair m, Seat s, int act, int floor) { m.Peer(s).ReachFloor(act, floor); m.Pump(); }

    public static void Die(this IMatchPair m, Seat s, int act, int floor) { m.Peer(s).Die(act, floor); m.Pump(); }

    public static void Turn(this IMatchPair m, Play[] host, Play[] client)
    {
        m.Host.EndTurn(host); m.Client.EndTurn(client); m.Pump();
    }

    /// <summary>Win the current duel for one seat, or draw it with null.</summary>
    public static void Decide(this IMatchPair m, Seat? winner) =>
        m.Turn(winner is Seat.Host or null ? new[] { Kill } : Array.Empty<Play>(),
               winner is Seat.Client or null ? new[] { Kill } : Array.Empty<Play>());

    /// <summary>Both beat the boss, then the duel is decided.</summary>
    public static void Act(this IMatchPair m, int act, Seat? winner) { m.BothBoss(act); m.Decide(winner); }

    public static void AssertResult(this IMatchPair m, MatchResult result, EndReason reason)
    {
        Assert.Equal((result, reason, Stage.Over), (m.Host.Result, m.Host.Reason, m.Host.Stage));
        Assert.Equal((result, reason, Stage.Over), (m.Client.Result, m.Client.Reason, m.Client.Stage));
    }

    public static void AssertOngoing(this IMatchPair m)
    {
        Assert.Equal(MatchResult.Ongoing, m.Host.Result);
        Assert.Equal(MatchResult.Ongoing, m.Client.Result);
    }

    public static MatchResult Wins(Seat s) => s == Seat.Host ? MatchResult.HostWins : MatchResult.ClientWins;
    public static Seat Other(this Seat s) => s == Seat.Host ? Seat.Client : Seat.Host;
}
