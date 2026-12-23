using Godot;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rooms;

namespace Sts2Pvp.Game;

/// <summary>
/// The damage your plays send at the opponent this turn, drawn the way the game draws an enemy's incoming attack: its attack
/// intent picture and number, where their intent would be.
/// </summary>
internal sealed class DamageTotal
{
    private Control? _root;
    private Label? _plain;
    private RichTextLabel? _rich;
    private TextureRect? _icon;
    private int _shown;

    public void Reset() { _root = null; _plain = null; _rich = null; _icon = null; _shown = 0; }

    public void Show(int damage)
    {
        bool alive = _root != null && GodotObject.IsInstanceValid(_root);
        if (damage == _shown && (damage == 0 || alive)) return;
        if (!alive)
        {
            if (damage == 0) { _shown = 0; return; }
            if (NCombatRoom.Instance?.GetCreatureNode(DuelBridge.Opponent) is not { } node) return; // try again next frame
            Build(node.IntentContainer.Position + node.IntentContainer.Size * 0.5f, node);
        }
        _root!.Visible = damage > 0;
        if (damage > 0)
        {
            // The game's own tiers of attack picture.
            int tier = damage < 5 ? 1 : damage < 10 ? 2 : damage < 20 ? 3 : damage < 40 ? 4 : 5;
            _icon!.Texture = PreloadManager.Cache.GetTexture2D(ImageHelper.GetImagePath($"atlases/intent_atlas.sprites/attack/intent_attack_{tier}.tres"));
            if (_rich != null) _rich.Text = damage.ToString();
            else _plain!.Text = damage.ToString();
        }
        _shown = damage;
        DuelBridge.Log($"damage total by the opponent: {(damage > 0 ? damage.ToString() : "none")}");
    }

    private void Build(Vector2 centre, Node parent)
    {
        _root = new Control { Position = centre, MouseFilter = Control.MouseFilterEnum.Ignore };
        _icon = new TextureRect
        {
            Position = new Vector2(-40, -44), Size = new Vector2(64, 64), MouseFilter = Control.MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        };
        _root.AddChild(_icon);
        var label = IntentLabel();
        _rich = label as RichTextLabel;
        if (_rich == null)
        {
            _plain = label as Label ?? new Label();
            label = _plain!;
            _plain.AddThemeFontSizeOverride("font_size", 28);
            _plain.AddThemeColorOverride("font_outline_color", Colors.Black);
            _plain.AddThemeConstantOverride("outline_size", 8);
        }
        label!.Position = new Vector2(4, -8);
        label.Size = new Vector2(100, 40);
        label.MouseFilter = Control.MouseFilterEnum.Ignore;
        _root.AddChild(label);
        parent.AddChild(_root);
    }

    /// <summary>The number label of the game's intent scene, so the font and outline are the game's; null if the scene changed.</summary>
    private static Control? IntentLabel()
    {
        try
        {
            var intent = PreloadManager.Cache.GetScene("res://scenes/combat/intent.tscn").Instantiate<Node>(PackedScene.GenEditState.Disabled);
            var label = intent.GetNodeOrNull<Control>("%Value");
            if (label != null) { label.Owner = null; label.GetParent()!.RemoveChild(label); }
            intent.Free();
            return label;
        }
        catch (Exception e)
        {
            ModEntry.Log.Error("[duel] damage total label: " + e.Message);
            return null;
        }
    }
}
