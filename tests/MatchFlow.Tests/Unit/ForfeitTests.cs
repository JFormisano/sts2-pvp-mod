namespace MatchFlow.Tests.Unit;

public class ForfeitTests
{
    public enum When { Running, WaitingAtBoss, OpponentWaiting, Planning, AfterEndingTurn, Tiebreaker, BetweenActs }

    private static IMatchPair At(When when, Seat quitter)
    {
        var m = MatchFactory.Create();
        switch (when)
        {
            case When.WaitingAtBoss: m.Boss(quitter, 1); break;
            case When.OpponentWaiting: m.Boss(quitter.Other(), 1); break;
            case When.Planning: m.BothBoss(1); break;
            case When.AfterEndingTurn: m.BothBoss(1); m.Peer(quitter).EndTurn(Drive.Hit(5)); m.Pump(); break;
            case When.Tiebreaker: m.Act(1, null); m.Act(2, null); m.Act(3, null); break;
            case When.BetweenActs: m.Act(1, quitter); break;
        }
        return m;
    }

    public static IEnumerable<object[]> Cases() =>
        from w in Enum.GetValues<When>() from s in Enum.GetValues<Seat>() select new object[] { w, s };

    [Theory]
    [MemberData(nameof(Cases))]
    public void QuittingForfeitsTheMatch(When when, Seat quitter)
    {
        var m = At(when, quitter);
        m.Peer(quitter).Quit();
        m.Pump();
        var stayed = m.Peer(quitter.Other());
        Assert.Equal((Drive.Wins(quitter.Other()), EndReason.Forfeit, Stage.Over), (stayed.Result, stayed.Reason, stayed.Stage));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void AnErrorOnOneSideIsNoResultForBoth(When when, Seat broken)
    {
        var m = At(when, broken);
        var match = ((RealPair)m).Session(broken);
        match.Abort("test");
        match.Dispose(); // leaving the broken run must not turn it into a forfeit
        m.Pump();
        m.AssertResult(MatchResult.NoResult, EndReason.ConnectionLost);
        Assert.Equal(Sts2Pvp.GameAdapter.MatchEndReason.Error, match.Result!.Reason);
    }

    [Theory]
    [InlineData(Seat.Host)]
    [InlineData(Seat.Client)]
    public void AHungOpponentEndsTheMatchWithNoResultForBoth(Seat hung)
    {
        var m = MatchFactory.Create();
        m.BothBoss(1);
        m.Freeze(hung);
        m.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(MatchResult.NoResult, m.Peer(hung.Other()).Result);
        m.Thaw(hung);
        m.Pump();
        m.AssertResult(MatchResult.NoResult, EndReason.ConnectionLost);
    }

    [Theory]
    [MemberData(nameof(Moments))]
    public void ADroppedConnectionWithNobodyQuittingIsNoResult(When when)
    {
        var m = At(when, Seat.Client);
        ((RealPair)m).CutLink();
        m.Advance(TimeSpan.FromSeconds(30));
        m.AssertResult(MatchResult.NoResult, EndReason.ConnectionLost);
    }

    [Theory]
    [InlineData(Seat.Host)]
    [InlineData(Seat.Client)]
    public void ACrashThatClosesTheSocketIsNoResultForTheOneStillRunning(Seat crashed)
    {
        var m = (RealPair)At(When.Planning, crashed);
        m.CloseSocket(crashed);
        m.Freeze(crashed);
        m.Pump();
        Assert.Equal(MatchResult.NoResult, m.Peer(crashed.Other()).Result);
    }

    [Theory]
    [InlineData(Seat.Host)]
    [InlineData(Seat.Client)]
    public void QuittingRightAfterAHangCannotMakeTheTwoSidesDisagree(Seat hung)
    {
        var m = MatchFactory.Create();
        m.BothBoss(1);
        m.Freeze(hung);
        m.Advance(TimeSpan.FromSeconds(30));
        m.Thaw(hung);
        m.Peer(hung).Quit(); // before this game has read anything that arrived while it hung
        m.Pump();
        m.AssertResult(MatchResult.NoResult, EndReason.ConnectionLost);
    }

    public static IEnumerable<object[]> Moments() => Enum.GetValues<When>().Select(w => new object[] { w });

    [Fact]
    public void AShortHiccupIsNotAForfeit()
    {
        var m = MatchFactory.Create();
        m.BothBoss(1);
        m.Freeze(Seat.Client);
        m.Advance(TimeSpan.FromSeconds(10));
        m.Thaw(Seat.Client);
        m.Advance(TimeSpan.FromSeconds(10));
        m.AssertOngoing();
        m.Decide(Seat.Client);
        Assert.Equal(new[] { 1 }, m.Client.Rewards);
    }

    [Fact]
    public void QuittingAfterTheMatchEndedChangesNothing()
    {
        var m = MatchFactory.Create();
        m.Act(1, null); m.Act(2, null); m.Act(3, Seat.Client);
        m.Client.Quit();
        m.Advance(TimeSpan.FromSeconds(30));
        m.AssertResult(MatchResult.ClientWins, EndReason.FinalDuel);
    }
}
