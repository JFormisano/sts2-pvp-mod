using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter.Coverage;

/// <summary>
/// The combat relics duels support. Each turn, a player's relics become <see cref="Play"/>s queued before their cards,
/// so they go through the same preview, network and resolution path as cards. Amounts are the v0.111.1 base values.
/// </summary>
public static class RelicTriggers
{
    private sealed record Trigger(Func<int, bool> OnTurn, Func<int, Effect[]> Effects, bool AtTurnEnd = false);

    private static bool Turn1(int t) => t == 1;
    private static bool Every(int t) => true;
    private static Effect Self(string power, int n) => new ApplyPower(PowerTarget.Self, power, n);
    private static Effect Foe(string power, int n) => new ApplyPower(PowerTarget.Opponent, power, n);
    private static Effect Block(int n) => new GainBlock(n, Unpowered: true);
    private static Effect Hit(int n) => new Damage(n, Unpowered: true);
    private static Trigger Once(params Effect[] e) => new(Turn1, _ => e);
    private static Trigger Each(params Effect[] e) => new(Every, _ => e);
    private static Trigger OnTurnN(int turn, params Effect[] e) => new(t => t == turn, _ => e);
    private static Trigger End(params Effect[] e) => new(Every, _ => e, AtTurnEnd: true);

