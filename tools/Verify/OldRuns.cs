namespace Sts2Pvp.Verify;

/// <summary>
/// Pictures and videos add up, so only the latest runs are kept. The CLI lists the folders it made and deletes nothing else.
/// </summary>
internal static class OldRuns
{
    public const int Keep = 10;
    /// <summary>Tests give this a place of its own.</summary>
    public static string ListFile { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "sts2pvp-verify", "runs.txt");

    public static void Add(string folder)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ListFile)!);
        File.AppendAllLines(ListFile, new[] { folder });
    }

    public static void Clear(Action<string> say)
    {
        if (!File.Exists(ListFile)) return;
        var all = File.ReadAllLines(ListFile).Where(Directory.Exists).Distinct().ToList();
        foreach (var folder in all.SkipLast(Keep).ToList())
        {
            if (!MayDelete(folder)) continue;
            try { Directory.Delete(folder, recursive: true); all.Remove(folder); say("deleted an old run: " + folder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { say($"could not delete the old run {folder}: {e.Message}"); }
        }
        File.WriteAllLines(ListFile, all);
    }

    /// <summary>Not while it holds the only copy of something of the player's: a mod that is not back yet, or saves from before a change. Nor with another run inside.</summary>
    private static bool MayDelete(string folder) => Run.Read(folder) is { Closed: true, ModInstalled: null, SavesChanged: false } run && run.Folder == folder
        && Directory.EnumerateFiles(folder, "run.json", SearchOption.AllDirectories).Count() == 1;
}
