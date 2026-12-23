using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Sts2Pvp.Verify;

/// <summary>The PC around the game: processes, saves, and whether someone is at the keyboard.</summary>
internal static class Pc
{
    /// <summary>A copy this run started, or null once it has quit. The start time tells it from a later process with the same number.</summary>
    public static Process? Process(GameCopy copy)
    {
        try
        {
            var p = System.Diagnostics.Process.GetProcessById(copy.Pid);
            return !p.HasExited && Math.Abs((p.StartTime - copy.Started).TotalSeconds) < 2 ? p : null;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return null; }
    }

    public static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        try { return ((IPEndPoint)l.LocalEndpoint).Port; }
        finally { l.Stop(); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput info);

    /// <summary>Since the real mouse or keyboard was last used. What the CLI does in the game does not count.</summary>
    public static double IdleSeconds()
    {
        if (!OperatingSystem.IsWindows()) return double.MaxValue;
        var info = new LastInput { Size = 8 };
        return GetLastInputInfo(ref info) ? unchecked((uint)Environment.TickCount - info.Time) / 1000.0 : 0;
    }

    /// <summary>Where the game keeps saves on this PC: its own folder and Steam's cloud copies.</summary>
    public static List<string> SaveRoots(string gameFolder)
    {
        var roots = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SlayTheSpire2") };
        for (var d = new DirectoryInfo(gameFolder); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "userdata")))
                roots.AddRange(Directory.GetDirectories(Path.Combine(d.FullName, "userdata")).Select(u => Path.Combine(u, "2868840")));
        return roots.Where(Directory.Exists).ToList();
    }

    private static readonly HashSet<string> SaveKinds = new(StringComparer.OrdinalIgnoreCase) { ".save", ".backup", ".run" };

    public static Dictionary<string, string> HashSaves(IEnumerable<string> roots) => roots
        .SelectMany(r => Directory.EnumerateFiles(r, "*", SearchOption.AllDirectories))
        .Where(f => SaveKinds.Contains(Path.GetExtension(f)))
        .ToDictionary(f => f, Hash);

    public static string Hash(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s));
    }

    public static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), overwrite: true);
        foreach (var d in Directory.GetDirectories(from)) CopyFolder(d, Path.Combine(to, Path.GetFileName(d)));
    }
}

internal static class Repo
{
    public static string Root()
    {
        foreach (var from in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(from); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "Sts2Pvp.csproj"))) return d.FullName;
        throw new VerifyException("Run this from inside the repository.");
    }

    /// <summary>Files git does not know that would still be built into the mod.</summary>
    public static IEnumerable<string> NewSource(string root) => Git(root, "ls-files", "--others", "--exclude-standard").Split('\n')
        .Where(f => f.EndsWith(".cs") && !f.StartsWith("tests/") && !f.StartsWith("tools/"));

    public static string Git(string root, params string[] args)
    {
        using var p = Process.Start(new ProcessStartInfo("git", args) { WorkingDirectory = root, RedirectStandardOutput = true })!;
        var text = p.StandardOutput.ReadToEnd().Trim();
        p.WaitForExit();
        return p.ExitCode == 0 ? text : throw new VerifyException("git " + string.Join(' ', args) + " failed.");
    }
}
