using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.Game;

/// <summary>
/// The wait between connecting and the run, laid out like the game's co-op character select: your character's art and
/// details (both lifted from the game's own screen), who is here, and the ribbons to leave or be ready.
/// </summary>
internal sealed class LobbyScreen
{
    /// <param name="ButtonText">The teal button under the player list, or null for none.</param>
    public record struct Side(string Name, string Text, string? ButtonText = null, Action? Button = null);

    public Control Root { get; }
    private readonly Label _status, _opponentName, _opponentLine, _seed;
    private readonly Panel _list, _modeBack;
    private readonly Label _mode;
    private readonly TextureRect _myCheck, _opponentCheck, _myIcon, _opponentIcon, _relicIcon, _relicOutline;
    private readonly Label _myLine;
    private readonly Control _art, _info;
    private Control? _background;
    private readonly PortraitRow _portraits;
    private RulesPanel? _rules;
    // For the test driver.
    public RulesPanel? Rules => _rules;
    public string Status => _status.Text;
    private CharacterModel? _opponent;
    private readonly NConfirmButton _confirm;
    private readonly Control _dimmedConfirm; // in the ribbon's place while the loadout does not fit
    private Button? _sideButton;
    private bool _canReady;
    private readonly Node _layer;
    private readonly NBackButton _back;
    // Custom duel only: the way to the builder, and what is in the loadout or what does not fit.
    private Button? _build;
    private RichTextLabel? _summary;
    private DeckBuilder? _builder;
    private CustomDuelRules _duelRules = new();
    private CharacterModel? _rival;
    private bool _ready, _fits = true, _rivalNamed, _statusRed;
    public bool LoadoutFits => _fits;
    public DeckBuilder? Builder => _builder;
    public Button? BuildButton => _build;
    public string Summary => _summary?.GetParsedText() ?? "";
    public bool ReadyEnabled => _canReady;
    public string Look =>
        $"ribbon {(_confirm.IsEnabled ? "live" : _dimmedConfirm.IsVisibleInTree() ? "dimmed" : "hidden")}, "
        + $"status {(_status.GetThemeColor("font_color") == GameUi.Rival ? "red" : "plain")}";

    public LobbyScreen(Node layer, Side waiting, string status, Action ready, Action back)
    {
        _layer = layer;
        Root = GameUi.Box(Colors.Black);
        Root.MouseFilter = Control.MouseFilterEnum.Stop;
        Root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Root.ClipContents = true;
        layer.AddChild(Root);
        GameUi.DropFocus();
        var screen = GameUi.Scene("screens/character_select_screen").Instantiate<Control>();
        _art = screen.GetNode<Control>("AnimatedBg");
        _info = screen.GetNode<Control>("InfoPanel");
        screen.RemoveChild(_art);
        screen.RemoveChild(_info);
        screen.Free();
        Root.AddChild(_art);
        Root.AddChild(_info);
        _relicIcon = _info.GetNode<TextureRect>("VBoxContainer/Relic/Icon");
        _relicOutline = _info.GetNode<TextureRect>("VBoxContainer/Relic/Icon/Outline");

        float more = 30 * waiting.Text.Count(c => c == '\n'); // a PC with several addresses lists one to a line
        _list = GameUi.Place(Root, GameUi.Backed(), 20, 24, 440, (waiting.ButtonText != null ? 270 : 186) + more);
        AddPlayer(40, out var myName, out _myLine, out _myIcon);
        myName.Text = SteamInvites.Available ? SteamInvites.MyName : "You";
        myName.AddThemeColorOverride("font_color", GameUi.Gold);
        AddPlayer(124, out _opponentName, out _opponentLine, out _opponentIcon);
        _opponentName.Text = waiting.Name;
        _opponentName.AddThemeColorOverride("font_color", GameUi.Quiet);
        _opponentLine.Text = waiting.Text;
        _myCheck = AddCheck(60);
        _opponentCheck = AddCheck(144);
        if (waiting.ButtonText is { } text)
        {
            _sideButton = GameUi.TealButton(text, waiting.Button!);
            GameUi.Place(Root, _sideButton, 40, 214 + more, 240, 60);
            if (GameUi.UsingController) Callable.From(_sideButton.GrabFocus).CallDeferred();
        }

        GameUi.OnScreen(Root, GameUi.Backed(), 610, 30, 700, 60);
        _status = GameUi.Text(status, GameUi.BodySize);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.VerticalAlignment = VerticalAlignment.Center;
        _status.CustomMinimumSize = new Vector2(680, 0);
        GameUi.OnScreen(Root, _status, 620, 30, 680, 60);
        _modeBack = GameUi.OnScreen(Root, GameUi.Backed(), 835, 100, 250, 44);
        _mode = GameUi.Text("Custom Duel", GameUi.BodySize, bold: true, color: GameUi.Gold);
        _mode.VerticalAlignment = VerticalAlignment.Center;
        GameUi.OnScreen(Root, _mode, 835, 100, 250, 44);
        ShowMode(MatchMode.Full);
        _seed = GameUi.Text("", GameUi.SmallSize, color: GameUi.Cream);
        GameUi.OnScreen(Root, _seed, 1480, 1030, 400, 30);
        _seed.HorizontalAlignment = HorizontalAlignment.Right;

        _portraits = new PortraitRow(Root, Pick);
        _back = GameUi.AddBackRibbon(Root, back);
        _dimmedConfirm = GameUi.DimmedConfirmRibbon(Root);
        _confirm = GameUi.ConfirmRibbon(Root, ready);
        ShowCharacter(PortraitRow.Picked);
        if (waiting.ButtonText == null) _portraits.FocusForController();
    }

