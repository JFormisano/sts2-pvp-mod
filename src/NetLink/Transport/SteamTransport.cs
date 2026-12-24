namespace Sts2Pvp.NetLink.Transport;

/// <summary>
/// Peer-to-peer link between two Steam accounts, relayed by Steam: no address, port forwarding or VPN.
/// One Steam message is one frame. Single-threaded: Steam's callbacks and the session's Pump both run on the game thread.
/// The host takes one connection, and only from a Steam friend.
/// </summary>
public sealed class SteamTransport : ITransport
{
    /// <summary>The game's own co-op listens on virtual port 0.</summary>
    public const int VirtualPort = 7;
    /// <summary>Steam's limit for one message.</summary>
    public const int MaxFrameBytes = 512 * 1024;

    private readonly ISteamSockets _steam;
    private readonly TimeSpan _listenLinger;
    private readonly Queue<byte[]> _inbox = new();
    private readonly Action<byte[]> _deliver; // made once: Drain runs on every frame
    private readonly TaskCompletionSource _connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly bool _isHost;
    private uint _listen, _connection;
    private bool _open, _closed;

    private SteamTransport(ISteamSockets steam, bool isHost, TimeSpan? listenLinger)
    {
        _steam = steam;
        _deliver = _inbox.Enqueue;
        _isHost = isHost;
        _listenLinger = listenLinger ?? TimeSpan.FromSeconds(1);
        _steam.Changed += OnChanged;
    }

    /// <summary>The other account's Steam id, once connected.</summary>
    public ulong Peer { get; private set; }

    public bool IsConnected => _open && !_closed;

    /// <summary>Host: listen and wait for a friend.</summary>
    public static Task<SteamTransport> AcceptAsync(ISteamSockets steam, CancellationToken ct = default, TimeSpan? listenLinger = null)
    {
        var t = new SteamTransport(steam, isHost: true, listenLinger);
        t._listen = steam.Listen(VirtualPort);
        return t.WaitAsync(t._listen != 0, "Steam would not open a connection for friends.", ct);
    }

    /// <summary>Guest: connect to the friend who sent the invite.</summary>
    public static Task<SteamTransport> ConnectAsync(ISteamSockets steam, ulong host, CancellationToken ct = default)
    {
        var t = new SteamTransport(steam, isHost: false, null) { Peer = host };
        t._connection = steam.Connect(host, VirtualPort);
        return t.WaitAsync(t._connection != 0, "Steam would not start the connection.", ct);
    }

    /// <summary>Wrap a connection that is already up (Steam's local socket pair, used by the in-game self-test).</summary>
    public static SteamTransport Attach(ISteamSockets steam, uint connection, ulong peer = 0) =>
        new(steam, isHost: false, null) { _connection = connection, _open = true, Peer = peer };

    private async Task<SteamTransport> WaitAsync(bool started, string failure, CancellationToken ct)
    {
        if (!started) _connected.TrySetException(new IOException(failure));
        try
        {
            // Cancel is pressed on the game thread, so Close stays on it.
            using var cancel = ct.Register(() => { _connected.TrySetCanceled(ct); Close(); });
            await _connected.Task;
            return this;
        }
        catch
        {
            Close();
            throw;
        }
    }

    private void OnChanged(SteamLinkChange c)
    {
        if (_closed) return;
        bool incoming = _isHost && c.ListenSocket == _listen;
        if (incoming && c.State == SteamLinkState.Connecting)
        {
            if (_connection != 0 || !_steam.IsFriend(c.Peer) || !_steam.Accept(c.Connection)) _steam.Close(c.Connection, linger: false);
            else { _connection = c.Connection; Peer = c.Peer; }
            return;
        }
        if (c.Connection != _connection)
        {
            if (incoming && c.State == SteamLinkState.Closed) _steam.Close(c.Connection, linger: false); // free the handle
            return;
        }
        if (c.State == SteamLinkState.Connected)
        {
            _open = true;
            _connected.TrySetResult();
        }
        else if (c.State == SteamLinkState.Closed)
        {
            Drain(); // a Bye or Reject sent just before closing is still readable
            _steam.Close(_connection, linger: false);
            _connection = 0;
            if (_open) Close();
            else if (_isHost) Peer = 0; // that friend gave up before connecting: keep waiting
            else _connected.TrySetException(new IOException(c.Reason.Length > 0 ? c.Reason : "Steam could not connect."));
        }
    }

    private void Drain()
    {
        if (_connection != 0) _steam.Receive(_connection, _deliver);
    }

    public bool Send(byte[] frame) => IsConnected && frame.Length <= MaxFrameBytes && _steam.Send(_connection, frame);

    public bool TryReceive(out byte[] frame)
    {
        if (_inbox.Count == 0 && !_closed) Drain();
        return _inbox.TryDequeue(out frame!);
    }

    public void Close()
    {
        if (_closed) return;
        _closed = true;
        _steam.Changed -= OnChanged;
        bool sending = _connection != 0;
        if (sending) _steam.Close(_connection, linger: true);
        _connection = 0;
        if (_listen == 0) return;
        // Steam allows one listener per port: with nothing to send, free it now so the player can host again at once.
        if (sending) _ = CloseListenAsync(_listen);
        else _steam.CloseListen(_listen);
    }

    /// <summary>Closing the listen socket drops unsent data on its connections, so give the last message time to leave.</summary>
    private async Task CloseListenAsync(uint socket)
    {
        await Task.Delay(_listenLinger);
        _steam.CloseListen(socket);
    }

    public void Dispose() => Close();
}
