using System.Text.Json;

namespace Sts2Pvp.Verify;

internal enum StepKind { Action, Check, Shortcut, Picture, Film }

/// <summary>One command as it went. <paramref name="Counts"/>: a failure here fails the whole run.</summary>
internal sealed record Step(DateTime At, string Copy, string Command, StepKind Kind, bool Ok, bool Counts, string Detail);

internal sealed class GameCopy
{
    public string Name { get; set; } = "";
    public int Port { get; set; }
    public int Pid { get; set; }
    public DateTime Started { get; set; }
    /// <summary>The mod's own lines about matches and duels.</summary>
    public string Log { get; set; } = "";
    /// <summary>Everything the game itself writes down, errors included.</summary>
    public string GameLog { get; set; } = "";
    public string? Filming { get; set; }
    /// <summary>The run meant this copy to quit. Otherwise a copy that is gone at the end has crashed.</summary>
    public bool MeantToQuit { get; set; }
}

/// <summary>
/// One run of the game under the CLI, from start to stop. It lives in run.json in the run's folder, because each command is a
/// process of its own. A small file in the temp folder says which run is open.
/// </summary>
internal sealed class Run
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    /// <summary>Tests give each run a place of its own.</summary>
    public static string OpenMark { get; set; } = Path.Combine(Path.GetTempPath(), "sts2pvp-verify-open.txt");

    public string Folder { get; set; } = "";
    public string Token { get; set; } = "";
    public DateTime Started { get; set; } = DateTime.Now;
    public string Build { get; set; } = "";
    public string Commit { get; set; } = "";
    public bool PcIsFree { get; set; }
    /// <summary>The game's folder for this mod, when a test build was put there.</summary>
    public string? ModInstalled { get; set; }
    public Dictionary<string, string> Saves { get; set; } = new();
    public List<string> SaveRoots { get; set; } = new();
    /// <summary>The mod's test switches it was started with, by copy.</summary>
    public List<string> Switches { get; set; } = new();
    /// <summary>With no command for this long the run is closed, so a session that died does not leave the test build in the game.</summary>
    public double IdleMinutes { get; set; } = 30;
    /// <summary>The copies are closed and the player's mod is back.</summary>
    public bool Closed { get; set; }
    public bool SavesChanged { get; set; }
    public List<GameCopy> Copies { get; set; } = new();
    public List<Step> Steps { get; set; } = new();

    public string Sub(string name) => Directory.CreateDirectory(Path.Combine(Folder, name)).FullName;

    public GameCopy Copy(string name) => Copies.FirstOrDefault(c => c.Name == name)
        ?? throw new VerifyException($"This run has no {name}. Start it with --copies 2.");

    public void Save()
    {
        var file = Path.Combine(Folder, "run.json");
        File.WriteAllText(file + ".new", JsonSerializer.Serialize(this, Json));
        File.Move(file + ".new", file, overwrite: true);
    }

    public static Run? Open() => File.Exists(OpenMark) ? Read(File.ReadAllText(OpenMark).Trim()) : null;

    public static Run? Read(string folder)
    {
        var file = Path.Combine(folder, "run.json");
        return File.Exists(file) ? JsonSerializer.Deserialize<Run>(File.ReadAllText(file)) : null;
    }

    /// <summary>Notes that someone is still at work on this run.</summary>
    public void Touch() => File.WriteAllText(Path.Combine(Folder, "last-used"), DateTime.UtcNow.ToString("O"));
    public TimeSpan Idle() => DateTime.UtcNow - File.GetLastWriteTimeUtc(Path.Combine(Folder, "last-used"));

    public void MarkOpen() { Touch(); Save(); File.WriteAllText(OpenMark, Folder); }
    public static void MarkClosed() => File.Delete(OpenMark);
}

/// <summary>Something the person or session running the CLI can put right. Shown without a stack trace.</summary>
internal sealed class VerifyException(string message) : Exception(message);
