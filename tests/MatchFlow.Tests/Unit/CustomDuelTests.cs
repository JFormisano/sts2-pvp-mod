using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Unit;

/// <summary>Custom Duel: no climb, and the one duel decides the match.</summary>
public class CustomDuelTests
{
    private static RealPair Match() => new("SEED123", mode: MatchMode.CustomDuel);

    [Fact]
    public void The_guest_takes_the_hosts_mode()
    {
        var m = Match();
        Assert.Equal(MatchMode.CustomDuel, m.Session(Seat.Client).Mode);
    }

    [Theory]
    [InlineData(Seat.Host)]
    [InlineData(Seat.Client)]
    public void The_first_duel_decides_the_match(Seat winner)
    {
        var m = Match();
        m.Act(1, winner);
        m.AssertResult(Drive.Wins(winner), EndReason.FinalDuel);
        Assert.Empty(m.Host.Rewards);
        Assert.Empty(m.Client.Rewards);
        Assert.True(m.Session(Seat.Host).LastDuel!.IsFinal);
        Assert.True(m.Session(Seat.Host).CanRematch);
        Assert.True(m.Session(Seat.Client).CanRematch);
    }

    [Fact]
    public void A_draw_goes_to_the_tiebreaker()
    {
        var m = Match();
        m.Act(1, null);
        Assert.Equal(Stage.Tiebreaker, m.Host.Stage);
        Assert.Equal(Stage.Tiebreaker, m.Client.Stage);
        m.Turn(new[] { Drive.Hit(9) }, new[] { Drive.Hit(1) });
        m.AssertResult(MatchResult.HostWins, EndReason.Tiebreaker);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Quitting_is_a_loss(bool duelling)
    {
        var m = Match();
        if (duelling) m.BothBoss(1);
        else m.Boss(Seat.Host, 1);
        m.Client.Quit();
        m.Pump();
        m.AssertResult(MatchResult.HostWins, EndReason.Forfeit);
    }

    [Fact]
    public void A_dropped_link_is_no_result()
    {
        var m = Match();
        m.BothBoss(1);
        m.CutLink();
        m.Advance(TimeSpan.FromSeconds(30));
        m.AssertResult(MatchResult.NoResult, EndReason.ConnectionLost);
    }

    [Fact]
    public void A_full_match_still_goes_past_the_first_duel()
    {
        var m = new RealPair("SEED123");
        m.Act(1, Seat.Host);
        m.AssertOngoing();
        Assert.False(m.Session(Seat.Host).LastDuel!.IsFinal);
    }

    [Theory]
    [InlineData(MatchMode.CustomDuel)]
    [InlineData(MatchMode.Full)]
    public void The_mode_survives_a_rematch(MatchMode mode)
    {
        var clock = new ManualClock();
        var (h, g) = LoopbackTransport.CreatePair();
        NetMatchSession Session(ITransport t, bool host, RematchStart rematch = RematchStart.None) =>
            new(new NetSession(t, host, new SessionOptions { Seed = "S", Mode = host ? mode : MatchMode.Full, Rematch = rematch, Clock = clock }));
        var host = Session(h, true);
        var guest = Session(g, false);
        void Deliver() { for (int i = 0; i < 12; i++) { host.Tick(); guest.Tick(); } }
        void BothReady() { host.Start(); guest.Start(); Deliver(); host.Ready(); guest.Ready(); Deliver(); }
        BothReady();
        guest.FloorEntered(1, 5);
        host.PlayerDied(1, 3); // a quick way to a finished match
        Deliver();
        var (hostLink, guestLink) = (host.TakeRematchLink()!, guest.TakeRematchLink()!);
        host.Dispose(); guest.Dispose(); // as the game does on leaving the run
        host = Session(hostLink.Transport, true, hostLink.Start);
        guest = Session(guestLink.Transport, false, guestLink.Start);
        BothReady();
        Assert.Equal((mode, MatchPhase.InRun), (host.Mode, host.Phase));
        Assert.Equal((mode, MatchPhase.InRun), (guest.Mode, guest.Phase));
    }
}
