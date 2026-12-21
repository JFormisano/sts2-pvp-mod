using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;

namespace CardCoverage.Tests.Real;

/// <summary>Loads the full v0.111.1 table the way the builder's loader does. CoverageCatalog.All itself only holds 3 seed rows at 8061d7c (reported as a bug).</summary>
public static class RealTable
{
    public static readonly IReadOnlyList<CatalogEntry> All = Load();

    static IReadOnlyList<CatalogEntry> Load()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "docs", "data", "v0.111.1-effects.json"))) dir = dir.Parent;
        if (dir == null) throw new FileNotFoundException("docs/data/v0.111.1-effects.json not found above the test binaries");
        return EffectsTable.Parse(File.ReadAllText(Path.Combine(dir.FullName, "docs", "data", "v0.111.1-effects.json")));
    }
    public static IEnumerable<CatalogEntry> Of(EntryKind k) => All.Where(e => e.Kind == k);
    public static CatalogEntry? Find(EntryKind k, string id) => All.FirstOrDefault(e => e.Kind == k && e.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    public static MappedPlay Mapped(CatalogEntry e) => CoverageCatalog.Mapped(e);
}
