using System.Net;
using System.Net.Sockets;
using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.NetLink.Tests;

/// <summary>The bytes on the wire, which two copies of the game must agree on: a 4-byte big-endian length, then the frame.</summary>
public class TcpFrameTests
{
    [Fact]
    public async Task A_frame_travels_as_its_big_endian_length_and_then_its_bytes()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var raw = new TcpClient();
        var connect = TcpTransport.ConnectAsync("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port);
        using var accepted = await listener.AcceptTcpClientAsync();
        listener.Stop();
        using var transport = await connect;
        var wire = accepted.GetStream();
        var frame = Enumerable.Range(0, 300).Select(i => (byte)i).ToArray();

        transport.Send(frame);
        var sent = new byte[304];
        await wire.ReadExactlyAsync(sent).AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(new byte[] { 0, 0, 1, 44 }.Concat(frame), sent);

        await wire.WriteAsync(sent);
        byte[] received = Array.Empty<byte>();
        for (int i = 0; i < 1000 && !transport.TryReceive(out received); i++) await Task.Delay(5);
        Assert.Equal(frame, received);
    }
}
