using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.Game;

/// <summary>
/// Which match screen is up: the menu screens (<see cref="MenuScreens"/>), and on a layer above the game the lobby, one popup
/// at a time, a status line during the match and passing notices. Holds no match state.
/// </summary>
internal static class MatchUi
{
    private static CanvasLayer? _layer;
    private static Label? _notice;
    private static Control? _noticeBack, _noticeAt;
    private static DuelSign? _duelSign;
    private static OpponentSign? _opponentSign;
    private static Popup? _popup;
    private static LobbyScreen? _lobby;
    /// <summary>For the test driver.</summary>
    public static LobbyScreen? Lobby => _lobby;
    private static Func<string>? _liveText;
    private static Action? _watch;
    private static double _noticeUntil;
    private static Attempt? _attempt;

    /// <summary>The connection being made: what the lobby and the error popups say about it, and how to try again.</summary>
    private sealed record Attempt(bool Host, string? Address, string? Friend, Action Again);

    private static CanvasLayer Layer()
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer)) return _layer;
        _layer = new CanvasLayer { Layer = 110, Name = "Sts2PvpMatch" };
        var notice = GameUi.Full();
        _noticeBack = notice; notice.Visible = false;
        _noticeAt = GameUi.Full(); // moved down while a sign is up
        notice.AddChild(_noticeAt);
        GameUi.OnScreen(_noticeAt, GameUi.Backed(), 510, 120, 900, 76);
        _notice = GameUi.Text("", GameUi.BodySize);
        _notice.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _notice.VerticalAlignment = VerticalAlignment.Center;
        _notice.CustomMinimumSize = new Vector2(860, 0);
        GameUi.OnScreen(_noticeAt, _notice, 530, 120, 860, 76);
        _layer.AddChild(notice);
        ((SceneTree)Engine.GetMainLoop()).Root.CallDeferred(Node.MethodName.AddChild, _layer);
        return _layer;
    }

    // ---------------------------------------------------------------- main menu and lobby

    public static void OnMainMenu(NMainMenu menu)
    {
        MenuScreens.AddMenuLine(menu);
        Layer();
        Verify.GameVerify.OnMainMenu();
        SteamInvites.SelfTest();
        SteamInvites.OnMainMenu();
    }

    /// <summary>TEST: STS2PVP_MATCH=host or join:&lt;ip&gt;, with optional STS2PVP_CHARACTER, STS2PVP_SEED and (host) STS2PVP_MODE=duel. Readies up by itself.</summary>
    public static void StartFromEnvironment()
    {
        var setting = MatchFlow.Setting!;
        bool join = setting.StartsWith("join:");
        if (!join && setting != "host") { MatchFlow.Log($"STS2PVP_MATCH={setting} not understood: use host or join:<ip>"); return; }
        var wanted = System.Environment.GetEnvironmentVariable("STS2PVP_CHARACTER");
        var characters = PortraitRow.Characters;
        PortraitRow.Picked = PortraitRow.ById(wanted);
        _ = ConnectSoonAsync(join ? setting[5..] : null, System.Environment.GetEnvironmentVariable("STS2PVP_SEED"), autoReady: true);
    }

    private static async Task ConnectSoonAsync(string? address, string? seed, bool autoReady)
    {
        try { await OpenPagesAndConnectAsync(address, seed, autoReady); }
        catch (Exception e) { ModEntry.Log.Error("[match] test start: " + e); }
    }

    private static async Task OpenPagesAndConnectAsync(string? address, string? seed, bool autoReady)
    {
        await Task.Delay(4000); // the menu is still fading in
        MatchAutoplay.Shot("menu");
        MenuScreens.Show(MenuScreens.Page.Pvp);
        await Task.Delay(1000);
        MatchAutoplay.Shot("pvp");
        var mode = System.Environment.GetEnvironmentVariable("STS2PVP_MODE") == "duel" ? MatchMode.CustomDuel : MatchMode.Full;
        if (address == null)
        {
            MenuScreens.Show(MenuScreens.Page.HostMode);
            await Task.Delay(1000);
            MatchAutoplay.Shot("mode");
            MenuScreens.ShowHost(mode);
        }
        else MenuScreens.Show(MenuScreens.Page.Join);
        await Task.Delay(1000);
        MatchAutoplay.Shot("setup");
        Connect(address, seed, autoReady, mode);
        await Task.Delay(1500);
        MatchAutoplay.Shot("lobby");
        if (LobbyCheck.Enabled && address == null) await LobbyCheck.Alone();
    }

    /// <summary>Over IP: null to host, else the host's address. The mode is the host's to choose.</summary>
    public static void Connect(string? address, string? seed, bool autoReady, MatchMode mode = MatchMode.Full)
    {
        if (MatchFlow.Busy) return;
        _attempt = new(address == null, address, null, () => Connect(address, seed, autoReady, mode));
        if (address == null) ShowLobby(new("Waiting for an opponent", "Your IP: " + string.Join("\nor ", MatchFlow.LocalAddresses()), "Copy IP",
            () => DisplayServer.ClipboardSet(MatchFlow.LocalAddresses().FirstOrDefault() ?? "")), "Waiting for your opponent to join.");
        else ShowJoining(address);
        _ = MatchFlow.ConnectAsync(address, seed, autoReady, mode);
        _lobby?.ShowSeed(MatchFlow.HostSeed);
        _lobby?.ShowMode(mode);
        if (address == null) _lobby?.ShowRules(MatchFlow.HostRules, host: true);
    }

    public static void HostSteam(string? seed, MatchMode mode)
    {
        if (MatchFlow.Busy) return;
        _attempt = new(true, null, null, () => HostSteam(seed, mode));
        ShowLobby(new("Waiting for a friend", "Invite sent", "Invite", SteamInvites.OpenInviteWindow), "Waiting for your friend to accept.");
        _ = MatchFlow.ConnectSteamAsync(null, seed, mode);
        _lobby?.ShowSeed(MatchFlow.HostSeed);
        _lobby?.ShowMode(mode);
        _lobby?.ShowRules(MatchFlow.HostRules, host: true);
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
        CloseModal();
        _popup = new Popup(Layer(), "PVP invite",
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
        CloseModal();
        _popup = new Popup(Layer(), $"Joining {who}", "Connecting, then checking that both games match.",
            red: new("Cancel", LeaveLobby));
    }

    /// <summary>Hosting or joining failed before there was a link.</summary>
    public static void ShowConnectFailed(string error)
    {
        var a = _attempt;
        if (a == null) return;
        var (title, text) = a.Host ? ("Could not host", error)
            : a.Friend != null ? ($"Couldn't join {a.Friend}", $"Ask them to invite you again.\n{error}")
            : ("Can't reach the host", $"No answer from {a.Address}.\nCheck the address, and that the host is still waiting.\n{error}");
        ShowError(title, text, "Try again", a.Again);
    }

    /// <summary>The link was up, but the match never started.</summary>
    public static void ShowNotStarted(string? detail, string? opponent)
    {
        var a = _attempt;
        bool host = a?.Host == true;
        var name = opponent ?? a?.Friend ?? "Your opponent";
        if (VersionMismatch.TryParse(detail) is { } m)
        {
            CloseModal();
            _popup = new Popup(Layer(),
                m.Mod ? "Your mod builds don't match" : "Your game versions don't match",
                m.Mod ? "You both need to install the same zip." : "You both need the same version of Slay the Spire 2.",
                red: new("Back", CloseModal));
            string Named(string version) => m.Mod ? "Build " + version : version;
            _popup.Compare("You", Named(host ? m.Host : m.Guest), name, Named(host ? m.Guest : m.Host));
        }
        else if (detail?.StartsWith("opponent left") == true)
            ShowError($"{name} left the lobby",
                host ? "The match did not start.\nHost again to wait for a new opponent." : "The match did not start.",
                host ? "Host again" : null, a?.Again);
        else ShowError("The match did not start", detail ?? "The connection was lost.", a != null ? "Try again" : null, a?.Again);
    }

    private static void ShowError(string title, string text, string? againText, Action? again)
    {
        CloseModal();
        _popup = new Popup(Layer(), title, text, red: new("Back", CloseModal),
            green: againText != null && again != null ? new(againText, () => { CloseModal(); again(); }) : null);
    }

    // ---------------------------------------------------------------- during the match

    public static void ShowWaiting(MatchFlow f)
    {
        if (f.Match.Mode == MatchMode.CustomDuel) ShowInRun(f, "Custom Duel", "Your duel starts as soon as your opponent is in.", progress: false);
        else ShowInRun(f, "Act boss beaten", "Your duel starts as soon as your opponent beats theirs.");
    }

    public static void ShowSpectating(MatchFlow f) => ShowInRun(f, "You died", "Your opponent is still climbing. They win if they get further than you did.");

    private static void ShowInRun(MatchFlow f, string title, string text, bool progress = true)
    {
        CloseModal();
        bool armed = false;
        string Body() => text + (armed ? "\n\nPress Forfeit again to give up the match." : progress ? "\n\n" + Opponent(f.Match) : "");
        // No key presses it: two taps of Esc must not lose the match.
        _popup = new Popup(Layer(), title, Body(), red: new("Forfeit", () => { if (armed) f.Match.Forfeit(); else armed = true; }, Hotkey: false));
        _popup.LetControllerFocus(_popup.Red!);
        _liveText = Body;
    }

    public static void ShowDuelResult(MatchFlow f, DuelReport r, Action onContinue)
    {
        var (title, text) = r.Verdict switch
        {
            MatchVerdict.Win => ("You won the duel", "You get an elite reward: gold, a relic and a card."),
            MatchVerdict.Loss => ("You lost the duel", "Your run goes on."),
            _ => ("The duel is a draw", "Nobody gets a reward. Your run goes on."),
        };
        CloseModal();
        _popup = new Popup(Layer(), title, text + "\nYour HP is back to what it was before the duel.", green: new("Continue", onContinue));
    }

    public static void ShowMatchResult(MatchFlow f, MatchResult r, Action toMenu, Action rematch)
    {
        var title = r.Verdict switch
        {
            MatchVerdict.Win => "Victory!", MatchVerdict.Loss => "Defeat", MatchVerdict.Draw => "Draw", _ => "No result",
        };
        bool won = r.Verdict == MatchVerdict.Win, draw = r.Verdict == MatchVerdict.Draw;
        var why = r.Reason switch
        {
            MatchEndReason.FinalDuel when f.Match.Mode == MatchMode.CustomDuel => draw ? "Neither of you won the duel." : won ? "You won the duel." : "Your opponent won the duel.",
            MatchEndReason.FinalDuel => won ? "You won the final duel." : "Your opponent won the final duel.",
            MatchEndReason.Tiebreaker => draw ? "Even the tiebreaker was a tie." : won ? "You won the tiebreaker." : "Your opponent won the tiebreaker.",
            MatchEndReason.RunDeath => draw ? "You both died on the same floor." : won ? "You got further than your opponent." : "Your opponent got further than you.",
            MatchEndReason.Forfeit => won ? "Your opponent quit." : "You quit the match.",
            MatchEndReason.ConnectionLost => "The connection was lost, so nobody wins.",
            MatchEndReason.Error => "The mod hit an error, so nobody wins.",
            MatchEndReason.BadLoadout => "A loadout broke the duel rules, so nobody wins.",
            MatchEndReason.Desync => "The two games no longer agreed, so nobody wins.",
            _ => "The match did not start.",
        };
        HideSigns();
        var menu = new Popup.Choice("Main menu", () => { CloseModal(); toMenu(); });
        CloseModal();
        if (!f.Match.CanRematch) { _popup = new Popup(Layer(), title, why, red: menu); return; }
        _popup = new Popup(Layer(), title, why + "\n\nA rematch takes you both back to the lobby.",
            red: menu, green: new("Rematch", () => { CloseModal(); rematch(); }));
        _watch = () =>
        {
            if (f.Match.CanRematch) return;
            CloseModal();
            _popup = new Popup(Layer(), title, $"{why}\n\n{f.FriendName ?? "Your opponent"} left.", red: menu);
        };
    }

    /// <summary>A message at the top of the screen for a few seconds.</summary>
    public static void Notice(string text)
    {
        Layer();
        _notice!.Text = text; _noticeBack!.Visible = true;
        if (_noticeBack.GetParent() == _layer) _layer!.MoveChild(_noticeBack, -1); // above an open popup
        _noticeUntil = Time.GetTicksMsec() + 8000;
        _ = HideNoticeAsync(); // Refresh only runs during a match
    }

    /// <summary>Takes a notice down early once what it says is over; a different one that has replaced it stays.</summary>
    public static void ClearNotice(string text)
    {
        if (_noticeBack != null && GodotObject.IsInstanceValid(_noticeBack) && _notice!.Text == text) _noticeBack.Visible = false;
    }

    private static async Task HideNoticeAsync()
    {
        await Task.Delay(8100);
        if (_noticeBack != null && GodotObject.IsInstanceValid(_noticeBack) && Time.GetTicksMsec() > _noticeUntil) _noticeBack.Visible = false;
    }

    /// <summary>Every frame while a match exists.</summary>
    public static void Refresh(MatchFlow f)
    {
        Layer();
        if (!MatchFlow.RunActive) RefreshLobby(f);
        if (_popup != null && _liveText != null) _popup.SetBody(_liveText());
        _watch?.Invoke();
        if (_noticeBack!.Visible && Time.GetTicksMsec() > _noticeUntil) _noticeBack.Visible = false;
        bool shown = MatchFlow.RunActive && _popup == null && f.Match.Phase != MatchPhase.Over;
        var duel = f.Match.Phase == MatchPhase.Dueling ? f.Match.Duel : null;
        ShowSigns(f.Match, duel, shown);
    }

    /// <summary>The duel sign in a duel, the opponent's progress the rest of the run; never both.</summary>
    private static void ShowSigns(IMatchSession match, NetDuelSession? duel, bool shown)
    {
        var ui = NRun.Instance?.GlobalUi;
        _duelSign = Hang(_duelSign, ui, shown && duel != null);
        // Not over the duel's last turn, which is still on screen when the match has already moved on.
        _opponentSign = Hang(_opponentSign, ui, shown && duel == null && !MatchFlow.InDuel && match.Mode == MatchMode.Full); // a custom duel has no climb to report
        if (_opponentSign?.Root.Visible == true && _opponentSign.InTheWay) _opponentSign.Root.Visible = false;
        StoneSign? up = _duelSign?.Root.Visible == true ? _duelSign : _opponentSign?.Root.Visible == true ? _opponentSign : null;
        _noticeAt!.OffsetTop = _noticeAt.OffsetBottom = up != null ? up.Root.OffsetBottom - 98 : 0; // clear of the sign
        if (shown && duel != null) _duelSign?.Show(DuelSignText.For(duel, duel.IsTiebreaker, duel.Rules, duel.TurnTime));
        else if (shown) _opponentSign?.Show(Opponent(match));
    }

    /// <summary>Makes the sign the first time it is wanted in a run, and shows or hides it.</summary>
    private static T? Hang<T>(T? sign, NGlobalUi? ui, bool wanted) where T : StoneSign, new()
    {
        // A run that is over, or that a rematch replaced, takes its sign with it.
        if (sign != null && (!GodotObject.IsInstanceValid(sign.Root) || ui != null && sign.Root.GetParent() != ui)) sign = null;
        if (sign == null && wanted && ui != null)
        {
            sign = new T();
            sign.AddTo(ui); // the mod's own popups and notices are on a layer above the whole game
        }
        if (sign == null) return null;
        sign.Root.Visible = wanted && !StoneSign.Covered;
        if (sign.Root.Visible && ui != null) sign.Follow(ui);
        return sign;
    }

    private static void HideSigns()
    {
        foreach (var sign in new StoneSign?[] { _duelSign, _opponentSign })
            if (sign != null && GodotObject.IsInstanceValid(sign.Root)) sign.Root.Visible = false;
        if (_noticeAt != null && GodotObject.IsInstanceValid(_noticeAt)) _noticeAt.OffsetTop = _noticeAt.OffsetBottom = 0;
    }

    private static void RefreshLobby(MatchFlow f)
    {
        if (f.Match.Phase != MatchPhase.Lobby || _attempt == null) return;
        if (!f.Match.CanReady) return;
        // A guest has been looking at "Joining" until the two games agreed.
        if (_lobby == null) ShowLobby(new("", ""), "");
        var name = f.FriendName ?? "Your opponent";
        var other = f.FriendName ?? "your opponent";
        bool ready = f.Match.LocalReady;
        bool custom = f.Match.Mode == MatchMode.CustomDuel;
        var then = custom ? "Build your loadout, then confirm." : "Pick a character, then confirm.";
        var status = ready && f.Match.OpponentReady ? "Starting the match."
            : ready ? $"Waiting for {other}. Go back to change your pick."
            : !f.LoadoutFits ? "Your loadout doesn't fit the rules yet."
            : f.Match.ReadyWithdrawn ? $"{name} changed the rules. Check them, then confirm again."
            : f.Match.OpponentReady ? $"{name} is ready. {then}"
            : _attempt.Host ? $"{name} joined. {then}"
            : $"Connected to {other}. {then}";
        _lobby!.Show(status, f.FriendName ?? "Opponent", PortraitRow.ById(f.Match.OpponentCharacter), ready, f.Match.OpponentReady, f.Match.Seed);
        _lobby.ShowMode(f.Match.Mode);
        _lobby.ShowRules(_attempt.Host ? MatchFlow.HostRules : f.Match.Rules, _attempt.Host);
    }

    private static string Opponent(IMatchSession m) => OpponentText.For(m.Opponent);

    // ---------------------------------------------------------------- closing

    /// <summary>Closes the popup and the lobby, whichever are up.</summary>
    public static void CloseModal()
    {
        _popup?.Close();
        if (_lobby != null && GodotObject.IsInstanceValid(_lobby.Root)) { _lobby.CloseBuilder(); _lobby.Root.QueueFree(); }
        _popup = null; _lobby = null; _liveText = null; _watch = null;
        if (GameUi.UsingController) Callable.From(ActiveScreenContext.Instance.FocusOnDefaultControl).CallDeferred();
    }

    /// <summary>A popup or the lobby is over the game.</summary>
    public static bool Covering => _popup != null || _lobby != null;

    /// <summary>A direction was pressed on a controller: give it something to move from, popup first.</summary>
    public static void FocusPadButton()
    {
        if (_popup != null) _popup.FocusPadButton();
        else _lobby?.FocusForPad();
    }

    /// <summary>The run is starting: let the lobby fade away as the game's own screen goes black under it.</summary>
    public static void FadeOutLobby()
    {
        if (_lobby is not { } lobby) { CloseModal(); return; }
        lobby.CloseBuilder();
        _lobby = null;
        CloseModal();
        lobby.Root.MouseFilter = Control.MouseFilterEnum.Ignore;
        var tween = lobby.Root.CreateTween();
        tween.TweenProperty(lobby.Root, "modulate:a", 0f, 0.8);
        tween.TweenCallback(Callable.From(lobby.Root.QueueFree));
    }

    /// <summary>For the test driver: press the open popup's button.</summary>
    public static bool PressPrimary()
    {
        if (_popup?.Primary is not { } button) return false;
        button.EmitSignal(NClickableControl.SignalName.Released, button);
        return true;
    }

    /// <summary>For the test driver: press the open popup's red button.</summary>
    public static bool PressRed()
    {
        if (_popup?.Red is not { } button) return false;
        button.EmitSignal(NClickableControl.SignalName.Released, button);
        return true;
    }

    public static void CloseAll()
    {
        CloseModal();
        HideSigns();
        if (_noticeBack != null) _noticeBack.Visible = false;
    }
}

/// <summary>The game does not know about our layer, so it would focus a control hidden under it.</summary>
[HarmonyPatch(typeof(ActiveScreenContext), nameof(ActiveScreenContext.FocusOnDefaultControl))]
internal static class CoveredFocusPatch
{
    static bool Prefix()
    {
        if (!MatchUi.Covering) return true;
        GameUi.DropFocus();
        return false;
    }
}

/// <summary>
/// A direction press on a controller. A popup's Forfeit is reached only this way, and so are the lobby's portraits for a
/// controller picked up while the lobby is already open, when nothing in it has focus.
/// </summary>
[HarmonyPatch(typeof(NControllerManager), nameof(NControllerManager._Input))]
internal static class PadDirectionPatch
{
    static void Postfix(NControllerManager __instance, InputEvent inputEvent)
    {
        if (__instance.InputType != InputType.Controller) return; // keyboard arrows are directions too
        if (inputEvent.IsActionPressed(MegaInput.up) || inputEvent.IsActionPressed(MegaInput.down)
            || inputEvent.IsActionPressed(MegaInput.left) || inputEvent.IsActionPressed(MegaInput.right))
            MatchUi.FocusPadButton();
    }
}
