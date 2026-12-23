using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Unit;

/// <summary>Another match over the link of a finished one. Messages are delivered only when a side is pumped.</summary>
public class RematchTests
{
    private readonly ManualClock _clock = new();
    private NetMatchSession _host, _guest;

    public RematchTests()
    {
        var (h, g) = LoopbackTransport.CreatePair();
        _host = Session(h, true, "FIRST", "IRONCLAD");
        _guest = Session(g, false, "", "SILENT");
        BothReady();
    }

    private NetMatchSession Session(ITransport t, bool host, string seed, string character, RematchStart rematch = RematchStart.None) =>
        new(new NetSession(t, host, new SessionOptions { Seed = seed, Character = character, Rematch = rematch, Clock = _clock }));

    private void Deliver()
    {
        for (int i = 0; i < 6; i++) { _host.Tick(); _guest.Tick(); }
    }

    private void BothReady()
    {
        if (_host.Phase == MatchPhase.NotStarted) _host.Start();
        if (_guest.Phase == MatchPhase.NotStarted) _guest.Start();
        Deliver();
        _host.Ready(); _guest.Ready();
        Deliver();
        Assert.Equal(MatchPhase.InRun, _host.Phase);
        Assert.Equal(MatchPhase.InRun, _guest.Phase);
    }

    /// <summary>The host dies and the guest gets further, which ends the match with a winner.</summary>
    private void PlayToAGuestWin()
    {
        _guest.FloorEntered(1, 5);
        _host.PlayerDied(1, 3);
        Deliver();
        Assert.Equal(MatchVerdict.Loss, _host.Result!.Verdict);
        Assert.Equal(MatchVerdict.Win, _guest.Result!.Verdict);
    }

    private NetMatchSession Rematch(NetMatchSession old, bool host, string seed, string character)
    {
        var link = old.TakeRematchLink()!;
        old.Dispose(); // as the game does on leaving the run: the link is no longer the old match's to close
        var next = Session(link.Transport, host, seed, character, link.Start);
        next.Start();
        return next;
    }

    private void HostRematches(string seed = "SECOND", string character = "DEFECT") => _host = Rematch(_host, true, seed, character);
    private void GuestRematches(string character = "REGENT") => _guest = Rematch(_guest, false, "", character);

