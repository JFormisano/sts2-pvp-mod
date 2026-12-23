using System.ComponentModel;
using System.Diagnostics;

namespace Sts2Pvp.Verify;

internal static class Film
{
    /// <summary>The list of pictures for a game that crashed before it could write one.</summary>
    public static void ListPictures(string folder)
    {
        var list = Path.Combine(folder, "frames.txt");
        if (File.Exists(list)) return;
        var pictures = Directory.GetFiles(folder, "*.jpg").Select(Path.GetFileName).Order().SkipLast(1); // the last may be half written
        File.WriteAllLines(list, pictures.SelectMany(p => new[] { "file " + p, "duration 0.083" }).Prepend("ffconcat version 1.0"));
    }

    /// <summary>Turns the pictures into a video next to their folder. Without ffmpeg they stay, with the command to run later.</summary>
    public static string Make(string folder)
    {
        var video = folder + ".mp4";
        var args = new[] { "-y", "-loglevel", "error", "-i", Path.Combine(folder, "frames.txt"), "-vf", "scale=trunc(iw/2)*2:trunc(ih/2)*2", "-fps_mode", "vfr", "-pix_fmt", "yuv420p", video };
        try
        {
            using var p = Process.Start(new ProcessStartInfo("ffmpeg", args) { RedirectStandardError = true })!;
            var error = p.StandardError.ReadToEnd();
            p.WaitForExit();
            if (p.ExitCode != 0) throw new VerifyException("ffmpeg failed: " + error);
            Directory.Delete(folder, recursive: true);
            return "films/" + Path.GetFileName(video);
        }
        catch (Win32Exception)
        {
            var name = Path.GetFileName(folder);
            return $"films/{name} (pictures only: this PC has no ffmpeg. Where there is one, run in films: ffmpeg -i {name}/frames.txt -fps_mode vfr -pix_fmt yuv420p {name}.mp4)";
        }
    }
}
