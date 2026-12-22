using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

/// <summary>What the duel screen spells out for a player: the powers on a fighter and the opponent's last plays.</summary>
public static class DuelReadout
{
    /// <summary>
    /// Stacks the game screen has nothing to show for: Osty's soak (the game shows it on Osty) and the second half of
    /// Toric Toughness (bookkeeping behind the ToricToughness stack).
    /// </summary>
    private static readonly HashSet<string> NotShown = new(StringComparer.Ordinal) { Powers.DieForYou, Powers.ToricToughnessLater, Powers.BeltBuckle };

    /// <param name="foe">The other fighter; Undying Sigil depends on them.</param>
    public static IReadOnlyList<(string Power, int Amount)> ShownPowers(Fighter f, Fighter? foe = null) =>
        f.Powers.Where(p => !NotShown.Contains(p.Key) && !Idle(p.Key, f, foe))
            // Pen Nib is stored as 1 + attacks counted; the relic shows the count.
            .Select(p => (p.Key, p.Key == Powers.PenNib ? p.Value - 1 : p.Value))
            .ToList();

    /// <summary>
    /// The duel keeps a stack for some relics the whole fight, to remember who holds them. While such a relic does nothing, it has no icon.
    /// The conditions are the ones DuelCore's Engine tests.
    /// </summary>
    private static bool Idle(string power, Fighter f, Fighter? foe) => power switch
    {
        Powers.RedSkull => f.Hp * 2 > f.MaxHp,
        Powers.PaelsLegion => f.Get(power) != 1, // higher values are the cooldown
        Powers.UndyingSigil => foe == null || foe.Hp > foe.Doom,
        _ => false,
    };

    /// <summary>
    /// The game's Red Skull acts as the duel's room loads, on the run's HP: the Strength it gave then, to take back now that
    /// full HP is shown. The duel gives Red Skull's Strength itself. (The relic counts exactly half HP as low.)
    /// </summary>
    public static int RedSkullRunStrength(bool holdsRedSkull, int runHp, int maxHp) => holdsRedSkull && runHp * 2 <= maxHp ? 3 : 0;

    private static readonly HashSet<string> DuelPowerNames = new(
        typeof(Powers).GetFields().Where(x => x.IsLiteral).Select(x => (string)x.GetRawConstantValue()!), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Once the duel is over the game's own icons are set to the duel's numbers, so each power reads once. The number for the game
    /// power called <paramref name="gamePower"/> (0 = remove it), or null if the duel has no power of that name.
    /// </summary>
    public static int? FinalAmount(Fighter f, string gamePower) =>
        DuelPowerNames.TryGetValue(gamePower, out var name) && !NotShown.Contains(name) ? f.Get(name) : null;

    /// <summary>
    /// The shown powers that need their own icon: all but those the game already shows with the same number. A relic can give the
    /// creature a real power (Bronze Scales, Gorget) that falls behind the duel's total.
    /// </summary>
    /// <param name="gameShows">The amount on the game's own icon, by duel power name; null if the creature has no such power.</param>
    public static IReadOnlyList<(string Power, int Amount)> NeedingIcon(Fighter f, Func<string, int?> gameShows, Fighter? foe = null) =>
        ShownPowers(f, foe).Where(p => gameShows(p.Power) != p.Amount).ToList();

    /// <summary>The cards and potions among a turn's plays, in play order. Relics, orbs and other triggers are not things the player played.</summary>
    public static IReadOnlyList<Play> Played(IEnumerable<Play> plays) =>
        plays.Where(p => !p.TurnStart && !p.TurnEnd && !p.Has(PlayTraits.Trigger)).ToList();
}
