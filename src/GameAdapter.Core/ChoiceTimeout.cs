namespace Sts2Pvp.GameAdapter;

/// <summary>
/// Time a player spends on card choices while their game turn is still starting. Planning has not opened then, so no session
/// timer covers it; it counts as part of the turn's time.
/// </summary>
public sealed class TurnStartClock
{
    private int _turn;
    private TimeSpan _spent;

    /// <summary>Adds time a choice was open in game turn <paramref name="turn"/>. True once the choice has to be answered.</summary>
    public bool Spend(int turn, TimeSpan elapsed)
    {
        if (turn != _turn) { _turn = turn; _spent = TimeSpan.Zero; }
        _spent += elapsed;
        return ChoiceTimeout.Due(Limit - _spent);
    }

    /// <summary>
    /// What to charge the planning timer as it opens for game turn <paramref name="turn"/>; leaves at least
    /// <see cref="ChoiceTimeout.Lead"/> on it. Time from any other turn is dropped. Turn 1 never takes it: the duel's
    /// timer is already running during its turn start.
    /// </summary>
    public TimeSpan Take(int turn)
    {
        var spent = turn != _turn ? TimeSpan.Zero : _spent < Limit - ChoiceTimeout.Lead ? _spent : Limit - ChoiceTimeout.Lead;
        Reset();
        return spent;
    }

    public void Reset() { _turn = 0; _spent = TimeSpan.Zero; }

    private static TimeSpan Limit => TimeSpan.FromSeconds(DuelCore.DuelRules.TurnTimerSeconds);
}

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
