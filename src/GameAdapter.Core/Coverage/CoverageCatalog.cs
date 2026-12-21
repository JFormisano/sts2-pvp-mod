namespace Sts2Pvp.GameAdapter.Coverage;

/// <summary>
/// Catalog of every card, power, relic and potion of game v0.111.1 and how duels handle it.
/// Entries are registered by the per-character data files (CatalogData.*.cs). Use <see cref="Mapped"/> to turn a card entry into a Play.
/// </summary>
public static class CoverageCatalog
{
    private static readonly List<CatalogEntry> Entries = new();
    private static readonly Dictionary<string, CatalogEntry> ById = new(StringComparer.OrdinalIgnoreCase);

    static CoverageCatalog() { CatalogData.Register(Add); }

    private static void Add(CatalogEntry e) { Entries.Add(e); ById[$"{e.Kind}:{e.Id}"] = e; }

    public static IReadOnlyList<CatalogEntry> All => Entries;
    public static IEnumerable<CatalogEntry> Of(EntryKind kind) => Entries.Where(e => e.Kind == kind);
    public static CatalogEntry? Find(EntryKind kind, string id) => ById.TryGetValue($"{kind}:{id}", out var e) ? e : null;

    /// <summary>Maps a Card or Potion entry that carries Commands through the real mapper.</summary>
    public static MappedPlay Mapped(CatalogEntry e, ICommandMapper? mapper = null)
        => (mapper ?? new CommandMapper()).Map(new CardInfo(e.Id, e.Id, e.Commands ?? Array.Empty<GameCommand>()));
}
