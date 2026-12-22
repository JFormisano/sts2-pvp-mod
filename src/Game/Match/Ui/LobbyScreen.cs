using Godot;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;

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
    private readonly Panel _list, _opponentFace;
    private readonly TextureRect _myCheck;
    private readonly NConfirmButton _confirm;
    private Button? _sideButton;
    private bool _canReady;

    public LobbyScreen(Node layer, CharacterModel character, Side waiting, string status, Action ready, Action leave)
    {
        Root = GameUi.Box(Colors.Black);
        Root.MouseFilter = Control.MouseFilterEnum.Stop;
        Root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Root.ClipContents = true;
        layer.AddChild(Root);
        GameUi.DropFocus();
        AddArtAndDetails(character);

        float more = 30 * waiting.Text.Count(c => c == '\n'); // a PC with several addresses lists one to a line
        _list = GameUi.Place(Root, GameUi.Backed(), 20, 24, 440, (waiting.ButtonText != null ? 270 : 186) + more);
        AddPlayer(40, out var myName, out var myLine, out _, character.IconTexture);
        myName.Text = SteamInvites.Available ? SteamInvites.MyName : "You";
        myName.AddThemeColorOverride("font_color", GameUi.Gold);
        myLine.Text = character.Title.GetFormattedText();
        AddPlayer(124, out _opponentName, out _opponentLine, out _opponentFace, null);
        _opponentName.Text = waiting.Name;
        _opponentName.AddThemeColorOverride("font_color", GameUi.Quiet);
        _opponentLine.Text = waiting.Text;
        _myCheck = GameUi.Place(Root, new TextureRect
        {
            Texture = ResourceLoader.Load<Texture2D>("res://images/atlases/compressed.sprites/confirm_button_tick.tres"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            SelfModulate = GameUi.ReadyGreen,
            Visible = false,
        }, 60, 60, 40, 40);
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
        _seed = GameUi.Text("", GameUi.SmallSize, color: GameUi.Cream);
        GameUi.OnScreen(Root, _seed, 1480, 1030, 400, 30);
        _seed.HorizontalAlignment = HorizontalAlignment.Right;

        _ = new PortraitRow(Root, locked: true);
        GameUi.AddBackRibbon(Root, leave);
        _confirm = GameUi.ConfirmRibbon(Root, ready);
    }

    private void AddArtAndDetails(CharacterModel character)
    {
        var screen = GameUi.Scene("screens/character_select_screen").Instantiate<Control>();
        var art = screen.GetNode<Control>("AnimatedBg");
        var info = screen.GetNode<Control>("InfoPanel");
        screen.RemoveChild(art);
        screen.RemoveChild(info);
        screen.Free();
        Root.AddChild(art);
        art.AddChild(GameUi.Scene($"screens/char_select/char_select_bg_{character.Id.Entry.ToLowerInvariant()}").Instantiate<Control>());
        Root.AddChild(info);

        var relic = character.StartingRelics[0];
        const string box = "VBoxContainer/";
        GameUi.Label(info, box + "Name").SetTextAutoSize(new LocString("characters", character.CharacterSelectTitle).GetFormattedText());
        GameUi.Label(info, box + "HpGoldSpacer/HpGold/Hp/Label").SetTextAutoSize($"{character.StartingHp}/{character.StartingHp}");
        GameUi.Label(info, box + "HpGoldSpacer/HpGold/Gold/Label").SetTextAutoSize($"{character.StartingGold}");
        GameUi.Rich(info, box + "DescriptionLabel").Text = new LocString("characters", character.CharacterSelectDesc).GetFormattedText();
        GameUi.Rich(info, box + "Relic/Name/RichTextLabel").Text = relic.Title.GetFormattedText();
        GameUi.Rich(info, box + "Relic/Description").Text = relic.DynamicDescription.GetFormattedText();
        info.GetNode<TextureRect>(box + "Relic/Icon").Texture = relic.Icon;
        info.GetNode<TextureRect>(box + "Relic/Icon/Outline").Texture = relic.IconOutline;
    }

    private void AddPlayer(float y, out Label name, out Label line, out Panel face, Texture2D? icon)
    {
        face = GameUi.Place(Root, GameUi.RoundBox(new Color(0, 0, 0, 0.45f), 26), 54, y + 10, 52, 52);
        if (icon != null)
            GameUi.Place(face, new TextureRect { Texture = icon, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered }, 2, 2, 48, 48);
        name = GameUi.Place(Root, GameUi.Text("", GameUi.BodySize, centered: false), 122, y + 2, 330, 34);
        line = GameUi.Place(Root, GameUi.Text("", GameUi.SmallSize, centered: false), 122, y + 38, 330, 30);
        name.ClipText = true;
    }

    /// <summary>Every frame once there is a link: who the other player is and whether this player may be ready.</summary>
    public void Show(string status, string opponent, string opponentLine, bool canReady, bool readied, string? seed)
    {
        if (_status.Text != status) _status.Text = status;
        _opponentName.Text = opponent;
        _opponentName.AddThemeColorOverride("font_color", GameUi.Rival);
        _opponentLine.Text = opponentLine;
        _myCheck.Visible = readied;
        _seed.Text = seed == null ? "" : "Seed " + seed;
        if (_sideButton != null)
        {
            _sideButton.QueueFree(); // the friend is here
            _sideButton = null;
            _list.Size = new Vector2(440, 186);
        }
        if (canReady != _canReady)
        {
            _canReady = canReady;
            if (canReady) _confirm.Enable();
            else _confirm.Disable();
        }
    }
}
