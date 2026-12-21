using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sts2Pvp.GameAdapter.Coverage;

/// <summary>
/// Loads docs/data/v0.111.1-effects.json (facts extracted from the game, no source) into catalog rows.
/// Schema: { "version": "0.111.1", "entries": [ { "id", "kind": "Card|Power|Relic|Potion", "character", "rarity", "notes",
///   "commands": [ { "kind": "Damage|GainBlock|ApplyPower|LoseHp|Heal|SummonOsty|Now", "amount", "hits", "target": "Self|Opponent|OpponentOsty|Both",
///   "powerId", "unblockable", "nowKind": "Draw|GainEnergy|Discard|Exhaust|CreateCard|XCostCount|Other", "source": "Fixed|OwnBlock", "strengthMultiplier" } ] } ] }
/// </summary>
public static class EffectsTable
{
    private static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private sealed class Cmd
    {
        public CommandKind Kind { get; set; }
        public int Amount { get; set; }
        public int Hits { get; set; } = 1;
        public CommandTarget Target { get; set; } = CommandTarget.Opponent;
        public string? PowerId { get; set; }
        public bool Unblockable { get; set; }
        public Sts2Pvp.DuelCore.NowKind? NowKind { get; set; }
        public Sts2Pvp.DuelCore.DamageSource? Source { get; set; }
        public int StrengthMultiplier { get; set; } = 1;
    }

    private sealed class Row
    {
        public string Id { get; set; } = "";
        public EntryKind Kind { get; set; }
        public string Character { get; set; } = "";
        public string? Rarity { get; set; }
        public string? Notes { get; set; }
        public List<Cmd>? Commands { get; set; }
    }

    private static string Join(string a, string b) => a.Length == 0 ? b : a + "; " + b;

    private sealed class Doc { public string? Version { get; set; } public List<Row> Entries { get; set; } = new(); }

    /// <summary>Parses the table; status is computed by mapping each row's commands (Partial if the mapper warns, Unsupported if it yields no effects).</summary>
    public static IReadOnlyList<CatalogEntry> Parse(string json, ICommandMapper? mapper = null)
    {
        mapper ??= new CommandMapper();
        var doc = JsonSerializer.Deserialize<Doc>(json, Opts) ?? new Doc();
        var list = new List<CatalogEntry>();
        foreach (var r in doc.Entries)
        {
            var cmds = (r.Commands ?? new()).Select(c => new GameCommand(c.Kind, c.Amount, c.Hits, c.Target, c.PowerId,
                c.Unblockable, c.NowKind ?? Sts2Pvp.DuelCore.NowKind.Other, c.Source ?? Sts2Pvp.DuelCore.DamageSource.Fixed, c.StrengthMultiplier)).ToList();
            // In 1v1 "any player" / "any ally" means yourself, so non-damage commands aimed there are self commands.
            if (r.Notes != null && (r.Notes.Contains("target AnyPlayer") || r.Notes.Contains("target AnyAlly")))
                cmds = cmds.Select(c => c.Kind == CommandKind.Damage ? c : c with { Target = CommandTarget.Self }).ToList();
            // Potions are never "powered": Strength, Dexterity, Weak, Frail and Vigor leave them alone.
            if (r.Kind == EntryKind.Potion)
                cmds = cmds.Select(c => c.Kind is CommandKind.Damage or CommandKind.GainBlock ? c with { Unpowered = true } : c).ToList();
            var status = CoverageStatus.Full; var notes = r.Notes ?? "";
            if (r.Kind is EntryKind.Card or EntryKind.Potion)
            {
                var m = mapper.Map(new CardInfo(r.Id, r.Id, cmds));
                if (cmds.Count == 0) notes = Join(notes, "no board effect (own hand/deck changes the game applies itself, or unplayable)");
                else if (m.Play.Effects.Count == 0) status = CoverageStatus.Unsupported;
                else if (m.Warnings.Count > 0) status = CoverageStatus.Partial;
                if (m.Warnings.Count > 0) notes = Join(notes, string.Join("; ", m.Warnings));
            }
            else if (r.Kind == EntryKind.Power)
            {
                bool ok = mapper.MapPower(r.Id) != null || CommandMapper.IsPassThroughPower(r.Id);
                if (!ok) { status = CoverageStatus.Unsupported; notes = Join(notes, "no duel model yet"); }
            }
            else if (r.Kind == EntryKind.Relic)
            {
                if (RelicTriggers.Covers(r.Id)) { }
                else if (cmds.Count == 0) { status = CoverageStatus.Unsupported; notes = Join(notes, "no duel effect (out-of-combat or hook-only)"); }
                else { status = CoverageStatus.Partial; notes = Join(notes, "combat effect; needs duel-start/turn-start relic hook (not wired yet)"); }
            }
            list.Add(new CatalogEntry(r.Id, r.Kind, r.Character, status, notes, cmds));
        }
        return Dispositions.Assign(list, mapper);
    }
}
