namespace Sts2Pvp.NetLink.Transport;

public enum SteamLinkState { Connecting, Connected, Closed }

/// <summary>A change on one Steam connection. <see cref="ListenSocket"/> is 0 for connections we opened ourselves.</summary>
public readonly record struct SteamLinkChange(uint Connection, uint ListenSocket, ulong Peer, SteamLinkState State, string Reason);

/// <summary>
/// The few Steam networking calls <see cref="SteamTransport"/> needs, so the transport can be tested without Steam.
/// Everything, events included, happens on the game thread. Handles are Steam's own; 0 is "none".
/// </summary>
public interface ISteamSockets
{
    event Action<SteamLinkChange> Changed;
    uint Listen(int virtualPort);
    uint Connect(ulong peer, int virtualPort);
    bool Accept(uint connection);
    bool Send(uint connection, byte[] frame);
    /// <summary>Hand every message waiting on the connection to <paramref name="deliver"/>, in order.</summary>
    void Receive(uint connection, Action<byte[]> deliver);
    /// <param name="linger">Let queued messages go out before the connection closes.</param>
    void Close(uint connection, bool linger);
    void CloseListen(uint listenSocket);
    bool IsFriend(ulong peer);
}
