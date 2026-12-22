using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

/// <summary>Facts about a resolved turn that the game's own relics ask about.</summary>
public static class DuelSignals
{
    /// <summary>Emotion Chip: did <paramref name="player"/> lose HP in this turn start or resolution? Blocked hits and hits Osty took don't count.</summary>
    public static bool LostHp(TurnResult result, int player) => result.Events.Any(e => e.Player == player && e.Amount > 0
        && e.Kind is EventKind.DamageToHp or EventKind.LoseHp or EventKind.PoisonTick or EventKind.SuddenDeathHpLoss);
}
