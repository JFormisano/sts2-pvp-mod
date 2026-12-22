namespace Sts2Pvp.GameAdapter;

/// <summary>What happens to a card choice (Survivor's discard) still open when the planning timer runs out.</summary>
public static class ChoiceTimeout
{
    /// <summary>Choices are answered this long before expiry, so the card still resolves while planning is open and its play counts.</summary>
    public static readonly TimeSpan Lead = TimeSpan.FromSeconds(5);

    public static bool Due(TimeSpan remaining) => remaining <= Lead;

    /// <summary>Keeps what the player had already selected, then adds cards in listed order only up to the minimum the choice demands.</summary>
    public static List<T> Pick<T>(IEnumerable<T> selected, IEnumerable<T> options, int min)
    {
        var picks = selected.ToList();
        picks.AddRange(options.Except(picks).Take(Math.Max(0, min - picks.Count)).ToList());
        return picks;
    }
}
