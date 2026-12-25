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
    /// <summary>The list the label shows; a session hands out the same one until the orbs change.</summary>
    private static IReadOnlyList<string>? _orbs;

    /// <summary>Forget the previous duel's label and text (called when a duel starts).</summary>
    public static void Reset() { _label = null; _shown = ""; _orbs = null; }

    public static void Update(IAdapterSession s)
    {
        try
        {
            var orbs = s.OpponentOrbs;
            bool labelOk = _label != null && GodotObject.IsInstanceValid(_label);
            if (ReferenceEquals(orbs, _orbs) && (_shown.Length == 0 || labelOk)) return;
            string text = orbs.Count == 0 ? "" : "Orbs: " + string.Join(", ", orbs.Select(Pretty));
            if (text == _shown && (text.Length == 0 || labelOk)) { _orbs = orbs; return; }
            var node = NCombatRoom.Instance?.GetCreatureNode(DuelBridge.Opponent);
            if (node == null) return; // not there yet: try again next frame (_shown stays unchanged until a label really shows it)
            if (!labelOk)
            {
                _label = new Label { Position = new Vector2(-90, 120), Text = text };
                _label.AddThemeFontSizeOverride("font_size", 22);
                node.AddChild(_label);
            }
            _label!.Text = text;
            _label.Visible = text.Length > 0;
            _shown = text;
            _orbs = orbs;
            DuelBridge.Log(text.Length == 0 ? "opponent orbs: none shown" : "opponent orbs (start of turn): " + string.Join(", ", orbs));
            if (Autoplay.Enabled) Autoplay.NoteOpponentOrbs(orbs.Count);
        }
        catch (Exception e) { ModEntry.Log.Error("[duel] orb display: " + e.Message); }
    }

    private static string Pretty(string id) => id.Replace("_ORB", "", StringComparison.OrdinalIgnoreCase).Replace('_', ' ');
}
