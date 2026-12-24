using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Orbs;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;

namespace Sts2Pvp.Game;

public static partial class DuelBridge
{
    /// <summary>One card, potion or relic/power hook whose commands are being recorded.</summary>
    internal sealed class RecordFrame
    {
        public List<GameCommand> Commands { get; } = new();
        public CardModel? Card { get; init; }
        public PotionModel? Potion { get; init; }
        /// <summary>The player chose the opponent's Osty as the target of this card or potion.</summary>
        public bool AimedAtOsty { get; init; }
        /// <summary>Set for Defect orb passives: they have no card or potion. True = end of turn, false = turn start.</summary>
        public bool? OrbTurnEnd { get; init; }
    }

    // Cards can play other cards, so recording is a stack. Plays join the duel in the order they started.
    private static readonly List<RecordFrame> Open = new();
    private static readonly List<RecordFrame> Started = new();
    private static readonly List<Play> Pending = new();

    public static List<GameCommand>? Recording => Open.Count > 0 && !StateSync.Syncing.Value ? Open[^1].Commands : null;

    /// <summary>
    /// Whether this damage was aimed at the opponent's Osty. A random hit (or an orb) can also pick him in the game;
    /// those go to the opponent, so only a deliberate choice counts.
    /// </summary>
    internal static bool AimedAtOsty(CardModel? card) =>
        Open.Count > 0 && Open[^1] is { AimedAtOsty: true } frame && (frame.Potion != null || (card != null && ReferenceEquals(frame.Card, card)));

    public static bool IsRecordingFor(CardModel? card) =>
        // Relic and power hooks that fire during a card or potion have no card source; they belong to that play.
        Recording != null && (card == null || Open.Any(f => ReferenceEquals(f.Card, card)));

    internal static RecordFrame Begin(CardModel? card = null, PotionModel? potion = null, bool? orbTurnEnd = null, bool aimedAtOsty = false)
    {
        var frame = new RecordFrame { Card = card, Potion = potion, OrbTurnEnd = orbTurnEnd, AimedAtOsty = aimedAtOsty };
        Open.Add(frame);
        Started.Add(frame);
        return frame;
    }

    /// <summary>Called when the card, potion or hook finished. Once nothing is left open, everything recorded becomes plays.</summary>
    internal static void End(RecordFrame frame)
    {
        if (!Open.Remove(frame) || Open.Count > 0) return;
        foreach (var f in Started)
        {
            if (f.Card is { } card) Commit(card.Id.Entry, string.IsNullOrEmpty(card.Title) ? card.Id.Entry : card.Title, Traits(card),
                f.Commands,
                Var(card, "CalculationBase"), Var(card, "ExtraDamage") ?? Var(card, "CalculationExtra"), killAmount: KillAmount(card));
            else if (f.Potion is { } potion)
            {
                var player = Local?.Player;
                var cmds = player == null ? f.Commands : CommandFilters.WithoutBeltBuckle(potion.Id.Entry, f.Commands,
                    player.Relics.Any(r => r.Id.Entry == "BELT_BUCKLE"), player.Potions.Count());
                Commit(potion.Id.Entry, potion.Id.Entry, PlayTraits.Potion, cmds);
            }
            else if (f.OrbTurnEnd is { } end)
            {
                // Orb passives: end of turn = one TurnEnd play (block protects this turn, damage last); turn start = a TurnStart play. Empty ones queue nothing.
                if (f.Commands.Count > 0) Commit(end ? "ORB_PASSIVES_END" : "ORB_PASSIVES_START", end ? OrbTurnEndLabel : "Orb passives (turn start)", PlayTraits.None, f.Commands, turnEnd: end, turnStart: !end);
            }
            else if (f.Commands.Count > 0) Commit("TRIGGER", "Trigger", PlayTraits.Trigger, f.Commands); // not a card: no per-card effects
        }
        Started.Clear();
        Flush();
    }

    /// <summary>A calculated card's base or per-stack value, with its upgrade.</summary>
    private static int? Var(CardModel card, string name) =>
        CommandMapper.IsCalculated(card.Id.Entry) && card.DynamicVars.TryGetValue(name, out var v) ? (int)v.BaseValue : null;

    /// <summary>What a kill with this card pays, with its upgrade.</summary>
    private static int? KillAmount(CardModel card) =>
        CommandMapper.KillAmountVar(card.Id.Entry) is { } name && card.DynamicVars.TryGetValue(name, out var v) ? (int)v.BaseValue : null;

    private static PlayTraits Traits(CardModel card)
    {
        var traits = PlayTraits.None;
        if (card.Type == CardType.Attack) traits |= PlayTraits.Attack;
        if (card.IsUpgraded) traits |= PlayTraits.Upgraded;
        if (card.Enchantment != null) traits |= PlayTraits.Enchanted;
        if (card.Tags.Contains(CardTag.Strike)) traits |= PlayTraits.Strike;
        if (card.Tags.Contains(CardTag.Defend)) traits |= PlayTraits.Defend;
        if (card.Tags.Contains(CardTag.Minion)) traits |= PlayTraits.Minion;
        if (card.Tags.Contains(CardTag.OstyAttack)) traits |= PlayTraits.OstyAttack;
        if (card.Tags.Contains(CardTag.Shiv)) traits |= PlayTraits.Shiv;
        return traits;
    }

    private static void Commit(string id, string label, PlayTraits traits, IReadOnlyList<GameCommand> cmds, int? formulaBase = null, int? formulaPer = null, bool turnEnd = false, bool turnStart = false, int? killAmount = null)
    {
        var mapped = Mapper.Map(new CardInfo(id, label, cmds, turnEnd, traits, formulaBase, formulaPer, turnStart, killAmount));
        foreach (var w in mapped.Warnings)
        {
            Log("mapper: " + w);
            if (Autoplay.Enabled && Autoplay.Scenario!.Script != null) Autoplay.NoteFault("mapper: " + w);
        }
        Pending.Add(mapped.Play);
    }

    /// <summary>Adds recorded plays to the duel. Triggers that fire before planning opens (a turn-start shuffle) wait for it.</summary>
    private static void Flush()
    {
        if (Session == null || Session.Phase != AdapterPhase.Planning || Pending.Count == 0) return;
        foreach (var play in Pending)
        {
            Session.AddPlay(play);
            Log($"queued {play.Label}: {string.Join(", ", play.Effects)}");
            if (Autoplay.Enabled) Autoplay.NotePlay(play);
        }
        Pending.Clear();
        _ = StateSync.ApplyPreviewAsync();
        _ = NotePlannedLossesAsync();
    }

    private static Task NotePlannedLossesAsync() =>
        Session is { Phase: AdapterPhase.Planning, Preview: { } preview } s && s.ActivePlayer == Me
            ? CombatFacts.LostHpAsync(Local!, _losses.Planned(preview.SelfHpLosses)) : Task.CompletedTask;
}
