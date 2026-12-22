using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Support;

/// <summary>
/// A reliable, ordered link whose frames the test delivers one at a time, so that it can cut or quit between any two.
/// A side learns that the other closed only after reading what was sent before the close, as on a socket.
/// </summary>
public sealed class SteppedLink
{
    private readonly Queue<byte[]>[] _inFlight = { new(), new() };   // by sender
    private readonly Queue<byte[]>[] _inbox = { new(), new() };      // by receiver
    private readonly bool[] _closed = new bool[2];
    private bool _cut;

    public SteppedLink() => Ends = new ITransport[] { new End(this, 0), new End(this, 1) };

    public ITransport[] Ends { get; }
    /// <summary>While true frames arrive as soon as they are sent.</summary>
    public bool Auto { get; set; } = true;

    public bool CanDeliver(Seat from) => _inFlight[(int)from].Count > 0;

    public void Deliver(Seat from) => _inbox[1 - (int)from].Enqueue(_inFlight[(int)from].Dequeue());

    /// <summary>The network fails: what is still in flight and everything sent from now on is lost.</summary>
    public void Cut()
    {
        _cut = true;
        foreach (var q in _inFlight) q.Clear();
    }

    /// <summary>The socket closes with no goodbye.</summary>
    public void Crash(Seat seat) => _closed[(int)seat] = true;

    private sealed class End(SteppedLink link, int me) : ITransport
    {
        public bool IsConnected => !link._closed[me] && !(link._closed[1 - me] && link._inFlight[1 - me].Count == 0);

        public bool Send(byte[] frame)
        {
            if (!IsConnected) return false;
            if (link._cut) return true;
            if (link.Auto) link._inbox[1 - me].Enqueue(frame);
            else link._inFlight[me].Enqueue(frame);
            return true;
        }

        public bool TryReceive(out byte[] frame) => link._inbox[me].TryDequeue(out frame!);
        public void Close() => link._closed[me] = true;
        public void Dispose() => Close();
    }
}
