using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

/// <summary>Facts about a resolved turn that the game's own relics ask about.</summary>
public static class DuelSignals
{
    /// <summary>Emotion Chip: did <paramref name="player"/> lose HP in this turn start or resolution? Blocked hits and hits Osty took don't count.</summary>
    public static bool LostHp(TurnResult result, int player) => HpLosses(result.Events, player) > 0;

    /// <summary>How many separate times <paramref name="player"/> lost HP, as the base game counts them: one for each hit or loss.</summary>
    public static int HpLosses(IEnumerable<DuelEvent> events, int player) => events.Count(e => e.Player == player && e.Amount > 0
        && e.Kind is EventKind.DamageToHp or EventKind.LoseHp or EventKind.PoisonTick or EventKind.SuddenDeathHpLoss);

    /// <summary>What <paramref name="player"/>'s cards earned by killing (Feed, Hand of Greed, The Hunt), paid to the run after the duel.</summary>
    public static IEnumerable<(KillReward Kind, int Amount)> KillRewards(TurnResult result, int player) => result.Events
        .Where(e => e.Kind == EventKind.KillReward && e.Player == player)
        .Select(e => (Enum.Parse<KillReward>(e.Detail!), e.Amount));
}

/// <summary>
/// Turns the duel's results into "you lost HP N times" for the game's combat history (Tear Asunder, Spite) and Centennial Puzzle.
/// Each method returns how many losses are new, so none is told twice. Losses from your own plays are told while you plan
/// (the preview shows them); the resolution then only adds what is left, which is what the opponent did.
/// </summary>
public sealed class HpLossTracker
{
    private int _planned;
    private TurnResult? _start;

    /// <summary>A turn began (Poison, Crimson Mantle). The same result twice counts once.</summary>
    public int TurnStart(TurnResult? start, int me)
    {
        if (start == null || ReferenceEquals(start, _start)) return 0;
        _start = start;
        _planned = 0;
        return DuelSignals.HpLosses(start.Events, me);
    }

    /// <summary>Your queued plays changed; <paramref name="total"/> is <see cref="OpponentPreview.SelfHpLosses"/>.</summary>
    public int Planned(int total)
    {
        int fresh = Math.Max(0, total - _planned);
        _planned += fresh;
        return fresh;
    }

    public int Resolved(TurnResult result, int me)
    {
        int fresh = Math.Max(0, DuelSignals.HpLosses(result.Events, me) - _planned);
        _planned = 0;
        return fresh;
    }
}
