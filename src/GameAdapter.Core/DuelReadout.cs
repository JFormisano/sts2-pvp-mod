using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

/// <summary>What the duel screen spells out for a player: the powers on a fighter and the opponent's last plays.</summary>
public static class DuelReadout
{
    /// <summary>
    /// Stacks the game screen has nothing to show for: Osty's soak (the game shows it on Osty) and the second half of
    /// Toric Toughness (bookkeeping behind the ToricToughness stack).
    /// </summary>
    private static readonly HashSet<string> NotShown = new(StringComparer.Ordinal) { Powers.DieForYou, Powers.SummonEachTurn, Powers.ToricToughnessLater, Powers.BeltBuckle };

    /// <summary>
    /// Adds to <paramref name="hash"/> everything the icon answers below read from the two fighters: while it comes out the same,
    /// so do <see cref="NeedingIcon"/>, <see cref="NotYetShown"/> and <see cref="FinalAmount"/>. The screen asks every frame and
    /// redraws only on a change, so a rule here that reads something new has to add it.
    /// </summary>
    public static void AddInputs(ref HashCode hash, Fighter f, Fighter foe)
    {
        hash.Add(f.Hp);
        hash.Add(f.MaxHp);
        foreach (var (power, stacks) in f.Powers) { hash.Add(power); hash.Add(stacks); }
        hash.Add(foe.Hp);
        hash.Add(foe.Doom);
    }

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

    /// <summary>Counters a relic keeps for itself: nothing a player gains or suffers, so never shown as on its way.</summary>
    private static readonly HashSet<string> Counters = new(StringComparer.Ordinal)
    {
        Powers.PenNib, Powers.PaelsLegion, Powers.Vambrace, Powers.UnsettlingLamp, Powers.ExtraTurnDue,
    };

    /// <summary>
    /// The powers, buffs and debuffs this turn's plays add to a fighter, with the amount added. Only Strength and Dexterity are
    /// listed when they go down; any other power going down is one being used up.
    /// </summary>
    public static IReadOnlyList<(string Power, int Amount)> Pending(Fighter start, Fighter after) =>
        start.Powers.Keys.Union(after.Powers.Keys)
            .Where(p => !NotShown.Contains(p) && !Counters.Contains(p))
            .Select(p => (Power: p, Amount: after.Get(p) - start.Get(p)))
            .Where(x => x.Amount > 0 || (x.Amount < 0 && x.Power is Powers.Strength or Powers.Dexterity))
            .OrderBy(x => x.Power, StringComparer.Ordinal)
            .ToList();

    /// <summary>The powers your turn-start plays (relics) add to you.</summary>
    public static IReadOnlyList<(string Power, int Amount)> FromTurnStart(IEnumerable<Play> plays) =>
        plays.Where(p => p.TurnStart).SelectMany(p => p.Effects).OfType<ApplyPower>()
            .Where(a => a.Target == PowerTarget.Self)
            .GroupBy(a => a.Power)
            .Select(g => (g.Key, g.Sum(a => a.Amount)))
            .ToList();

    /// <summary>
    /// What is still to show as coming. The game gives the creature some relic powers itself (Bronze Scales, Gorget, Akabeko),
    /// so its icon reads them before the duel has added them: that part isn't counted a second time.
    /// </summary>
    /// <param name="start">The fighter as the turn started.</param>
    /// <param name="gameShows">As for <see cref="NeedingIcon"/>.</param>
    public static IReadOnlyList<(string Power, int Amount)> NotYetShown(IReadOnlyList<(string Power, int Amount)> pending,
        Fighter start, IReadOnlyList<(string Power, int Amount)> fromTurnStart, Func<string, int?> gameShows) =>
        pending.Select(p =>
            {
                int relic = fromTurnStart.Where(r => r.Power == p.Power).Sum(r => r.Amount);
                int ahead = (gameShows(p.Power) ?? 0) - start.Get(p.Power);
                return (p.Power, Amount: p.Amount - Math.Max(0, Math.Min(relic, ahead)));
            })
            .Where(p => p.Amount != 0)
            .ToList();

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

    /// <summary>
    /// Where the icon numbered <paramref name="index"/> (from 0) goes in a fighter's power row, laid out as the game lays out its own:
    /// as many columns as fit the row, or half the game's icons if that is more.
    /// </summary>
    public static (int Column, int Row) RowSlot(int index, float iconWidth, float rowWidth, int gameIcons)
    {
        int columns = Math.Max(1, Math.Max((int)Math.Ceiling(rowWidth / iconWidth), (gameIcons + 1) / 2));
        return (index % columns, index / columns);
    }

    /// <summary>The cards and potions among a turn's plays, in play order. Relics, orbs and other triggers are not things the player played.</summary>
    public static IReadOnlyList<Play> Played(IEnumerable<Play> plays) =>
        plays.Where(p => !p.TurnStart && !p.TurnEnd && !p.Has(PlayTraits.Trigger)).ToList();
}
