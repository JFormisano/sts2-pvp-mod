using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.NetLink.Tests;

public class SteamTransportTests
{
    private const ulong HostId = 1001, GuestId = 1002, StrangerId = FakeNetwork.StrangerId;

    private static Task<SteamTransport> Host(FakeSteam s, CancellationToken ct = default) => SteamTransport.AcceptAsync(s, ct, TimeSpan.Zero);

    private static async Task<(SteamTransport Host, SteamTransport Guest, FakeNetwork Net)> Pair()
    {
        var net = new FakeNetwork();
        var (h, g) = (net.Account(HostId), net.Account(GuestId));
        var host = Host(h);
        var guest = SteamTransport.ConnectAsync(g, HostId);
        net.Run();
        return (await host, await guest, net);
    }

    [Fact]
    public async Task A_friend_connects_and_both_sessions_start_the_match()
    {
        var (ht, gt, _) = await Pair();
        var host = new NetSession(ht, true, new SessionOptions { Seed = "ABC", GameVersion = "v", ModVersion = "m", PlayerName = "Ann" });
        var guest = new NetSession(gt, false, new SessionOptions { GameVersion = "v", ModVersion = "m", PlayerName = "Ben" });

        guest.Start();
        for (int i = 0; i < 3; i++) { host.Pump(); guest.Pump(); }
        host.SetReady();
        guest.SetReady();
        for (int i = 0; i < 3; i++) { host.Pump(); guest.Pump(); }

        Assert.Equal("ABC", guest.Seed);
        Assert.Equal("Ann", guest.OpponentName);
        Assert.Equal(SessionPhase.Running, host.Phase);
        Assert.Equal(SessionPhase.Running, guest.Phase);
        Assert.Equal(GuestId, ht.Peer);
    }

    [Fact]
    public async Task The_other_side_learns_why_you_left()
    {
        var (ht, gt, net) = await Pair();
        var host = new NetSession(ht, true);
        var guest = new NetSession(gt, false);

        guest.Leave("done");
        net.Run();
        host.Pump();

        Assert.Equal("opponent left: done", host.DisconnectReason);
        Assert.False(ht.IsConnected);
        Assert.False(gt.IsConnected);
    }

    [Fact]
    public async Task Someone_who_is_not_a_friend_is_turned_away_and_the_host_keeps_waiting()
    {
        var net = new FakeNetwork();
        var host = Host(net.Account(HostId));
        var stranger = SteamTransport.ConnectAsync(net.Account(StrangerId), HostId);
        net.Run();

        await Assert.ThrowsAsync<IOException>(() => stranger);
        Assert.False(host.IsCompleted);
    }

    [Fact]
    public async Task A_second_friend_is_turned_away()
    {
        var (ht, _, net) = await Pair();
        var third = SteamTransport.ConnectAsync(net.Account(1003), HostId);
        net.Run();

        await Assert.ThrowsAsync<IOException>(() => third);
        Assert.True(ht.IsConnected);
        Assert.Equal(GuestId, ht.Peer);
    }

    [Fact]
    public async Task Connecting_to_someone_who_is_not_hosting_fails_with_steams_reason()
    {
        var net = new FakeNetwork();
        net.Account(HostId);
        var guest = SteamTransport.ConnectAsync(net.Account(GuestId), HostId);
        net.Run();

        var e = await Assert.ThrowsAsync<IOException>(() => guest);
        Assert.Equal("nobody there", e.Message);
    }

