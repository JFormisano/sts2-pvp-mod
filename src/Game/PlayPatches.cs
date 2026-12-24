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

/// <summary>3. Wrap each card play: start recording before OnPlay, turn the recording into a DuelCore Play afterwards.</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.OnPlayWrapper))]
internal static class CardPlayPatch
{
    static void Prefix(CardModel __instance, Creature? target, bool isAutoPlay, out DuelBridge.RecordFrame? __state)
    {
        __state = DuelBridge.Active && __instance.Owner?.Creature == DuelBridge.Local
            ? DuelBridge.Begin(card: __instance, aimedAtOsty: !isAutoPlay && target != null && target == OpponentLook.Osty) : null;
    }

    static void Postfix(DuelBridge.RecordFrame? __state, ref Task __result) => __result = Recorder.Finish(__state, __result);
}

internal static class Recorder
{
    /// <summary>A hook on a relic or power of yours: recorded as its own play, unless a play is already being recorded.</summary>
    public static DuelBridge.RecordFrame? BeginHook(object source, bool? orbTurnEnd = null)
    {
        var owner = source is RelicModel relic ? relic.Owner?.Creature : (source as PowerModel)?.Owner;
        if (!DuelBridge.Active || DuelBridge.Recording != null || owner != DuelBridge.Local) return null;
        var frame = DuelBridge.Begin(orbTurnEnd: orbTurnEnd);
        if (Autoplay.Enabled) Autoplay.NoteHook(source.GetType().Name);
        return frame;
    }

    /// <summary>The game's task, which ends the recording when it finishes. Unchanged if nothing was being recorded.</summary>
    public static Task Finish(DuelBridge.RecordFrame? frame, Task inner) => frame == null ? inner : FinishAsync(frame, inner);

    private static async Task FinishAsync(DuelBridge.RecordFrame frame, Task inner)
    {
        try { await inner; }
        finally { DuelBridge.End(frame); }
    }
}

/// <summary>3b. Same for potions: recorded, free, queued in play order with the cards.</summary>
[HarmonyPatch(typeof(PotionModel), nameof(PotionModel.OnUseWrapper))]
internal static class PotionUsePatch
{
    static void Prefix(PotionModel __instance, Creature? target, out DuelBridge.RecordFrame? __state)
    {
        __state = DuelBridge.Active && __instance.Owner?.Creature == DuelBridge.Local
            ? DuelBridge.Begin(potion: __instance, aimedAtOsty: target != null && target == OpponentLook.Osty) : null;
    }

    static void Postfix(DuelBridge.RecordFrame? __state, ref Task __result) => __result = Recorder.Finish(__state, __result);
}

/// <summary>
/// 3c. Relics and card powers that can fire outside any card or potion (an end-of-turn exhaust, a turn-start shuffle): their hooks
/// are recorded as their own play. Inside a play they are already recorded with it.
/// </summary>
[HarmonyPatch]
internal static class OutsidePlayTriggerPatch
{
    static IEnumerable<MethodBase> TargetMethods()
    {
        foreach (var name in OutsidePlayTriggers.Relics.Concat(OutsidePlayTriggers.Powers))
        {
            var type = AccessTools.TypeByName(name);
            if (type == null) { ModEntry.Log.Error("[duel] no type " + name); continue; }
            foreach (var m in AccessTools.GetDeclaredMethods(type).Where(m => m.Name.StartsWith("After") && m.ReturnType == typeof(Task)))
                yield return m;
        }
    }

    static void Prefix(object __instance, out DuelBridge.RecordFrame? __state) => __state = Recorder.BeginHook(__instance);

    static void Postfix(DuelBridge.RecordFrame? __state, ref Task __result) => __result = Recorder.Finish(__state, __result);
}

/// <summary>
/// 5. Orbs. Evokes and channels made by a card are captured by the card's own recording (orb damage and block carry no card source).
/// End-of-turn passives run when the turn ends: they are recorded into their own play, marked TurnEnd, so the block counts this turn
/// and the damage comes last in the chain. Turn-start passives are buffered until planning opens.
/// </summary>
[HarmonyPatch(typeof(MegaCrit.Sts2.Core.Entities.Orbs.OrbQueue), nameof(MegaCrit.Sts2.Core.Entities.Orbs.OrbQueue.BeforeTurnEnd))]
internal static class OrbTurnEndPatch
{
    static void Prefix(MegaCrit.Sts2.Core.Entities.Orbs.OrbQueue __instance, out DuelBridge.RecordFrame? __state) =>
        __state = OrbScope.IsLocal(__instance) ? DuelBridge.Begin(orbTurnEnd: true) : null;
    static void Postfix(DuelBridge.RecordFrame? __state, ref Task __result) => __result = Recorder.Finish(__state, __result);
}

[HarmonyPatch(typeof(MegaCrit.Sts2.Core.Entities.Orbs.OrbQueue), nameof(MegaCrit.Sts2.Core.Entities.Orbs.OrbQueue.AfterTurnStart))]
internal static class OrbTurnStartPatch
{
    static void Prefix(MegaCrit.Sts2.Core.Entities.Orbs.OrbQueue __instance, out DuelBridge.RecordFrame? __state) =>
        __state = OrbScope.IsLocal(__instance) ? DuelBridge.Begin(orbTurnEnd: false) : null;
    static void Postfix(DuelBridge.RecordFrame? __state, ref Task __result)
    {
        if (__state != null) __result = Publish(Recorder.Finish(__state, __result));
    }

    // The opponent sees the orbs we hold once every start-of-turn channel is done (this is the last step of the turn start);
    // later changes stay hidden until the turn resolves.
    private static async Task Publish(Task passives)
    {
        await passives;
        DuelBridge.OrbsToPublish = true;
    }
}

internal static class OrbScope
{
    private static readonly FieldInfo OwnerField = AccessTools.Field(typeof(MegaCrit.Sts2.Core.Entities.Orbs.OrbQueue), "_owner");

    public static bool IsLocal(MegaCrit.Sts2.Core.Entities.Orbs.OrbQueue q) =>
        DuelBridge.Active && OwnerField?.GetValue(q) is Player p && p.Creature == DuelBridge.Local;
}
