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
}
