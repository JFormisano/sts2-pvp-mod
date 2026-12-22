using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Models.Relics;

namespace Sts2Pvp.Game;

// Cards and relics the game runs by itself in a duel. These patches only make sure what they do to the board is recorded,
// or give them the fact they would have read from a normal fight.

/// <summary>
/// Turn-start and turn-end powers and relics that hit or block outside any card. Each is recorded as a play of that moment:
/// turn start counts from step one, turn end blocks this turn and hits last.
/// </summary>
[HarmonyPatch]
internal static class TurnHookPatch
{
    static IEnumerable<MethodBase> TargetMethods() => new[]
    {
        AccessTools.Method(typeof(LoopPower), nameof(LoopPower.AfterPlayerTurnStart)),
        AccessTools.Method(typeof(CoolantPower), nameof(CoolantPower.AfterSideTurnStart)),
        AccessTools.Method(typeof(EmotionChip), nameof(EmotionChip.AfterPlayerTurnStart)),
        AccessTools.Method(typeof(HailstormPower), nameof(HailstormPower.BeforeSideTurnEnd)),
        AccessTools.Method(typeof(ConsumingShadowPower), nameof(ConsumingShadowPower.AfterSideTurnEnd)),
    };

    static void Prefix(object __instance, MethodBase __originalMethod, out DuelBridge.RecordFrame? __state)
    {
        var owner = __instance is RelicModel relic ? relic.Owner?.Creature : (__instance as PowerModel)?.Owner;
        __state = DuelBridge.Active && DuelBridge.Recording == null && owner == DuelBridge.Local
            ? DuelBridge.Begin(orbTurnEnd: __originalMethod.Name.EndsWith("TurnEnd")) : null;
        if (__state != null && Autoplay.Enabled) Autoplay.NoteHook(__instance.GetType().Name);
    }

    static void Postfix(DuelBridge.RecordFrame? __state, ref Task __result)
    {
        if (__state != null) __result = Recorder.Finish(__state, __result);
    }
}

/// <summary>
/// A channel outside any card or hook already being recorded (Spinner, Lightning Rod, Infused Core, Trash to Treasure at turn
/// start): the orb it pushes out and what reacts to it (Thunder, Metronome) are recorded as a turn-start play.
/// </summary>
[HarmonyPatch(typeof(OrbCmd), nameof(OrbCmd.Channel), typeof(PlayerChoiceContext), typeof(OrbModel), typeof(Player))]
internal static class OrbChannelPatch
{
    static void Prefix(Player player, out DuelBridge.RecordFrame? __state)
    {
        __state = DuelBridge.Active && DuelBridge.Recording == null && player.Creature == DuelBridge.Local ? DuelBridge.Begin(orbTurnEnd: false) : null;
        if (__state != null && Autoplay.Enabled) Autoplay.NoteHook("Channel");
    }

    static void Postfix(DuelBridge.RecordFrame? __state, ref Task __result)
    {
        if (__state != null) __result = Recorder.Finish(__state, __result);
    }
}

/// <summary>Showing the duel's Vulnerable on our own creature is not us applying it: Vicious must not draw for it.</summary>
[HarmonyPatch(typeof(ViciousPower), nameof(ViciousPower.AfterPowerAmountChanged))]
internal static class ViciousSyncPatch
{
    static bool Prefix(ref Task __result)
    {
        if (!StateSync.Syncing.Value) return true;
        __result = Task.CompletedTask;
        return false;
    }
}

/// <summary>
/// DuelCore gives Red Skull's Strength itself. The game relic reacting to a heal card would record it a second time, and reacting to
/// the duel's room loading on a hurt run it would give Strength that full HP doesn't earn. <see cref="MatchFlow.InDuel"/> covers
/// that load, which comes before the duel is set up.
/// </summary>
[HarmonyPatch(typeof(RedSkull), "ModifyStrengthIfNecessary")]
internal static class RedSkullPatch
{
    static bool Prefix(ref Task __result)
    {
        if (!DuelBridge.Active && !MatchFlow.InDuel) return true;
        __result = Task.CompletedTask;
        return false;
    }
}

/// <summary>Emotion Chip reads the game's damage history, which a duel never writes: the duel's turn result answers instead.</summary>
[HarmonyPatch(typeof(EmotionChip), "LostHpInPreviousTurn", MethodType.Getter)]
internal static class EmotionChipPatch
{
    static bool Prefix(ref bool __result)
    {
        if (!DuelBridge.Active) return true;
        __result = DuelBridge.LostHpLastTurn;
        return false;
    }
}
