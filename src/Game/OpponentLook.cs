using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using Sts2Pvp.DuelCore;

namespace Sts2Pvp.Game;

/// <summary>
/// How the opponent looks: the other player's character and name, facing the local player, with Osty in front while alive.
/// Like the opponent itself, Osty only mirrors DuelCore: <see cref="StateSync"/> sets his HP and nothing damages him in the game.
/// </summary>
internal static class OpponentLook
{
    public const string NameKey = "STS2PVP_OPPONENT.name";
    private const string DefaultCharacter = "DEFECT";
    private const int MaxNameLength = 32;

    public static string VisualsPath { get; private set; } = PathFor(DefaultCharacter);

    /// <summary>The opponent's Osty while he is alive: an enemy creature with its own health bar, so it can be aimed at. Null otherwise.</summary>
    public static Creature? Osty { get; private set; }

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

    /// <summary>
    /// Stands the opponent as the local player's mirror image: on the same floor line, as far right of the middle of the screen as
    /// the player is left of it. The game puts it wherever the fight's first enemy stood. Health bar, icons and hitbox are children
    /// of the node, so they follow, and <see cref="Place"/> measures Osty from here.
    /// </summary>
    public static void StandOpposite(NCreature opponent, NCreature local)
    {
        var before = opponent.GlobalPosition;
        float middle = local.GetParent<Control>().GlobalPosition.X; // the game places players leftwards from here
        opponent.GlobalPosition = new Vector2(2f * middle - local.GlobalPosition.X, local.GlobalPosition.Y);
        DuelBridge.Log($"opponent stood opposite the player at {local.GlobalPosition.X:0}, middle {middle:0}: ({before.X:0}, {before.Y:0}) -> ({opponent.GlobalPosition.X:0}, {opponent.GlobalPosition.Y:0})");
    }

    /// <summary>Adds, updates or removes the opponent's Osty to match <paramref name="opponent"/>.</summary>
    public static void ShowOsty(Fighter opponent)
    {
        try
        {
            if (!opponent.OstyAlive || opponent.Hp <= 0) { RemoveOsty(); return; }
            var osty = Osty ?? AddOsty();
            if (osty == null) return; // no combat screen yet: the next sync tries again
            osty.SetMaxHpInternal(opponent.OstyMaxHp);
            osty.SetCurrentHpInternal(opponent.OstyHp!.Value);
            if (NCombatRoom.Instance?.GetCreatureNode(osty) is { } node && node.IsNodeReady()) Place(node, opponent.OstyMaxHp);
        }
        catch (Exception e)
        {
            ModEntry.Log.Error("[duel] opponent Osty display: " + e);
            if (Autoplay.Enabled) Autoplay.NoteFault("opponent Osty display: " + e.Message);
        }
    }

    public static void Reset() => Osty = null;

    private static Creature? AddOsty()
    {
        var state = CombatManager.Instance.DebugOnlyGetState();
        if (state == null || NCombatRoom.Instance?.GetCreatureNode(DuelBridge.Opponent) == null) return null;
        ModelDb.Inject(typeof(DuelOstyMonster));
        var osty = state.CreateCreature(ModelDb.Monster<DuelOstyMonster>().ToMutable(), CombatSide.Enemy, null);
        state.AddCreature(osty);
        CombatManager.Instance.AddCreature(osty);
        NCombatRoom.Instance.AddCreature(osty);
        osty.Monster!.RollMove(state.Players.Select(p => p.Creature)); // without a move the enemy turn would fail
        Osty = osty;
        DuelBridge.Log("opponent Osty added");
        return osty;
    }

    private static void RemoveOsty()
    {
        if (Osty is not { } osty) return;
        Osty = null;
        var node = NCombatRoom.Instance?.GetCreatureNode(osty);
        CombatManager.Instance.DebugOnlyGetState()?.RemoveCreature(osty);
        CombatManager.Instance.RemoveCreature(osty);
        if (node != null) { NCombatRoom.Instance!.RemoveCreatureNode(node); node.Visible = false; }
        DuelBridge.Log("opponent Osty removed");
    }

    /// <summary>Mirrors where the game puts your own Osty: in front of its owner, a little up, growing with his max HP.</summary>
    private static void Place(NCreature node, int maxHp)
    {
        var owner = NCombatRoom.Instance!.GetCreatureNode(DuelBridge.Opponent);
        if (owner == null) return;
        float grown = Mathf.Clamp(maxHp / 150f, 0f, 1f);
        var model = MegaCrit.Sts2.Core.Models.Monsters.Osty.MinOffset.Lerp(MegaCrit.Sts2.Core.Models.Monsters.Osty.MaxOffset, grown);
        var range = MegaCrit.Sts2.Core.Models.Monsters.Osty.ScaleRange;
        node.SetScaleAndHue(Mathf.Lerp(range.X, range.Y, grown), 0f);
        FaceLeft(node.Visuals);
        node.Position = owner.Position + new Vector2(-(owner.Hitbox.Size.X * 0.5f + model.X), model.Y);
    }
}