    private void AssertNewLobby()
    {
        Deliver();
        foreach (var side in new[] { _host, _guest })
        {
            Assert.Equal(MatchPhase.Lobby, side.Phase);
            Assert.True(side.CanReady);
            Assert.False(side.LocalReady);
            Assert.False(side.OpponentReady);
            Assert.Equal("SECOND", side.Seed);
            Assert.Equal(0, side.Opponent.Act);
            Assert.False(side.Opponent.Dead);
        }
        Assert.Equal(_guest.LocalCharacter, _host.OpponentCharacter);
        Assert.Equal(_host.LocalCharacter, _guest.OpponentCharacter);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Both_meet_in_a_new_lobby_whoever_asks_first(bool hostFirst)
    {
        PlayToAGuestWin();

        if (hostFirst) { HostRematches(); Deliver(); GuestRematches(); }
        else { GuestRematches(); Deliver(); HostRematches(); }

        AssertNewLobby();
        Assert.Equal("DEFECT", _host.LocalCharacter);
        Assert.Equal("REGENT", _guest.LocalCharacter);
        BothReady();
    }

    [Fact]
    public void Both_asking_before_either_hears_the_other_still_meet()
    {
        PlayToAGuestWin();

        HostRematches();
        GuestRematches();

        AssertNewLobby();
        BothReady();
    }

    [Fact]
    public void The_first_to_ask_waits_and_the_other_is_told()
    {
        PlayToAGuestWin();

        HostRematches();
        Deliver();

        Assert.Equal(MatchPhase.Lobby, _host.Phase);
        Assert.False(_host.CanReady);
        Assert.Equal(MatchPhase.Over, _guest.Phase);
        Assert.True(_guest.CanRematch);
    }

    [Fact]
    public void A_character_can_be_changed_while_waiting_and_in_the_new_lobby()
    {
        PlayToAGuestWin();
        GuestRematches();
        _guest.PickCharacter("NECROBINDER");
        HostRematches();
        Deliver();
        _host.PickCharacter("IRONCLAD");

        AssertNewLobby();
        Assert.Equal("NECROBINDER", _host.OpponentCharacter);
        Assert.Equal("IRONCLAD", _guest.OpponentCharacter);
    }

    [Fact]
    public void What_the_other_side_still_sends_about_the_last_match_is_dropped()
    {
        PlayToAGuestWin();
        var (hostEnd, guestEnd) = LoopbackTransport.CreatePair();
        var first = new NetSession(hostEnd, true, new SessionOptions { Clock = _clock });
        var old = new NetSession(guestEnd, false, new SessionOptions { Clock = _clock });
        first.Start(); old.Start();
        for (int i = 0; i < 4; i++) { first.Pump(); old.Pump(); }

        var link = first.ReleaseForRematch()!;
        var next = new NetSession(link.Transport, true, new SessionOptions { Seed = "NEW", Rematch = link.Start, Clock = _clock });
        next.Start();
        old.ReportProgress(2, 20);
        old.SetReady();
        next.Pump();

        Assert.Equal(0, next.Opponent.Act);
        Assert.False(next.OpponentReady);
        Assert.False(next.HandshakeComplete);
    }

    [Fact]
    public void Leaving_the_result_screen_ends_the_others_wait()
    {
        PlayToAGuestWin();
        HostRematches();
        Deliver();

        _guest.Dispose();
        Deliver();

        Assert.Equal(MatchPhase.Over, _host.Phase);
        Assert.Equal(MatchEndReason.NotStarted, _host.Result!.Reason);
        Assert.StartsWith("opponent left", _host.Result.Detail);
    }

    [Fact]
    public void No_rematch_once_the_other_side_has_left()
    {
        PlayToAGuestWin();

        _guest.Dispose();
        _host.Tick();

        Assert.False(_host.CanRematch);
        Assert.Null(_host.TakeRematchLink());
    }

    [Fact]
    public void No_rematch_after_a_quit()
    {
        _guest.Forfeit();
        Deliver();

        Assert.False(_host.CanRematch);
        Assert.False(_guest.CanRematch);
    }

    [Fact]
    public void No_rematch_with_no_result()
    {
        _guest.Abort("broke");
        Deliver();

        Assert.False(_host.CanRematch);
        Assert.False(_guest.CanRematch);
    }

    [Fact]
    public void No_rematch_before_the_match_is_over() => Assert.Null(_host.TakeRematchLink());

    [Fact]
    public void A_rematch_can_be_played_to_the_end_and_followed_by_another()
    {
        PlayToAGuestWin();
        HostRematches(); GuestRematches();
        BothReady();
        PlayToAGuestWin();

        GuestRematches(); HostRematches("THIRD");
        BothReady();

        Assert.Equal("THIRD", _guest.Seed);
    }

    [Fact]
    public void The_new_match_notices_a_dead_link()
    {
        PlayToAGuestWin();
        HostRematches();

        _clock.Advance(TimeSpan.FromSeconds(30));
        _host.Tick();

        Assert.Equal(MatchPhase.Over, _host.Phase);
    }

    /// <summary>
    /// The game leaves the run between taking the link and starting the next session, which takes a few seconds. The other
    /// player can leave in that time (Main menu on their result screen, or Back in the new lobby).
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void Leaving_while_the_other_is_between_matches_is_noticed(bool hostStays, bool leaverHadRematched)
    {
        PlayToAGuestWin();
        if (leaverHadRematched)
        {
            if (hostStays) GuestRematches(); else HostRematches();
            Deliver();
        }
        var old = hostStays ? _host : _guest;
        var leaver = hostStays ? _guest : _host;
        var link = old.TakeRematchLink()!;
        old.Dispose();

        leaver.Dispose();
        var next = Session(link.Transport, hostStays, "SECOND", "DEFECT", link.Start);
        next.Start();
        next.Tick();

        Assert.Equal(MatchPhase.Over, next.Phase);
        Assert.Equal(MatchEndReason.NotStarted, next.Result!.Reason);
        Assert.StartsWith("opponent left", next.Result.Detail);
    }

    private void HostWinsTheDuel()
    {
        _host.StartDuel();
        _guest.StartDuel();
        Deliver();
        _host.Duel!.AddPlay(Drive.Kill);
        _host.Duel.EndPlanning();
        _guest.Duel!.EndPlanning();
        Deliver();
        foreach (var side in new[] { _host, _guest })
            if (side.Duel!.Phase == AdapterPhase.TurnResolved) side.Duel.Continue();
        Deliver();
        foreach (var side in new[] { _host, _guest })
            if (side.Phase == MatchPhase.DuelFinished) side.Continue();
        Deliver();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_link_that_died_while_between_matches_is_noticed(bool hostStays)
    {
        PlayToAGuestWin();
        var old = hostStays ? _host : _guest;
        var link = old.TakeRematchLink()!;
        old.Dispose();

        link.Transport.Close(); // nothing from the other side, the socket is simply gone
        var next = Session(link.Transport, hostStays, "SECOND", "DEFECT", link.Start);
        next.Start();
        next.Tick();

        Assert.Equal(MatchPhase.Over, next.Phase);
        Assert.Equal(MatchEndReason.NotStarted, next.Result!.Reason);
    }

    /// <summary>One player can sit on the result screen for as long as they like: both sides keep pinging.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_long_stay_on_the_result_screen_keeps_the_link(bool hostWaits)
    {
        PlayToAGuestWin();
        if (hostWaits) HostRematches(); else GuestRematches();

        for (int second = 0; second < 1800; second++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            _host.Tick();
            _guest.Tick();
        }
        Assert.Equal(MatchPhase.Lobby, (hostWaits ? _host : _guest).Phase);
        Assert.True((hostWaits ? _guest : _host).CanRematch);

        if (hostWaits) GuestRematches(); else HostRematches();
        AssertNewLobby();
        BothReady();
    }

    /// <summary>The first rematch's ask must not count as an ask for the second.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void After_a_rematch_one_ask_alone_waits_again(bool hostFirst)
    {
        PlayToAGuestWin();
        if (hostFirst) { HostRematches(); Deliver(); GuestRematches(); }
        else { GuestRematches(); Deliver(); HostRematches(); }
        BothReady();
        PlayToAGuestWin();

        // The one who answered last time asks first now.
        if (hostFirst) GuestRematches(); else HostRematches("THIRD");
        Deliver();
        Assert.False((hostFirst ? _guest : _host).CanReady);
        Assert.True((hostFirst ? _host : _guest).CanRematch);

        if (hostFirst) HostRematches("THIRD"); else GuestRematches();
        BothReady();
        Assert.Equal("THIRD", _guest.Seed);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void A_full_match_of_duels_can_be_rematched_and_played_again(int matches)
    {
        var (h, g) = LoopbackTransport.CreatePair();
        var pair = new RealPair("FIRST", h, g);
        var sessions = (Host: (NetMatchSession)pair.Session(Seat.Host), Guest: (NetMatchSession)pair.Session(Seat.Client));
        pair.Act(1, Seat.Host); pair.Act(2, Seat.Client); pair.Act(3, Seat.Host);
        pair.AssertResult(MatchResult.HostWins, EndReason.FinalDuel);

        for (int i = 0; i < matches; i++)
        {
            var (hostLink, guestLink) = (sessions.Host.TakeRematchLink()!, sessions.Guest.TakeRematchLink()!);
            sessions.Host.Dispose();
            sessions.Guest.Dispose();
            _host = Session(hostLink.Transport, true, "SECOND", "DEFECT", hostLink.Start);
            _guest = Session(guestLink.Transport, false, "", "REGENT", guestLink.Start);
            BothReady();
            sessions = (_host, _guest);
            // The duels of the new match start from act 1 again.
            for (int act = 1; act <= 3; act++)
            {
                _host.BossDefeated(act, Drive.BossFloor, new DuelLoadout(80), 80);
                _guest.BossDefeated(act, Drive.BossFloor, new DuelLoadout(80), 80);
                Deliver();
                Assert.Equal(MatchPhase.DuelStarting, _host.Phase);
                Assert.Equal(MatchPhase.DuelStarting, _guest.Phase);
                HostWinsTheDuel();
            }
            Assert.Equal(MatchPhase.Over, _host.Phase);
            Assert.True(_host.CanRematch);
        }
    }
}
