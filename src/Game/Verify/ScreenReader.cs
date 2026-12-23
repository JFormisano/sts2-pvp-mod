using Godot;
using Sts2Pvp.GameAdapter.Verify;

namespace Sts2Pvp.Game.Verify;

/// <summary>
/// Lists what a player can see: texts, and clickable things with the text on them. Knows Godot only; what is special about the
/// game's own classes comes in through <see cref="Units"/>, <see cref="ClickableTypes"/> and <see cref="Name"/>.
/// Something drawn behind an opaque screen is still listed. A click finds out, and a screenshot shows it.
/// </summary>
internal sealed class ScreenReader(SceneTree tree)
{
    /// <summary>Classes listed as one thing with everything in them, e.g. a card in the hand.</summary>
    public HashSet<string> Units { get; } = new();
    public HashSet<string> ClickableTypes { get; } = new();
    /// <summary>One more text for a control, e.g. "opponent" for the opponent's fighter.</summary>
    public Func<Control, string?> Name { get; set; } = _ => null;

    public sealed record Seen(ScreenItem Item, Control Control, Control Hit);

    public List<Seen> Read()
    {
        var found = new List<Seen>();
        Walk(tree.Root, 1, new Rect2(Vector2.Zero, tree.Root.GetVisibleRect().Size), found);
        return found;
    }

    /// <summary>Where a control is on the screen, also inside a CanvasLayer or something scaled.</summary>
    public static Rect2 Place(Control c) => c.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, c.Size);

    private void Walk(Node node, float alpha, Rect2 clip, List<Seen> found)
    {
        if (node is SubViewport) return; // drawn elsewhere, with places of its own
        if (node is CanvasLayer { Visible: false }) return;
        if (node is CanvasItem item)
        {
            if (!item.Visible) return;
            alpha *= item.Modulate.A;
            if (alpha < 0.05f) return;
        }
        if (node is Control c)
        {
            if (c.ClipContents) clip = clip.Intersection(Place(c));
            bool unit = Is(c, Units), clickable = unit || c is BaseButton or LineEdit or Slider || Is(c, ClickableTypes);
            var texts = new List<string>();
            if (Name(c) is { } name) texts.Add(name);
            if (clickable) CollectTexts(c, alpha, texts);
            else if (TextOf(c) is { } text) texts.Add(text);
            var hit = unit ? c.GetType().GetProperty("Hitbox")?.GetValue(c) as Control ?? c : c;
            var place = Place(hit).Intersection(clip);
            if ((clickable || texts.Count > 0) && place.Size.X >= 1 && place.Size.Y >= 1)
                found.Add(new(new ScreenItem(c.GetType().Name, tree.Root.GetPathTo(c), texts, place.Position.X, place.Position.Y, place.Size.X, place.Size.Y,
                    clickable, Enabled(hit), c.HasFocus() || hit.HasFocus()), c, hit));
            if (unit) return;
            // The texts are on the button already; a button inside a button is still its own thing.
            if (clickable) { foreach (var child in node.GetChildren()) WalkForButtons(child, alpha, clip, found); return; }
        }
        foreach (var child in node.GetChildren()) Walk(child, alpha, clip, found);
    }

    private void WalkForButtons(Node node, float alpha, Rect2 clip, List<Seen> found)
    {
        if (node is Control c && (c is BaseButton or LineEdit or Slider || Is(c, Units) || Is(c, ClickableTypes))) { Walk(node, alpha, clip, found); return; }
        if (node is CanvasItem { Visible: false }) return;
        foreach (var child in node.GetChildren()) WalkForButtons(child, alpha, clip, found);
    }

    private static void CollectTexts(Node node, float alpha, List<string> texts)
    {
        if (node is CanvasItem item) { if (!item.Visible || (alpha *= item.Modulate.A) < 0.05f) return; }
        if (node is Control c && TextOf(c) is { } text) texts.Add(text);
        foreach (var child in node.GetChildren()) CollectTexts(child, alpha, texts);
    }

    private static string? TextOf(Control c)
    {
        var text = c switch
        {
            Label l => l.Text,
            RichTextLabel r => r.GetParsedText(),
            Button b => b.Text,
            LineEdit e => e.Text.Length > 0 ? e.Text : e.PlaceholderText,
            _ => null,
        };
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static bool Is(Control c, HashSet<string> names)
    {
        if (names.Count == 0) return false;
        for (var t = c.GetType(); t != null && t != typeof(Control); t = t.BaseType)
            if (names.Contains(t.Name)) return true;
        return false;
    }

    private static bool Enabled(Control c) => c switch
    {
        BaseButton b => !b.Disabled,
        LineEdit e => e.Editable,
        _ => c.GetType().GetProperty("IsEnabled")?.GetValue(c) as bool? ?? true,
    };
}
