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
    public string Log { get; set; } = "";
    public string? Filming { get; set; }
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

    public static Run? Open()
    {
        if (!File.Exists(OpenMark)) return null;
        var file = Path.Combine(File.ReadAllText(OpenMark).Trim(), "run.json");
        return File.Exists(file) ? JsonSerializer.Deserialize<Run>(File.ReadAllText(file)) : null;
    }

    public void MarkOpen() { Save(); File.WriteAllText(OpenMark, Folder); }
    public static void MarkClosed() => File.Delete(OpenMark);
}

/// <summary>Something the person or session running the CLI can put right. Shown without a stack trace.</summary>
internal sealed class VerifyException(string message) : Exception(message);
