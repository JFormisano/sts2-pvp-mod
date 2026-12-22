using Godot;
using MegaCrit.Sts2.Core.Animation;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using Sts2Pvp.DuelCore;

namespace Sts2Pvp.Game;

/// <summary>
/// How the opponent proxy looks: the other player's character and name, facing the local player, with Osty in front while alive.
/// Display only. Osty here is a picture and an HP label, not a creature, so nothing can target him.
/// </summary>
internal static class OpponentLook
{
    public const string NameKey = "STS2PVP_OPPONENT.name";
    private const string DefaultCharacter = "DEFECT";
    private const int MaxNameLength = 32;

    public static string VisualsPath { get; private set; } = PathFor(DefaultCharacter);

    private static NCreatureVisuals? _osty;
    private static Label? _ostyLabel;
    private static CreatureAnimator? _ostyAnimator;

    private static string PathFor(string id) => SceneHelper.GetScenePath("creature_visuals/" + id.ToLowerInvariant());

    /// <summary>Call before the opponent creature is made. Both values may come from the network, so neither is trusted.</summary>
    public static void Prepare(string? characterId, string? name)
    {
        var character = ModelDb.AllCharacters.FirstOrDefault(c => string.Equals(c.Id.Entry, characterId, StringComparison.OrdinalIgnoreCase))
            ?? ModelDb.AllCharacters.First(c => c.Id.Entry == DefaultCharacter);
        VisualsPath = PathFor(character.Id.Entry);
        // Braces and brackets would be read as formatting by the game's text code.
        var shown = new string((name ?? "").Where(ch => !char.IsControl(ch) && "{}[]".IndexOf(ch) < 0).Take(MaxNameLength).ToArray()).Trim();
        if (shown.Length == 0) shown = character.Title.GetFormattedText();
        LocManager.Instance.GetTable("monsters").MergeWith(new Dictionary<string, string> { [NameKey] = shown });
        DuelBridge.Log($"opponent shown as {character.Id.Entry}, named '{shown}'");
    }

    /// <summary>Turns the character's art to face left. Only the body is mirrored: the game positions the UI by the visuals' scale.</summary>
    public static void FaceLeft(NCreatureVisuals visuals)
    {
        foreach (var path in new[] { "%Visuals", "%PhobiaModeVisuals" })
            if (visuals.GetNodeOrNull<Node2D>(path) is { } body)
                body.Scale = new Vector2(-Mathf.Abs(body.Scale.X), body.Scale.Y);
    }

    /// <summary>Shows, sizes or hides the opponent's Osty to match <paramref name="opponent"/>.</summary>
    public static void ShowOsty(Fighter opponent)
    {
        try
        {
            bool alive = opponent.OstyAlive && opponent.Hp > 0;
            bool built = _osty != null && GodotObject.IsInstanceValid(_osty);
            if (!built)
            {
                if (!alive) return;
                var node = NCombatRoom.Instance?.GetCreatureNode(DuelBridge.Opponent);
                if (node == null || !node.IsNodeReady()) return; // the next sync tries again
                Build(node, opponent);
            }
            _osty!.Visible = _ostyLabel!.Visible = alive;
            if (!alive) return;
            _osty.Scale = Vector2.One * OstySize(opponent.OstyMaxHp) * _osty.DefaultScale;
            _ostyLabel.Text = $"Osty {opponent.OstyHp}/{opponent.OstyMaxHp}";
        }
        catch (Exception e) { ModEntry.Log.Error("[duel] opponent Osty display: " + e); }
    }

    public static void Reset() { _osty = null; _ostyLabel = null; _ostyAnimator = null; }

    private static float OstySize(int maxHp) => Mathf.Lerp(Osty.ScaleRange.X, Osty.ScaleRange.Y, Mathf.Clamp(maxHp / 150f, 0f, 1f));

    /// <summary>Mirrors where the game puts your own Osty: in front of its owner, a little up.</summary>
    private static void Build(NCreature owner, Fighter opponent)
    {
        var model = ModelDb.Monster<Osty>();
        var visuals = model.CreateVisuals();
        owner.AddChild(visuals);
        var offset = Osty.MinOffset.Lerp(Osty.MaxOffset, Mathf.Clamp(opponent.OstyMaxHp / 150f, 0f, 1f));
        visuals.Position = new Vector2(-(owner.Hitbox.Size.X * 0.5f + offset.X), offset.Y);
        FaceLeft(visuals);
        if (visuals.SpineBody != null) _ostyAnimator = model.GenerateAnimator(visuals.SpineBody);
        _ostyLabel = new Label { Position = visuals.Position + new Vector2(-55, 20) };
        _ostyLabel.AddThemeFontSizeOverride("font_size", 22);
        owner.AddChild(_ostyLabel);
        _osty = visuals;
        DuelBridge.Log($"opponent Osty shown, HP {opponent.OstyHp}/{opponent.OstyMaxHp}");
    }
}