    public void FocusForPad()
    {
        if (_builder != null) { _builder.FocusForPad(); return; }
        var focused = Root.GetViewport().GuiGetFocusOwner();
        if (focused == null || !Root.IsAncestorOf(focused)) _portraits.FocusForController();
    }

    private void Pick(CharacterModel character)
    {
        MatchFlow.Pick(character);
        ShowCharacter(character);
    }

    private TextureRect AddCheck(float y) => GameUi.Place(Root, new TextureRect
    {
        Texture = ResourceLoader.Load<Texture2D>("res://images/atlases/compressed.sprites/confirm_button_tick.tres"),
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        SelfModulate = GameUi.ReadyGreen,
        Visible = false,
    }, 60, y, 40, 40);

    /// <summary>The picked character's art, details and place in the player list.</summary>
    private void ShowCharacter(CharacterModel character)
    {
        _myIcon.Texture = character.IconTexture;
        _myLine.Text = character.Title.GetFormattedText();
        ShowLoadout();
        _background?.QueueFree();
        _background = GameUi.Scene($"screens/char_select/char_select_bg_{character.Id.Entry.ToLowerInvariant()}").Instantiate<Control>();
        _art.AddChild(_background);

        var info = _info;
        var relic = character.StartingRelics[0];
        const string box = "VBoxContainer/";
        GameUi.Label(info, box + "Name").SetTextAutoSize(new LocString("characters", character.CharacterSelectTitle).GetFormattedText());
        GameUi.Label(info, box + "HpGoldSpacer/HpGold/Hp/Label").SetTextAutoSize($"{character.StartingHp}/{character.StartingHp}");
        GameUi.Label(info, box + "HpGoldSpacer/HpGold/Gold/Label").SetTextAutoSize($"{character.StartingGold}");
        GameUi.Rich(info, box + "DescriptionLabel").Text = new LocString("characters", character.CharacterSelectDesc).GetFormattedText();
        GameUi.Rich(info, box + "Relic/Name/RichTextLabel").Text = relic.Title.GetFormattedText();
        GameUi.Rich(info, box + "Relic/Description").Text = relic.DynamicDescription.GetFormattedText();
        _relicIcon.Texture = relic.Icon;
        _relicOutline.Texture = relic.IconOutline;
    }

