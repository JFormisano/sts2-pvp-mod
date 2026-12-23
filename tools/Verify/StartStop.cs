using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Sts2Pvp.GameAdapter.Verify;

namespace Sts2Pvp.Verify;

internal sealed record StartOptions
{
    public string? Out { get; init; }
    /// <summary>A folder with a built mod, or null to use the one that is installed.</summary>
    public string? Mod { get; init; }
    public int Copies { get; init; } = 1;
    public bool PcIsFree { get; init; }
    public double IdleMinutes { get; init; } = 30;
    public string GameFolder { get; init; } = @"C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2";
    public string Exe { get; init; } = "SlayTheSpire2.exe";
    public string[] ExeArgs { get; init; } = Array.Empty<string>();
    /// <summary>null: the usual places on this PC.</summary>
    public List<string>? SaveRoots { get; init; }
    public Dictionary<string, string> HostEnv { get; init; } = new();
    public Dictionary<string, string> GuestEnv { get; init; } = new();
}

/// <summary>Opening and closing a run, so that the PC is left as it was found.</summary>
internal static class StartStop
{
    private const int PcIdleMinutes = 5, StartMinutes = 3;
    private const string CommitFile = "commit.txt";

    /// <summary>Builds the mod into a folder of its own; nothing is installed. Notes the commit beside it.</summary>
    public static void Build(string to, Action<string> say)
    {
        var root = Repo.Root();
        to = Path.GetFullPath(to);
        if (Directory.Exists(to) && Directory.EnumerateFileSystemEntries(to).Any()) throw new VerifyException($"{to} is not empty.");
        bool changed = Repo.Git(root, "status", "--porcelain", "--untracked-files=no").Length > 0 || Repo.NewSource(root).Any();
        var commit = Repo.Git(root, "rev-parse", "HEAD") + (changed ? " plus changes that are not committed" : "");
        // --no-incremental: the build id must come from this commit. ModsDir: a plain build would install into the game.
        using var p = Process.Start(new ProcessStartInfo("dotnet", new[] { "build", Path.Combine(root, "Sts2Pvp.csproj"), "-c", "Release", "--no-incremental", "-v", "q", $"-p:ModsDir={to}{Path.DirectorySeparatorChar}", $"-p:PathMap={root}=/src" }))!;
        p.WaitForExit();
        if (p.ExitCode != 0) throw new VerifyException("The build failed.");
        File.WriteAllText(Path.Combine(to, CommitFile), commit);
        say($"built {commit}\ninto {to}");
    }

    public static Run Start(StartOptions o, Action<string> say)
    {
        if (Run.Open() is { } open) throw new VerifyException($"A run is still open in {open.Folder}. Close it with: verify stop");
        var exe = Path.Combine(o.GameFolder, o.Exe);
        if (!File.Exists(exe)) throw new VerifyException($"No game at {exe}. Say where with --game.");
        if (Process.GetProcessesByName(Path.GetFileNameWithoutExtension(o.Exe)).Length > 0) throw new VerifyException("The game is already running. It may be the player's own: ask, never close it.");
        if (!o.PcIsFree && Pc.IdleSeconds() < PcIdleMinutes * 60) throw new VerifyException($"The PC was used in the last {PcIdleMinutes} minutes. Ask first, then add --pc-is-free.");
        var folder = Path.GetFullPath(o.Out ?? throw new VerifyException("Say where the results go with --out."));
        if (Inside(folder, Repo.Root())) throw new VerifyException("The pictures show the game's art, so --out must be outside the repository.");
        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any()) throw new VerifyException($"{folder} is not empty.");
        if (o.Mod is { } m && !File.Exists(Path.Combine(m, "Sts2Pvp.dll"))) throw new VerifyException($"No Sts2Pvp.dll in {m}. Make one with: verify build --to <folder>");

