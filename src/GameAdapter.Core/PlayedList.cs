using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

/// <summary>One line of the "Opponent played last turn" list: a card or potion, and how often it was played in a row.</summary>
public sealed record PlayedLine(Play Play, int Count)
{
    public bool Potion => Play.Has(PlayTraits.Potion);
    public bool Upgraded => Play.Has(PlayTraits.Upgraded);
}

/// <summary>The lines and sizes of the "Opponent played last turn" tablet, in the game's 1920x1080 space.</summary>
public static class PlayedList
{
    /// <summary>Lines shown before the list scrolls.</summary>
    public const int Shown = 6;
    public const float Width = 174, LineHeight = 34, FirstLine = 74;
    /// <summary>Its usual top edge, and its left edge from the right side of the screen.</summary>
    public const float Top = 78, FromRight = 180;

    /// <summary>The plays in the order played, with back-to-back repeats of the same card or potion as one line.</summary>
    public static IReadOnlyList<PlayedLine> Lines(IEnumerable<Play> plays)
    {
        var lines = new List<PlayedLine>();
        foreach (var play in plays)
        {
            if (lines.Count > 0 && Same(lines[^1].Play, play)) lines[^1] = lines[^1] with { Count = lines[^1].Count + 1 };
            else lines.Add(new PlayedLine(play, 1));
        }
        return lines;
    }

    // An upgraded copy is a different line: its name is green and its card reads differently.
    private static bool Same(Play a, Play b) =>
        a.Label == b.Label && a.CardId == b.CardId && (a.Traits & (PlayTraits.Potion | PlayTraits.Upgraded)) == (b.Traits & (PlayTraits.Potion | PlayTraits.Upgraded));

    public static bool Scrolls(int lines) => lines > Shown;

    /// <summary>92 px plus 34 a line, up to <see cref="Shown"/> lines.</summary>
    public static float Height(int lines) => 92 + LineHeight * Math.Min(lines, Shown);
}
