namespace MatchFlow.Tests.EndToEnd;

/// <summary>Whole 3-act matches: two peers over NetLink, climbing floors and fighting multi-turn duels.</summary>
public class FullMatchTests
{
    private static void Climb(IMatchPair m, int act, Seat faster)
    {
        for (int f = 1; f < Drive.BossFloor; f++)
        {
            m.Floor(faster, act, f);
            if (f <= 9) m.Floor(faster.Other(), act, f);
        }
        m.Boss(faster, act);
        for (int f = 10; f < Drive.BossFloor; f++) m.Floor(faster.Other(), act, f);
        Assert.Equal(Stage.WaitingAtBoss, m.Peer(faster).Stage);
        m.Boss(faster.Other(), act);
    }

    /// <summary>Trade blows until one side dies; the stronger side wins.</summary>
    private static int Fight(IMatchPair m, int hostHit, int clientHit)
    {
        int turns = 0;
        while (m.Host.Stage == Stage.Duel)
        {
            var duel = m.Host.Duel!;
            Assert.Equal(duel.Hp, m.Client.Duel!.Hp);
            Assert.Equal(duel.Turn, m.Client.Duel!.Turn);
            m.Turn(new[] { Cards.Defend(), Drive.Hit(hostHit) }, new[] { Cards.Defend(), Drive.Hit(clientHit) });
            Assert.True(++turns < 60, "the duel never ended");
        }
        return turns;
    }

    [Fact]
    public void ThreeActsWithASplitAndADecider()
    {
        var m = MatchFactory.Create("E2E-1");

        Climb(m, 1, Seat.Host);
        Assert.True(Fight(m, 25, 12) > 1);
        Climb(m, 2, Seat.Client);
        m.Client.SetRunHp(20, 95);
        Fight(m, 12, 30);
        Climb(m, 3, Seat.Host);
        Fight(m, 22, 14);

        m.AssertResult(MatchResult.HostWins, EndReason.FinalDuel);
        Assert.Equal(new[] { 1 }, m.Host.Rewards);
        Assert.Equal(new[] { 2 }, m.Client.Rewards);
    }

    [Fact]
    public void ThreeDrawsGoToTheTiebreakerAndCanStillDraw()
    {
        var m = MatchFactory.Create("E2E-2");
        for (int act = 1; act <= 3; act++)
        {
            Climb(m, act, act % 2 == 0 ? Seat.Client : Seat.Host);
            Fight(m, 18, 18);
        }
        Assert.Equal(Stage.Tiebreaker, m.Host.Stage);
        Assert.Equal(Stage.Tiebreaker, m.Client.Stage);
        m.Turn(new[] { Drive.Hit(9) }, new[] { Drive.Hit(9) });

        m.AssertResult(MatchResult.Draw, EndReason.Tiebreaker);
        Assert.Empty(m.Host.Rewards);
        Assert.Empty(m.Client.Rewards);
    }

    [Fact]
    public void SuddenDeathEndsAnEarlyDuelBetweenTwoTurtles()
    {
        var m = MatchFactory.Create("E2E-3");
        Climb(m, 1, Seat.Client);
        int turns = 0;
        while (m.Host.Stage == Stage.Duel)
        {
            m.Turn(new[] { Cards.Defend() }, new[] { Cards.Defend() });
            Assert.True(++turns < 60, "sudden death never ended it");
        }
        Assert.True(turns >= 15);
        m.AssertOngoing();
        Assert.Equal(Stage.Running, m.Client.Stage);
        Climb(m, 2, Seat.Host);
        Assert.Equal(1, m.Host.Duel!.Turn);
    }

    [Fact]
    public void MatchEndsByDeathInActThree()
    {
        var m = MatchFactory.Create("E2E-4");
        Climb(m, 1, Seat.Host); Fight(m, 40, 10);
        Climb(m, 2, Seat.Host); Fight(m, 40, 10);
        m.Floor(Seat.Host, 3, 4);
        m.Floor(Seat.Client, 3, 7);
        m.Die(Seat.Client, 3, 7);
        m.Floor(Seat.Host, 3, 7);
        m.AssertOngoing();
        m.Floor(Seat.Host, 3, 8);
        m.AssertResult(MatchResult.HostWins, EndReason.Death);
    }
}
