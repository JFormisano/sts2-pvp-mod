using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

// Thin Harmony wrappers: every decision lives in Sts2Pvp.GameAdapter.Core. Nothing here runs outside a duel (STS2PVP_DUEL, or a match duel).

/// <summary>1. Combat start: swap the encounter for the proxy opponent and create the duel session.</summary>
[HarmonyPatch(typeof(CombatManager), nameof(CombatManager.AfterCombatRoomLoaded))]
internal static class DuelSetupPatch
{
    static void Prefix()
    {
        if (MatchFlow.TakeDuelRoom())
        {
            try { MatchFlow.Current!.SetUpDuel(); }
            catch (Exception e) { MatchFlow.Current?.Fail("duel setup", e); }
            return;
        }
        if (!DuelBridge.Enabled || MatchFlow.RunActive) return;
        try { DuelSetup.Run(); }
        catch (Exception e) { ModEntry.Log.Error("[duel] setup failed: " + e); }
    }
}

/// <summary>A card choice takes a player's end turn back; the timer has to end it again.</summary>
[HarmonyPatch(typeof(CombatManager), nameof(CombatManager.UndoReadyToEndTurn))]
internal static class EndTurnTakenBackPatch
{
    static void Postfix(Player player) => DuelBridge.NoteEndTurnTakenBack(player);
}

/// <summary>4. Start of each player turn: begin the next DuelCore turn and show its state.</summary>
[HarmonyPatch(typeof(Hook), nameof(Hook.AfterPlayerTurnStart))]
internal static class TurnStartPatch
{
    static void Postfix(ref Task __result)
    {
        if (!DuelBridge.Active && DuelBridge.Connecting == null) return;
        var inner = __result;
        __result = Chain(inner);
    }

    private static async Task Chain(Task inner) { await inner; await DuelBridge.BeginNextTurnAsync(); }
}

/// <summary>
/// 4c. Phylactery Unbound summons in the game after the turn-start sync, on top of the Osty HP the duel already counts:
/// show the duel's numbers again.
/// </summary>
[HarmonyPatch]
internal static class SideTurnStartResyncPatch
{
    static IEnumerable<MethodBase> TargetMethods() => AccessTools.GetDeclaredMethods(typeof(Hook)).Where(m => m.Name == nameof(Hook.AfterSideTurnStart));

    static void Postfix(object[] __args, ref Task __result)
    {
        if (DuelBridge.Active && __args.OfType<CombatSide>().FirstOrDefault() == CombatSide.Player) __result = Chain(__result);
    }

    private static async Task Chain(Task inner) { await inner; await StateSync.ApplyPreviewAsync(); }
}

/// <summary>
/// 4a. The game never takes an extra turn of its own in a duel: it would skip the opponent's move, which is where the duel turn
/// resolves. The duel gives extra turns (Ambergris, Pael's Eye).
/// </summary>
[HarmonyPatch(typeof(Hook), nameof(Hook.ShouldTakeExtraTurn))]
internal static class ExtraTurnPatch
{
    static void Postfix(ref bool __result)
    {
        if (DuelBridge.Active) __result = false;
    }
}

/// <summary>4b. End of the player's turn, while the hand is still there.</summary>
[HarmonyPatch]
internal static class TurnEndRelicPatch
{
    static IEnumerable<MethodBase> TargetMethods() => AccessTools.GetDeclaredMethods(typeof(Hook)).Where(m => m.Name == "BeforeSideTurnEnd");

    static void Prefix(object[] __args)
    {
        if (__args.OfType<CombatSide>().FirstOrDefault() == CombatSide.Player) DuelBridge.EndOfTurnRelics();
    }
}

internal static class FrameHook
{
    private static bool _hooked; private static ulong _last;
    public static void Install()
    {
        if (_hooked) return;
        if (Engine.GetMainLoop() is not SceneTree tree) return;
        _hooked = true; _last = Time.GetTicksMsec();
        tree.ProcessFrame += () =>
        {
            ulong now = Time.GetTicksMsec();
            double dt = (now - _last) / 1000.0; _last = now;
            try { DuelBridge.Frame(dt); Autoplay.Frame(dt); } catch (Exception e) { DuelBridge.FailDuel("frame", e); }
        };
    }
}

/// <summary>
/// Cards and orbs that pick among "hittable enemies" (loops and random picks) must see one opponent, not also his Osty.
/// Aiming goes through another list, so Osty stays targetable.
/// </summary>
[HarmonyPatch(typeof(CombatState), nameof(CombatState.HittableEnemies), MethodType.Getter)]
internal static class HittableEnemiesPatch
{
    static void Postfix(ref IReadOnlyList<Creature> __result)
    {
        if (DuelBridge.Active && OpponentLook.Osty is { } osty && __result.Contains(osty)) __result = __result.Where(c => c != osty).ToList();
    }
}