    private static readonly Dictionary<string, Trigger> ById = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ANCHOR"] = Once(Block(10)),
        ["FAKE_ANCHOR"] = Once(Block(4)),
        ["BAG_OF_MARBLES"] = Once(Foe(Powers.Vulnerable, 1)),
        ["RED_MASK"] = Once(Foe(Powers.Weak, 1)),
        ["AKABEKO"] = Once(Self(Powers.Vigor, 8)),
        ["VAJRA"] = Once(Self(Powers.Strength, 1)),
        ["SWORD_OF_JADE"] = Once(Self(Powers.Strength, 3)),
        ["ODDLY_SMOOTH_STONE"] = Once(Self(Powers.Dexterity, 1)),
        ["BRONZE_SCALES"] = Once(Self(Powers.Thorns, 3)),
        ["GORGET"] = Once(Self(Powers.Plating, 4)),
        ["BLOOD_VIAL"] = Once(new Heal(2)),
        ["FAKE_BLOOD_VIAL"] = Once(new Heal(1)),
        ["ROYAL_POISON"] = Once(new LoseHp(4)),
        ["TWISTED_FUNNEL"] = Once(Foe(Powers.Poison, 4)),
        ["FESTIVE_POPPER"] = Once(Hit(9)),
        ["DIAMOND_DIADEM"] = Once(Block(20), Self(Powers.Blur, 1)),
        ["PHILOSOPHERS_STONE"] = Once(Self(Powers.Strength, 1), Foe(Powers.Strength, 1)),
        ["HAND_DRILL"] = Once(Self(Powers.HandDrill, 1)),
        ["SELF_FORMING_CLAY"] = Once(Self(Powers.SelfFormingClay, 1)),
        ["RED_SKULL"] = Once(Self(Powers.RedSkull, 1)),
        ["HORN_CLEAT"] = OnTurnN(2, Block(14)),
        ["CAPTAINS_WHEEL"] = OnTurnN(3, Block(18)),
        ["SPARKLING_ROUGE"] = OnTurnN(3, Self(Powers.Strength, 1), Self(Powers.Dexterity, 1)),
        ["MERCURY_HOURGLASS"] = Each(Hit(3)),
        ["SAI"] = Each(Block(7)),
        ["BRIMSTONE"] = Each(Self(Powers.Strength, 2), Foe(Powers.Strength, 1)),
        ["MR_STRUGGLES"] = new(Every, t => new[] { Hit(t) }),
        ["STONE_CALENDAR"] = new(t => t == 7, _ => new[] { Hit(52) }, AtTurnEnd: true),
        ["ORICHALCUM"] = End(new BlockIfNone(6)),
        ["FAKE_ORICHALCUM"] = End(new BlockIfNone(3)),
        ["PARRYING_SHIELD"] = End(new DamageIfBlock(10, 6)),
        ["BEATING_REMNANT"] = Once(Self(Powers.BeatingRemnant, 1)),
        ["PAELS_LEGION"] = Once(Self(Powers.PaelsLegion, 1)),
        ["UNDYING_SIGIL"] = Once(Self(Powers.UndyingSigil, 1)),
        ["HELICAL_DART"] = Once(Self(Powers.HelicalDart, 1)),
        ["RIPPLE_BASIN"] = End(new BlockIfNoAttack(4)),
        ["TOASTY_MITTENS"] = Each(Self(Powers.Strength, 1)), // the game does the exhaust
        ["STRIKE_DUMMY"] = Once(Self(Powers.StrikeDummy, 3)),
        ["FAKE_STRIKE_DUMMY"] = Once(Self(Powers.StrikeDummy, 1)),
        ["MINIATURE_CANNON"] = Once(Self(Powers.MiniatureCannon, 3)),
        ["MYSTIC_LIGHTER"] = Once(Self(Powers.MysticLighter, 9)),
        ["VITRUVIAN_MINION"] = Once(Self(Powers.Vitruvian, 1)),
        ["VAMBRACE"] = Once(Self(Powers.Vambrace, 1)),
        ["UNSETTLING_LAMP"] = Once(Self(Powers.UnsettlingLamp, 1)),
        ["REPTILE_TRINKET"] = Once(Self(Powers.ReptileTrinket, 3)),
        ["DEMON_TONGUE"] = Once(Self(Powers.DemonTongue, 1)),
    };

    /// <summary>Relics whose effect depends on something the game layer reads: a counter, potions held, cards in hand or played.</summary>
    private static readonly string[] FromGameState = { "LIZARD_TAIL", "PEN_NIB", "GIRYA", "EMBER_TEA", "BELT_BUCKLE", "CLOAK_CLASP", "SCREAMING_FLAGON", "PAELS_EYE" };

    /// <summary>Handled by the fighter itself (<see cref="StartingOsty"/> and <see cref="OstyEachTurn"/>), so both screens have it at once.</summary>
    private static readonly string[] Phylacteries = { "BOUND_PHYLACTERY", "PHYLACTERY_UNBOUND" };

    /// <summary>
    /// The HP Osty has on turn 1 of a duel, or null without a relic that summons him. As in any fight of the base game, he
    /// starts fresh: nothing carries over from the run. Bound Phylactery summons 1 at combat start; Phylactery Unbound
    /// summons 5 at combat start and 2 more at the start of turn 1.
    /// </summary>
    public static int? StartingOsty(IEnumerable<string> relicIds)
    {
        int hp = 0;
        foreach (var id in relicIds)
        {
            if (id.Equals("BOUND_PHYLACTERY", StringComparison.OrdinalIgnoreCase)) hp += 1;
            else if (id.Equals("PHYLACTERY_UNBOUND", StringComparison.OrdinalIgnoreCase)) hp += 7;
        }
        return hp > 0 ? hp : null;
    }

    /// <summary>What the Phylacteries summon at the start of every later turn.</summary>
    public static int OstyEachTurn(IEnumerable<string> relicIds)
    {
        int hp = 0;
        foreach (var id in relicIds)
        {
            if (id.Equals("BOUND_PHYLACTERY", StringComparison.OrdinalIgnoreCase)) hp += 1;
            else if (id.Equals("PHYLACTERY_UNBOUND", StringComparison.OrdinalIgnoreCase)) hp += 2;
        }
        return hp;
    }

    public static bool Covers(string relicId) => ById.ContainsKey(relicId) || FromGameState.Contains(relicId, StringComparer.OrdinalIgnoreCase)
        || Phylacteries.Contains(relicId, StringComparer.OrdinalIgnoreCase);

    /// <summary>The plays these relics add on the player's own turn number (1-based), in the order the relics are held.</summary>
    /// <param name="counter">The number shown on a relic (Pen Nib attacks, Girya lifts, Ember Tea combats left).</param>
    /// <param name="potions">Potions held at the start of the turn.</param>
    public static IReadOnlyList<Play> For(IEnumerable<string> relicIds, int turn, Func<string, int>? counter = null, int potions = 0)
    {
        var plays = new List<Play>();
        foreach (var raw in relicIds)
        {
            var id = raw.ToUpperInvariant();
            Effect[]? effects = null;
            bool atEnd = false;
            if (ById.TryGetValue(id, out var t)) { if (t.OnTurn(turn)) effects = t.Effects(turn); atEnd = t.AtTurnEnd; }
            // A counter below zero means the relic is used up.
            else if (id == "LIZARD_TAIL" && turn == 1 && (counter?.Invoke(id) ?? 0) >= 0) effects = new[] { Self(Powers.LizardTail, 1) };
            else if (id == "PEN_NIB" && turn == 1) effects = new[] { Self(Powers.PenNib, 1 + Math.Max(0, counter?.Invoke(id) ?? 0) % 10) };
            else if (id == "GIRYA" && turn == 1 && counter?.Invoke(id) is int lifts and > 0) effects = new[] { Self(Powers.Strength, lifts) };
            else if (id == "EMBER_TEA" && turn == 1 && counter?.Invoke(id) > 0) effects = new[] { Self(Powers.Strength, 2) };
            else if (id == "BELT_BUCKLE" && potions == 0) effects = new[] { Self(Powers.BeltBuckle, 2) };
            if (effects != null) plays.Add(new Play(id, effects) { TurnStart = !atEnd, TurnEnd = atEnd });
        }
        return plays;
    }

    /// <summary>End-of-turn relics that read your hand. Add them after your last card, before planning ends.</summary>
    /// <param name="paelsEyeFires">The game's own Pael's Eye says this turn earns an extra one. It exhausts the hand first.</param>
    public static IReadOnlyList<Play> ForTurnEnd(IEnumerable<string> relicIds, int cardsInHand, bool paelsEyeFires = false)
    {
        var ids = relicIds.Select(r => r.ToUpperInvariant()).ToList();
        if (paelsEyeFires && ids.Contains("PAELS_EYE")) cardsInHand = 0;
        var plays = new List<Play>();
        foreach (var id in ids)
        {
            if (id == "PAELS_EYE" && paelsEyeFires) plays.Add(new Play(id, Self(Powers.PaelsEye, 1)) { TurnEnd = true });
            if (id == "CLOAK_CLASP" && cardsInHand > 0) plays.Add(new Play(id, Block(cardsInHand)) { TurnEnd = true });
            if (id == "SCREAMING_FLAGON" && cardsInHand == 0) plays.Add(new Play(id, Hit(20)) { TurnEnd = true });
        }
        return plays;
    }
}
