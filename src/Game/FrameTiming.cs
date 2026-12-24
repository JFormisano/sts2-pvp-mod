using System.Diagnostics;

namespace Sts2Pvp.Game;

/// <summary>
/// Test only: what the duel screen costs each frame, for comparing before and after a change. Off unless STS2PVP_TIMING=1.
/// Logs a line every <see cref="Window"/> frames and one for what is left when the duel's read-outs are cleared.
/// </summary>
internal static class FrameTiming
{
    private const int Window = 600;
    private static readonly bool On = System.Environment.GetEnvironmentVariable("STS2PVP_TIMING") == "1";
    private static long _bytesBefore, _ticks, _worst, _bytes;
    private static int _frames;

    public static long Start()
    {
        if (!On) return 0;
        _bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        return Stopwatch.GetTimestamp();
    }

    public static void Stop(long started)
    {
        if (!On) return;
        long took = Stopwatch.GetTimestamp() - started;
        _ticks += took;
        _worst = Math.Max(_worst, took);
        _bytes += GC.GetAllocatedBytesForCurrentThread() - _bytesBefore;
        if (++_frames >= Window) Flush();
    }

    public static void Flush()
    {
        if (_frames == 0) return;
        double microseconds = 1_000_000.0 / Stopwatch.Frequency;
        DuelBridge.Log(FormattableString.Invariant(
            $"TIMING readout frames={_frames} average_us={_ticks * microseconds / _frames:F1} worst_us={_worst * microseconds:F1} bytes_per_frame={_bytes / _frames}"));
        _frames = 0;
        _ticks = _worst = _bytes = 0;
    }
}
