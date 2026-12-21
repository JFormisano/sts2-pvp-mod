using Godot;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// Shows the opponent's orbs as a text line under the opponent proxy: the orbs they held at the START of this turn
/// (<see cref="IAdapterSession.OpponentOrbs"/>). Anything they change during the turn stays hidden until the turn resolves.
/// </summary>
internal static class OrbDisplay
{
    private static Label? _label;
    private static string _shown = "";

    public static void Update(IAdapterSession s)
    {
        try
        {
            var orbs = s.OpponentOrbs;
            string text = orbs.Count == 0 ? "" : "Orbs: " + string.Join(", ", orbs.Select(Pretty));
            if (text == _shown && (_label == null || GodotObject.IsInstanceValid(_label))) return;
            _shown = text;
            DuelBridge.Log(text.Length == 0 ? "opponent orbs: none shown" : "opponent orbs (start of turn): " + string.Join(", ", orbs));
            if (Autoplay.Enabled) Autoplay.NoteOpponentOrbs(orbs.Count);
            var node = NCombatRoom.Instance?.GetCreatureNode(DuelBridge.Opponent);
            if (node == null) return;
            if (_label == null || !GodotObject.IsInstanceValid(_label))
            {
                _label = new Label { Position = new Vector2(-90, 120), Text = text };
                _label.AddThemeFontSizeOverride("font_size", 22);
                node.AddChild(_label);
            }
            _label.Text = text;
            _label.Visible = text.Length > 0;
        }
        catch (Exception e) { ModEntry.Log.Error("[duel] orb display: " + e.Message); }
    }

    private static string Pretty(string id) => id.Replace("_ORB", "", StringComparison.OrdinalIgnoreCase).Replace('_', ' ');
}
