using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;

namespace Sts2Pvp.Game;

/// <summary>
/// The lobby's row of the game's character portraits: your pick, and the other player's in red. The last pick is
/// remembered. There is no game lobby behind them, so <see cref="PortraitIconsPatch"/> keeps the game's per-player
/// icons off and the row draws its own pawns.
/// </summary>
internal sealed class PortraitRow : ICharacterSelectButtonDelegate
{
    public static IReadOnlyList<CharacterModel> Characters => ModelDb.AllCharacters.ToList();
    private static string? _picked;
    public static CharacterModel Picked { get => ById(_picked); set => _picked = value.Id.Entry; }
    /// <summary>The character with this id, or the first one for an id the game does not know.</summary>
    public static CharacterModel ById(string? id) =>
        ModelDb.AllCharacters.FirstOrDefault(c => string.Equals(c.Id.Entry, id, StringComparison.OrdinalIgnoreCase))
        ?? ModelDb.AllCharacters.First(); // asked every frame in the lobby, so no list is made

    private const float Width = 580, Height = 148;
    private readonly Action<CharacterModel> _onPick;
    private readonly List<(NCharacterSelectButton Button, Panel Frame)> _buttons = new();
    private CharacterModel? _opponent;
    private bool _locked, _built;

    StartRunLobby ICharacterSelectButtonDelegate.Lobby => null!;

    public PortraitRow(Control parent, Action<CharacterModel> onPick)
    {
        _onPick = onPick;
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 20);
        GameUi.OnScreen(parent, row, 960 - Width / 2, 872, Width, Height);

        var scene = GameUi.Scene("screens/char_select/char_select_button");
        foreach (var character in Characters)
        {
            var button = scene.Instantiate<NCharacterSelectButton>();
            row.AddChild(button);
            button.Init(character, this);
            button.DebugUnlock(); // a match has everything unlocked
            var frame = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
            var edge = new StyleBoxFlat { DrawCenter = false, BorderColor = GameUi.Rival };
            edge.SetBorderWidthAll(6);
            frame.AddThemeStyleboxOverride("panel", edge);
            button.AddChild(frame);
            frame.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _buttons.Add((button, frame));
        }
        Mine.Select();
        _built = true;
        Refresh();
    }

    private NCharacterSelectButton Mine => _buttons.First(b => b.Button.Character.Id == Picked.Id).Button;

    /// <param name="opponent">The other player's pick, or null while there is none.</param>
    /// <param name="locked">Ready: the pick cannot change.</param>
    public void Show(CharacterModel? opponent, bool locked)
    {
        if (opponent?.Id == _opponent?.Id && locked == _locked) return;
        bool unlocked = _locked && !locked;
        _opponent = opponent;
        _locked = locked;
        if (locked) GameUi.DropFocus(); // a controller must not move a pick that is locked
        Refresh();
        if (unlocked) FocusForController();
    }

    private Control? _above;

    /// <summary>Up from a portrait goes to <paramref name="above"/>, and down from it comes back to your pick.</summary>
    public void LinkAbove(Control above)
    {
        foreach (var (button, _) in _buttons) button.FocusNeighborTop = button.GetPathTo(above);
        _above = above;
        LinkDown();
    }

    /// <summary>A controller picks a portrait just by reaching it, so down must follow the pick.</summary>
    private void LinkDown()
    {
        if (_above != null) _above.FocusNeighborBottom = _above.GetPathTo(Mine);
    }

    public void FocusForController()
    {
        if (GameUi.UsingController && !_locked) Callable.From(Mine.GrabFocus).CallDeferred();
    }

    private void Refresh()
    {
        var mine = Mine;
        LinkDown();
        foreach (var (button, frame) in _buttons)
        {
            bool isMine = button == mine, theirs = button.Character.Id == _opponent?.Id;
            if (_locked) button.Disable(); else button.Enable();
            button.FocusMode = _locked ? Control.FocusModeEnum.None : Control.FocusModeEnum.All;
            button.Modulate = _locked && !isMine && !theirs ? new Color(1, 1, 1, 0.4f) : Colors.White;
            frame.Visible = theirs && !isMine; // on the same pick your gold border stays, with both pawns under it

            var pawns = button.GetNode<Control>("%PlayerIconContainer");
            foreach (var old in pawns.GetChildren()) { pawns.RemoveChild(old); old.QueueFree(); }
            if (isMine) AddPawn(pawns, GameUi.Gold);
            if (theirs) AddPawn(pawns, GameUi.Rival);
        }
    }

    private static void AddPawn(Control pawns, Color color)
    {
        var pawn = GameUi.Scene("screens/char_select/char_select_player_icon").Instantiate<TextureRect>();
        pawn.Modulate = color;
        pawns.AddChild(pawn);
    }

    /// <summary>The game calls this as a portrait is clicked, or reached with a controller.</summary>
    public void SelectCharacter(NCharacterSelectButton button, CharacterModel character)
    {
        if (!_built) return;
        if (_locked) { button.Deselect(); return; }
        Picked = character;
        foreach (var (other, _) in _buttons)
            if (other != button) other.Deselect();
        SfxCmd.Play(character.CharacterSelectSfx);
        Refresh();
        _onPick(character);
    }
}

[HarmonyPatch(typeof(NCharacterSelectButton), "RefreshPlayerIcons")]
internal static class PortraitIconsPatch
{
    /// <summary>The game reads its lobby here to count players. Our rows have none.</summary>
    static bool Prefix(ICharacterSelectButtonDelegate? ____delegate) => ____delegate is not PortraitRow;
}