        var run = new Run
        {
            Folder = folder, Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)), PcIsFree = o.PcIsFree, IdleMinutes = o.IdleMinutes,
            Switches = Switches("host", o.HostEnv).Concat(o.Copies == 2 ? Switches("guest", o.GuestEnv) : Array.Empty<string>()).ToList(),
            SaveRoots = o.SaveRoots ?? Pc.SaveRoots(o.GameFolder), Commit = "see the build below (the installed mod was used)",
        };
        Directory.CreateDirectory(folder);
        run.Saves = Pc.HashSaves(run.SaveRoots);
        foreach (var (root, i) in run.SaveRoots.Select((r, i) => (r, i))) BackUpSaves(root, Path.Combine(run.Sub("saves-before"), i.ToString()), run.Saves.Keys);
        run.MarkOpen(); // from here on, stop puts everything back
        OldRuns.Add(folder);
        bool interrupted = false;
        ConsoleCancelEventHandler onCancel = (_, e) => { e.Cancel = true; interrupted = true; };
        Console.CancelKeyPress += onCancel;
        try
        {
            StartGuard();
            if (o.Mod is { } mod) Install(run, mod, Path.Combine(o.GameFolder, "mods", "Sts2Pvp"));
            StartCopy(run, "host", exe, o, o.HostEnv, say, () => interrupted);
            if (o.Copies == 2) StartCopy(run, "guest", exe, o, o.GuestEnv, say, () => interrupted);
            return run;
        }
        catch { Stop(run, say); throw; }
        finally { Console.CancelKeyPress -= onCancel; }
    }

    private static IEnumerable<string> Switches(string copy, Dictionary<string, string> env) => env.Select(e => $"{copy}: started with {e.Key}={e.Value}");

    /// <summary>A process of its own that outlives this one, and the session.</summary>
    private static void StartGuard()
    {
        bool windows = OperatingSystem.IsWindows();
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, windows ? "verify.exe" : "verify"), "guard") { UseShellExecute = windows, WindowStyle = ProcessWindowStyle.Hidden };
        if (!windows) start.RedirectStandardInput = start.RedirectStandardOutput = start.RedirectStandardError = true; // it must not hold on to ours
        Process.Start(start);
    }

    /// <summary>Waits until the run is closed, or closes it once nobody has used it for a while.</summary>
    public static void Guard()
    {
        if (Run.Open() is not { } run) return;
        // Dates only: on Windows, reading a file could get in the way of a command that is writing it.
        var opened = File.GetLastWriteTimeUtc(Run.OpenMark);
        while (File.Exists(Run.OpenMark) && File.GetLastWriteTimeUtc(Run.OpenMark) == opened)
        {
            if (run.Idle().TotalMinutes < run.IdleMinutes) { Thread.Sleep(2000); continue; }
            run = Run.Open()!;
            Note(run, $"closed by itself: no command for {run.IdleMinutes:0.##} minutes", ok: false, "the session that opened it probably ended");
            try { Stop(run, _ => { }); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(30000); } // a file was in use
        }
    }

    private static bool Inside(string folder, string parent) =>
        (folder + Path.DirectorySeparatorChar).StartsWith(parent + Path.DirectorySeparatorChar, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static void BackUpSaves(string root, string to, IEnumerable<string> files)
    {
        foreach (var f in files.Where(f => Inside(f, root)))
        {
            var copy = Path.Combine(to, Path.GetRelativePath(root, f));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(f, copy);
        }
    }

    private static void Install(Run run, string mod, string installed)
    {
        if (Directory.Exists(installed)) Pc.CopyFolder(installed, Path.Combine(run.Folder, "mod-before"));
        run.ModInstalled = installed;
        if (File.Exists(Path.Combine(mod, CommitFile))) run.Commit = File.ReadAllText(Path.Combine(mod, CommitFile)).Trim();
        else run.Commit = "see the build below (the folder did not say)";
        run.Save();
        Directory.CreateDirectory(installed);
        foreach (var name in new[] { "Sts2Pvp.dll", "Sts2Pvp.json" }) File.Copy(Path.Combine(mod, name), Path.Combine(installed, name), overwrite: true);
    }

    private static void StartCopy(Run run, string name, string exe, StartOptions o, Dictionary<string, string> env, Action<string> say, Func<bool> interrupted)
    {
        var copy = new GameCopy { Name = name, Port = Pc.FreePort(), Log = Path.Combine(run.Sub("logs"), name + ".log"), GameLog = Path.Combine(run.Sub("logs"), name + "-game.log") };
        // Set on this process, which the game takes them from. Started through the shell on Windows, the game does not hold on to
        // our output, or whoever reads that would wait until the game closes.
        foreach (string left in Environment.GetEnvironmentVariables().Keys.Cast<string>().Where(k => k.StartsWith("STS2PVP_")).ToList()) Environment.SetEnvironmentVariable(left, null);
        foreach (var (k, v) in env) Environment.SetEnvironmentVariable(k, v);
        Environment.SetEnvironmentVariable("STS2PVP_LOGFILE", copy.Log);
        Environment.SetEnvironmentVariable(DoorSetting.Variable, new DoorSetting(copy.Port, run.Token).ToString());
        var p = Process.Start(new ProcessStartInfo(exe, o.ExeArgs.Concat(new[] { "--log-file", copy.GameLog })) { WorkingDirectory = o.GameFolder, UseShellExecute = OperatingSystem.IsWindows() })!;
        (copy.Pid, copy.Started) = (p.Id, p.StartTime);
        run.Copies.Add(copy);
        run.Save();
        for (var clock = Stopwatch.StartNew(); ; Thread.Sleep(500))
        {
            if (interrupted()) throw new VerifyException("Interrupted. Everything is put back.");
            run.Touch();
            try
            {
                var hello = Door.Ask(copy.Port, run.Token, TimeSpan.FromSeconds(20), "hello");
                run.Build = hello.GetProperty("Build").GetString()!;
                run.Save();
                say($"{name} is at the main menu, build {run.Build}");
                if (hello.GetProperty("SavedRun").GetBoolean()) say("note: this profile has a saved run. Stay out of Singleplayer and Multiplayer, or it could be lost.");
                return;
            }
            catch (DoorClosedException) when (Pc.Process(copy) != null && clock.Elapsed.TotalMinutes < StartMinutes) { }
            catch (DoorClosedException) { throw new VerifyException($"The {name} never opened its test connection. Is this a build from before the CLI, or is the mod switched off?"); }
        }
    }

    /// <summary>Closes the copies this run started, puts the mod back, compares the saves and writes the report. Safe to run again.</summary>
    public static bool Stop(Run run, Action<string> say)
    {
        foreach (var copy in run.Copies)
        {
            FinishFilm(run, copy);
            if (Pc.Process(copy) is not { } p)
            {
                if (!copy.MeantToQuit) Note(run, $"the {copy.Name} was still running at the end", false, "it was gone: a crash, or someone closed it");
                continue;
            }
            copy.MeantToQuit = true; // from here on by us, also if stop has to run twice
            run.Save();
            try { Door.Ask(copy.Port, run.Token, TimeSpan.FromSeconds(5), "quit"); }
            catch (Exception e) when (e is DoorClosedException or VerifyException) { }
            if (p.WaitForExit(15000)) continue;
            p.Kill();
            p.WaitForExit(15000);
            say($"{copy.Name} did not quit by itself and was stopped");
            run.Steps.Add(new(DateTime.Now, copy.Name, "quit", StepKind.Action, Ok: false, Counts: false, "it hung and had to be stopped"));
        }
        if (run.ModInstalled is { } installed)
        {
            var before = Path.Combine(run.Folder, "mod-before");
            bool back = true;
            if (Directory.Exists(before)) { Pc.CopyFolder(before, installed); back = Same(before, installed); Note(run, "the player's own mod is back", back, installed); }
            else { foreach (var name in new[] { "Sts2Pvp.dll", "Sts2Pvp.json" }) File.Delete(Path.Combine(installed, name)); Note(run, "the test build is gone again", true, "there was no mod before"); }
            if (back) run.ModInstalled = null;
        }
        var now = Pc.HashSaves(run.SaveRoots);
        var changed = run.Saves.Keys.Union(now.Keys).Where(f => run.Saves.GetValueOrDefault(f) != now.GetValueOrDefault(f)).Order().ToList();
        Note(run, "saves are untouched", changed.Count == 0, changed.Count == 0 ? $"{now.Count} files are the same" : "changed: " + string.Join(", ", changed) + "; copies from before are in saves-before");
        run.SavesChanged = changed.Count > 0;
        run.Closed = run.ModInstalled == null;
        run.Save();
        var report = Path.Combine(run.Folder, "report.md");
        File.WriteAllText(report, Report.Text(run));
        if (run.Closed) { Run.MarkClosed(); OldRuns.Clear(say); }
        else say("The player's own mod is NOT back yet. Run verify stop again.");
        say(File.ReadLines(report).First().TrimStart('#', ' '));
        say("report: " + report);
        return Report.Passed(run);
    }

    /// <summary>A film nobody cut still belongs in the report, most of all when the game crashed in it.</summary>
    private static void FinishFilm(Run run, GameCopy copy)
    {
        if (copy.Filming is not { } folder) return;
        copy.Filming = null;
        var (ok, detail) = (false, "");
        try
        {
            try { Door.Ask(copy.Port, run.Token, TimeSpan.FromSeconds(20), "cut"); }
            catch (Exception e) when (e is DoorClosedException or VerifyException) { Film.ListPictures(folder); }
            (ok, detail) = (true, Film.Make(folder));
        }
        catch (Exception e) when (e is VerifyException or IOException) { detail = e.Message; }
        run.Steps.Add(new(DateTime.Now, copy.Name, "cut (by stop)", StepKind.Film, ok, Counts: false, detail));
        run.Save();
    }

    /// <summary>Only a failure counts: tidying up is not a check of the feature.</summary>
    private static void Note(Run run, string what, bool ok, string detail) =>
        run.Steps.Add(new(DateTime.Now, "PC", what, StepKind.Action, ok, Counts: !ok, detail));

    private static bool Same(string before, string installed) => Directory.EnumerateFiles(before, "*", SearchOption.AllDirectories)
        .All(f => Path.Combine(installed, Path.GetRelativePath(before, f)) is var now && File.Exists(now) && Pc.Hash(now) == Pc.Hash(f));
}
