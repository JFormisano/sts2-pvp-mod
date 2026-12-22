using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;

namespace Sts2Pvp.Game;

/// <summary>
/// The game's character portraits in a row. The last pick is remembered across screens. There is no game lobby behind them,
/// so <see cref="PortraitIconsPatch"/> keeps the game's per-player icons off and the row draws its own pawn.
/// </summary>
internal sealed class PortraitRow : ICharacterSelectButtonDelegate
{
    public static IReadOnlyList<CharacterModel> Characters => ModelDb.AllCharacters.ToList();
    private static int _picked;
    public static CharacterModel Picked => Characters[_picked];

    private const float Width = 580, Height = 148;
    private readonly Action<CharacterModel>? _onPick;
    private readonly bool _locked;
    private bool _ready;

    StartRunLobby ICharacterSelectButtonDelegate.Lobby => null!;

    /// <param name="locked">Shows the pick and lets nothing change it.</param>
    public PortraitRow(Control parent, bool locked = false, Action<CharacterModel>? onPick = null)
    {
        _locked = locked;
        _onPick = onPick;
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 20);
        GameUi.OnScreen(parent, row, 960 - Width / 2, 872, Width, Height);

        var scene = GameUi.Scene("screens/char_select/char_select_button");
        var characters = Characters;
        var buttons = new List<NCharacterSelectButton>();
        for (int i = 0; i < characters.Count; i++)
        {
            var button = scene.Instantiate<NCharacterSelectButton>();
            row.AddChild(button);
            button.Init(characters[i], this);
            button.DebugUnlock(); // a match has everything unlocked
            buttons.Add(button);
        }
        buttons[_picked].Select();
        AddPawn(buttons[_picked], GameUi.Gold);
        if (locked)
            for (int i = 0; i < buttons.Count; i++)
            {
                buttons[i].Disable();
                if (i != _picked) buttons[i].Modulate = new Color(1, 1, 1, 0.4f);
            }
        _ready = true;
    }

    private static void AddPawn(NCharacterSelectButton button, Color color)
    {
        var pawn = GameUi.Scene("screens/char_select/char_select_player_icon").Instantiate<TextureRect>();
        pawn.Modulate = color;
        button.GetNode<Control>("%PlayerIconContainer").AddChild(pawn);
    }

    public void SelectCharacter(NCharacterSelectButton button, CharacterModel character)
    {
        var all = button.GetParent().GetChildren().OfType<NCharacterSelectButton>().ToList();
        if (_locked && _ready) return;
        _picked = Characters.ToList().FindIndex(c => c.Id == character.Id);
        foreach (var other in all.Where(o => o != button))
        {
            other.Deselect();
            foreach (var pawn in other.GetNode<Control>("%PlayerIconContainer").GetChildren()) pawn.QueueFree();
        }
        if (!_ready) return;
        SfxCmd.Play(character.CharacterSelectSfx);
        AddPawn(button, GameUi.Gold);
        _onPick?.Invoke(character);
    }
}

[HarmonyPatch(typeof(NCharacterSelectButton), "RefreshPlayerIcons")]
internal static class PortraitIconsPatch
{
    /// <summary>The game reads its lobby here to count players. Our rows have none.</summary>
    static bool Prefix(ICharacterSelectButtonDelegate? ____delegate) => ____delegate is not PortraitRow;
}
