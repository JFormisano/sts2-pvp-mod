using System.Collections.Concurrent;

namespace Sts2Pvp.NetLink.Transport;

/// <summary>In-memory transport pair for tests and single-process demos.</summary>
public sealed class LoopbackTransport : ITransport
{
    private readonly ConcurrentQueue<byte[]> _inbox = new();
    private LoopbackTransport? _peer;
    private volatile bool _closed;

    /// <summary>Test hook: drop every outgoing frame (simulates a stalled link) while still "connected".</summary>
    public bool DropOutgoing { get; set; }

    public static (LoopbackTransport A, LoopbackTransport B) CreatePair()
    {
        var a = new LoopbackTransport();
        var b = new LoopbackTransport();
        a._peer = b;
        b._peer = a;
        return (a, b);
    }

    public bool IsConnected => !_closed && _peer is { _closed: false };

    public bool Send(byte[] frame)
    {
        if (!IsConnected) return false;
        if (!DropOutgoing) _peer!._inbox.Enqueue((byte[])frame.Clone());
        return true;
    }

    public bool TryReceive(out byte[] frame) => _inbox.TryDequeue(out frame!);

    public void Close() => _closed = true;
    public void Dispose() => Close();
}
