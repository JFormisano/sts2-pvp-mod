using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.Game;

/// <summary>
/// The screens under the main menu: the "PVP" line, the Host and Join banners, and the panel behind each. All three are
/// copies of the game's Multiplayer screen on the menu's own screen stack, so Back, the blur and the controller work as
/// they do there. The banners and their two pictures are that screen's.
/// </summary>
internal static class MenuScreens
{
    public enum Page { Pvp, HostMode, Host, Join }

    private static readonly Dictionary<Page, NMultiplayerSubmenu> Pages = new();
    public const string OursMeta = "pvp", FocusMeta = "pvpFocus";
    private static string _address = "127.0.0.1", _seed = "";
    private static MatchMode _mode = MatchMode.Full; // picked on the way to the Host page

    public static void AddMenuLine(NMainMenu menu)
    {
        var multiplayer = menu.GetNode<NMainMenuTextButton>("MainMenuTextButtons/MultiplayerButton");
        var line = (NMainMenuTextButton)multiplayer.Duplicate();
        line.Name = "PvpButton";
        multiplayer.AddSibling(line);
        line.label!.Text = "PVP";
        Callable.From(() => line.label!.PivotOffset = line.label.Size * 0.5f).CallDeferred();
        line.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(_ => GameUi.Press(() => Show(Page.Pvp))));
        // The menu wired its own lines to the two side markers before this one existed.
        line.Connect(NClickableControl.SignalName.Focused, Callable.From<NMainMenuTextButton>(b =>
            Callable.From(() => { AccessTools.Method(typeof(NMainMenu), "MainMenuButtonFocused").Invoke(menu, new object[] { b }); }).CallDeferred()));
        line.Connect(NClickableControl.SignalName.Unfocused, Callable.From<NMainMenuTextButton>(b =>
            AccessTools.Method(typeof(NMainMenu), "MainMenuButtonUnfocused").Invoke(menu, new object[] { b })));
    }

    /// <summary>Puts a page on top of the main menu's screen stack.</summary>
    public static void Show(Page page)
    {
        var stack = NGame.Instance?.MainMenu?.SubmenuStack;
        if (stack == null) return;
        if (!Pages.TryGetValue(page, out var screen) || !GodotObject.IsInstanceValid(screen) || screen.GetParent() != stack)
            screen = Pages[page] = Build(stack, page);
        if (stack.Peek() != screen) stack.Push(screen);
    }

    public static void ShowHost(MatchMode mode)
    {
        _mode = mode;
        Show(Page.Host);
    }

    private static NMultiplayerSubmenu Build(NSubmenuStack stack, Page page)
    {
        var screen = GameUi.Scene("screens/multiplayer_submenu").Instantiate<NMultiplayerSubmenu>();
        screen.Visible = false;
        screen.SetMeta(OursMeta, true); // before _Ready, so the game's handlers never act on it
        stack.AddChild(screen);
        // With a saved co-op run the game shows Load and Abandon in place of Host. It decides that once, as the screen is made.
        screen.GetNode<Control>("ButtonContainer/HostButton").Visible = true;
        screen.GetNode<Control>("ButtonContainer/LoadButton").Visible = false;
        screen.GetNode<Control>("ButtonContainer/AbandonButton").Visible = false;
        if (page is Page.Pvp or Page.HostMode)
        {
            screen.SetMeta(FocusMeta, screen.GetNode("ButtonContainer/HostButton"));
            if (page == Page.Pvp) FillPvp(screen);
            else FillHostMode(screen);
        }
        else
        {
            screen.GetNode<Control>("ButtonContainer").Visible = false;
            var content = GameUi.Full();
            screen.AddChild(content);
            screen.MoveChild(content, screen.GetNode("BackButton").GetIndex());
            var first = page == Page.Host ? FillHost(screen, content) : FillJoin(content);
            screen.SetMeta(FocusMeta, first);
            screen.VisibilityChanged += () => FocusForController(screen, first);
        }
        return screen;
    }

    private static void FocusForController(Control screen, Control first)
    {
        if (screen.Visible && GameUi.UsingController) Callable.From(first.GrabFocus).CallDeferred();
    }

    private static void FillPvp(NMultiplayerSubmenu screen)
    {
        var host = Banner(screen, "ButtonContainer/HostButton", () => Show(Page.HostMode));
        var join = Banner(screen, "ButtonContainer/JoinButton", () => Show(Page.Join));
        var text = TextUnder(screen);
        GameUi.OnScreen(text, GameUi.Text("You each climb your own run on the same seed and duel after every act boss."), 360, 40, 1200, 34);
        GameUi.OnScreen(text, GameUi.Text("The run is not saved, and leaving it forfeits the match.", GameUi.SmallSize, color: GameUi.Quiet), 360, 985, 1200, 30);
        var build = GameUi.Text("Build " + MatchFlow.ModVersion, GameUi.SmallSize, color: GameUi.Quiet);
        GameUi.OnScreen(text, build, 1380, 1030, 500, 30);
        build.HorizontalAlignment = HorizontalAlignment.Right;
        screen.VisibilityChanged += () =>
        {
            FocusForController(screen, (Control)host);
            if (!screen.Visible) return; // the game rewrites the banners' words on a language change
            Words(host, "Host", "Invite a friend to a match.\nYou pick the seed.");
            Words(join, "Join", "Join a PVP match hosted by a friend.");
        };
    }

    /// <summary>Host asks what to host: the same two banners.</summary>
    private static void FillHostMode(NMultiplayerSubmenu screen)
    {
        var full = Banner(screen, "ButtonContainer/HostButton", () => ShowHost(MatchMode.Full));
        var custom = Banner(screen, "ButtonContainer/JoinButton", () => ShowHost(MatchMode.CustomDuel));
        var text = TextUnder(screen);
        GameUi.OnScreen(text, GameUi.Text("What do you want to host?"), 360, 44, 1200, 34);
        screen.VisibilityChanged += () =>
        {
            FocusForController(screen, (Control)full);
            if (!screen.Visible) return;
            Words(full, "Full match", "Climb all three acts. Duel after every act boss.");
            Words(custom, "Custom Duel", "Build a deck, pick relics and potions, then fight one duel.");
        };
    }

    /// <summary>A place for a banner page's own words, drawn under everything else on it.</summary>
    private static Control TextUnder(Control screen)
    {
        var text = GameUi.Full();
        screen.AddChild(text);
        screen.MoveChild(text, 0);
        return text;
    }

    /// <summary>One of the Multiplayer screen's banners, sent to our page instead of the game's.</summary>
    private static Node Banner(NMultiplayerSubmenu screen, string path, Action opens)
    {
        var banner = screen.GetNode<NSubmenuButton>(path);
        banner.Connect(NClickableControl.SignalName.Released, Callable.From<NButton>(_ => GameUi.Press(opens)));
        return banner;
    }

    private static void Words(Node banner, string title, string description)
    {
        banner.GetNode<MegaLabel>("%Title").SetTextAutoSize(title);
        banner.GetNode<MegaRichTextLabel>("%Description").Text = description;
    }

    // ---------------------------------------------------------------- the two panels

    private static Control FillHost(NMultiplayerSubmenu screen, Control content)
    {
        GameUi.OnScreen(content, GameUi.Stone(), 440, 140, 1040, 800);
        var title = GameUi.Text("", GameUi.TitleSize, bold: true, color: GameUi.Gold);
        GameUi.OnScreen(content, title, 560, 182, 800, 46);
        screen.VisibilityChanged += () => title.Text = _mode == MatchMode.CustomDuel ? "Host a Custom Duel" : "Host a match";
        Button? invite = null;
        if (SteamInvites.Available)
        {
            GameUi.OnScreen(content, GameUi.Text("Play with a Steam friend", GameUi.ButtonSize, bold: true), 560, 262, 800, 40);
            GameUi.OnScreen(content, GameUi.Text("Steam opens its invite window. You wait in the lobby."), 560, 308, 800, 34);
            invite = GameUi.TealButton("Invite a Steam friend", () => MatchUi.HostSteam(_seed, _mode));
            GameUi.OnScreen(content, invite, 740, 375, 440, 80);
            GameUi.OnScreen(content, Divider(), 520, 515, 880, 3);
        }
        GameUi.OnScreen(content, GameUi.Text("Host by IP", GameUi.ButtonSize, bold: true, centered: false), 540, 556, 560, 40);
        GameUi.OnScreen(content, GameUi.Text("For the same network, or two copies on one PC.", GameUi.SmallSize, centered: false), 540, 598, 560, 30);
        var host = GameUi.TealButton("Host by IP", () => MatchUi.Connect(null, _seed, false, _mode));
        GameUi.OnScreen(content, host, 1140, 564, 240, 60);
        GameUi.OnScreen(content, Divider(), 520, 690, 880, 3);
        GameUi.OnScreen(content, GameUi.Text("Seed (optional)", GameUi.ButtonSize, bold: true, centered: false), 540, 747, 400, 40);
        GameUi.OnScreen(content, GameUi.Field(_seed, "Random", t => _seed = t), 1020, 736, 360, 60);
        return invite ?? host;
    }

    private static Control FillJoin(Control content)
    {
        GameUi.OnScreen(content, GameUi.Stone(), 440, 140, 1040, 800);
        GameUi.OnScreen(content, GameUi.Text("Join a match", GameUi.TitleSize, bold: true, color: GameUi.Gold), 560, 182, 800, 46);
        GameUi.OnScreen(content, Divider(), 520, 690, 880, 3);
        GameUi.OnScreen(content, GameUi.Text("Host's IP", GameUi.ButtonSize, bold: true, centered: false), 540, 769, 190, 40);
        var address = GameUi.Field(_address, "host's IP address", t => _address = t);
        GameUi.OnScreen(content, address, 740, 758, 360, 60);
        var join = GameUi.TealButton("Join by IP", () => MatchUi.Connect(_address.Trim(), null, false));
        GameUi.OnScreen(content, join, 1140, 758, 240, 60);
        if (SteamInvites.Available) FriendList.Add(content, join);
        return join;
    }

    private static ColorRect Divider() => GameUi.Box(GameUi.DarkBox);
}

/// <summary>
/// The game's handlers stay connected to the banners of our copies of its screen, and a connection made from C# cannot be
/// taken off again from outside. So they are told to do nothing there.
/// </summary>
[HarmonyPatch]
internal static class GameBannerPatch
{
    static IEnumerable<System.Reflection.MethodBase> TargetMethods() =>
        new[] { "OnHostPressed", "OpenJoinFriendsScreen" }.Select(name => AccessTools.Method(typeof(NMultiplayerSubmenu), name));

    static bool Prefix(NMultiplayerSubmenu __instance) => !__instance.HasMeta(MenuScreens.OursMeta);
}

/// <summary>
/// What the game focuses for a controller on our copies of its screen. Its own answer is a banner that is hidden on Host
/// and Join.
/// </summary>
[HarmonyPatch(typeof(NMultiplayerSubmenu), "InitialFocusedControl", MethodType.Getter)]
internal static class PageFocusPatch
{
    static bool Prefix(NMultiplayerSubmenu __instance, ref Control? __result)
    {
        if (!__instance.HasMeta(MenuScreens.FocusMeta)) return true;
        __result = __instance.GetMeta(MenuScreens.FocusMeta).As<Control>();
        return false;
    }
}
