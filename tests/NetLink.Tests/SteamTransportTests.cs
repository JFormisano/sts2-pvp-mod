using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.NetLink.Tests;

public class SteamTransportTests
{
    private const ulong HostId = 1001, GuestId = 1002, StrangerId = 9999;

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

    /// <summary>Stands in for Steam: events are queued and delivered by <see cref="Run"/>, as Steam's callbacks are once a frame.</summary>
    private sealed class FakeNetwork
    {
        private readonly Dictionary<ulong, FakeSteam> _accounts = new();
        private readonly Queue<Action> _callbacks = new();
        private uint _handle;

        public FakeSteam Account(ulong id) => _accounts[id] = new FakeSteam(this, id);
        public uint NextHandle() => ++_handle;
        public void Later(Action a) => _callbacks.Enqueue(a);
        public FakeSteam Find(ulong id) => _accounts[id];
        public void Run() { while (_callbacks.TryDequeue(out var a)) a(); }
    }

    private sealed class FakeSteam(FakeNetwork net, ulong id) : ISteamSockets
    {
        private sealed class End
        {
            public required FakeSteam Other;
            public uint OtherHandle, ListenSocket;
            public readonly Queue<byte[]> Inbox = new();
        }

        private readonly Dictionary<uint, End> _ends = new();
        private uint _listen;

        public event Action<SteamLinkChange>? Changed;
        public bool Listening => _listen != 0;

        public bool IsFriend(ulong peer) => peer != StrangerId;
        public uint Listen(int virtualPort) => _listen = net.NextHandle();
        public void CloseListen(uint listenSocket) => _listen = 0;

        public uint Connect(ulong peer, int virtualPort)
        {
            var host = net.Find(peer);
            uint mine = net.NextHandle(), theirs = net.NextHandle();
            _ends[mine] = new End { Other = host, OtherHandle = theirs };
            net.Later(() =>
            {
                if (!host.Listening) { Raise(mine, SteamLinkState.Closed, peer, "nobody there"); return; }
                host._ends[theirs] = new End { Other = this, OtherHandle = mine, ListenSocket = host._listen };
                host.Raise(theirs, SteamLinkState.Connecting, id);
            });
            return mine;
        }

        public bool Accept(uint connection)
        {
            var end = _ends[connection];
            net.Later(() => Raise(connection, SteamLinkState.Connected, end.Other.Id));
            net.Later(() => end.Other.Raise(end.OtherHandle, SteamLinkState.Connected, id));
            return true;
        }

        private ulong Id => id;

        public bool Send(uint connection, byte[] frame)
        {
            if (!_ends.TryGetValue(connection, out var end) || !end.Other._ends.TryGetValue(end.OtherHandle, out var far)) return false;
            far.Inbox.Enqueue((byte[])frame.Clone());
            return true;
        }

        public void Receive(uint connection, Action<byte[]> deliver)
        {
            if (_ends.TryGetValue(connection, out var end))
                while (end.Inbox.TryDequeue(out var frame)) deliver(frame);
        }

        public void Close(uint connection, bool linger)
        {
            if (!_ends.Remove(connection, out var end)) return;
            net.Later(() => end.Other.Raise(end.OtherHandle, SteamLinkState.Closed, id, "closed by peer"));
        }

        private void Raise(uint connection, SteamLinkState state, ulong peer, string reason = "")
        {
            if (!_ends.TryGetValue(connection, out var end)) return;
            Changed?.Invoke(new SteamLinkChange(connection, end.ListenSocket, peer, state, reason));
        }
    }
}
