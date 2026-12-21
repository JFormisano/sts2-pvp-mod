namespace Sts2Pvp.GameAdapter.Coverage;

/// <summary>What happens to a catalog entry in a duel. <see cref="NotBuilt"/> is the only open state.</summary>
public enum Disposition
{
    /// <summary>Handled: mapped to the duel engine, or run by the game because it only touches your own hand, deck or energy.</summary>
    Works,
    /// <summary>Never matters in a duel (out of combat, or a power no card, potion or relic gives).</summary>
    NoDuelEffect,
    /// <summary>Its rule is known (docs/data/v0.111.1-rules.json) but the duel does not do it yet.</summary>
    NotBuilt,
    /// <summary>Proposed to Jacob as not allowed in duels.</summary>
    ProposedBan,
}

public static class Dispositions
{
    /// <summary>Powers whose only hooks run after combat, so a duel never sees them.</summary>
    private static readonly string[] AfterCombatOnly = { "ForbiddenGrimoire", "Royalties", "TheHunt" };

    /// <summary>Multiplayer-only cards and their powers: they can't be offered in the solo runs duels are built from.</summary>
    private static readonly HashSet<string> Multiplayer = new(StringComparer.OrdinalIgnoreCase) { "BEACON_OF_HOPE", "COVERED", "CACOPHONY", "CONCOCT", "COORDINATE", "FADE", "FLANKING", "HAMMER_TIME", "HIBERNATE", "IMITATION_LEARNING", "INTERCEPT", "KNOCKDOWN", "ONE_FOR_ALL", "SNEAKY", "SOULBOUND", "TAG_TEAM", "TANK", "UNDERWORLD" };

    /// <summary>Relics that only act outside combat (a duel starts at full HP and is not a room).</summary>
    private static readonly HashSet<string> OutOfCombat = new(StringComparer.OrdinalIgnoreCase) { "BLACK_BLOOD", "BURNING_BLOOD", "BOOK_REPAIR_KNIFE", "FRAGRANT_MUSHROOM", "LAVA_LAMP", "LEES_WAFFLE", "FAKE_LEES_WAFFLE", "MEAL_TICKET", "MEAT_ON_THE_BONE", "PRECARIOUS_SHEARS", "REGAL_PILLOW", "ETERNAL_FEATHER", "PLANISPHERE", "SLING_OF_COURAGE", "PANTOGRAPH", "DATA_DISK" };

    /// <summary>Relics that act while a card is played: the game runs them and the play records what they do.</summary>
    private static readonly HashSet<string> GameRun = new(StringComparer.OrdinalIgnoreCase) { "BONE_FLUTE", "BOOK_OF_FIVE_RINGS", "CHARONS_ASHES", "DAUGHTER_OF_THE_WIND", "FORGOTTEN_SOUL", "GALACTIC_DUST", "INTIMIDATING_HELMET", "KUNAI", "KUSARIGAMA", "LETTER_OPENER", "LOST_WISP", "MINI_REGENT", "ORNAMENTAL_FAN", "PERMAFROST", "RAINBOW_RING", "REGALITE", "SHURIKEN", "THE_ABACUS", "TINGSHA", "TOUGH_BANDAGES", "TUNING_FORK", "FAKE_SNECKO_EYE", "SNECKO_EYE" };

    /// <summary>Proposed to Jacob, with the reason. Not enforced anywhere.</summary>
    public static readonly IReadOnlyDictionary<string, string> ProposedBans = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["LIZARD_TAIL"] = "revives once per run, which a duel can't track",
        ["UNDYING_SIGIL"] = "changes when Doom triggers",
        ["BEATING_REMNANT"] = "a 20 HP per turn cap",
        ["PAELS_LEGION"] = "a pet with its own cooldown",
        ["AMBERGRIS"] = "an extra turn has no meaning with simultaneous turns",
        ["AMBERGRIS_POWER"] = "an extra turn has no meaning with simultaneous turns",
    };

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

    private static readonly HashSet<string> OrbPowers = new(StringComparer.OrdinalIgnoreCase)
    { "StormPower", "TrashToTreasurePower", "LoopPower", "LightningRodPower", "SpinnerPower", "ThunderPower", "CoolantPower", "ConsumingShadowPower", "HailstormPower" };

    private static Disposition Of(CatalogEntry r, ICommandMapper mapper, HashSet<string> given)
    {
        bool Modelled(string id) => mapper.MapPower(id) != null || CommandMapper.IsPassThroughPower(id)
            || AfterCombatOnly.Any(a => Key(id).StartsWith(a, StringComparison.OrdinalIgnoreCase));
        if (ProposedBans.ContainsKey(r.Id)) return Disposition.ProposedBan;
        if (Multiplayer.Contains(r.Kind == EntryKind.Power && r.Id.EndsWith("_POWER") ? r.Id[..^6] : r.Id)) return Disposition.NoDuelEffect;
        if (r.Kind == EntryKind.Relic && OutOfCombat.Contains(r.Id)) return Disposition.NoDuelEffect;
        if (r.Kind == EntryKind.Relic && GameRun.Contains(r.Id)) return Disposition.Works;
        // Orb triggers need the game layer to capture what orbs do (docs/card-coverage.md).
        if (r.Kind == EntryKind.Power && OrbPowers.Contains(Key(r.Id))) return Disposition.NotBuilt;
        switch (r.Kind)
        {
            case EntryKind.Card:
            case EntryKind.Potion:
                if (r.Status == CoverageStatus.Full) return Disposition.Works;
                if ((r.Commands ?? Array.Empty<GameCommand>()).Any(c => c.PowerId != null && OrbPowers.Contains(Key(c.PowerId)))) return Disposition.NotBuilt;
                var missing = (r.Commands ?? Array.Empty<GameCommand>())
                    .Where(c => c.Kind == CommandKind.ApplyPower && !Modelled(c.PowerId ?? "")).ToList();
                return missing.Count == 0 ? Disposition.Works : Disposition.NotBuilt;
            case EntryKind.Power:
                if (Modelled(r.Id)) return Disposition.Works;
                return given.Contains(Key(r.Id)) ? Disposition.NotBuilt : Disposition.NoDuelEffect;
            default:
                if (RelicTriggers.Covers(r.Id)) return Disposition.Works;
                var hooks = Hooks(r.Notes);
                var board = (r.Commands ?? Array.Empty<GameCommand>()).Where(c => c.Kind != CommandKind.Now).ToList();
                if (board.Count > 0) return Disposition.NotBuilt;
                if (hooks.Any(h => h.StartsWith("modifies damage") || h.StartsWith("modifies block"))) return Disposition.NotBuilt;
                bool inCombat = hooks.Any(h => CombatHooks.Any(h.Contains) && !h.Contains("reward") && !h.Contains("after obtained"));
                if (!inCombat) return Disposition.NoDuelEffect;
                // In-combat relics with no board command only touch your own hand, deck or energy, which the game runs itself.
                return (r.Commands?.Count ?? 0) > 0 || !hooks.Any(h => BoardHooks.Any(h.Contains) && !h.Contains("card played"))
                    ? Disposition.Works : Disposition.NotBuilt;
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
