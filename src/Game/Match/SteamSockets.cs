using System.Runtime.InteropServices;
using Steamworks;
using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.Game;

/// <summary>
/// Steamworks behind <see cref="ISteamSockets"/>. The game has already started Steam and runs its callbacks every frame.
/// </summary>
internal sealed class SteamSockets : ISteamSockets
{
    private const int Reliable = 8; // k_nSteamNetworkingSend_Reliable
    private readonly nint[] _messages = new nint[32];

    public static SteamSockets Instance => _instance ??= new SteamSockets();
    private static SteamSockets? _instance;

    public event Action<SteamLinkChange>? Changed;
    private readonly Callback<SteamNetConnectionStatusChangedCallback_t> _status;

    private SteamSockets() => _status = Callback<SteamNetConnectionStatusChangedCallback_t>.Create(OnStatus);

    private void OnStatus(SteamNetConnectionStatusChangedCallback_t data)
    {
        SteamLinkState? state = data.m_info.m_eState switch
        {
            ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting => SteamLinkState.Connecting,
            ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected => SteamLinkState.Connected,
            ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer => SteamLinkState.Closed,
            ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally => SteamLinkState.Closed,
            _ => null,
        };
        if (state is not { } s || Changed == null) return; // nothing of ours is open
        var change = new SteamLinkChange(data.m_hConn.m_HSteamNetConnection, data.m_info.m_hListenSocket.m_HSteamListenSocket,
            data.m_info.m_identityRemote.GetSteamID64(), s, data.m_info.m_szEndDebug ?? "");
        MatchFlow.Log($"steam connection {change.Connection} {change.State} {change.Reason}");
        try { Changed.Invoke(change); }
        catch (Exception e) { ModEntry.Log.Error("[match] steam connection change: " + e); }
    }

    public uint Listen(int virtualPort) => SteamNetworkingSockets.CreateListenSocketP2P(virtualPort, 0, null).m_HSteamListenSocket;

    public uint Connect(ulong peer, int virtualPort)
    {
        var identity = new SteamNetworkingIdentity();
        identity.SetSteamID64(peer);
        return SteamNetworkingSockets.ConnectP2P(ref identity, virtualPort, 0, null).m_HSteamNetConnection;
    }

    public bool Accept(uint connection) => SteamNetworkingSockets.AcceptConnection(new HSteamNetConnection(connection)) == EResult.k_EResultOK;

    public bool Send(uint connection, byte[] frame)
    {
        var pinned = GCHandle.Alloc(frame, GCHandleType.Pinned);
        try
        {
            var result = SteamNetworkingSockets.SendMessageToConnection(new HSteamNetConnection(connection), pinned.AddrOfPinnedObject(), (uint)frame.Length, Reliable, out _);
            return result == EResult.k_EResultOK;
        }
        finally { pinned.Free(); }
    }

    public void Receive(uint connection, Action<byte[]> deliver)
    {
        int n;
        do
        {
            n = SteamNetworkingSockets.ReceiveMessagesOnConnection(new HSteamNetConnection(connection), _messages, _messages.Length);
            for (int i = 0; i < n; i++)
            {
                try
                {
                    var message = SteamNetworkingMessage_t.FromIntPtr(_messages[i]);
                    var frame = new byte[message.m_cbSize];
                    Marshal.Copy(message.m_pData, frame, 0, frame.Length);
                    deliver(frame);
                }
                finally { SteamNetworkingMessage_t.Release(_messages[i]); }
            }
        }
        while (n == _messages.Length);
    }

    public void Close(uint connection, bool linger) => SteamNetworkingSockets.CloseConnection(new HSteamNetConnection(connection), 0, null, linger);

    public void CloseListen(uint listenSocket) => SteamNetworkingSockets.CloseListenSocket(new HSteamListenSocket(listenSocket));

    public bool IsFriend(ulong peer) => SteamFriends.HasFriend(new CSteamID(peer), EFriendFlags.k_EFriendFlagImmediate);
}
