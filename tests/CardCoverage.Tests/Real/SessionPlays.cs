using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;

namespace CardCoverage.Tests.Real;

/// <summary>Plays turns through the real hot-seat session, which is where calculated amounts are worked out.</summary>
public abstract class SessionPlays : RealPlays
{
    protected static HotSeatSession Start()
    {
        var s = new HotSeatSession(new Fighter(80), new Fighter(80)); s.Start(); return s;
    }

    /// <summary>Plans and resolves the current turn. In an extra turn only the players taking it plan.</summary>
    protected static void Turn(HotSeatSession s, Play[] a, Play[] b)
    {
        if (s.Phase == AdapterPhase.TurnResolved) s.Continue();
        if (s.Phase == AdapterPhase.Handoff) s.ConfirmHandoff();
        foreach (var p in s.ActivePlayer == 0 ? a : b) s.AddPlay(p);
        s.EndPlanning();
        if (s.Phase != AdapterPhase.Handoff) return;
        s.ConfirmHandoff();
        foreach (var p in b) s.AddPlay(p);
        s.EndPlanning();
    }
}
