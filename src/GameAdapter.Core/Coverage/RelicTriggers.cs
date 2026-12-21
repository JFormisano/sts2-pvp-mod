using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter.Coverage;

/// <summary>
/// The combat relics duels support. Each turn, a player's relics become <see cref="Play"/>s queued before their cards,
/// so they go through the same preview, network and resolution path as cards. Amounts are the v0.111.1 base values.
/// </summary>
public static class RelicTriggers
{
    private sealed record Trigger(Func<int, bool> OnTurn, Effect Effect);

    private static bool Turn1(int t) => t == 1;
    private static Effect Self(string power, int n) => new ApplyPower(PowerTarget.Self, power, n);
    private static Effect Foe(string power, int n) => new ApplyPower(PowerTarget.Opponent, power, n);

    private static readonly Dictionary<string, Trigger> ById = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ANCHOR"] = new(Turn1, new GainBlock(10, Unpowered: true)),
        ["BAG_OF_MARBLES"] = new(Turn1, Foe(Powers.Vulnerable, 1)),
        ["RED_MASK"] = new(Turn1, Foe(Powers.Weak, 1)),
        ["AKABEKO"] = new(Turn1, Self(Powers.Vigor, 8)),
        ["VAJRA"] = new(Turn1, Self(Powers.Strength, 1)),
        ["ODDLY_SMOOTH_STONE"] = new(Turn1, Self(Powers.Dexterity, 1)),
        ["BRONZE_SCALES"] = new(Turn1, Self(Powers.Thorns, 3)),
        ["BLOOD_VIAL"] = new(Turn1, new Heal(2)),
        ["HORN_CLEAT"] = new(t => t == 2, new GainBlock(14, Unpowered: true)),
        ["CAPTAINS_WHEEL"] = new(t => t == 3, new GainBlock(18, Unpowered: true)),
        ["MERCURY_HOURGLASS"] = new(_ => true, new Damage(3, Unpowered: true)),
    };

    public static bool Covers(string relicId) => ById.ContainsKey(relicId);

    /// <summary>The plays these relics add on the given turn (1-based), in the order the relics are held.</summary>
    public static IReadOnlyList<Play> For(IEnumerable<string> relicIds, int turn) => relicIds
        .Where(id => ById.TryGetValue(id, out var t) && t.OnTurn(turn))
        .Select(id => new Play(id.ToUpperInvariant(), ById[id].Effect) { TurnStart = true })
        .ToList();
}
