using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter.Coverage;

/// <summary>How a catalog entry is handled in a duel.</summary>
public enum CoverageStatus
{
    /// <summary>Every effect is mapped to a DuelCore primitive.</summary>
    Full,
    /// <summary>Mapped, but some effect is approximated or dropped (see Notes).</summary>
    Partial,
    /// <summary>Nothing meaningful maps; the entry has no duel effect (or is disabled).</summary>
    Unsupported,
}

public enum EntryKind { Card, Power, Relic, Potion }

/// <summary>One row of the coverage catalog (also rendered into docs/card-coverage.md).</summary>
public sealed record CatalogEntry(
    string Id,
    EntryKind Kind,
    string Character,
    CoverageStatus Status,
    string Notes = "",
    IReadOnlyList<GameCommand>? Commands = null,
    Disposition Disposition = Disposition.NeedsRule);

/// <summary>Now/later classification of game commands and DuelCore effects.</summary>
public static class Classification
{
    /// <summary>Timing and resolution phase a recorded game command ends up with after mapping.</summary>
    public static (Timing Timing, Phase Phase) Of(GameCommand c) => c.Kind switch
    {
        CommandKind.Now => (Timing.Now, Phase.None),
        CommandKind.GainBlock => c.Target == CommandTarget.Self ? (Timing.Later, Phase.Block) : (Timing.Later, Phase.None),
        CommandKind.Damage => c.Target == CommandTarget.Self ? (Timing.Later, Phase.SelfPower) : (Timing.Later, Phase.Chain),
        CommandKind.ApplyPower => c.Target == CommandTarget.Self ? (Timing.Later, Phase.SelfPower) : (Timing.Later, Phase.Chain),
        CommandKind.LoseHp or CommandKind.Heal or CommandKind.SummonOsty => (Timing.Later, Phase.SelfPower),
        _ => (Timing.Later, Phase.None),
    };

    /// <summary>Timing of a mapped DuelCore effect.</summary>
    public static Timing Of(Effect e) => e.Timing;

    /// <summary>True if the whole play is only Now effects (resolves entirely at play time).</summary>
    public static bool IsAllNow(Play p) => p.Effects.All(e => e.Timing == Timing.Now);
}
