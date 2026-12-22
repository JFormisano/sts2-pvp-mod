using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.ValueProps;

namespace Sts2Pvp.Game;

/// <summary>
/// A duel never deals damage through the game, so the game's combat history stays empty. Cards that read it (Tear Asunder,
/// Spite, Beat Into Shape) are told here. It is display and card amounts only: DuelCore still owns HP.
/// </summary>
internal static class CombatFacts
{
    /// <summary>One of our hits on the opponent, logged as it is played. How much gets through isn't known yet.</summary>
    public static void Hit(Creature target, Creature? dealer, ValueProp props, CardModel? card)
    {
        if (target.CombatState is { } combat) CombatManager.Instance.History.DamageReceived(combat, target, dealer, new DamageResult(target, props), card);
    }

    /// <summary>We lost HP <paramref name="times"/> times. Also wakes Centennial Puzzle, which only acts once a combat.</summary>
    public static async Task LostHpAsync(Creature me, int times)
    {
        if (times <= 0 || me.CombatState is not { } combat) return;
        const ValueProp props = ValueProp.Unblockable | ValueProp.Unpowered;
        // The amount only has to be above 0: the readers count entries.
        var loss = new DamageResult(me, props) { UnblockedDamage = 1 };
        for (int i = 0; i < times; i++) CombatManager.Instance.History.DamageReceived(combat, me, null, loss, null);
        if (me.Player?.Relics.OfType<CentennialPuzzle>().FirstOrDefault() is { } puzzle)
            await puzzle.AfterDamageReceived(new BlockingPlayerChoiceContext(), me, loss, props, null, null);
    }
}
