namespace Sts2Pvp.Verify.Tests;

public sealed class OldRunsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;
    public OldRunsTests() => OldRuns.ListFile = Path.Combine(_root, "list", "runs.txt");
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Made(string name, Action<Run>? but = null)
    {
        var run = new Run { Folder = Directory.CreateDirectory(Path.Combine(_root, name)).FullName, Closed = true };
        but?.Invoke(run);
        run.Save();
        OldRuns.Add(run.Folder);
        return run.Folder;
    }

    [Fact] public void Only_the_latest_ten_are_kept_and_only_runs_are_deleted()
    {
        var mine = Directory.CreateDirectory(Path.Combine(_root, "not-a-run")).FullName;
        var old = Made("old");
        var latest = Enumerable.Range(0, OldRuns.Keep).Select(i => Made("run" + i)).ToList();
        OldRuns.Clear(_ => { });
        Assert.False(Directory.Exists(old));
        Assert.All(latest.Append(mine), f => Assert.True(Directory.Exists(f)));
    }

    [Fact] public void A_run_that_holds_something_of_the_players_stays()
    {
        var keep = new[] { Made("mod", r => r.ModInstalled = "x"), Made("open", r => r.Closed = false), Made("saves", r => r.SavesChanged = true), Made("unknown") };
        keep = keep.Append(Made("outer")).ToArray();
        File.Delete(Path.Combine(keep[3], "run.json")); // no longer known to be ours
        for (int i = 1; i < OldRuns.Keep; i++) Made("run" + i);
        Made(Path.Combine("outer", "inner")); // one of the latest, so what is around it stays too
        OldRuns.Clear(_ => { });
        Assert.All(keep, f => Assert.True(Directory.Exists(f)));
    }
}
