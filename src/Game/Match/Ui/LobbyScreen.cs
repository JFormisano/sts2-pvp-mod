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
    private Button? _sideButton;
    private bool _canReady;

    public LobbyScreen(Node layer, Side waiting, string status, Action ready, Action back)
    {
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
        GameUi.AddBackRibbon(Root, back);
        _confirm = GameUi.ConfirmRibbon(Root, ready);
        ShowCharacter(PortraitRow.Picked);
        if (waiting.ButtonText == null) _portraits.FocusForController();
    }

    public void FocusForPad()
    {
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
    }

    /// <summary>The custom duel's limits: the host can change them, the guest reads them. Does nothing in a full match.</summary>
    public void ShowRules(CustomDuelRules rules, bool host)
    {
        if (!_mode.Visible) return;
        _rules ??= new RulesPanel(Root, host);
        _rules.Show(rules);
    }

    public void ShowSeed(string? seed) => _seed.Text = seed == null ? "" : "Seed " + seed;

    /// <summary>Every frame once there is a link: who the other player is, what they picked and who is ready.</summary>
    public void Show(string status, string opponent, CharacterModel character, bool ready, bool opponentReady, string? seed)
    {
        if (_status.Text != status) _status.Text = status;
        _opponentName.Text = opponent;
        _opponentName.AddThemeColorOverride("font_color", GameUi.Rival);
        if (_opponent?.Id != character.Id)
        {
            _opponent = character;
            _opponentIcon.Texture = character.IconTexture;
            _opponentLine.Text = character.Title.GetFormattedText();
        }
        _myCheck.Visible = ready;
        _opponentCheck.Visible = opponentReady;
        ShowSeed(seed);
        _portraits.Show(character, ready);
        if (_sideButton != null)
        {
            _sideButton.QueueFree(); // the friend is here
            _sideButton = null;
            _list.Size = new Vector2(440, 186);
            _portraits.FocusForController();
        }
        bool canReady = !ready;
        if (canReady != _canReady)
        {
            _canReady = canReady;
            if (canReady) _confirm.Enable();
            else _confirm.Disable();
        }
    }
}
