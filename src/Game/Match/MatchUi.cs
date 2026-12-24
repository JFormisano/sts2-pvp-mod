using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// Which match screen is up: the menu screens (<see cref="MenuScreens"/>), and on a layer above the game the lobby, one popup
/// at a time, a status line during the match and passing notices. Holds no match state.
/// </summary>
internal static partial class MatchUi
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

    // ---------------------------------------------------------------- main menu

    public static void OnMainMenu(NMainMenu menu)
    {
        MenuScreens.AddMenuLine(menu);
        Layer();
        Verify.GameVerify.OnMainMenu();
        SteamInvites.SelfTest();
        SteamInvites.OnMainMenu();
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
