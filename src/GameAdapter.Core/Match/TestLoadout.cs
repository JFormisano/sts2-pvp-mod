namespace Sts2Pvp.GameAdapter;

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
