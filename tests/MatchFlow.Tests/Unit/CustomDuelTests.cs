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
    [InlineData(9, 1, MatchResult.HostWins)]
    [InlineData(1, 9, MatchResult.ClientWins)]
    [InlineData(5, 5, MatchResult.Draw)]
    public void The_tiebreaker_settles_a_draw_either_way(int host, int guest, MatchResult result)
    {
        var m = Match();
        m.Act(1, null);
        m.Turn(new[] { Drive.Hit(host) }, new[] { Drive.Hit(guest) });
        m.AssertResult(result, EndReason.Tiebreaker);
        Assert.Empty(m.Host.Rewards);
        Assert.Empty(m.Client.Rewards);
    }

    [Theory]
    [InlineData(Seat.Host)]
    [InlineData(Seat.Client)]
    public void Quitting_while_the_run_loads_is_a_loss(Seat quitter)
    {
        var m = Match();
        m.Peer(quitter).Quit();
        m.Pump();
        m.AssertResult(Drive.Wins(quitter.Other()), EndReason.Forfeit);
    }

    [Fact]
    public void A_link_dropped_while_one_side_waits_is_no_result()
    {
        var m = Match();
        m.Boss(Seat.Host, 1);
        m.CutLink();
        m.Advance(TimeSpan.FromSeconds(30));
        m.AssertResult(MatchResult.NoResult, EndReason.ConnectionLost);
    }

    [Fact]
    public void A_full_match_is_decided_by_the_third_duel()
    {
        var m = new RealPair("SEED123");
        m.Act(1, Seat.Host);
        m.Act(2, Seat.Host);
        m.AssertOngoing();
        m.Act(3, Seat.Client);
        m.AssertResult(MatchResult.ClientWins, EndReason.FinalDuel);
    }

    [Fact]
    public void A_build_from_before_custom_duel_is_refused()
    {
        var (hostLink, guest) = LoopbackTransport.CreatePair();
        var host = new NetSession(hostLink, true, new SessionOptions { GameVersion = "1", ModVersion = "1", Seed = "S", Mode = MatchMode.CustomDuel });
        host.Start();
        guest.Send(System.Text.Encoding.UTF8.GetBytes(
            """{"t":"hello","protocolVersion":5,"gameVersion":"1","modVersion":"1","playerName":"old"}"""));
        host.Pump();
        Assert.False(host.HandshakeComplete);
        Assert.Equal(SessionPhase.Disconnected, host.Phase);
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

    [Fact]
    public void Custom_duel_rematches_in_a_row_after_a_win_a_loss_and_a_draw()
    {
        var clock = new ManualClock();
        var (h, g) = LoopbackTransport.CreatePair();
        NetMatchSession Session(ITransport t, bool host, RematchStart rematch = RematchStart.None) =>
            new(new NetSession(t, host, new SessionOptions { Seed = "S", Mode = MatchMode.CustomDuel, Rematch = rematch, Clock = clock }));
        var host = Session(h, true);
        var guest = Session(g, false);
        void Deliver()
        {
            for (int i = 0; i < 12; i++)
                foreach (var s in new[] { host, guest })
                {
                    s.Tick();
                    if (s.Phase == MatchPhase.DuelStarting) s.StartDuel();
                    if (s.Phase == MatchPhase.Dueling && s.Duel!.Phase == AdapterPhase.TurnResolved) s.Duel.Continue();
                }
        }
        void Turn(Sts2Pvp.DuelCore.Play hostPlay, Sts2Pvp.DuelCore.Play guestPlay)
        {
            host.Duel!.AddPlay(hostPlay); guest.Duel!.AddPlay(guestPlay);
            host.Duel.EndPlanning(); guest.Duel.EndPlanning();
            Deliver();
        }

        MatchVerdict[] wanted = { MatchVerdict.Win, MatchVerdict.Loss, MatchVerdict.Draw, MatchVerdict.Win };
        for (int n = 0; n < wanted.Length; n++)
        {
            host.Start(); guest.Start(); Deliver();
            var rules = new CustomDuelRules(MaxRelics: n + 1);
            host.SetRules(rules); Deliver();
            Assert.Equal(rules, guest.Rules);
            host.Ready(); guest.Ready(); Deliver();
            host.BossDefeated(1, 1, new DuelLoadout(80), 80);
            guest.BossDefeated(1, 1, new DuelLoadout(80), 80);
            Deliver();
            if (wanted[n] == MatchVerdict.Win) Turn(Drive.Kill, Drive.Hit(1));
            else if (wanted[n] == MatchVerdict.Loss) Turn(Drive.Hit(1), Drive.Kill);
            else
            {
                Turn(Drive.Kill, Drive.Kill); // both die: a tiebreaker, where equal hits draw
                Assert.True(host.Duel!.IsTiebreaker);
                Turn(Drive.Hit(5), Drive.Hit(5));
            }
            Assert.Equal(wanted[n], host.Result!.Verdict);
            var (hostLink, guestLink) = (host.TakeRematchLink()!, guest.TakeRematchLink()!);
            host.Dispose(); guest.Dispose();
            host = Session(hostLink.Transport, true, hostLink.Start);
            guest = Session(guestLink.Transport, false, guestLink.Start);
        }
    }

    [Fact]
    public void A_rematch_after_a_custom_duel_is_one_duel_again()
    {
        var clock = new ManualClock();
        var (h, g) = LoopbackTransport.CreatePair();
        NetMatchSession Session(ITransport t, bool host, RematchStart rematch = RematchStart.None) =>
            new(new NetSession(t, host, new SessionOptions { Seed = "S", Mode = host ? MatchMode.CustomDuel : MatchMode.Full, Rematch = rematch, Clock = clock }));
        NetMatchSession host = Session(h, true);
        NetMatchSession guest = Session(g, false);
        void Deliver()
        {
            for (int i = 0; i < 12; i++)
                foreach (var s in new[] { host, guest })
                {
                    s.Tick();
                    if (s.Phase == MatchPhase.DuelStarting) s.StartDuel();
                }
        }
        void PlayOneDuel()
        {
            host.Start(); guest.Start(); Deliver();
            host.Ready(); guest.Ready(); Deliver();
            host.BossDefeated(1, 1, new DuelLoadout(80), 80);
            guest.BossDefeated(1, 1, new DuelLoadout(80), 80);
            Deliver();
            host.Duel!.AddPlay(Drive.Kill); host.Duel.EndPlanning(); guest.Duel!.EndPlanning();
            Deliver();
            Assert.Equal((MatchVerdict.Win, MatchVerdict.Loss), (host.Result!.Verdict, guest.Result!.Verdict));
        }
        PlayOneDuel();
        var (hostLink, guestLink) = (host.TakeRematchLink()!, guest.TakeRematchLink()!);
        host.Dispose(); guest.Dispose();
        host = Session(hostLink.Transport, true, hostLink.Start);
        guest = Session(guestLink.Transport, false, guestLink.Start);
        PlayOneDuel();
        Assert.Equal(MatchMode.CustomDuel, guest.Mode);
    }
}
