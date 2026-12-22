using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Tests;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.EndToEnd;

/// <summary>The match rules over the Steam transport: how a quit and a lost link are told apart.</summary>
public class SteamMatchTests
{
    private const ulong HostId = 1001, GuestId = 1002;

    private static async Task<(NetMatchSession Host, NetMatchSession Guest, FakeNetwork Net)> Started()
    {
        var net = new FakeNetwork();
        var (h, g) = (net.Account(HostId), net.Account(GuestId));
        var accepting = SteamTransport.AcceptAsync(h, default, TimeSpan.Zero);
        var connecting = SteamTransport.ConnectAsync(g, HostId);
        net.Run();
        var host = new NetMatchSession(new NetSession(await accepting, true, new SessionOptions { Seed = "ABC" }));
        var guest = new NetMatchSession(new NetSession(await connecting, false));
        host.Start();
        guest.Start();
        Pump(host, guest);
        host.Ready();
        guest.Ready();
        Pump(host, guest);
        Assert.Equal(MatchPhase.InRun, host.Phase);
        Assert.Equal(MatchPhase.InRun, guest.Phase);
        return (host, guest, net);
    }

    private static void Pump(NetMatchSession a, NetMatchSession b)
    {
        for (int i = 0; i < 4; i++) { a.Tick(); b.Tick(); }
    }

    [Fact]
    public async Task Quitting_is_a_forfeit()
    {
        var (host, guest, net) = await Started();

        guest.Dispose();
        net.Run();
        host.Tick();

        Assert.Equal(MatchVerdict.Win, host.Result!.Verdict);
        Assert.Equal(MatchEndReason.Forfeit, host.Result.Reason);
    }

    [Fact]
    public async Task A_dropped_Steam_link_gives_nobody_a_result()
    {
        var (host, guest, net) = await Started();

        net.Drop();
        Pump(host, guest);

        foreach (var side in new[] { host, guest })
        {
            Assert.Equal(MatchVerdict.Abandoned, side.Result!.Verdict);
            Assert.Equal(MatchEndReason.ConnectionLost, side.Result.Reason);
        }
    }
}
