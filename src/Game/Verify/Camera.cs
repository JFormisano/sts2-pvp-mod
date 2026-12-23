using System.Collections.Concurrent;
using System.Globalization;
using Godot;

namespace Sts2Pvp.Game.Verify;

/// <summary>Screenshots, and films as numbered pictures with a list that ffmpeg turns into a video.</summary>
internal sealed class Camera
{
    private const double FrameEvery = 1 / 12.0, LongestFilm = 120;
    private const int FilmWidth = 1280;

    private readonly SceneTree _tree;
    private readonly ConcurrentBag<Task> _saving = new();
    private readonly List<(string File, double At)> _frames = new();
    private string? _folder;
    private double _started, _next;

    public Camera(SceneTree tree)
    {
        _tree = tree;
        tree.ProcessFrame += Frame;
    }

    private static double Now => Time.GetTicksMsec() / 1000.0;

    public async Task ShotAsync(string path)
    {
        await _tree.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var error = _tree.Root.GetTexture().GetImage().SavePng(path);
        if (error != Error.Ok) throw new IOException($"Could not save {path}: {error}");
    }

    public void StartFilm(string folder)
    {
        if (_folder != null) throw new InvalidOperationException("Already filming.");
        Directory.CreateDirectory(folder);
        _frames.Clear();
        _started = _next = Now;
        _folder = folder;
    }

    /// <summary>Writes the list of pictures and how long each was up. Returns how many there are.</summary>
    public async Task<int> StopFilmAsync()
    {
        if (_folder is not { } folder) throw new InvalidOperationException("Not filming.");
        double end = Math.Min(Now, _started + LongestFilm);
        _folder = null;
        await Task.WhenAll(_saving);
        _saving.Clear();
        var list = new List<string> { "ffconcat version 1.0" };
        for (int i = 0; i < _frames.Count; i++)
        {
            double up = Math.Max(0.01, (i + 1 < _frames.Count ? _frames[i + 1].At : end) - _frames[i].At);
            list.Add("file " + _frames[i].File);
            list.Add("duration " + up.ToString("0.000", CultureInfo.InvariantCulture));
        }
        if (_frames.Count > 0) list.Add("file " + _frames[^1].File); // ffmpeg drops the last duration otherwise
        File.WriteAllLines(Path.Combine(folder, "frames.txt"), list);
        return _frames.Count;
    }

    private void Frame()
    {
        if (_folder == null || Now < _next || Now > _started + LongestFilm) return;
        _next = Now + FrameEvery;
        var image = _tree.Root.GetTexture().GetImage();
        var file = $"{_frames.Count:00000}.jpg";
        var path = Path.Combine(_folder, file);
        _frames.Add((file, Now));
        _saving.Add(Task.Run(() =>
        {
            if (image.GetWidth() > FilmWidth) image.Resize(FilmWidth, image.GetHeight() * FilmWidth / image.GetWidth() / 2 * 2, Image.Interpolation.Bilinear);
            image.SaveJpg(path, 0.85f);
        }));
    }
}