    [Fact]
    public async Task Cancelling_the_wait_frees_the_port_at_once()
    {
        var net = new FakeNetwork();
        var steam = net.Account(HostId);
        using var cts = new CancellationTokenSource();
        var host = SteamTransport.AcceptAsync(steam, cts.Token, TimeSpan.FromMinutes(1));

        cts.Cancel();

        Assert.False(steam.Listening);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host);
    }

    [Fact]
    public async Task An_oversized_frame_is_refused()
    {
        var (ht, _, _) = await Pair();
        Assert.False(ht.Send(new byte[SteamTransport.MaxFrameBytes + 1]));
    }

    [Theory]
    [InlineData("+sts2pvp 76561198000000001", 76561198000000001UL)]
    [InlineData("-foo +sts2pvp 42 -bar", 42UL)]
    public void An_invite_names_its_host(string connect, ulong expected)
    {
        Assert.True(SteamInvite.TryParse(connect, out var host));
        Assert.Equal(expected, host);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("+connect_lobby 42")]
    [InlineData("+sts2pvp")]
    [InlineData("+sts2pvp abc")]
    [InlineData("+sts2pvp 0")]
    public void Anything_else_is_not_an_invite(string? connect) => Assert.False(SteamInvite.TryParse(connect, out _));

    [Fact]
    public void A_formatted_invite_parses_back()
    {
        Assert.True(SteamInvite.TryParse(SteamInvite.Format(HostId), out var host));
        Assert.Equal(HostId, host);
    }

    [Fact]
    public async Task A_guest_who_gives_up_while_connecting_leaves_the_host_waiting_for_the_next_one()
    {
        var net = new FakeNetwork();
        var h = net.Account(HostId);
        var host = Host(h);
        using var cts = new CancellationTokenSource();
        var first = SteamTransport.ConnectAsync(net.Account(GuestId), HostId, cts.Token);
        cts.Cancel();
        net.Run();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.False(host.IsCompleted);
        Assert.Equal(0, h.OpenConnections);

        var second = SteamTransport.ConnectAsync(net.Account(1003), HostId);
        net.Run();
        Assert.Equal(1003UL, (await host).Peer);
        Assert.True((await second).IsConnected);
    }

    [Fact]
    public async Task An_invite_the_host_has_cancelled_fails_instead_of_hanging()
    {
        var net = new FakeNetwork();
        using var cts = new CancellationTokenSource();
        var host = Host(net.Account(HostId), cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host);

        var guest = SteamTransport.ConnectAsync(net.Account(GuestId), HostId);
        net.Run();
        await Assert.ThrowsAsync<IOException>(() => guest);
    }

    [Fact]
    public async Task Steam_refusing_to_listen_is_an_error()
    {
        var steam = new FakeNetwork().Account(HostId);
        steam.RefuseListen = true;
        await Assert.ThrowsAsync<IOException>(() => Host(steam));
    }

    [Fact]
    public async Task A_connection_steam_will_not_accept_is_closed_and_the_host_keeps_waiting()
    {
        var net = new FakeNetwork();
        var h = net.Account(HostId);
        h.RefuseAccept = true;
        var host = Host(h);
        var guest = SteamTransport.ConnectAsync(net.Account(GuestId), HostId);
        net.Run();

        await Assert.ThrowsAsync<IOException>(() => guest);
        Assert.False(host.IsCompleted);
        Assert.Equal(0, h.OpenConnections);
    }

    [Fact]
    public async Task A_dropped_link_is_not_mistaken_for_the_opponent_leaving()
    {
        var (ht, gt, net) = await Pair();
        var host = new NetSession(ht, true);
        var guest = new NetSession(gt, false);

        net.Drop();
        host.Pump();
        guest.Pump();

        Assert.Equal("connection closed", host.DisconnectReason);
        Assert.Equal("connection closed", guest.DisconnectReason);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{\"t\":\"nonsense\"}")]
    [InlineData("{}")]
    [InlineData("{\"t\":\"commit\",\"act\":\"one\"}")]
    public async Task Bad_data_from_the_other_side_ends_the_link(string frame)
    {
        var (ht, gt, _) = await Pair();
        var host = new NetSession(ht, true);

        gt.Send(System.Text.Encoding.UTF8.GetBytes(frame));
        host.Pump();

        Assert.Equal("malformed frame", host.DisconnectReason);
        Assert.False(ht.IsConnected);
    }
}
