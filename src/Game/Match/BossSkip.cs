using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Runs;

namespace Sts2Pvp.Game;

/// <summary>
/// TEST-ONLY. Off unless STS2PVP_BOSS_SKIP=1. Outside a fight F9 travels to the act's next boss; in a run fight F9 puts every enemy on 1 HP
/// and F10 puts you on 1 HP. The kill (or death) itself is still played out, so it goes through the real hooks.
/// </summary>
internal static class BossSkip
{
    public static bool Enabled { get; } = System.Environment.GetEnvironmentVariable("STS2PVP_BOSS_SKIP") == "1";
    private static bool _wasF9, _wasF10, _travelling;

    public static void Frame(MatchFlow flow)
    {
        bool f9 = Input.IsKeyPressed(Key.F9), f10 = Input.IsKeyPressed(Key.F10);
        bool hit9 = f9 && !_wasF9, hit10 = f10 && !_wasF10;
        _wasF9 = f9; _wasF10 = f10;
        if (!(hit9 || hit10) || !MatchFlow.RunActive || MatchFlow.InDuel || flow.Match.Phase != GameAdapter.MatchPhase.InRun) return;
        var fight = CombatManager.Instance.IsInProgress ? CombatManager.Instance.DebugOnlyGetState() : null;
        if (hit10) { if (fight != null) { fight.Players[0].Creature.SetCurrentHpInternal(1); MatchFlow.Log("test: player on 1 HP"); } return; }
        if (fight != null)
        {
            Weaken(fight);
            MatchFlow.Log("test: enemies on 1 HP");
        }
        else if (!_travelling) _ = TravelAsync();
    }

    public static void Weaken(CombatState fight)
    {
        foreach (var e in fight.Enemies.ToList()) if (e.CurrentHp > 1) e.SetCurrentHpInternal(1);
    }

    public static async Task TravelAsync()
    {
        var run = RunManager.Instance;
        var state = run.DebugOnlyGetState();
        if (state == null) return;
        _travelling = true;
        try
        {
            var map = state.Map;
            var next = state.CurrentMapCoord != map.BossMapPoint.coord ? map.BossMapPoint : map.SecondBossMapPoint;
            if (next == null || state.CurrentMapCoord == next.coord) return;
            MatchFlow.Log("test: travelling to the act boss");
            await run.FadeOut();
            await run.EnterMapCoord(next.coord);
            await run.FadeIn();
        }
        catch (Exception e) { ModEntry.Log.Error("[match] boss skip failed: " + e); }
        finally { _travelling = false; }
    }
}
