using System.Net;
using System.Net.Sockets;
using NetLink.Tests.Support;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using Xunit;
using static NetLink.Tests.Support.Match;

namespace NetLink.Tests;

/// <summary>Two in-process peers over a real TCP socket on 127.0.0.1, real clock.</summary>
public class TcpEndToEndTests
{
    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        int p = ((IPEndPoint)l.LocalEndpoint).Port; l.Stop(); return p;
    }

    private sealed class Rig : IDisposable
    {
        public Peer Host = null!, Client = null!;
        public static async Task<Rig> Create(TimeSpan? turn = null, string clientMod = "0.1")
        {
            int port = FreePort();
            var ct = new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token;
            var acceptTask = TcpTransport.AcceptAsync(port, ct);
            await Task.Delay(100);
            var c = await TcpTransport.ConnectAsync("127.0.0.1", port, ct);
            var h = await acceptTask;
            SessionOptions O(string n, string mod) => new()
            {
                PlayerName = n, GameVersion = "1.0", ModVersion = mod, Seed = "TCPSEED",
                TurnTime = turn ?? TimeSpan.FromSeconds(120), TurnGrace = TimeSpan.FromMilliseconds(300),
            };
            return new Rig { Host = new Peer(h, true, O("Hosty", "0.1")), Client = new Peer(c, false, O("Clienty", clientMod)) };
        }

        public bool Until(Func<bool> cond, int ms = 5000)
        {
            var end = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < end)
            {
                Host.S.Pump(); Client.S.Pump();
                if (cond()) return true;
                Thread.Sleep(2);
            }
            return cond();
        }

        public void Dispose() { Host.S.Dispose(); Client.S.Dispose(); }
    }

    [Fact]
    public async Task Handshake_and_ready_over_tcp()
    {
        using var r = await Rig.Create();
        r.Client.S.Start(); r.Host.S.Start();
        Assert.True(r.Until(() => r.Host.S.HandshakeComplete && r.Client.S.HandshakeComplete));
        Assert.Equal("TCPSEED", r.Client.S.Seed);
        r.Host.S.SetReady(); r.Client.S.SetReady();
        Assert.True(r.Until(() => r.Host.S.Phase == SessionPhase.Running && r.Client.S.Phase == SessionPhase.Running));
    }

    [Fact]
    public async Task Version_mismatch_is_rejected_over_tcp()
    {
        using var r = await Rig.Create(clientMod: "9.9");
        r.Client.S.Start(); r.Host.S.Start();
        Assert.True(r.Until(() => r.Client.Rejections.Count == 1));
        Assert.True(r.Until(() => r.Host.S.Phase == SessionPhase.Disconnected && r.Client.S.Phase == SessionPhase.Disconnected));
    }

    [Fact]
    public async Task Full_act_flow_wait_duel_three_turns_result_over_tcp()
    {
        using var r = await Rig.Create();
        r.Client.S.Start(); r.Host.S.Start();
        Assert.True(r.Until(() => r.Host.S.HandshakeComplete && r.Client.S.HandshakeComplete));
        r.Host.S.SetReady(); r.Client.S.SetReady();
        Assert.True(r.Until(() => r.Host.S.Phase == SessionPhase.Running && r.Client.S.Phase == SessionPhase.Running));

        r.Host.S.FinishAct(1, 16);
        Assert.True(r.Until(() => r.Client.S.Opponent.ActFinished));
        Assert.Equal(SessionPhase.WaitingForOpponentAct, r.Host.S.Phase);
        r.Client.S.FinishAct(1, 17);
        Assert.True(r.Until(() => r.Host.DuelReadyAct == 1 && r.Client.DuelReadyAct == 1));

        r.Host.S.BeginDuel(1, "H0"); r.Client.S.BeginDuel(1, "H0");
        Assert.True(r.Until(() => r.Host.DuelBeganAct == 1 && r.Client.DuelBeganAct == 1));

        for (int t = 1; t <= 3; t++)
        {
            r.Host.S.StartTurn(t); r.Client.S.StartTurn(t);
            r.Host.S.EndTurn(new[] { Card($"H{t}a"), Card($"H{t}b", 1) });
            Assert.False(r.Until(() => r.Client.Reveals.Count == t, 150)); // hidden until client ends too
            r.Client.S.EndTurn(new[] { Card($"C{t}") });
            Assert.True(r.Until(() => r.Host.Reveals.Count == t && r.Client.Reveals.Count == t));
            Assert.Equal(new[] { $"H{t}a", $"H{t}b" }, r.Client.Reveals[t - 1].OpponentPlays.Select(p => p.Id));
            Assert.Equal(new[] { $"C{t}" }, r.Host.Reveals[t - 1].OpponentPlays.Select(p => p.Id));
            r.Host.S.ReportTurnHash("h" + t); r.Client.S.ReportTurnHash("h" + t);
            Assert.True(r.Until(() => r.Host.HashAgreed.Count == t && r.Client.HashAgreed.Count == t));
        }
        r.Host.S.ReportDuelResult("draw"); r.Client.S.ReportDuelResult("draw");
        Assert.True(r.Until(() => r.Host.Results.Count == 1 && r.Client.Results.Count == 1));
        Assert.Empty(r.Host.Desyncs); Assert.Empty(r.Client.Desyncs);
    }

    [Fact]
    public async Task Desync_is_detected_over_tcp()
    {
        using var r = await Rig.Create();
        r.Client.S.Start(); r.Host.S.Start();
        Assert.True(r.Until(() => r.Host.S.HandshakeComplete && r.Client.S.HandshakeComplete));
        r.Host.S.SetReady(); r.Client.S.SetReady();
        Assert.True(r.Until(() => r.Host.S.Phase == SessionPhase.Running && r.Client.S.Phase == SessionPhase.Running));
        r.Host.S.FinishAct(1, 1); r.Client.S.FinishAct(1, 1);
        Assert.True(r.Until(() => r.Host.DuelReadyAct == 1 && r.Client.DuelReadyAct == 1));
        r.Host.S.BeginDuel(1, "H"); r.Client.S.BeginDuel(1, "H");
        Assert.True(r.Until(() => r.Host.DuelBeganAct == 1 && r.Client.DuelBeganAct == 1));
        r.Host.S.StartTurn(1); r.Client.S.StartTurn(1);
        r.Host.S.EndTurn(new[] { Card("A") }); r.Client.S.EndTurn(new[] { Card("B") });
        Assert.True(r.Until(() => r.Host.Reveals.Count == 1 && r.Client.Reveals.Count == 1));
        r.Host.S.ReportTurnHash("one"); r.Client.S.ReportTurnHash("two");
        Assert.True(r.Until(() => r.Host.Desyncs.Count == 1 && r.Client.Desyncs.Count == 1));
    }

    [Fact]
    public async Task Real_time_turn_timer_auto_ends_turn_over_tcp()
    {
        using var r = await Rig.Create(turn: TimeSpan.FromMilliseconds(400));
        r.Client.S.Start(); r.Host.S.Start();
        Assert.True(r.Until(() => r.Host.S.HandshakeComplete && r.Client.S.HandshakeComplete));
        r.Host.S.SetReady(); r.Client.S.SetReady();
        Assert.True(r.Until(() => r.Host.S.Phase == SessionPhase.Running && r.Client.S.Phase == SessionPhase.Running));
        r.Host.S.FinishAct(1, 1); r.Client.S.FinishAct(1, 1);
        Assert.True(r.Until(() => r.Host.DuelReadyAct == 1 && r.Client.DuelReadyAct == 1));
        r.Host.S.BeginDuel(1, "H"); r.Client.S.BeginDuel(1, "H");
        Assert.True(r.Until(() => r.Host.DuelBeganAct == 1 && r.Client.DuelBeganAct == 1));
        r.Host.S.StartTurn(1); r.Client.S.StartTurn(1);
        r.Host.S.SetPlays(new[] { Card("Queued") });
        Assert.True(r.Until(() => r.Host.Reveals.Count == 1 && r.Client.Reveals.Count == 1, 4000));
        Assert.Equal(1, r.Host.TimerExpired.Single());
        Assert.Equal("Queued", r.Client.Reveals[0].OpponentPlays.Single().Id);
    }

    [Fact]
    public async Task Closing_one_side_disconnects_the_other_over_tcp()
    {
        using var r = await Rig.Create();
        r.Client.S.Start(); r.Host.S.Start();
        Assert.True(r.Until(() => r.Host.S.HandshakeComplete && r.Client.S.HandshakeComplete));
        r.Client.S.Dispose();
        Assert.True(r.Until(() => r.Host.S.Phase == SessionPhase.Disconnected));
        Assert.Single(r.Host.Disconnects);
    }

    [Fact]
    public async Task Abrupt_socket_close_without_bye_is_detected_over_tcp()
    {
        int port = FreePort();
        var ct = new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token;
        var accept = TcpTransport.AcceptAsync(port, ct);
        await Task.Delay(100);
        using var raw = new TcpClient();
        await raw.ConnectAsync("127.0.0.1", port, ct);
        var hostT = await accept;
        var host = new Peer(hostT, true, new SessionOptions());
        raw.Client.LingerState = new LingerOption(true, 0);
        raw.Close(); // RST, no Bye
        var end = DateTime.UtcNow.AddSeconds(5);
        while (host.S.Phase != SessionPhase.Disconnected && DateTime.UtcNow < end) { host.S.Pump(); Thread.Sleep(5); }
        Assert.Equal(SessionPhase.Disconnected, host.S.Phase);
    }

    [Fact]
    public async Task Oversized_frame_is_refused_and_does_not_kill_the_process()
    {
        int port = FreePort();
        var ct = new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token;
        var accept = TcpTransport.AcceptAsync(port, ct);
        await Task.Delay(100);
        var c = await TcpTransport.ConnectAsync("127.0.0.1", port, ct);
        var h = await accept;
        Assert.False(c.Send(new byte[TcpTransport.MaxFrameBytes + 1]));
        Assert.True(c.Send(new byte[10]));
        c.Close(); h.Close();
    }
}
