namespace Sts2Pvp.GameAdapter.Verify;

/// <summary>
/// One thing on the screen, as the verification CLI sees it: a text, or something that can be clicked together with all the
/// text on it. Places are in the game's own 1920 x 1080 units.
/// </summary>
/// <param name="Texts">Each piece of text on it, in reading order. A card has its cost, name and description.</param>
public sealed record ScreenItem(string Type, string Path, IReadOnlyList<string> Texts, float X, float Y, float Width, float Height,
    bool Clickable, bool Enabled, bool Focused);

/// <summary>
/// How a command names something on the screen:
/// <c>Host by IP</c> its text (a whole piece of text wins over a part), <c>.NEndTurnButton</c> its class, <c>/BackButton</c> the end
/// of its node path, <c>@960,400</c> a place. <c>#2</c> at the end takes the second match; without it, two matches are an error.
/// </summary>
public sealed record Locator(Locator.By Kind, string Value, int? Number, float X = 0, float Y = 0)
{
    public enum By { Text, Type, Path, Place }

    public static Locator Parse(string s)
    {
        s = s.Trim();
        if (s.StartsWith('@'))
        {
            var xy = s[1..].Split(',');
            if (xy.Length == 2 && Coordinate(xy[0], out var x) && Coordinate(xy[1], out var y)) return new(By.Place, s, null, x, y);
            throw new FormatException($"'{s}' is not a place. Write it like @960,400.");
        }
        int? number = null;
        int hash = s.LastIndexOf('#');
        if (hash > 0 && int.TryParse(s[(hash + 1)..], out var n) && n > 0) { number = n; s = s[..hash].Trim(); }
        if (s.Length == 0) throw new FormatException("Name something on the screen: its text, .Class, /NodePath or @x,y.");
        if (s.Length > 1 && s[0] == '.' && char.IsLetter(s[1])) return new(By.Type, s[1..], number);
        if (s.Length > 1 && s[0] == '/') return new(By.Path, s[1..], number);
        return new(By.Text, s, number);
    }

    private static bool Coordinate(string s, out float value) =>
        float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value) && float.IsFinite(value);

    /// <summary>Everything this names, the best kind of match only: whole texts before parts of texts.</summary>
    public IReadOnlyList<ScreenItem> Matches(IEnumerable<ScreenItem> items)
    {
        var all = items.ToList();
        const StringComparison Any = StringComparison.OrdinalIgnoreCase;
        switch (Kind)
        {
            case By.Type: return all.Where(i => i.Type.Equals(Value, Any)).ToList();
            case By.Path: return all.Where(i => i.Path.Equals(Value, Any) || i.Path.EndsWith("/" + Value, Any)).ToList();
            case By.Text:
                var whole = all.Where(i => i.Texts.Any(t => t.Equals(Value, Any))).ToList();
                return whole.Count > 0 ? whole : all.Where(i => i.Texts.Any(t => t.Contains(Value, Any))).ToList();
            default: throw new InvalidOperationException("A place is not looked up.");
        }
    }

    /// <summary>The one item to act on. A clickable match wins over a plain text saying the same.</summary>
    public ScreenItem Pick(IEnumerable<ScreenItem> items)
    {
        var found = Matches(items);
        if (found.Any(i => i.Clickable)) found = found.Where(i => i.Clickable).ToList();
        if (found.Count == 0) throw new LocatorException($"Nothing on the screen matches '{Value}'. Use look to see what is there.");
        if (Number is { } n)
            return n <= found.Count ? found[n - 1] : throw new LocatorException($"'{Value}' has {found.Count} match(es), not {n}.");
        return found.Count == 1 ? found[0] : throw new LocatorException($"'{Value}' has {found.Count} matches. Add #1 to #{found.Count}:\n"
            + string.Join("\n", found.Take(10).Select((i, k) => $"  #{k + 1} {Describe(i)}")));
    }

    public static string Describe(ScreenItem i) =>
        $"{(i.Clickable ? i.Enabled ? "[click] " : "[off]   " : "        ")}.{i.Type} {string.Join(" | ", i.Texts.Select(t => t.ReplaceLineEndings(" ")))} "
        + $"@{i.X + i.Width / 2:0},{i.Y + i.Height / 2:0} /{i.Path}{(i.Focused ? " (focused)" : "")}";
}

public sealed class LocatorException(string message) : Exception(message);
