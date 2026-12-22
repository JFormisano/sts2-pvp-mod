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

/// <summary>2a. Record damage a card deals instead of dealing it.</summary>
[HarmonyPatch]
internal static class RecordDamagePatch
{
    static MethodBase TargetMethod() => AccessTools.Method(typeof(CreatureCmd), nameof(CreatureCmd.Damage),
        new[] { typeof(PlayerChoiceContext), typeof(IEnumerable<Creature>), typeof(decimal), typeof(ValueProp), typeof(Creature), typeof(CardModel), typeof(CardPlay) });

    static bool Prefix(ref IEnumerable<Creature>? targets, decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource, CardPlay? cardPlay, ref Task<IEnumerable<DamageResult>> __result)
    {
        if (targets == null) return true;
        if (!DuelBridge.IsRecordingFor(cardSource ?? cardPlay?.Card))
        {
            // Relics that fire on their own must not hurt the opponent's stand-in: DuelCore deals that damage, and a kill here
            // would end the fight before the turn resolves.
            if (!DuelBridge.Active || !targets.Any(IsOpponentSide)) return true;
            targets = targets.Where(t => !IsOpponentSide(t)).ToList();
            if (targets.Any()) return true;
            __result = Task.FromResult<IEnumerable<DamageResult>>(Array.Empty<DamageResult>());
            return false;
        }
        var all = targets.ToList();
        foreach (var t in all)
        {
            if (t == OpponentLook.Osty && OpponentLook.Osty != null)
            {
                // An area attack reaches the player only (Osty soaks it through the redirect).
                if (all.Contains(DuelBridge.Opponent!)) continue;
                DuelBridge.Recording!.Add(new GameCommand(CommandKind.Damage, (int)amount,
                    Target: DuelBridge.AimedAtOsty(cardSource ?? cardPlay?.Card) ? CommandTarget.OpponentOsty : CommandTarget.Opponent,
                    Unblockable: props.HasFlag(ValueProp.Unblockable), Unpowered: props.HasFlag(ValueProp.Unpowered)));
                continue;
            }
            var target = t == DuelBridge.Opponent ? CommandTarget.Opponent : t == DuelBridge.Local ? CommandTarget.Self : (CommandTarget?)null;
            if (target == null) continue; // your own Osty and anything else: not part of the duel board
            bool unblockable = props.HasFlag(ValueProp.Unblockable);
            DuelBridge.Recording!.Add(target == CommandTarget.Self
                ? new GameCommand(CommandKind.LoseHp, (int)amount)
                : new GameCommand(CommandKind.Damage, (int)amount, Target: CommandTarget.Opponent, Unblockable: unblockable,
                    Unpowered: props.HasFlag(ValueProp.Unpowered)));
            if (target == CommandTarget.Opponent) CombatFacts.Hit(t, dealer, props, cardSource);
        }
        __result = Task.FromResult<IEnumerable<DamageResult>>(Array.Empty<DamageResult>());
        return false;
    }

    private static bool IsOpponentSide(Creature c) => c == DuelBridge.Opponent || c == OpponentLook.Osty;
}

/// <summary>2b. Record block a card gives.</summary>
[HarmonyPatch]
internal static class RecordBlockPatch
{
    static MethodBase TargetMethod() => AccessTools.Method(typeof(CreatureCmd), nameof(CreatureCmd.GainBlock),
        new[] { typeof(Creature), typeof(decimal), typeof(ValueProp), typeof(CardPlay), typeof(bool) });

    static bool Prefix(Creature creature, decimal amount, ValueProp props, CardPlay? cardPlay, ref Task<decimal> __result)
    {
        if (!DuelBridge.IsRecordingFor(cardPlay?.Card)) return true;
        if (creature == DuelBridge.Local) DuelBridge.Recording!.Add(new GameCommand(CommandKind.GainBlock, (int)amount, Target: CommandTarget.Self,
            Unpowered: props.HasFlag(ValueProp.Unpowered)));
        __result = Task.FromResult(0m);
        return false;
    }
}

/// <summary>2c. Record powers a card applies.</summary>
[HarmonyPatch]
internal static class RecordPowerPatch
{
    static MethodBase TargetMethod() => AccessTools.Method(typeof(PowerCmd), nameof(PowerCmd.Apply),
        new[] { typeof(PlayerChoiceContext), typeof(PowerModel), typeof(Creature), typeof(decimal), typeof(Creature), typeof(CardModel), typeof(bool) });

