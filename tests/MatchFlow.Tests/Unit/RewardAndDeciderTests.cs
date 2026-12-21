namespace MatchFlow.Tests.Unit;

public class RewardAndDeciderTests
{
    [Theory]
    [InlineData(1, Seat.Host)]
    [InlineData(1, Seat.Client)]
    [InlineData(2, Seat.Host)]
    [InlineData(2, Seat.Client)]
    public void ActOneAndTwoWinnerGetsOneRewardAndTheMatchGoesOn(int act, Seat winner)
    {
        var m = MatchFactory.Create();
        for (int a = 1; a < act; a++) m.Act(a, null);
        m.Act(act, winner);
        m.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(new[] { act }, m.Peer(winner).Rewards);
        Assert.Empty(m.Peer(winner.Other()).Rewards);
        Assert.Equal(Stage.Running, m.Host.Stage);
        Assert.Equal(Stage.Running, m.Client.Stage);
        m.AssertOngoing();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ActOneAndTwoDrawGivesNoRewardAndNoTiebreaker(int act)
    {
        var m = MatchFactory.Create();
        for (int a = 1; a < act; a++) m.Act(a, null);
        m.Act(act, null);
        Assert.Empty(m.Host.Rewards);
        Assert.Empty(m.Client.Rewards);
        Assert.Equal(Stage.Running, m.Host.Stage);
        Assert.Equal(Stage.Running, m.Client.Stage);
        m.AssertOngoing();
    }

    [Theory]
    [InlineData(Seat.Host)]
    [InlineData(Seat.Client)]
    public void ActThreeWinnerWinsTheMatchWhateverCameBefore(Seat winner)
    {
        var m = MatchFactory.Create();
        m.Act(1, winner.Other());
        m.Act(2, winner.Other());
        m.Act(3, winner);
        m.AssertResult(Drive.Wins(winner), EndReason.FinalDuel);
        Assert.Empty(m.Peer(winner).Rewards); // no reward after the last duel
    }

    [Fact]
    public void ActThreeDrawGoesToATiebreakerAtMaxHp()
    {
        var m = MatchFactory.Create();
        m.Act(1, null); m.Act(2, null);
        m.Host.SetRunHp(3, 70); m.Client.SetRunHp(3, 75);
        m.BothBoss(3);
        m.Decide(null);
        Assert.Equal(Stage.Tiebreaker, m.Host.Stage);
        Assert.Equal(Stage.Tiebreaker, m.Client.Stage);
        Assert.Equal(new[] { 70, 75 }, m.Host.Duel!.Hp);
        Assert.Equal(new[] { 70, 75 }, m.Client.Duel!.Hp);
        m.AssertOngoing();
    }

    [Theory]
    [InlineData(20, 10, MatchResult.HostWins)]
    [InlineData(10, 20, MatchResult.ClientWins)]
    [InlineData(15, 15, MatchResult.Draw)]
    [InlineData(0, 0, MatchResult.Draw)]
    public void TiebreakerIsDecidedByHpAfterOneTurn(int hostHits, int clientHits, MatchResult expected)
    {
        var m = MatchFactory.Create();
        m.Act(1, null); m.Act(2, null); m.Act(3, null);
        m.Turn(new[] { Drive.Hit(hostHits) }, new[] { Drive.Hit(clientHits) });
        m.AssertResult(expected, EndReason.Tiebreaker);
    }

    [Fact]
    public void TiebreakerIsOneTurnOnly() // normal energy is enforced by the game, not by the duel engine
    {
        var m = MatchFactory.Create();
        m.Act(1, null); m.Act(2, null); m.Act(3, null);
        var deck = Enumerable.Range(0, 30).Select(_ => Drive.Hit(1)).ToArray();
        m.Turn(deck, deck.Take(29).ToArray());
        m.AssertResult(MatchResult.HostWins, EndReason.Tiebreaker);
    }
}
