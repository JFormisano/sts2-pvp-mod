using System.Net;
using System.Net.Sockets;
using System.Text;
using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.NetLink.Tests;

/// <summary>Bug 94: what was sent just before a close still arrives, also when the closing side had not read everything (real sockets).</summary>
public class TcpCloseTests
{
    private static async Task<(TcpTransport, TcpTransport)> Pair()
    {
        int port = FreePort();
        var accept = TcpTransport.AcceptAsync(port);
        TcpTransport? guest = null;
        for (int i = 0; guest == null; i++)
            try { guest = await TcpTransport.ConnectAsync("127.0.0.1", port); }
            catch (SocketException) when (i < 50) { await Task.Delay(10); }
        return (await accept, guest);
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        try { return ((IPEndPoint)l.LocalEndpoint).Port; }
        finally { l.Stop(); }
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(200_000)]
    public async Task A_goodbye_arrives_although_the_closing_side_had_unread_data(int frameBytes)
    {
        int lost = 0;
        for (int round = 0; round < 50; round++)
        {
            var (leaver, other) = await Pair();
            var frame = new byte[frameBytes];
            for (int i = 0; i < 40; i++) other.Send(frame); // more than the leaver reads before it closes
            leaver.Send(Encoding.UTF8.GetBytes("bye"));
            leaver.Close();

            for (int i = 0; i < 500 && other.IsConnected; i++) await Task.Delay(5);
            Assert.False(other.IsConnected);
            string? last = null;
            while (other.TryReceive(out var f)) last = Encoding.UTF8.GetString(f);
            if (last != "bye") lost++;
            other.Close();
        }
        Assert.Equal(0, lost);
    }

    /// <summary>A frozen game on the other side does not answer the close. This side must not wait for it for long.</summary>
    [Fact]
    public async Task Closing_does_not_wait_long_for_a_side_that_never_closes()
    {
        int port = FreePort();
        var accept = TcpTransport.AcceptAsync(port);
        using var raw = new TcpClient();
        for (int i = 0; !raw.Connected; i++)
            try { await raw.ConnectAsync("127.0.0.1", port); }
            catch (SocketException) when (i < 50) { await Task.Delay(10); }
        var leaver = await accept;

        var time = System.Diagnostics.Stopwatch.StartNew();
        leaver.Close();

        Assert.InRange(time.ElapsedMilliseconds, 0, 2000);
    }
}