    static bool Prefix(PlayerChoiceContext choiceContext, PowerModel power, Creature target, decimal amount, Creature? applier, CardModel? cardSource, ref Task __result)
    {
        // The duel has no powers on Osty, so nothing lands on him: not a debuff aimed at him, nor a relic's.
        if (DuelBridge.Active && target == OpponentLook.Osty) { __result = Task.CompletedTask; return false; }
        if (!DuelBridge.IsRecordingFor(cardSource)) return true;
        if (target == DuelBridge.Local && CommandFilters.IsBeltBuckleLoss(DuelBridge.Mapper, power.Id.Entry, (int)amount,
                applier != null || cardSource != null, target.Player?.Relics.Any(r => r.Id.Entry == "BELT_BUCKLE") == true))
        {
            __result = Task.CompletedTask;
            return false;
        }
        if (ViciousDraw.For(choiceContext, power, target, amount, applier) is { } draw)
        {
            DuelBridge.Recording!.Add(new GameCommand(CommandKind.ApplyPower, (int)amount, Target: CommandTarget.Opponent, PowerId: power.Id.Entry));
            __result = draw;
            return false;
        }
        // Own hand/energy/deck powers (EnergyNextTurn, RetainHand...) are "now": let the game apply them.
        if (target == DuelBridge.Local && CommandMapper.IsPassThroughPower(power.Id.Entry)) return true;
        var who = target == DuelBridge.Local ? CommandTarget.Self : target == DuelBridge.Opponent ? CommandTarget.Opponent : (CommandTarget?)null;
        if (target == DuelBridge.Local && CommandMapper.IsAlsoAppliedInGame(power.Id.Entry))
        {
            // Stacks on a power we already have go on to ModifyAmount, which records them (2c').
            if (target.GetPower(power.Id) == null)
                DuelBridge.Recording!.Add(new GameCommand(CommandKind.ApplyPower, (int)amount, Target: CommandTarget.Self, PowerId: power.Id.Entry));
            return true;
        }
        if (who != null) DuelBridge.Recording!.Add(new GameCommand(CommandKind.ApplyPower, (int)amount, Target: who.Value, PowerId: power.Id.Entry));
        __result = Task.CompletedTask;
        return false;
    }
}

/// <summary>
/// 2c'. More stacks of a power the creature already has (put there by an earlier state sync) skip PowerCmd.Apply and arrive
/// here. Without this, a second Bash or Inflame is not counted.
/// </summary>
[HarmonyPatch(typeof(PowerCmd), nameof(PowerCmd.ModifyAmount))]
internal static class RecordPowerStacksPatch
{
    static bool Prefix(PlayerChoiceContext choiceContext, PowerModel power, decimal offset, Creature? applier, CardModel? cardSource, ref Task<int> __result)
    {
        if (!DuelBridge.IsRecordingFor(cardSource)
            || !CommandFilters.IsAddedStack(DuelBridge.Mapper, power.Id.Entry, (int)offset, applier != null || cardSource != null)) return true;
        var target = power.Owner;
        var who = target == DuelBridge.Local ? CommandTarget.Self : target == DuelBridge.Opponent ? CommandTarget.Opponent : (CommandTarget?)null;
        if (who == null) return true;
        DuelBridge.Recording!.Add(new GameCommand(CommandKind.ApplyPower, (int)offset, Target: who.Value, PowerId: power.Id.Entry));
        if (who == CommandTarget.Self && CommandMapper.IsAlsoAppliedInGame(power.Id.Entry)) return true;
        __result = ViciousDraw.For(choiceContext, power, target, offset, applier) is { } draw ? After(draw, power.Amount) : Task.FromResult(power.Amount);
        return false;
    }

    private static async Task<int> After(Task draw, int amount) { await draw; return amount; }
}

/// <summary>Vulnerable we put on the opponent never reaches their stand-in, so Vicious would not see it: draw for it here.</summary>
internal static class ViciousDraw
{
    public static Task? For(PlayerChoiceContext choiceContext, PowerModel power, Creature target, decimal amount, Creature? applier)
    {
        if (power is not VulnerablePower || amount <= 0 || target != DuelBridge.Opponent || applier != DuelBridge.Local) return null;
        var player = DuelBridge.Local?.Player;
        return player?.Creature.GetPower<ViciousPower>() is { } vicious ? CardPileCmd.Draw(choiceContext, vicious.Amount, player) : null;
    }
}

// Summons and heals are recorded but still run in the game: the next StateSync overwrites HP with DuelCore's result.
// Parameters are read from __args so these don't depend on the exact overloads.

