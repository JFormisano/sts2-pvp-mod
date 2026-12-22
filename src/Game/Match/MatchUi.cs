using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// Match screens, built from plain Godot controls on a layer above the game: menu button and lobby, a status line during the match,
/// and one modal at a time (waiting, spectating, results). Holds no match state.
/// </summary>
internal static class MatchUi
{
    private static CanvasLayer? _layer;
    private static Label? _hud, _notice;
    private static Control? _modal;
    private static Label? _live;            // line of the open modal that is refreshed every frame
    private static Func<string>? _liveText;
    private static Button? _ready, _primary, _invite;
    private static double _noticeUntil;
    private static string _address = "127.0.0.1", _seed = "";
    private static int _character;

    private static CanvasLayer Layer()
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer)) return _layer;
        _layer = new CanvasLayer { Layer = 110, Name = "Sts2PvpMatch" };
        _hud = OutlinedLabel(22); _hud.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop); _hud.OffsetTop = 84;
        _notice = OutlinedLabel(28); _notice.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop); _notice.OffsetTop = 130;
        foreach (var l in new[] { _hud, _notice }) { l.GrowHorizontal = Control.GrowDirection.Both; l.Visible = false; _layer.AddChild(l); }
        ((SceneTree)Engine.GetMainLoop()).Root.CallDeferred(Node.MethodName.AddChild, _layer);
        return _layer;
    }

    private static Label OutlinedLabel(int size)
    {
        var l = new Label { HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeConstantOverride("outline_size", 8);
        l.AddThemeColorOverride("font_outline_color", Colors.Black);
        return l;
    }

    // ---------------------------------------------------------------- main menu and lobby

    public static void AddMenuButton(NMainMenu menu)
    {
        var b = MakeButton("PVP Match", ShowSetup);
        b.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight);
        b.GrowHorizontal = Control.GrowDirection.Begin;
        b.OffsetRight = -40; b.OffsetLeft = -260; b.OffsetTop = 140; b.OffsetBottom = 200;
        menu.AddChild(b);
        if (menu.SubmenuStack.GetParent() == menu) menu.MoveChild(b, menu.SubmenuStack.GetIndex()); // submenus cover it
        SteamInvites.SelfTest();
        SteamInvites.OnMainMenu();
    }

    private static List<CharacterModel> Characters => ModelDb.AllCharacters.ToList();

    /// <summary>TEST: STS2PVP_MATCH=host or join:&lt;ip&gt;, with optional STS2PVP_CHARACTER and STS2PVP_SEED. Readies up by itself.</summary>
    public static void StartFromEnvironment()
    {
        var setting = MatchFlow.Setting!;
        bool join = setting.StartsWith("join:");
        if (!join && setting != "host") { MatchFlow.Log($"STS2PVP_MATCH={setting} not understood: use host or join:<ip>"); return; }
        var wanted = System.Environment.GetEnvironmentVariable("STS2PVP_CHARACTER");
        var character = Characters.FirstOrDefault(c => string.Equals(c.Id.Entry, wanted, StringComparison.OrdinalIgnoreCase)) ?? Characters[0];
        _ = ConnectSoonAsync(join ? setting[5..] : null, character, System.Environment.GetEnvironmentVariable("STS2PVP_SEED"), autoReady: true);
    }

    private static async Task ConnectSoonAsync(string? address, CharacterModel character, string? seed, bool autoReady)
    {
        await Task.Delay(4000); // the menu is still fading in
        MatchAutoplay.Shot("menu");
        ShowSetup();
        await Task.Delay(500);
        MatchAutoplay.Shot("setup");
        Connect(address, character, seed, autoReady);
    }

    private static void ShowSetup()
    {
        var box = Modal("PVP Match", "Each player climbs their own run on the same seed. You duel after every act boss.\nThe run is not saved, and leaving it forfeits the match.\nBuild " + MatchFlow.ModVersion);
        box.AddChild(CharacterRow());
        var seed = Field(_seed, "random"); seed.TextChanged += t => _seed = t;
        box.AddChild(Row("Seed (host)", seed));
        if (SteamInvites.Available) box.AddChild(Buttons(MakeButton("Invite a Steam friend", () => HostSteam(Characters[_character], _seed))));
        var ip = Field(_address, "host's IP address"); ip.TextChanged += t => _address = t;
        box.AddChild(Row("Host's address", ip));
        box.AddChild(Buttons(
            MakeButton("Host", () => Connect(null, Characters[_character], _seed, false)),
            MakeButton("Join", () => Connect(_address.Trim(), Characters[_character], null, false)),
            MakeButton("Close", CloseModal)));
    }

    private static HBoxContainer CharacterRow()
    {
        var pick = new OptionButton();
        pick.AddThemeFontSizeOverride("font_size", 24);
        foreach (var c in Characters) pick.AddItem(c.Title.GetFormattedText());
        pick.Selected = _character;
        pick.ItemSelected += i => _character = (int)i;
        return Row("Character", pick);
    }

    private static void Connect(string? address, CharacterModel character, string? seed, bool autoReady)
    {
        if (MatchFlow.Busy) return;
        var where = address == null
            ? $"Waiting for your opponent to join.\nYour address: {string.Join("  or  ", MatchFlow.LocalAddresses())}"
            : $"Joining {address}...";
        ShowLobby(where);
        _ = MatchFlow.ConnectAsync(address, character, seed, autoReady);
    }

    private static void HostSteam(CharacterModel character, string? seed)
    {
        if (MatchFlow.Busy) return;
        var box = ShowLobby("Waiting for your friend to accept the invite.");
        box.AddChild(Buttons(_invite = MakeButton("Open invite window", SteamInvites.OpenInviteWindow)));
        _ = MatchFlow.ConnectSteamAsync(null, character, seed);
    }

    /// <summary>A friend's invite, waiting for this player to pick a character and join.</summary>
    public static void ShowInvite(string friend, ulong host)
    {
        var box = Modal("PVP invite", $"{friend} invited you to a PVP match.\nThe run is not saved, and leaving it forfeits the match.\nBuild {MatchFlow.ModVersion}");
        box.AddChild(CharacterRow());
        box.AddChild(Buttons(
            MakeButton("Join", () =>
            {
                if (!SteamInvites.CanJoinNow) { CloseModal(); SteamInvites.Offer(host); return; } // a run began under this screen
                if (MatchFlow.Busy) return;
                LeaveSubmenus();
                ShowLobby($"Joining {friend}...");
                _ = MatchFlow.ConnectSteamAsync(host, Characters[_character]);
            }),
            MakeButton("Decline", CloseModal)));
    }

    /// <summary>The run starts from the main menu itself, so close whatever screen is open on it.</summary>
    private static void LeaveSubmenus()
    {
        var menu = NGame.Instance?.MainMenu;
        while (menu?.SubmenuStack.Peek() != null) menu.SubmenuStack.Pop();
    }

    private static VBoxContainer ShowLobby(string where)
    {
        var box = Modal("PVP Match", "");
        Live(box, () => MatchFlow.Current switch
        {
            null => where,
            { Readied: true } f => $"Ready. Waiting for {f.FriendName ?? "your opponent"}.",
            { Match.CanReady: true, FriendName: { } friend } => $"{friend} joined. Press Ready to start, or Cancel.",
            { Match.CanReady: true } => "Connected. Press Ready to start.",
            _ => "Connected. Checking versions...",
        });
        _ready = MakeButton("Ready", () => MatchFlow.Current?.Ready());
        _ready.Disabled = true;
        box.AddChild(Buttons(_ready, MakeButton("Cancel", () => { MatchFlow.CancelLobby(); CloseModal(); })));
        return box;
    }

    public static void ShowLobbyError(string message)
    {
        var box = Modal("PVP Match", message);
        box.AddChild(Buttons(MakeButton("Back", ShowSetup), MakeButton("Close", CloseModal)));
    }

    // ---------------------------------------------------------------- during the match

    public static void ShowWaiting(MatchFlow f)
    {
        var box = Modal("Act boss beaten", "Your duel starts as soon as your opponent beats theirs.");
        Live(box, () => Opponent(f.Match));
        box.AddChild(Buttons(ConfirmButton("Forfeit match", f.Match.Forfeit)));
    }

    public static void ShowSpectating(MatchFlow f)
    {
        var box = Modal("You died", "Your opponent is still climbing. They win if they get further than you did.");
        Live(box, () => Opponent(f.Match));
        box.AddChild(Buttons(ConfirmButton("Forfeit match", f.Match.Forfeit)));
    }

    public static void ShowDuelResult(MatchFlow f, DuelReport r, Action onContinue)
    {
        var (title, text) = r.Verdict switch
        {
            MatchVerdict.Win => ("You won the duel", "You get an elite reward: gold, a relic and a card."),
            MatchVerdict.Loss => ("You lost the duel", "Your run goes on."),
            _ => ("The duel is a draw", "Nobody gets a reward. Your run goes on."),
        };
        var box = Modal(title, text + "\nYour HP is back to what it was before the duel.");
        box.AddChild(Buttons(_primary = MakeButton("Continue", onContinue)));
    }

    public static void ShowMatchResult(MatchResult r, Action toMenu)
    {
        var title = r.Verdict switch
        {
            MatchVerdict.Win => "Victory!", MatchVerdict.Loss => "Defeat", MatchVerdict.Draw => "Draw", _ => "No result",
        };
        bool won = r.Verdict == MatchVerdict.Win, draw = r.Verdict == MatchVerdict.Draw;
        var why = r.Reason switch
        {
            MatchEndReason.FinalDuel => won ? "You won the final duel." : "Your opponent won the final duel.",
            MatchEndReason.Tiebreaker => draw ? "Even the tiebreaker was a tie." : won ? "You won the tiebreaker." : "Your opponent won the tiebreaker.",
            MatchEndReason.RunDeath => draw ? "You both died on the same floor." : won ? "You got further than your opponent." : "Your opponent got further than you.",
            MatchEndReason.Forfeit => won ? "Your opponent quit." : "You quit the match.",
            MatchEndReason.ConnectionLost => "The connection was lost, so nobody wins.",
            MatchEndReason.Error => "The mod hit an error, so nobody wins.",
            MatchEndReason.Desync => "The two games no longer agreed, so nobody wins.",
            _ => "The match did not start.",
        };
        _hud!.Visible = false;
        var box = Modal(title, why);
        box.AddChild(Buttons(MakeButton("Main menu", () => { CloseModal(); toMenu(); })));
    }

    /// <summary>A message at the top of the screen for a few seconds.</summary>
    public static void Notice(string text)
    {
        Layer();
        _notice!.Text = text; _notice.Visible = true;
        if (_notice.GetParent() == _layer) _layer!.MoveChild(_notice, -1); // above an open modal
        _noticeUntil = Time.GetTicksMsec() + 8000;
        _ = HideNoticeAsync(); // Refresh only runs during a match
    }

    private static async Task HideNoticeAsync()
    {
        await Task.Delay(8100);
        if (_notice != null && GodotObject.IsInstanceValid(_notice) && Time.GetTicksMsec() > _noticeUntil) _notice.Visible = false;
    }

    /// <summary>Every frame while a match exists.</summary>
    public static void Refresh(MatchFlow f)
    {
        Layer();
        if (_invite != null) _invite.Visible = false; // a match exists, so the friend is here
        if (_ready != null) _ready.Disabled = !f.Match.CanReady || f.Readied;
        if (_live != null) _live.Text = _liveText!();
        if (_notice!.Visible && Time.GetTicksMsec() > _noticeUntil) _notice.Visible = false;
        _hud!.Visible = MatchFlow.RunActive && _modal == null && f.Match.Phase != MatchPhase.Over;
        if (_hud.Visible) _hud.Text = f.Match.Phase == MatchPhase.Dueling && f.Match.Duel is { } d ? DuelLine(d) : Opponent(f.Match);
    }

    private static string DuelLine(NetDuelSession d) => (d.IsTiebreaker ? "Tiebreaker" : $"Duel turn {d.Turn}") + d.Phase switch
    {
        AdapterPhase.Planning => $": {(int)Math.Ceiling(d.TimeRemaining.TotalSeconds)} s left",
        AdapterPhase.WaitingForOpponent or AdapterPhase.NotStarted => ": waiting for your opponent",
        _ => "",
    };

    private static string Opponent(IMatchSession m)
    {
        var o = m.Opponent;
        if (o.Act < 1) return "Opponent: starting";
        return $"Opponent: act {o.Act}, floor {o.Floor}" + (o.Dead ? " (died)" : o.ActFinished ? " (beat the boss)" : "");
    }

    // ---------------------------------------------------------------- building blocks

    public static void CloseModal()
    {
        if (_modal != null && GodotObject.IsInstanceValid(_modal)) _modal.QueueFree();
        _modal = null; _live = null; _liveText = null; _ready = null; _primary = null; _invite = null;
    }

    /// <summary>For the test driver: press the open result screen's Continue button.</summary>
    public static bool PressPrimary()
    {
        if (_primary == null) return false;
        _primary.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }

    public static void CloseAll()
    {
        CloseModal();
        if (_hud != null) _hud.Visible = false;
        if (_notice != null) _notice.Visible = false;
    }

    /// <summary>Opens a modal (replacing the current one) and returns the box to add rows to.</summary>
    private static VBoxContainer Modal(string title, string text)
    {
        var layer = Layer();
        CloseModal();
        var dim = new ColorRect { Color = new Color(0, 0, 0, 0.75f), MouseFilter = Control.MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer();
        var solid = new StyleBoxFlat { BgColor = new Color(0.1f, 0.12f, 0.15f) };
        solid.SetCornerRadiusAll(12);
        panel.AddThemeStyleboxOverride("panel", solid);
        var margin = new MarginContainer();
        foreach (var side in new[] { "margin_left", "margin_right", "margin_top", "margin_bottom" }) margin.AddThemeConstantOverride(side, 32);
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(640, 0) };
        box.AddThemeConstantOverride("separation", 20);
        dim.AddChild(center); center.AddChild(panel); panel.AddChild(margin); margin.AddChild(box);
        box.AddChild(Text(title, 40));
        if (text.Length > 0) box.AddChild(Text(text, 24));
        layer.AddChild(dim);
        _modal = dim;
        return box;
    }

    private static void Live(VBoxContainer box, Func<string> text)
    {
        _liveText = text;
        _live = Text(text(), 24);
        box.AddChild(_live);
    }

    private static Label Text(string text, int size)
    {
        var l = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        l.AddThemeFontSizeOverride("font_size", size);
        return l;
    }

    private static Button MakeButton(string text, Action onPressed)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(180, 56) };
        b.AddThemeFontSizeOverride("font_size", 26);
        b.Pressed += () =>
        {
            try { onPressed(); } catch (Exception e) { ModEntry.Log.Error("[match] button: " + e); }
        };
        return b;
    }

    /// <summary>Needs a second press, so one stray click cannot lose the match.</summary>
    private static Button ConfirmButton(string text, Action onConfirmed)
    {
        Button? b = null; bool armed = false;
        b = MakeButton(text, () => { if (armed) onConfirmed(); else { armed = true; b!.Text = "Press again to forfeit"; } });
        return b;
    }

    private static LineEdit Field(string text, string placeholder)
    {
        var e = new LineEdit { Text = text, PlaceholderText = placeholder };
        e.AddThemeFontSizeOverride("font_size", 24);
        return e;
    }

    private static HBoxContainer Row(string label, Control field)
    {
        var row = new HBoxContainer();
        var l = Text(label, 24); l.HorizontalAlignment = HorizontalAlignment.Left; l.CustomMinimumSize = new Vector2(220, 0);
        field.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(l); row.AddChild(field);
        return row;
    }

    private static HBoxContainer Buttons(params Button[] buttons)
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 16);
        foreach (var b in buttons) row.AddChild(b);
        return row;
    }
}
