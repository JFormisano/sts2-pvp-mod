namespace Sts2Pvp.GameAdapter;

public sealed record LoadoutCard(string Id, bool Upgraded = false);

/// <summary>What a player built for a custom duel: the whole deck, the relics on top of the starting one, and the potions.</summary>
public sealed record CustomLoadout(IReadOnlyList<LoadoutCard> Cards, IReadOnlyList<string> Relics, IReadOnlyList<string> Potions);

/// <summary>What one character can build from. The game fills it in from its own data.</summary>
/// <param name="Cards">Every allowed card (the character's own and colorless), and whether it can be upgraded.</param>
/// <param name="Basics">The starter deck's own Strike and Defend: capped at the number it starts with, not at the copy limit.</param>
public sealed record LoadoutPool(
    IReadOnlyDictionary<string, bool> Cards,
    IReadOnlyList<string> StarterDeck,
    IReadOnlySet<string> Basics,
    IReadOnlySet<string> StartingRelics,
    IReadOnlySet<string> Relics,
    IReadOnlySet<string> Potions)
{
    /// <summary>How many copies of a card a deck may hold.</summary>
    public int CopyLimit(string id, CustomDuelRules rules) => Basics.Contains(id) ? StarterDeck.Count(s => s == id) : rules.MaxCopies;
}

public static class LoadoutCheck
{
    /// <summary>Why this loadout can't be taken into a duel; empty if it can. A null loadout is the starter deck.</summary>
    /// <param name="name">What to call a card, relic or potion in the text; its id if not given.</param>
    public static IReadOnlyList<string> Problems(CustomLoadout? build, LoadoutPool pool, CustomDuelRules rules, Func<string, string>? name = null)
    {
        name ??= id => id;
        build ??= new CustomLoadout(pool.StarterDeck.Select(id => new LoadoutCard(id)).ToList(), Array.Empty<string>(), Array.Empty<string>());
        // It comes off the network, so nothing in it is taken on trust.
        if (build.Cards == null || build.Relics == null || build.Potions == null
            || build.Cards.Any(c => c?.Id == null) || build.Relics.Contains(null!) || build.Potions.Contains(null!))
            return new[] { "The loadout is incomplete." };

        return CardProblems(build.Cards, pool, rules, name)
            .Concat(RelicProblems(build.Relics, pool, rules, name))
            .Concat(PotionProblems(build.Potions, pool, rules, name))
            .ToList();
    }

    /// <summary>The deck's share of <see cref="Problems"/>.</summary>
    public static IReadOnlyList<string> CardProblems(IReadOnlyList<LoadoutCard> cards, LoadoutPool pool, CustomDuelRules rules, Func<string, string>? name = null)
    {
        name ??= id => id;
        var problems = new List<string>();
        if (cards.Count < rules.MinDeck)
            problems.Add($"Add {Count(rules.MinDeck - cards.Count, "card", "cards")}. The host's minimum is {rules.MinDeck}.");
        TooMany(problems, "Remove", cards.Count, rules.MaxDeck, "card", "cards");

        foreach (var copies in cards.GroupBy(c => c.Id))
        {
            var id = copies.Key;
            if (!pool.Cards.TryGetValue(id, out var upgradable)) { problems.Add($"{name(id)} isn't a card your character can use."); continue; }
            if (!upgradable && copies.Any(c => c.Upgraded)) problems.Add($"{name(id)} can't be upgraded.");
            bool basic = pool.Basics.Contains(id);
            int limit = pool.CopyLimit(id, rules);
            int over = copies.Count() - limit;
            if (over > 0)
                problems.Add($"Remove {Count(over, "copy", "copies")} of {name(id)}. {(basic ? "You start with" : "The host's limit is")} {limit}.");
        }

        int upgrades = cards.Count(c => c.Upgraded);
        TooMany(problems, "Undo", upgrades, rules.MaxUpgrades, "upgrade", "upgrades");
        return problems;
    }

    public static IReadOnlyList<string> RelicProblems(IReadOnlyList<string> chosen, LoadoutPool pool, CustomDuelRules rules, Func<string, string>? name = null)
    {
        name ??= id => id;
        var problems = new List<string>();
        foreach (var relics in chosen.GroupBy(r => r))
        {
            if (!pool.Relics.Contains(relics.Key)) problems.Add($"{name(relics.Key)} isn't a relic.");
            else if (pool.StartingRelics.Contains(relics.Key)) problems.Add($"You already start with {name(relics.Key)}.");
            else if (relics.Count() > 1) problems.Add($"{name(relics.Key)} is in your relics twice.");
        }
        // Repeats are reported above, not counted again here.
        TooMany(problems, "Remove", chosen.Distinct().Count(), rules.MaxRelics, "relic", "relics");
        return problems;
    }

    public static IReadOnlyList<string> PotionProblems(IReadOnlyList<string> chosen, LoadoutPool pool, CustomDuelRules rules, Func<string, string>? name = null)
    {
        name ??= id => id;
        var problems = new List<string>();
        foreach (var id in chosen.Distinct().Where(id => !pool.Potions.Contains(id))) problems.Add($"{name(id)} isn't a potion.");
        TooMany(problems, "Remove", chosen.Count, rules.MaxPotions, "potion", "potions");
        return problems;
    }

    private static void TooMany(List<string> problems, string verb, int have, int limit, string one, string many)
    {
        if (have > limit) problems.Add($"{verb} {Count(have - limit, one, many)}. The host's limit is {limit}.");
    }

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
}

/// <summary>
/// TEST-ONLY. A loadout written as text, until there is a builder screen:
/// <c>cards=STRIKE_IRONCLAD*5,BASH+;relics=VAJRA,ANCHOR;potions=FIRE_POTION*2</c>. <c>cards</c> is the whole deck.
/// </summary>
public static class TestLoadout
{
    public static CustomLoadout Parse(string text)
    {
        var parts = new Dictionary<string, List<string>> { ["cards"] = new(), ["relics"] = new(), ["potions"] = new() };
        const StringSplitOptions Tidy = StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries;
        foreach (var part in text.Split(';', Tidy))
        {
            var sides = part.Split('=', 2, StringSplitOptions.TrimEntries);
            if (sides.Length != 2 || !parts.TryGetValue(sides[0], out var list)) throw new FormatException($"Expected cards=, relics= or potions=, not \"{part}\".");
            foreach (var entry in sides[1].Split(',', Tidy))
            {
                var counted = entry.Split('*', 2, StringSplitOptions.TrimEntries);
                int times = 1;
                if (counted.Length == 2 && (!int.TryParse(counted[1], out times) || times is < 1 or > 99)) throw new FormatException($"Bad count in \"{entry}\".");
                for (int i = 0; i < times; i++) list.Add(counted[0]);
            }
        }
        var cards = parts["cards"].Select(c => c.EndsWith('+') ? new LoadoutCard(c[..^1], true) : new LoadoutCard(c)).ToList();
        return new CustomLoadout(cards, parts["relics"], parts["potions"]);
    }
}
