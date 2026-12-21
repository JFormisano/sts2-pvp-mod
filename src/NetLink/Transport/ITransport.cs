namespace Sts2Pvp.NetLink.Transport;

/// <summary>
/// Reliable, ordered, message-framed link between exactly two peers.
/// Poll-based so the game thread never races a network thread: IO threads only enqueue.
/// </summary>
public interface ITransport : IDisposable
{
    bool IsConnected { get; }

    /// <summary>Queue one frame for delivery. Never blocks on the network. Returns false if closed.</summary>
    bool Send(byte[] frame);

    /// <summary>Dequeue one received frame, if any.</summary>
    bool TryReceive(out byte[] frame);

    void Close();
}
