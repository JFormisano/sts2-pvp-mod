using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace Sts2Pvp.NetLink.Transport;

/// <summary>
/// LAN transport: TCP with 4-byte big-endian length-prefixed frames.
/// One reader thread and one writer thread per connection; the game thread only touches queues.
/// </summary>
public sealed class TcpTransport : ITransport
{
    public const int MaxFrameBytes = 1 << 20;
    public const int DefaultPort = 33772;

    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly ConcurrentQueue<byte[]> _inbox = new();
    private readonly BlockingCollection<byte[]> _outbox = new();
    private readonly Thread _writer;
    private volatile bool _closed;

    private TcpTransport(TcpClient client)
    {
        _client = client;
        _client.NoDelay = true;
        _stream = client.GetStream();
        new Thread(ReadLoop) { IsBackground = true, Name = "NetLink-read" }.Start();
        _writer = new Thread(WriteLoop) { IsBackground = true, Name = "NetLink-write" };
        _writer.Start();
    }

    public bool IsConnected => !_closed;

    /// <summary>Host side: listen and wait for the single opponent.</summary>
    public static async Task<TcpTransport> AcceptAsync(int port, CancellationToken ct = default)
    {
        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start(1);
        try
        {
            var client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
            return new TcpTransport(client);
        }
        finally { listener.Stop(); }
    }

    /// <summary>Client side: connect to the host's address.</summary>
    public static async Task<TcpTransport> ConnectAsync(string host, int port, CancellationToken ct = default)
    {
        var client = new TcpClient();
        await client.ConnectAsync(host, port, ct).ConfigureAwait(false);
        return new TcpTransport(client);
    }

    public bool Send(byte[] frame)
    {
        if (_closed || frame.Length > MaxFrameBytes) return false;
        try { _outbox.Add(frame); return true; } catch (InvalidOperationException) { return false; }
    }

    public bool TryReceive(out byte[] frame) => _inbox.TryDequeue(out frame!);

    private void WriteLoop()
    {
        try
        {
            var header = new byte[4];
            foreach (var frame in _outbox.GetConsumingEnumerable())
            {
                header[0] = (byte)(frame.Length >> 24); header[1] = (byte)(frame.Length >> 16);
                header[2] = (byte)(frame.Length >> 8); header[3] = (byte)frame.Length;
                _stream.Write(header, 0, 4);
                _stream.Write(frame, 0, frame.Length);
            }
        }
        catch { /* socket gone */ }
        finally { Close(); }
    }

    private void ReadLoop()
    {
        try
        {
            var header = new byte[4];
            while (!_closed)
            {
                ReadExactly(header, 4);
                int len = (header[0] << 24) | (header[1] << 16) | (header[2] << 8) | header[3];
                if (len < 0 || len > MaxFrameBytes) break; // protocol violation: drop the link
                var buf = new byte[len];
                ReadExactly(buf, len);
                _inbox.Enqueue(buf);
            }
        }
        catch { /* socket gone */ }
        finally { Close(); }
    }

    private void ReadExactly(byte[] buf, int count)
    {
        int off = 0;
        while (off < count)
        {
            int n = _stream.Read(buf, off, count - off);
            if (n <= 0) throw new EndOfStreamException();
            off += n;
        }
    }

    public void Close()
    {
        if (_closed) return;
        _closed = true;
        _outbox.CompleteAdding();
        // Let queued frames (e.g. Reject, Bye) reach the wire before the socket goes away.
        if (Thread.CurrentThread != _writer) _writer.Join(500);
        try { _client.Close(); } catch { }
    }

    public void Dispose() => Close();
}
