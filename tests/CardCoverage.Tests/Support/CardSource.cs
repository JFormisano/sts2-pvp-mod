using Sts2Pvp.DuelCore;

namespace CardCoverage.Tests.Support;

public enum ItemKind { Card, Power, Potion, Relic }

/// <summary>One catalog entry as the duel sees it. Effects are DuelCore primitives, already classified (Now / Later).
/// For a Relic or Power, Effects are what it does when it is played or when the duel starts.</summary>
public sealed record CardInfo(string Name, string Character, ItemKind Kind, IReadOnlyList<Effect> Effects)
{
    public Play ToPlay() => new(Name, Effects);
}

/// <summary>
/// The only seam between these tests and the M3 catalog. <see cref="ReferenceCardSource"/> is the tests' own table, written
/// from the agreed rules and the base-game values. When the builder's catalog lands, add a source that adapts it and switch
/// <see cref="CardSources.Create"/>; every test then runs against the real data.
/// </summary>
public interface ICardSource
{
    CardInfo Get(string name);
    IEnumerable<CardInfo> All { get; }
}

public static class CardSources
{
    public static ICardSource Create() => new ReferenceCardSource();
}
