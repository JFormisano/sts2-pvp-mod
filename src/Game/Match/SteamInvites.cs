using Godot;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Platform.Steam;
using MegaCrit.Sts2.Core.Runs;
using Steamworks;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.Game;

/// <summary>
/// PVP invites through Steam: offering one while we host, and picking up the ones a friend sends.
/// An invite only ever opens a question on screen; nothing connects until the player presses Join.
/// </summary>
internal static class SteamInvites
{
    public static bool Available => SteamInitializer.Initialized;

    private static Callback<GameRichPresenceJoinRequested_t>? _requested;
    private static ulong _pending; // host of an invite not yet shown

    /// <summary>Called each time the main menu comes up, which is always after the game has started Steam.</summary>
    public static void OnMainMenu()
    {
        if (!Available) return;
        if (_requested == null)
        {
            _requested = Callback<GameRichPresenceJoinRequested_t>.Create(OnRequested);
            // Accepting an invite while the game is closed starts it with the invite on the command line.
            // Steam gives it either as ordinary arguments or through its own call, depending on the app's settings.
            SteamApps.GetLaunchCommandLine(out var launch, 1024);
            if (SteamInvite.TryParse(OS.GetCmdlineArgs(), out var host) || SteamInvite.TryParse(launch, out host)) _pending = host;
        }
        if (_pending != 0) Callable.From(ShowPending).CallDeferred(); // the menu is still being built
    }

    private static void OnRequested(GameRichPresenceJoinRequested_t request)
    {
        try
        {
            if (!SteamInvite.TryParse(request.m_rgchConnect, out var host)) return;
            MatchFlow.Log("invite received");
            Offer(host);
        }
        catch (Exception e) { ModEntry.Log.Error("[match] invite: " + e); }
    }

    /// <summary>A run is never interrupted for an invite, and none is joined from inside one.</summary>
    public static bool CanJoinNow => !MatchFlow.RunActive && !RunManager.Instance.IsInProgress && NGame.Instance?.MainMenu != null;

    /// <summary>Show this invite now if the player can take it, else at the next main menu.</summary>
    public static void Offer(ulong host)
    {
        _pending = host;
        ShowPending();
    }

    private static void ShowPending()
    {
        if (_pending == 0 || NGame.Instance == null) return;
        var name = FriendName(_pending);
        if (!CanJoinNow)
        {
            MatchUi.Notice($"{name} invited you to a PVP match. Return to the main menu to join.");
            return;
        }
        var host = _pending;
        _pending = 0;
        MatchFlow.CancelLobby(); // our own unanswered hosting or joining
        MatchUi.ShowInvite(name, host);
    }

    public static string MyName => SteamFriends.GetPersonaName();
    public static string FriendName(ulong id) => SteamFriends.GetFriendPersonaName(new CSteamID(id));

    // ---------------------------------------------------------------- the two ways to connect

    /// <summary>Host: listen for a friend, advertising "Join Game" in the friends list and opening Steam's invite window.</summary>
    public static async Task<ITransport> HostAsync(CancellationToken ct)
    {
        var waiting = SteamTransport.AcceptAsync(SteamSockets.Instance, ct);
        SteamFriends.SetRichPresence("connect", SteamInvite.Format(SteamUser.GetSteamID().m_SteamID));
        try
        {
            if (!waiting.IsCompleted) OpenInviteWindow();
            return await waiting;
        }
        finally { SteamFriends.SetRichPresence("connect", null); }
    }

    public static async Task<ITransport> JoinAsync(ulong host, CancellationToken ct) =>
        await SteamTransport.ConnectAsync(SteamSockets.Instance, host, ct);

    public static void OpenInviteWindow()
    {
        if (!SteamUtils.IsOverlayEnabled())
        {
            MatchUi.Notice("The Steam overlay is off. Your friend can right-click you in Steam's friends list and pick Join Game.");
            return;
        }
        SteamFriends.ActivateGameOverlayInviteDialogConnectString(SteamInvite.Format(SteamUser.GetSteamID().m_SteamID));
    }

    // ---------------------------------------------------------------- self-test

    /// <summary>
    /// TEST: STS2PVP_STEAM_SELFTEST=1 runs a handshake and match start over a local Steam socket pair, on one account,
    /// and logs the result. It covers the real send and receive calls, not the connection between two accounts.
    /// </summary>
    public static void SelfTest()
    {
        if (!Available || System.Environment.GetEnvironmentVariable("STS2PVP_STEAM_SELFTEST") != "1") return;
        try
        {
            var none = new SteamNetworkingIdentity();
            if (!SteamNetworkingSockets.CreateSocketPair(out var a, out var b, false, ref none, ref none))
            {
                MatchFlow.Log("steam self-test FAILED: no socket pair");
                return;
            }
            var steam = SteamSockets.Instance;
            var options = new SessionOptions { GameVersion = "selftest", ModVersion = "selftest", Seed = "SELFTEST" };
            using var host = new NetSession(SteamTransport.Attach(steam, a.m_HSteamNetConnection), true, options);
            using var guest = new NetSession(SteamTransport.Attach(steam, b.m_HSteamNetConnection), false, options);
            guest.Start();
            void PumpBoth() { for (int i = 0; i < 4; i++) { host.Pump(); guest.Pump(); } }
            PumpBoth();
            if (host.HandshakeComplete && guest.HandshakeComplete) { host.SetReady(); guest.SetReady(); PumpBoth(); }
            bool ok = guest.Seed == "SELFTEST" && host.Phase == SessionPhase.Running && guest.Phase == SessionPhase.Running;
            MatchFlow.Log($"steam self-test {(ok ? "PASSED" : "FAILED")}: host {host.Phase}, guest {guest.Phase}, overlay {SteamUtils.IsOverlayEnabled()}");
        }
        catch (Exception e) { MatchFlow.Log("steam self-test FAILED: " + e); }
    }
}
