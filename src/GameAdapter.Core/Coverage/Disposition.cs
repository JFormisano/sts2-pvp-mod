namespace Sts2Pvp.GameAdapter.Coverage;

/// <summary>What happens to a catalog entry in a duel. <see cref="NeedsRule"/> is the only open state.</summary>
public enum Disposition
{
    /// <summary>Handled: mapped to the duel engine, or run by the game because it only touches your own hand, deck or energy.</summary>
    Works,
    /// <summary>Never matters in a duel (out of combat, or a power no card, potion or relic gives).</summary>
    NoDuelEffect,
    /// <summary>Changes the board in a way the duel does not model yet.</summary>
    NeedsRule,
    /// <summary>Proposed to Jacob as not allowed in duels.</summary>
    ProposedBan,
}

public static class Dispositions
{
    /// <summary>Powers whose only hooks run after combat, so a duel never sees them.</summary>
    private static readonly string[] AfterCombatOnly = { "ForbiddenGrimoire", "Royalties", "TheHunt" };

    private static readonly string[] BoardHooks = { "damage", "block", "power", "hp", "death", "summon", "osty", "orb", "attack", "card played", "heal" };
    private static readonly string[] CombatHooks = { "combat start", "turn", "card", "energy", "shuffle", "draw", "room entered", "flush" };

    public static IReadOnlyList<CatalogEntry> Assign(IReadOnlyList<CatalogEntry> rows, ICommandMapper mapper)
    {
        var given = new HashSet<string>(
            rows.Where(r => r.Kind != EntryKind.Power).SelectMany(r => r.Commands ?? Array.Empty<GameCommand>())
                .Where(c => c.PowerId != null).Select(c => Key(c.PowerId!)),
            StringComparer.OrdinalIgnoreCase);
        return rows.Select(r => r with { Disposition = Of(r, mapper, given) }).ToList();
    }

    private static string Key(string id) => id.Replace("_", "");

    private static Disposition Of(CatalogEntry r, ICommandMapper mapper, HashSet<string> given)
    {
        bool Modelled(string id) => mapper.MapPower(id) != null || CommandMapper.IsPassThroughPower(id)
            || AfterCombatOnly.Any(a => Key(id).StartsWith(a, StringComparison.OrdinalIgnoreCase));
        switch (r.Kind)
        {
            case EntryKind.Card:
            case EntryKind.Potion:
                if (r.Status == CoverageStatus.Full) return Disposition.Works;
                var missing = (r.Commands ?? Array.Empty<GameCommand>())
                    .Where(c => c.Kind == CommandKind.ApplyPower && !Modelled(c.PowerId ?? "")).ToList();
                return missing.Count == 0 ? Disposition.Works : Disposition.NeedsRule;
            case EntryKind.Power:
                if (Modelled(r.Id)) return Disposition.Works;
                return given.Contains(Key(r.Id)) ? Disposition.NeedsRule : Disposition.NoDuelEffect;
            default:
                if (RelicTriggers.Covers(r.Id)) return Disposition.Works;
                var hooks = Hooks(r.Notes);
                var board = (r.Commands ?? Array.Empty<GameCommand>()).Where(c => c.Kind != CommandKind.Now).ToList();
                if (board.Count > 0) return Disposition.NeedsRule;
                if (hooks.Any(h => h.StartsWith("modifies damage") || h.StartsWith("modifies block"))) return Disposition.NeedsRule;
                bool inCombat = hooks.Any(h => CombatHooks.Any(h.Contains) && !h.Contains("reward") && !h.Contains("after obtained"));
                if (!inCombat) return Disposition.NoDuelEffect;
                // In-combat relics with no board command only touch your own hand, deck or energy, which the game runs itself.
                return (r.Commands?.Count ?? 0) > 0 || !hooks.Any(h => BoardHooks.Any(h.Contains) && !h.Contains("card played"))
                    ? Disposition.Works : Disposition.NeedsRule;
        }
    }

    private static IEnumerable<string> Hooks(string notes)
    {
        int i = notes.IndexOf("triggers:", StringComparison.Ordinal);
        if (i < 0) return Array.Empty<string>();
        var rest = notes[(i + 9)..];
        int end = rest.IndexOf(';');
        return (end < 0 ? rest : rest[..end]).Split(',', StringSplitOptions.TrimEntries);
    }
}
