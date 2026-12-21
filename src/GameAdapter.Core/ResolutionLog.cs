using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

public static class ResolutionLog
{
    /// <summary>One line per resolved turn, stable format for the manual verification checklist: <c>RESOLVED turn=3 hp0=41 hp1=37 hash=0123456789abcdef outcome=Ongoing</c>.</summary>
    public static string Format(DuelState state, TurnResult result) =>
        $"RESOLVED turn={state.Turn} hp0={state[0].Hp} hp1={state[1].Hp} hash={result.StateHash} outcome={result.Outcome}";
}
