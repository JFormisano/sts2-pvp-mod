namespace MatchFlow.Tests.Unit;

public class WaitingAndDuelStartTests
{
    [Fact]
    public void BothPlayersGetTheSameSeed()
    {
        var m = MatchFactory.Create("ABC123");
        Assert.Equal("ABC123", m.Host.Seed);
        Assert.Equal("ABC123", m.Client.Seed);
    }

    [Theory]
    [InlineData(Seat.Host)]
    [InlineData(Seat.Client)]
    public void FasterPlayerWaitsAtTheBoss(Seat first)
    {
        var m = MatchFactory.Create();
        m.Boss(first, 1);
        Assert.Equal(Stage.WaitingAtBoss, m.Peer(first).Stage);
        Assert.Equal(Stage.Running, m.Peer(first.Other()).Stage);
        Assert.Null(m.Peer(first).Duel);

        m.Boss(first.Other(), 1);
        Assert.Equal(Stage.Duel, m.Host.Stage);
        Assert.Equal(Stage.Duel, m.Client.Stage);
        Assert.Equal(1, m.Host.Duel!.Turn);
    }

    [Fact]
    public void WaitingHasNoTimeLimit()
    {
        var m = MatchFactory.Create();
        m.Boss(Seat.Host, 1);
        m.Advance(TimeSpan.FromMinutes(45));
        Assert.Equal(Stage.WaitingAtBoss, m.Host.Stage);
        m.AssertOngoing();
    }

    [Fact]
    public void DuelStartsAtEachPlayersOwnMaxHpNotRunHp()
    {
        var m = MatchFactory.Create();
        m.Host.SetRunHp(5, 92);
        m.Client.SetRunHp(31, 66);
        m.BothBoss(1);
        foreach (var peer in new[] { m.Host, m.Client })
        {
            Assert.Equal(new[] { 92, 66 }, peer.Duel!.Hp);
            Assert.Equal(new[] { 92, 66 }, peer.Duel!.MaxHp);
        }
    }

    [Fact]
    public void DuelDamageDoesNotCarryBackIntoTheRun()
    {
        var m = MatchFactory.Create();
        m.Host.SetRunHp(40, 80);
        m.Client.SetRunHp(55, 80);
        m.BothBoss(1);
        m.Turn(new[] { Drive.Hit(30) }, new[] { Drive.Hit(10) });
        Assert.Equal(new[] { 70, 50 }, m.Host.Duel!.Hp);
        m.Decide(Seat.Host);
        Assert.Equal(40, m.Host.RunHp);
        Assert.Equal(55, m.Client.RunHp);
        Assert.Equal(80, m.Client.RunMaxHp);
    }

    [Fact]
    public void SecondDuelResetsToTheNewMaxHpAndTurnOne()
    {
        var m = MatchFactory.Create();
        m.BothBoss(1);
        m.Turn(new[] { Drive.Hit(30) }, new[] { Drive.Hit(10) });
        m.Decide(Seat.Host);
        m.Floor(Seat.Host, 2, 1); m.Floor(Seat.Client, 2, 1);
        m.Client.SetRunHp(12, 95);
        m.BothBoss(2);
        Assert.Equal(1, m.Client.Duel!.Turn);
        Assert.Equal(2, m.Client.Duel!.Act);
        Assert.Equal(new[] { 80, 95 }, m.Client.Duel!.Hp);
        Assert.Equal(new[] { 80, 95 }, m.Host.Duel!.Hp);
    }

    [Theory]
    [InlineData(2, Seat.Host)]
    [InlineData(2, Seat.Client)]
    [InlineData(3, Seat.Host)]
    [InlineData(3, Seat.Client)]
    public void LaterActsStillWaitForTheSlowerPlayer(int act, Seat first)
    {
        var m = MatchFactory.Create();
        for (int a = 1; a < act; a++) m.Act(a, Seat.Host);
        // The slower player is already climbing this act, which must not count as beating its boss.
        m.Floor(first.Other(), act, 3);
        m.Floor(first, act, 16);
        m.Boss(first, act);
        Assert.Equal(Stage.WaitingAtBoss, m.Peer(first).Stage);
        Assert.Equal(Stage.Running, m.Peer(first.Other()).Stage);
    }
}
