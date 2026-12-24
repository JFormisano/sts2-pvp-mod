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

internal static class DuelSide
{
    /// <summary>Which fighter of the duel a creature is; null for anything else (your own Osty, a creature already gone).</summary>
    public static CommandTarget? Of(Creature creature) =>
        creature == DuelBridge.Local ? CommandTarget.Self : creature == DuelBridge.Opponent ? CommandTarget.Opponent : null;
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
            var target = DuelSide.Of(t);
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
        var who = DuelSide.Of(target);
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
        var who = DuelSide.Of(target);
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
