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
        // The two values friends read for their list of hosts; both are gone as soon as the slot is taken or given up.
        SteamFriends.SetRichPresence(FriendHosts.BuildKey, MatchFlow.BuildMarker);
        SteamFriends.SetRichPresence("connect", SteamInvite.Format(SteamUser.GetSteamID().m_SteamID));
        try
        {
            if (!waiting.IsCompleted) OpenInviteWindow();
            return await waiting;
        }
        finally
        {
            SteamFriends.SetRichPresence("connect", null);
            SteamFriends.SetRichPresence(FriendHosts.BuildKey, null);
        }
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

    // ---------------------------------------------------------------- friends who are hosting

    /// <summary>Friends playing this game who are waiting for an opponent. Cheap: Steam answers from its own cache.</summary>
    public static IReadOnlyList<HostingFriend> HostingFriends()
    {
        if (FakeHosts > 0)
            return Enumerable.Range(1, FakeHosts).Select(i => new HostingFriend((ulong)i, $"Test friend {i}")).ToList();
        var game = SteamUtils.GetAppID();
        var playing = new List<FriendPresence>();
        int count = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);
        for (int i = 0; i < count; i++)
        {
            var friend = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
            if (!SteamFriends.GetFriendGamePlayed(friend, out var played) || played.m_gameID.AppID() != game) continue;
            playing.Add(new(friend.m_SteamID, SteamFriends.GetFriendPersonaName(friend),
                SteamFriends.GetFriendRichPresence(friend, "connect"),
                SteamFriends.GetFriendRichPresence(friend, FriendHosts.BuildKey)));
        }
        return FriendHosts.From(playing, MatchFlow.BuildMarker);
    }

    /// <summary>TEST: STS2PVP_FAKE_HOSTS=n lists n made-up friends, to check the rows on one account.</summary>
    private static int FakeHosts { get; } =
        int.TryParse(System.Environment.GetEnvironmentVariable("STS2PVP_FAKE_HOSTS"), out var n) ? n : 0;

    /// <summary>A friend's Steam picture, or null while Steam doesn't have it.</summary>
    public static Texture2D? Picture(ulong friend)
    {
        int image = SteamFriends.GetMediumFriendAvatar(new CSteamID(friend));
        if (image <= 0 || !SteamUtils.GetImageSize(image, out var width, out var height)) return null;
        var pixels = new byte[width * height * 4];
        if (!SteamUtils.GetImageRGBA(image, pixels, pixels.Length)) return null;
        return ImageTexture.CreateFromImage(Image.CreateFromData((int)width, (int)height, false, Image.Format.Rgba8, pixels));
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
