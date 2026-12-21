using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Managers;

namespace Sts2Pvp.Game;

// Thin wrappers that report the run to MatchFlow. All of them do nothing outside a match.

[HarmonyPatch(typeof(NMainMenu), nameof(NMainMenu._Ready))]
internal static class MatchMenuPatch
{
    private static bool _autoStarted;
    static void Postfix(NMainMenu __instance)
    {
        try
        {
            if (Autoplay.Enabled) return;
            MatchUi.AddMenuButton(__instance);
            if (_autoStarted || string.IsNullOrEmpty(MatchFlow.Setting)) return;
            _autoStarted = true;
            MatchUi.StartFromEnvironment();
        }
        catch (Exception e) { ModEntry.Log.Error("[match] menu: " + e); }
    }
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.EnterMapPointInternal))]
internal static class FloorEnteredPatch
{
    static void Prefix(int actFloor)
    {
        if (!MatchFlow.RunActive || RunManager.Instance.DebugOnlyGetState() is not { } state) return;
        MatchFlow.Current!.OnFloorEntered(state.CurrentActIndex + 1, actFloor);
    }
}

[HarmonyPatch(typeof(Player), nameof(Player.AfterCombatEnd))]
internal static class CaptureOstyPatch
{
    static void Prefix(Player __instance) { if (MatchFlow.RunActive && !MatchFlow.InDuel) MatchFlow.Current!.CaptureOsty(__instance); }
}

[HarmonyPatch(typeof(SaveManager), nameof(SaveManager.UpdateProgressAfterCombatWon))]
internal static class MatchSkipCombatProgress
{
    /// <summary>Match runs have everything unlocked, so they must not count towards the player's own profile.</summary>
    static bool Prefix() => !MatchFlow.RunActive;
}

[HarmonyPatch(typeof(ProgressSaveManager), nameof(ProgressSaveManager.SaveProgress))]
internal static class MatchSkipProgressSave
{
    /// <summary>A test run may not write it on the way out either.</summary>
    static bool Prefix() => !MatchFlow.RunActive && !MatchFlow.IsTestRun;
}

[HarmonyPatch(typeof(RunManager), nameof(RunManager.EnterNextAct))]
internal static class EnterNextActPatch
{
    static bool Prefix(ref Task __result) => !MatchFlow.RunActive || !MatchFlow.Current!.TryHoldNextAct(ref __result);
}

[HarmonyPatch(typeof(NRun), nameof(NRun.ShowGameOverScreen))]
internal static class GameOverPatch
{
    static bool Prefix() => !MatchFlow.RunActive || !MatchFlow.Current!.OnRunEnded();
}

/// <summary>Every way out of a run ends here, including the window's close button. A crash does not, so it stays "connection lost".</summary>
[HarmonyPatch(typeof(RunManager), nameof(RunManager.CleanUp))]
internal static class RunCleanUpPatch
{
    static void Prefix() { if (RunManager.Instance.DebugOnlyGetState() != null) MatchFlow.OnRunCleanUp(); }
}

/// <summary>Nobody dies for real in a match duel: DuelCore decides it, and a real death would end the run. Abandoning still works.</summary>
[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.Kill), typeof(IReadOnlyCollection<Creature>), typeof(bool))]
internal static class NoDuelDeathPatch
{
    static void Prefix(ref IReadOnlyCollection<Creature> creatures)
    {
        if (!MatchFlow.InDuel || RunManager.Instance.IsAbandoned) return;
        var rest = new List<Creature>();
        foreach (var c in creatures)
        {
            if (c != DuelBridge.Local && c != DuelBridge.Opponent) rest.Add(c);
            else if (c.CurrentHp < 1) c.SetCurrentHpInternal(1);
        }
        creatures = rest;
    }
}

// DuelCore ticks Poison and Doom itself; the game's own ticks would apply them twice.
[HarmonyPatch(typeof(PoisonPower), nameof(PoisonPower.AfterSideTurnStart))]
internal static class DuelPoisonPatch
{
    static bool Prefix(PoisonPower __instance, ref Task __result) => DuelPowers.RunGameTick(__instance, ref __result);
}

[HarmonyPatch(typeof(DoomPower), nameof(DoomPower.BeforeSideTurnEnd))]
internal static class DuelDoomBeforePatch
{
    static bool Prefix(DoomPower __instance, ref Task __result) => DuelPowers.RunGameTick(__instance, ref __result);
}

[HarmonyPatch(typeof(DoomPower), nameof(DoomPower.AfterSideTurnEnd))]
internal static class DuelDoomAfterPatch
{
    static bool Prefix(DoomPower __instance, ref Task __result) => DuelPowers.RunGameTick(__instance, ref __result);
}

internal static class DuelPowers
{
    public static bool RunGameTick(PowerModel power, ref Task result)
    {
        if (DuelBridge.Local == null || (power.Owner != DuelBridge.Local && power.Owner != DuelBridge.Opponent)) return true;
        result = Task.CompletedTask;
        return false;
    }
}

internal static class CombatWonHook
{
    private static bool _hooked;
    public static void Install()
    {
        if (_hooked) return;
        _hooked = true;
        CombatManager.Instance.CombatWon += OnWon;
    }

    private static void OnWon(CombatRoom room)
    {
        try { if (MatchFlow.RunActive) MatchFlow.Current!.OnCombatWon(room); }
        catch (Exception e) { ModEntry.Log.Error("[match] combat won: " + e); }
    }
}
