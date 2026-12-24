using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.NetLink.Tests;

/// <summary>Stands in for Steam: events are queued and delivered by <see cref="Run"/>, as Steam's callbacks are once a frame.</summary>
internal sealed class FakeNetwork
{
    public const ulong StrangerId = 9999;

    private readonly Dictionary<ulong, FakeSteam> _accounts = new();
    private readonly Queue<Action> _callbacks = new();
    private uint _handle;

    public FakeSteam Account(ulong id) => _accounts[id] = new FakeSteam(this, id);
    public uint NextHandle() => ++_handle;
    public void Later(Action a) => _callbacks.Enqueue(a);
    public FakeSteam Find(ulong id) => _accounts[id];
    public void Run() { while (_callbacks.TryDequeue(out var a)) a(); }
    /// <summary>The network goes away: both ends are told Steam found a problem, with no goodbye.</summary>
    public void Drop() { foreach (var a in _accounts.Values) a.Drop(); Run(); }
}

internal sealed class FakeSteam(FakeNetwork net, ulong id) : ISteamSockets
{
    internal sealed class End
    {
        public required FakeSteam Other;
        public uint OtherHandle, ListenSocket;
        public readonly Queue<byte[]> Inbox = new();
    }

    private readonly Dictionary<uint, End> _ends = new();
    private uint _listen;

    public event Action<SteamLinkChange>? Changed;
    public bool Listening => _listen != 0;
    public bool RefuseListen { get; set; }
    public bool RefuseAccept { get; set; }
    public int OpenConnections => _ends.Count;
    public void Drop()
    {
        foreach (var (connection, end) in _ends.ToList())
            net.Later(() => Raise(connection, SteamLinkState.Closed, end.Other.Id, "problem detected locally"));
    }

    public bool IsFriend(ulong peer) => peer != FakeNetwork.StrangerId;
    public uint Listen(int virtualPort) => RefuseListen ? 0 : _listen = net.NextHandle();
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
        if (RefuseAccept) return false;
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
