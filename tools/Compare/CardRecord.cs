using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;

namespace Sts2Pvp.Compare;

/// <summary>How every table entry is translated into the duel, and the message each translated play is sent as.</summary>
internal static class CardRecord
{
    public static SortedDictionary<string, string> All()
    {
        var all = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var mapper = new CommandMapper();
        var powerIds = new SortedSet<string>(RandomDuels.AllPowers, StringComparer.Ordinal);
        foreach (var entry in CoverageCatalog.All)
        {
            var text = Dump.Of(entry) + "\n";
            var commands = entry.Commands ?? Array.Empty<GameCommand>();
            foreach (var c in commands) if (c.PowerId != null) powerIds.Add(c.PowerId);
            if (entry.Kind is EntryKind.Card or EntryKind.Potion) text += Translations(mapper, entry.Id, commands);
            if (entry.Kind == EntryKind.Relic) text += Relic(entry.Id);
            all[$"{entry.Kind}:{entry.Id}"] = text;
        }
        foreach (var id in powerIds)
            foreach (var form in new[] { id, id + "Power", "POWER." + id.ToUpperInvariant() })
                all["power:" + form] = Dump.Of(new object?[] { mapper.MapPower(form), CommandMapper.IsPassThroughPower(form), CommandMapper.IsAlsoAppliedInGame(form) });
        // Command lists no card has today, so every branch of the mapper is compared.
        var ids = CoverageCatalog.All.Where(e => e.Kind == EntryKind.Card).Select(e => e.Id).ToArray();
        var powers = powerIds.ToArray();
        for (int seed = 0; seed < 5000; seed++)
        {
            var r = new Random(seed);
            var commands = Enumerable.Range(0, r.Next(1, 5)).Select(_ => new GameCommand((CommandKind)r.Next(7), r.Next(0, 4) * 3, r.Next(0, 3),
                (CommandTarget)r.Next(5), r.Next(2) == 0 ? powers[r.Next(powers.Length)] : "DoomPower", r.Next(5) == 0, (NowKind)r.Next(7),
                (DamageSource)r.Next(2), r.Next(4) == 0 ? 3 : 1, r.Next(4) == 0)).ToArray();
            all["synthetic:" + seed] = Translations(mapper, ids[r.Next(ids.Length)], commands);
        }
        return all;
    }

    private static string Translations(CommandMapper mapper, string id, IReadOnlyList<GameCommand> commands)
    {
        var doubled = commands.Select(c => c with { Amount = c.Amount * 2, Hits = c.Hits + 1, Unpowered = !c.Unpowered }).ToList();
        var cards = new[]
        {
            new CardInfo(id, id, commands),
            new CardInfo(id, id, commands, Traits: PlayTraits.Potion),
            new CardInfo(id, id, doubled, Traits: PlayTraits.Attack | PlayTraits.Upgraded, FormulaBase: 13, FormulaPer: 7, KillAmount: 9),
            new CardInfo(id, id, commands, TurnEnd: true, TurnStart: true),
        };
        var text = "";
        foreach (var card in cards)
        {
            var mapped = mapper.Map(card);
            text += Dump.Of(mapped) + " sent=" + PlayCodec.ToItem(mapped.Play).Extra + "\n";
        }
        return text + Dump.Of(new object?[] { CommandMapper.IsCalculated(id), CommandMapper.KillAmountVar(id) });
    }

    private static string Relic(string id)
    {
        var ids = new[] { id };
        var lines = new List<object?> { RelicTriggers.Covers(id), RelicTriggers.StartingOsty(ids) };
        for (int turn = 1; turn <= 8; turn++)
            for (int counter = -1; counter <= 11; counter++)
                lines.Add(RelicTriggers.For(ids, turn, _ => counter, potions: counter % 2 == 0 ? 0 : 1));
        lines.Add(RelicTriggers.ForTurnEnd(ids, 0));
        lines.Add(RelicTriggers.ForTurnEnd(ids, 3));
        return Dump.Of(lines);
    }

    public static IEnumerable<string> Lines() => All().Select(kv => $"cards {kv.Key} {Dump.Digest(kv.Value)}");
}
