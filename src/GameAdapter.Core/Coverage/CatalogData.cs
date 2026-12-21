namespace Sts2Pvp.GameAdapter.Coverage;

/// <summary>Registration point for catalog rows. Rows are generated from the game's decompiled card, power, relic and potion models.</summary>
internal static partial class CatalogData
{
    internal static void Register(Action<CatalogEntry> add)
    {
        // Seed rows (basic cards); the full per-character tables are added as the decompiled data is pulled in.
        add(new("STRIKE_IRONCLAD", EntryKind.Card, "Ironclad", CoverageStatus.Full, "Damage 6",
            new[] { new GameCommand(CommandKind.Damage, 6) }));
        add(new("DEFEND_IRONCLAD", EntryKind.Card, "Ironclad", CoverageStatus.Full, "Block 5",
            new[] { new GameCommand(CommandKind.GainBlock, 5, Target: CommandTarget.Self) }));
        add(new("BASH", EntryKind.Card, "Ironclad", CoverageStatus.Full, "Damage 8, Vulnerable 2",
            new[] { new GameCommand(CommandKind.Damage, 8), new GameCommand(CommandKind.ApplyPower, 2, PowerId: "VULNERABLE_POWER") }));
        RegisterMore(add);
    }

    static partial void RegisterMore(Action<CatalogEntry> add);
}
