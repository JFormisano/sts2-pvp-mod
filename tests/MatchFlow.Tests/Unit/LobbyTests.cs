using MatchFlow.Tests.Support;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using Xunit;

namespace MatchFlow.Tests.Unit;

/// <summary>Picking characters and taking Ready back in the lobby. Messages are delivered only when a side is pumped.</summary>
public class LobbyTests
{
    private readonly NetMatchSession _host, _guest;
    private readonly List<string> _started = new();

    public LobbyTests()
    {
        var (h, g) = LoopbackTransport.CreatePair();
        _host = Session(h, true, "IRONCLAD");
        _guest = Session(g, false, "SILENT");
        _host.MatchStarted += seed => _started.Add($"host {seed} {_host.LocalCharacter} vs {_host.OpponentCharacter}");
        _guest.MatchStarted += seed => _started.Add($"guest {seed} {_guest.LocalCharacter} vs {_guest.OpponentCharacter}");
    }

    private static NetMatchSession Session(ITransport t, bool host, string character) =>
        new(new NetSession(t, host, new SessionOptions { Seed = host ? "SEED" : "", Character = character, Clock = new ManualClock() }));

    private void Connect()
    {
        _host.Start(); _guest.Start();
        Deliver();
    }

    private void Deliver()
    {
        for (int i = 0; i < 4; i++) { _host.Tick(); _guest.Tick(); }
    }

    private void AssertStarted(string host, string guest)
    {
        Deliver();
        Assert.Equal(new[] { $"host SEED {host} vs {guest}", $"guest SEED {guest} vs {host}" }, _started);
        Assert.Equal(MatchPhase.InRun, _host.Phase);
        Assert.Equal(MatchPhase.InRun, _guest.Phase);
    }

    private void AssertStillInLobby()
    {
        Deliver();
        Assert.Empty(_started);
        Assert.Equal(MatchPhase.Lobby, _host.Phase);
        Assert.Equal(MatchPhase.Lobby, _guest.Phase);
    }

    [Fact]
    public void Each_sees_the_others_pick_change()
    {
        Connect();
        _host.PickCharacter("DEFECT"); _guest.PickCharacter("REGENT");
        Deliver();
        Assert.Equal("REGENT", _host.OpponentCharacter);
        Assert.Equal("DEFECT", _guest.OpponentCharacter);
    }

    [Fact]
    public void A_pick_made_before_the_guest_arrives_reaches_them()
    {
        _host.Start();
        _host.PickCharacter("DEFECT");
        _guest.Start();
        Deliver();
        Assert.Equal("DEFECT", _guest.OpponentCharacter);
    }

    [Fact]
    public void A_guest_pick_made_before_the_welcome_reaches_the_host()
    {
        _host.Start(); _guest.Start();
        _guest.PickCharacter("REGENT");
        Deliver();
        Assert.Equal("REGENT", _host.OpponentCharacter);
    }

    [Fact]
    public void Both_may_pick_the_same_character()
    {
        Connect();
        _guest.PickCharacter("IRONCLAD");
        _host.Ready(); _guest.Ready();
        AssertStarted("IRONCLAD", "IRONCLAD");
    }

    [Fact]
    public void Ready_locks_the_pick()
    {
        Connect();
        _guest.Ready();
        _guest.PickCharacter("REGENT");
        Deliver();
        Assert.Equal("SILENT", _guest.LocalCharacter);
        Assert.Equal("SILENT", _host.OpponentCharacter);
        Assert.True(_host.OpponentReady);
    }

    [Fact]
    public void Taking_ready_back_stops_the_start_and_unlocks_the_pick()
    {
        Connect();
        _host.Ready(); Deliver();
        _host.Unready(); Deliver();
        _guest.Ready();
        AssertStillInLobby();
        Assert.False(_guest.OpponentReady);

        _host.PickCharacter("DEFECT");
        _host.Ready();
        AssertStarted("DEFECT", "SILENT");
    }

    [Fact]
    public void Ready_cannot_be_taken_back_once_the_other_is_ready()
    {
        Connect();
        _guest.Ready(); Deliver();
        // The host knows the guest is ready but has not pressed: the guest still can, as far as the guest knows.
        _host.Ready();
        _host.Unready();
        AssertStarted("IRONCLAD", "SILENT");
    }

    [Fact]
    public void Guest_taking_ready_back_as_the_host_readies_is_too_late_once_the_host_has_started()
    {
        Connect();
        _guest.Ready(); Deliver();
        _host.Ready();                // the host starts; the guest has not heard yet
        _guest.Unready();
        _guest.PickCharacter("REGENT"); // and changes pick before hearing
        AssertStarted("IRONCLAD", "SILENT");
        Assert.Equal("REGENT", _guest.DroppedCharacter); // so the guest can be told
        Assert.Null(_host.DroppedCharacter);
    }

    [Fact]
    public void Taking_ready_back_too_late_without_a_new_pick_drops_nothing()
    {
        Connect();
        _guest.Ready(); Deliver();
        _host.Ready();
        _guest.Unready();
        _guest.PickCharacter("REGENT");
        _guest.PickCharacter("SILENT"); // back to the one the host has
        AssertStarted("IRONCLAD", "SILENT");
        Assert.Null(_guest.DroppedCharacter);
    }

    [Fact]
    public void Guest_taking_ready_back_that_arrives_first_stops_the_start()
    {
        Connect();
        _guest.Ready(); Deliver();
        _guest.Unready();
        _host.Tick();
        _host.Ready();
        AssertStillInLobby();
        Assert.False(_host.OpponentReady);
    }

    [Fact]
    public void Host_taking_ready_back_as_the_guest_readies_stops_the_start()
    {
        Connect();
        _host.Ready(); Deliver();
        _guest.Ready();   // in flight to the host
        _host.Unready();  // pressed before it arrives
        AssertStillInLobby();
        Assert.True(_guest.LocalReady);
        Assert.False(_guest.OpponentReady);
    }

    [Fact]
    public void Both_pressing_ready_at_once_starts_one_match()
    {
        Connect();
        _host.PickCharacter("DEFECT"); _guest.PickCharacter("REGENT");
        _host.Ready(); _guest.Ready();
        AssertStarted("DEFECT", "REGENT");
    }

    [Fact]
    public void A_pick_crossing_the_others_ready_still_starts_with_the_same_two()
    {
        Connect();
        _guest.Ready();
        _host.PickCharacter("DEFECT"); // the guest's Ready has not arrived
        _host.Ready();
        AssertStarted("DEFECT", "SILENT");
    }
}
