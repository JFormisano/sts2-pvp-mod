namespace Sts2Pvp.GameAdapter.Coverage;

/// <summary>
/// Catalog of every card, power, relic and potion of game v0.111.1 and how duels handle it, loaded from the
/// embedded docs/data/v0.111.1-effects.json. Use <see cref="Mapped"/> to turn a card or potion entry into a Play.
/// </summary>
public static class CoverageCatalog
{
    private static readonly Lazy<IReadOnlyList<CatalogEntry>> Entries = new(Load);
    private static readonly Lazy<Dictionary<string, CatalogEntry>> ById =
        new(() => Entries.Value.ToDictionary(e => $"{e.Kind}:{e.Id}", StringComparer.OrdinalIgnoreCase));

    private static IReadOnlyList<CatalogEntry> Load()
    {
        using var stream = typeof(CoverageCatalog).Assembly.GetManifestResourceStream("sts2pvp.effects.json")
            ?? throw new InvalidOperationException("The effects table is not embedded in this assembly.");
        using var reader = new StreamReader(stream);
        return EffectsTable.Parse(reader.ReadToEnd());
    }

    public static IReadOnlyList<CatalogEntry> All => Entries.Value;
    public static IEnumerable<CatalogEntry> Of(EntryKind kind) => All.Where(e => e.Kind == kind);
    public static CatalogEntry? Find(EntryKind kind, string id) => ById.Value.TryGetValue($"{kind}:{id}", out var e) ? e : null;

    /// <summary>Maps a Card or Potion entry that carries Commands through the real mapper.</summary>
    public static MappedPlay Mapped(CatalogEntry e, ICommandMapper? mapper = null)
        => (mapper ?? new CommandMapper()).Map(new CardInfo(e.Id, e.Id, e.Commands ?? Array.Empty<GameCommand>(),
            Traits: e.Kind == EntryKind.Potion ? Sts2Pvp.DuelCore.PlayTraits.Potion : Sts2Pvp.DuelCore.PlayTraits.None));
}
