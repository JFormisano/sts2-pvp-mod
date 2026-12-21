namespace MatchFlow.Tests.Unit;

public class DeathTests
{
    [Theory]
    [InlineData(Seat.Host)]
    [InlineData(Seat.Client)]
    public void SurvivorKeepsPlayingAndWinsOnlyOncePastTheDeadPlayersFloor(Seat dies)
    {
        var survivor = dies.Other();
        var m = MatchFactory.Create();
        m.Floor(survivor, 1, 3);
        m.Die(dies, 1, 8);
        m.AssertOngoing();
        for (int f = 4; f <= 8; f++) m.Floor(survivor, 1, f);
        m.AssertOngoing(); // reaching the same floor is not passing it
        m.Floor(survivor, 1, 9);
        m.AssertResult(Drive.Wins(survivor), EndReason.Death);
    }

    [Theory]
    [InlineData(Seat.Host)]
    [InlineData(Seat.Client)]
    public void DeathBehindTheSurvivorEndsTheMatchAtOnce(Seat dies)
    {
        var m = MatchFactory.Create();
        m.Floor(dies.Other(), 1, 12);
        m.Die(dies, 1, 5);
        m.AssertResult(Drive.Wins(dies.Other()), EndReason.Death);
    }

    [Theory]
    [InlineData(Seat.Host)]
    [InlineData(Seat.Client)]
    public void SurvivorWhoDiesBeforeTheDeadPlayersFloorLoses(Seat firstToDie)
    {
        var m = MatchFactory.Create();
        m.Die(firstToDie, 1, 9);
        m.Floor(firstToDie.Other(), 1, 6);
        m.Die(firstToDie.Other(), 1, 6);
        m.AssertResult(Drive.Wins(firstToDie), EndReason.Death);
    }

    [Theory]
    [InlineData(Seat.Host)]
    [InlineData(Seat.Client)]
    public void SameFloorDeathsAreADraw(Seat firstToDie)
    {
        var m = MatchFactory.Create();
        m.Die(firstToDie, 1, 9);
        m.Floor(firstToDie.Other(), 1, 9);
        m.Die(firstToDie.Other(), 1, 9);
        m.AssertResult(MatchResult.Draw, EndReason.Death);
    }

    [Theory]
    [InlineData(5, 7, MatchResult.ClientWins)]
    [InlineData(7, 5, MatchResult.HostWins)]
    [InlineData(6, 6, MatchResult.Draw)]
    public void DeathsThatCrossOnTheWireGiveBothPeersTheSameResult(int hostFloor, int clientFloor, MatchResult expected)
    {
        var m = MatchFactory.Create();
        m.Host.ReachFloor(1, hostFloor); m.Client.ReachFloor(1, clientFloor);
        m.Host.Die(1, hostFloor);
        m.Client.Die(1, clientFloor); // neither has pumped yet
        m.Pump();
        m.AssertResult(expected, EndReason.Death);
    }

    [Fact]
    public void ActIsComparedBeforeFloor()
    {
        var m = MatchFactory.Create();
        m.Act(1, Seat.Host);
        m.Die(Seat.Host, 1 + 1, 1);
        m.AssertOngoing();
        // The client's floor 1 of act 2 is the same spot; dying there too is a draw.
        m.Floor(Seat.Client, 2, 1);
        m.AssertOngoing();
        m.Floor(Seat.Client, 2, 2);
        m.AssertResult(MatchResult.ClientWins, EndReason.Death);
    }

    [Theory]
    [InlineData(Seat.Host)]
    [InlineData(Seat.Client)]
    public void DeathWhileTheOtherWaitsAtTheBossEndsTheWait(Seat waiter)
    {
        var m = MatchFactory.Create();
        m.Boss(waiter, 1);
        m.Die(waiter.Other(), 1, 10);
        m.AssertResult(Drive.Wins(waiter), EndReason.Death);
    }

    /// <summary>Whether clearing the boss already counts as passing its floor is not written down, so only the
    /// next floor is required to win. Either way the survivor must not be stuck waiting or draw a duel.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DyingOnTheBossFloorTheOtherClearedNeverLeavesThemStuck(bool deathBeforeBossKill)
    {
        var m = MatchFactory.Create();
        if (deathBeforeBossKill) { m.Die(Seat.Client, 1, Drive.BossFloor); m.Boss(Seat.Host, 1); }
        else { m.Boss(Seat.Host, 1); m.Die(Seat.Client, 1, Drive.BossFloor); }
        Assert.NotEqual(Stage.WaitingAtBoss, m.Host.Stage);
        Assert.NotEqual(Stage.Duel, m.Host.Stage);
        m.Floor(Seat.Host, 2, 1);
        m.AssertResult(MatchResult.HostWins, EndReason.Death);
    }

    [Fact]
    public void SurvivorHasNoMoreDuels()
    {
        var m = MatchFactory.Create();
        m.Die(Seat.Client, 2, 5); // host is still in act 1
        m.Boss(Seat.Host, 1);
        Assert.Equal(Stage.Running, m.Host.Stage);
        Assert.Null(m.Host.Duel);
        m.AssertOngoing();
    }

    [Fact]
    public void LosingAnEarlyDuelIsNotARunDeath()
    {
        var m = MatchFactory.Create();
        m.Act(1, Seat.Host);
        m.Floor(Seat.Host, 2, 9);
        m.AssertOngoing();
        m.BothBoss(2);
        Assert.Equal(Stage.Duel, m.Client.Stage);
    }

    [Fact]
    public void TheFirstResultSticks()
    {
        var m = MatchFactory.Create();
        m.Floor(Seat.Host, 1, 12);
        m.Die(Seat.Client, 1, 5);
        m.Die(Seat.Host, 1, 12);
        m.Floor(Seat.Client, 3, 1);
        m.Host.Quit();
        m.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(MatchResult.HostWins, m.Host.Result);
        Assert.Equal(MatchResult.HostWins, m.Client.Result);
        Assert.Equal(EndReason.Death, m.Client.Reason);
    }
}
