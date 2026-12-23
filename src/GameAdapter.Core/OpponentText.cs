using Sts2Pvp.NetLink;

namespace Sts2Pvp.GameAdapter;

/// <summary>The line saying how far the opponent has climbed.</summary>
public static class OpponentText
{
    public static string For(OpponentProgress o) => o.Act < 1
        ? "Opponent: starting"
        : $"Opponent: Act {o.Act} Floor {o.Floor}" + (o.Dead ? " (died)" : o.ActFinished ? " (beat the boss)" : "");
}
