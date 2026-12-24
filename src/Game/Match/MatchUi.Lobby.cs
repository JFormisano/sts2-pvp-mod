using Godot;
using MegaCrit.Sts2.Core.Nodes;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.Game;

internal static partial class MatchUi
{
    /// <summary>Over IP: null to host, else the host's address. The mode is the host's to choose.</summary>
    public static void Connect(string? address, string? seed, bool autoReady, MatchMode mode = MatchMode.Full)
    {
        if (MatchFlow.Busy) return;
        _attempt = new(address == null, address, null, () => Connect(address, seed, autoReady, mode));
        if (address == null) ShowLobby(new("Waiting for an opponent", "Your IP: " + string.Join("\nor ", MatchFlow.LocalAddresses()), "Copy IP",
            () => DisplayServer.ClipboardSet(MatchFlow.LocalAddresses().FirstOrDefault() ?? "")), "Waiting for your opponent to join.");
        else ShowJoining(address);
        _ = MatchFlow.ConnectAsync(address, seed, autoReady, mode);
        ShowConnecting(mode, hosting: address == null);
    }

    public static void HostSteam(string? seed, MatchMode mode)
    {
        if (MatchFlow.Busy) return;
        _attempt = new(true, null, null, () => HostSteam(seed, mode));
        ShowLobby(new("Waiting for a friend", "Invite sent", "Invite", SteamInvites.OpenInviteWindow), "Waiting for your friend to accept.");
        _ = MatchFlow.ConnectSteamAsync(null, seed, mode);
        ShowConnecting(mode, hosting: true);
    }

    /// <summary>What the lobby knows as soon as the attempt has begun. There is none if it failed at once, or while joining.</summary>
    private static void ShowConnecting(MatchMode mode, bool hosting)
    {
        _lobby?.ShowSeed(MatchFlow.HostSeed);
        _lobby?.ShowMode(mode);
        if (hosting) _lobby?.ShowRules(MatchFlow.HostRules, host: true);
    }

    /// <summary>Over Steam, to a friend we picked from the list or whose invite we accepted.</summary>
    public static void JoinSteam(string friend, ulong host)
    {
        if (!SteamInvites.CanJoinNow) { CloseModal(); SteamInvites.Offer(host); return; } // a run began under this screen
        if (MatchFlow.Busy) return;
        _attempt = new(false, null, friend, () => JoinSteam(friend, host));
        ShowJoining(friend);
        _ = MatchFlow.ConnectSteamAsync(host);
    }

    /// <summary>A friend's invite, waiting for this player to join.</summary>
    public static void ShowInvite(string friend, ulong host)
    {
        Open("PVP invite",
            $"{friend} invited you to a PVP match.\n\nThe run is not saved, and leaving it forfeits the match.\nBuild {MatchFlow.ModVersion}",
            red: new("Decline", CloseModal),
            green: new("Join", () =>
            {
                LeaveSubmenus(); // the invite may have come up over any screen under the menu
                JoinSteam(friend, host);
            }));
    }

    /// <summary>The run starts from the main menu itself, so close whatever screen is open on it.</summary>
    private static void LeaveSubmenus()
    {
        var menu = NGame.Instance?.MainMenu;
        while (menu?.SubmenuStack.Peek() != null) menu.SubmenuStack.Pop();
    }

    private static void LeaveLobby()
    {
        MatchFlow.CancelLobby();
        CloseModal();
    }

    /// <summary>Back takes Ready back first, and leaves on the next press.</summary>
    private static void BackFromLobby()
    {
        if (MatchFlow.Current is not { Match.LocalReady: true } f) { LeaveLobby(); return; }
        if (!f.Match.OpponentReady) f.Unready(); // with both ready the run is about to start
    }

    private static void ShowLobby(LobbyScreen.Side waiting, string status)
    {
        CloseModal();
        _lobby = new LobbyScreen(Layer(), waiting, status, () => MatchFlow.Current?.Ready(), BackFromLobby);
        _layer!.MoveChild(_noticeBack!, -1); // notices stay on top
    }

    /// <summary>Back in the lobby after a match, over the same link. The lobby fills in once the opponent is there too.</summary>
    public static void ShowRematchLobby(string? friend, MatchMode? mode)
    {
        ShowLobby(new(friend ?? "Opponent", "Not back yet"), $"Waiting for {friend ?? "your opponent"} to rematch.");
        if (mode is { } m) // a guest hears it again once the host is back
        {
            _lobby!.ShowMode(m);
            _lobby.ShowRules(MatchFlow.HostRules, host: true); // only the host passes a mode
        }
    }

    public static void ShowLobbySeed(string? seed) => _lobby?.ShowSeed(seed);

    private static void ShowJoining(string who)
    {
        Open($"Joining {who}", "Connecting, then checking that both games match.",
            red: new("Cancel", LeaveLobby));
    }

    private static void RefreshLobby(MatchFlow f)
    {
        if (f.Match.Phase != MatchPhase.Lobby || _attempt == null) return;
        if (!f.Match.CanReady) return;
        // A guest has been looking at "Joining" until the two games agreed.
        if (_lobby == null) ShowLobby(new("", ""), "");
        _lobby!.ShowMode(f.Match.Mode);
        _lobby.ShowRules(_attempt.Host ? MatchFlow.HostRules : f.Match.Rules, _attempt.Host);
        var name = f.FriendName ?? "Your opponent";
        var other = f.FriendName ?? "your opponent";
        bool ready = f.Match.LocalReady;
        bool custom = f.Match.Mode == MatchMode.CustomDuel;
        var then = custom ? "Build your loadout, then confirm." : "Pick a character, then confirm.";
        var status = ready && f.Match.OpponentReady ? "Starting the match."
            : ready ? $"Waiting for {other}. Go back to change your pick."
            : !_lobby.LoadoutFits ? "Your loadout doesn't fit the rules yet."
            : f.Match.ReadyWithdrawn ? $"{name} changed the rules. Check them, then confirm again."
            : f.Match.OpponentReady ? $"{name} is ready. {then}"
            : _attempt.Host ? $"{name} joined. {then}"
            : $"Connected to {other}. {then}";
        _lobby.Show(status, f.FriendName ?? "Opponent", PortraitRow.ById(f.Match.OpponentCharacter), ready, f.Match.OpponentReady, f.Match.Seed);
    }

    private static string Opponent(IMatchSession m) => OpponentText.For(m.Opponent);
}
