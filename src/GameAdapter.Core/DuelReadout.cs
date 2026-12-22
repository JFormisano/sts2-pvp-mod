using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

/// <summary>What the duel screen spells out for a player: the powers on a fighter and the opponent's last plays.</summary>
public static class DuelReadout
{
    /// <summary>
    /// Stacks the game screen has nothing to show for: Osty's soak (the game shows it on Osty) and the second half of
    /// Toric Toughness (bookkeeping behind the ToricToughness stack).
    /// </summary>
    private static readonly HashSet<string> NotShown = new(StringComparer.Ordinal) { Powers.DieForYou, Powers.ToricToughnessLater };

    public static IReadOnlyList<(string Power, int Amount)> ShownPowers(Fighter f) =>
        f.Powers.Where(p => !NotShown.Contains(p.Key))
            // Pen Nib is stored as 1 + attacks counted; the relic shows the count.
            .Select(p => (p.Key, p.Key == Powers.PenNib ? p.Value - 1 : p.Value))
            .ToList();

    /// <summary>
    /// The shown powers that need their own icon: all but those the game already shows with the same number. A relic can give the
    /// creature a real power (Bronze Scales, Gorget) that falls behind the duel's total.
    /// </summary>
    /// <param name="gameShows">The amount on the game's own icon, by duel power name; null if the creature has no such power.</param>
    public static IReadOnlyList<(string Power, int Amount)> NeedingIcon(Fighter f, Func<string, int?> gameShows) =>
        ShownPowers(f).Where(p => gameShows(p.Power) != p.Amount).ToList();

    /// <summary>The cards and potions among a turn's plays, in play order. Relics, orbs and other triggers are not things the player played.</summary>
    public static IReadOnlyList<Play> Played(IEnumerable<Play> plays) =>
        plays.Where(p => !p.TurnStart && !p.TurnEnd && !p.Has(PlayTraits.Trigger)).ToList();
}