/// <summary>2d. Record Osty summons made by a card or potion.</summary>
[HarmonyPatch]
internal static class RecordSummonPatch
{
    /// <summary>True inside OstyCmd.Summon (it flows into the async method), so its own heals aren't counted twice.</summary>
    internal static readonly AsyncLocal<bool> InSummon = new();

    static IEnumerable<MethodBase> TargetMethods() => AccessTools.GetDeclaredMethods(typeof(OstyCmd)).Where(m => m.Name == nameof(OstyCmd.Summon));

    static void Prefix(object[] __args, out bool __state)
    {
        __state = InSummon.Value;
        InSummon.Value = true;
        if (DuelBridge.Recording == null || __state) return;
        var amount = __args.FirstOrDefault(a => a is decimal or int);
        if (amount != null) DuelBridge.Recording.Add(new GameCommand(CommandKind.SummonOsty, Convert.ToInt32(amount), Target: CommandTarget.Self));
    }

    static void Finalizer(bool __state) => InSummon.Value = __state;
}

/// <summary>2e. Record heals on yourself or your Osty.</summary>
[HarmonyPatch]
internal static class RecordHealPatch
{
    static IEnumerable<MethodBase> TargetMethods() => AccessTools.GetDeclaredMethods(typeof(CreatureCmd)).Where(m => m.Name == nameof(CreatureCmd.Heal));

    static void Prefix(object[] __args)
    {
        if (DuelBridge.Recording == null || RecordSummonPatch.InSummon.Value) return;
        var target = __args.OfType<Creature>().FirstOrDefault();
        var amount = __args.FirstOrDefault(a => a is decimal or int);
        if (target == null || amount == null) return;
        var who = target == DuelBridge.Local ? CommandTarget.Self
            : target.PetOwner != null && target.PetOwner == DuelBridge.Local?.Player ? CommandTarget.SelfOsty : (CommandTarget?)null;
        if (who != null) DuelBridge.Recording.Add(new GameCommand(CommandKind.Heal, Convert.ToInt32(amount), Target: who.Value));
    }
}

/// <summary>3. Wrap each card play: start recording before OnPlay, turn the recording into a DuelCore Play afterwards.</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.OnPlayWrapper))]
internal static class CardPlayPatch
{
    static void Prefix(CardModel __instance, Creature? target, bool isAutoPlay, out DuelBridge.RecordFrame? __state)
    {
        __state = DuelBridge.Active && __instance.Owner?.Creature == DuelBridge.Local
            ? DuelBridge.Begin(card: __instance, aimedAtOsty: !isAutoPlay && target != null && target == OpponentLook.Osty) : null;
    }

    static void Postfix(DuelBridge.RecordFrame? __state, ref Task __result)
    {
        if (__state != null) __result = Recorder.Finish(__state, __result);
    }
}

internal static class Recorder
{
    public static async Task Finish(DuelBridge.RecordFrame frame, Task inner)
    {
        try { await inner; }
        finally { DuelBridge.End(frame); }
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

/// <summary>3b. Same for potions: recorded, free, queued in play order with the cards.</summary>
[HarmonyPatch(typeof(PotionModel), nameof(PotionModel.OnUseWrapper))]
internal static class PotionUsePatch
{
    static void Prefix(PotionModel __instance, Creature? target, out DuelBridge.RecordFrame? __state)
    {
        __state = DuelBridge.Active && __instance.Owner?.Creature == DuelBridge.Local
            ? DuelBridge.Begin(potion: __instance, aimedAtOsty: target != null && target == OpponentLook.Osty) : null;
    }

    static void Postfix(DuelBridge.RecordFrame? __state, ref Task __result)
    {
        if (__state != null) __result = Recorder.Finish(__state, __result);
    }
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

    static void Prefix(object __instance, out DuelBridge.RecordFrame? __state)
    {
        var owner = __instance is RelicModel relic ? relic.Owner?.Creature : (__instance as PowerModel)?.Owner;
        __state = DuelBridge.Active && DuelBridge.Recording == null && owner == DuelBridge.Local ? DuelBridge.Begin() : null;
        if (__state != null && Autoplay.Enabled) Autoplay.NoteHook(__instance.GetType().Name);
    }

    static void Postfix(DuelBridge.RecordFrame? __state, ref Task __result)
    {
        if (__state != null) __result = Recorder.Finish(__state, __result);
    }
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
    static void Postfix(DuelBridge.RecordFrame? __state, ref Task __result) { if (__state != null) __result = Recorder.Finish(__state, __result); }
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