    private void AddPlayer(float y, out Label name, out Label line, out TextureRect icon)
    {
        var face = GameUi.Place(Root, GameUi.RoundBox(new Color(0, 0, 0, 0.45f), 26), 54, y + 10, 52, 52);
        icon = GameUi.Place(face, new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered }, 2, 2, 48, 48);
        name = GameUi.Place(Root, GameUi.Text("", GameUi.BodySize, centered: false), 122, y + 2, 330, 34);
        line = GameUi.Place(Root, GameUi.Text("", GameUi.SmallSize, centered: false), 122, y + 38, 330, 30);
        name.ClipText = true;
    }

    /// <summary>A full match is the usual thing and says nothing.</summary>
    public void ShowMode(MatchMode mode)
    {
        _mode.Visible = _modeBack.Visible = mode == MatchMode.CustomDuel;
        if (_rules != null) _rules.Root.Visible = _mode.Visible;
        if (_build != null) _build.Visible = _summary!.Visible = _mode.Visible;
    }

    /// <summary>The custom duel's limits: the host can change them, the guest reads them. Does nothing in a full match.
    /// Called every frame, so the panel and the loadout are only looked at again when the limits differ.</summary>
    public void ShowRules(CustomDuelRules rules, bool host)
    {
        if (!_mode.Visible) return;
        if (_rules == null || rules != _duelRules)
        {
            _duelRules = rules;
            _rules ??= new RulesPanel(Root, host, () => ShowRules(MatchFlow.HostRules, host: true));
            _rules.Show(rules);
            if (_build == null) AddBuildButton();
            ShowLoadout();
        }
        _builder?.Show(rules, _rival);
    }

    private void AddBuildButton()
    {
        _build = GameUi.TealButton("Build your loadout", OpenBuilder);
        _build.AddThemeFontSizeOverride("font_size", 32);
        GameUi.OnScreen(Root, _build, 318, 744, 480, 84);
        _summary = GameUi.Problem(24, 640);
        GameUi.OnScreen(Root, _summary, 238, 838, 640, 32);
        _portraits.LinkAbove(_build);
    }

    private void ShowLoadout()
    {
        if (_build == null) return;
        var character = PortraitRow.Picked;
        var draft = GameLoadouts.Draft(character.Id.Entry);
        var problems = MatchFlow.LoadoutProblems(_duelRules);
        _fits = problems.Count == 0;
        int cards = draft?.Cards.Count ?? 0;
        static string Many(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";
        var text = _fits
            ? $"[center]{Many(cards, "card")}, {Many(draft?.Relics.Count ?? 0, "relic")}, {Many(draft?.Potions.Count ?? 0, "potion")}[/center]"
            : GameUi.ProblemMarkup(problems[0]);
        if (_summary!.Text != text) _summary.Text = text;
        _build.Disabled = _ready; // what was readied is what goes into the duel
    }

    public void OpenBuilder()
    {
        if (_builder != null || _ready) return;
        var character = PortraitRow.Picked;
        if (GameLoadouts.Draft(character.Id.Entry) is not { } draft) return;
        EnableConfirm(false);
        _back.Disable(); // both ribbons listen for keys even while hidden
        Root.Visible = false;
        _builder = new DeckBuilder(_layer, character, draft, _duelRules, () => Callable.From(CloseBuilder).CallDeferred());
        _builder.Show(_duelRules, _rival);
    }

    public void CloseBuilder()
    {
        if (_builder == null) return;
        _builder.Close();
        _builder = null;
        if (!GodotObject.IsInstanceValid(Root)) return;
        Root.Visible = true;
        _back.Enable();
        ShowLoadout();
        if (GameUi.UsingController) Callable.From(_build!.GrabFocus).CallDeferred();
    }

    private void EnableConfirm(bool canReady)
    {
        if (canReady == _canReady) return;
        _canReady = canReady;
        if (canReady) _confirm.Enable();
        else _confirm.Disable();
    }

    public void ShowSeed(string? seed) => _seed.Text = seed == null ? "" : "Seed " + seed;

    /// <summary>Every frame once there is a link: who the other player is, what they picked and who is ready.</summary>
    public void Show(string status, string opponent, CharacterModel character, bool ready, bool opponentReady, string? seed)
    {
        if (_status.Text != status) _status.Text = status;
        _opponentName.Text = opponent;
        // Setting a color again, even the same one, makes Godot lay the label out again.
        if (!_rivalNamed) _opponentName.AddThemeColorOverride("font_color", GameUi.Rival);
        _rivalNamed = true;
        if (_opponent?.Id != character.Id)
        {
            _opponent = character;
            _opponentIcon.Texture = character.IconTexture;
            _opponentLine.Text = character.Title.GetFormattedText();
        }
        _rival = character;
        _ready = ready;
        if (_build != null) _build.Disabled = ready; // what was readied is what goes into the duel
        _myCheck.Visible = ready;
        _opponentCheck.Visible = opponentReady;
        ShowSeed(seed);
        _portraits.Show(character, ready);
        if (_sideButton != null)
        {
            _sideButton.QueueFree(); // the friend is here
            _sideButton = null;
            _list.Size = new Vector2(440, 186);
            if (_builder == null) _portraits.FocusForController();
        }
        bool unfit = !ready && !_fits && _mode.Visible;
        if (unfit != _statusRed) _status.AddThemeColorOverride("font_color", unfit ? GameUi.Rival : GameUi.Cream);
        _statusRed = unfit;
        _dimmedConfirm.Visible = unfit;
        EnableConfirm(!ready && _fits && _builder == null);
    }
}
