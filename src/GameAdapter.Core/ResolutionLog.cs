using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

public static class ResolutionLog
{
    /// <summary>One line per resolved turn, stable format for the manual verification checklist: <c>RESOLVED turn=3 hp0=41 hp1=37 hash=0123456789abcdef outcome=Ongoing</c>.</summary>
    public static string Format(DuelState state, TurnResult result) =>
        $"RESOLVED turn={state.Turn} hp0={state[0].Hp} hp1={state[1].Hp} hash={result.StateHash} outcome={result.Outcome}";

    /// <summary>
    /// The line beside <see cref="Format"/> that shows where the turn's damage went: what each side still has of block and Osty,
    /// and how much their block and Osty took.
    /// </summary>
    public static string Defenses(DuelState state, TurnResult result)
    {
        string Osty(int p) => state[p].OstyHp?.ToString() ?? "-";
        int Sum(EventKind kind, int p) => result.Events.Where(e => e.Kind == kind && e.Player == p).Sum(e => e.Amount);
        return $"AFTER turn={state.Turn} block0={state[0].Block} block1={state[1].Block} osty0={Osty(0)} osty1={Osty(1)}" +
            $" blocked0={Sum(EventKind.DamageBlocked, 0)} blocked1={Sum(EventKind.DamageBlocked, 1)}" +
            $" ostyhit0={Sum(EventKind.DamageToOsty, 0)} ostyhit1={Sum(EventKind.DamageToOsty, 1)}";
    }
}
