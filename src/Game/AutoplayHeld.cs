using System.Text.RegularExpressions;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// TEST-ONLY. The held-display check (scenario heldpreview): reads what the health bars and power icons actually draw, not the
/// creatures' numbers, which hold the preview.
/// </summary>
public static partial class Autoplay
{
    private static void CheckHeldPatches()
    {
        foreach (var method in HeldDrawPatch.TargetMethods().Append(AccessTools.Method(typeof(NPower), "RefreshAmount")).Append(AccessTools.Method(typeof(NPower), "FlashPower"))
            .Append(AccessTools.PropertyGetter(typeof(PowerModel), nameof(PowerModel.HoverTips))))
            if (method == null || Harmony.GetPatchInfo(method)?.Owners.Contains(ModEntry.ModId) != true)
                NoteFault("a held-display patch is missing: " + (method?.Name ?? "a method the game no longer has"));
    }

    private static void Wrong(IAdapterSession s, string what)
    {
        if (Record == null) return;
        var line = $"turn {s.Turn}: {what}";
        if (Record.Mismatches.Contains(line)) return;
        Record.Mismatches.Add(line);
        Log("MISMATCH " + line);
    }

    private static T? Find<T>(Node node) where T : Node =>
        node as T ?? node.GetChildren().Select(Find<T>).FirstOrDefault(n => n != null);

    private static IEnumerable<T> FindAll<T>(Node node) where T : Node =>
        (node is T t ? new[] { t } : Enumerable.Empty<T>()).Concat(node.GetChildren().SelectMany(FindAll<T>));

    private static TField Part<TField>(object node, string field) => (TField)AccessTools.Field(node.GetType(), field).GetValue(node)!;

    private static NHealthBar? Bar(Creature? c) =>
        c != null && NCombatRoom.Instance?.GetCreatureNode(c) is { } node ? Find<NHealthBar>(node) : null;

    /// <summary>Every frame a turn is held: the opponent's and their Osty's bars read the start-of-turn numbers. A one-frame flash is caught too.</summary>
    private static void WatchHeldBars(IAdapterSession s)
    {
        if (Scenario?.HeldDamage == null || HeldDisplay.Opponent is not { } opp) return;
        if (Bar(DuelBridge.Opponent) is not { } bar) return;
        var hp = Part<Label>(bar, "_hpLabel").Text;
        var wantHp = $"{Math.Max(1, opp.Hp)}/{opp.MaxHp}";
        if (hp != wantHp) Wrong(s, $"opponent HP bar reads {hp}, the turn started at {wantHp}");
        bool shield = Part<Control>(bar, "_blockContainer").Visible;
        var block = Part<Label>(bar, "_blockLabel").Text;
        if (shield != opp.Block > 0 || (shield && block != opp.Block.ToString()))
            Wrong(s, $"opponent block reads {(shield ? block : "nothing")}, the turn started at {opp.Block}");
        if (opp.OstyAlive && Bar(OpponentLook.Osty) is { } ostyBar)
        {
            var osty = Part<Label>(ostyBar, "_hpLabel").Text;
            if (osty != $"{opp.OstyHp}/{opp.OstyMaxHp}") Wrong(s, $"opponent's Osty bar reads {osty}, the turn started at {opp.OstyHp}/{opp.OstyMaxHp}");
        }
        if (opp.Poison == 0 && Part<Control>(bar, "_poisonForeground").Visible) Wrong(s, "the poison overlay shows before the turn resolved");
        if (opp.Doom == 0 && Part<Control>(bar, "_doomForeground").Visible) Wrong(s, "the doom overlay shows before the turn resolved");
    }

    /// <summary>After a card: the opponent's drawn icons are the ones they started the turn with, at the same numbers.</summary>
    private static void CheckHeldIcons(IAdapterSession s, RunRecord record, string card)
    {
        if (HeldDisplay.Opponent is not { } opp || NCombatRoom.Instance?.GetCreatureNode(DuelBridge.Opponent) is not { } node) { Wrong(s, "nothing is held after " + card); return; }
        var want = new[] { (typeof(StrengthPower), opp.Strength), (typeof(VulnerablePower), opp.Vulnerable), (typeof(PoisonPower), opp.Poison), (typeof(DoomPower), opp.Doom) };
        var icons = FindAll<NPower>(node).Where(i => !i.IsQueuedForDeletion() && i.Visible).ToList();
        foreach (var (type, amount) in want)
        {
            var drawn = icons.Where(i => i.Model.GetType() == type).Select(i => Part<Label>(i, "_amountLabel").Text).ToList();
            var expected = amount == 0 ? "" : amount.ToString();
            if (string.Join(",", drawn) != expected) Wrong(s, $"after {card}, the opponent's {type.Name} icon reads '{string.Join(",", drawn)}', should read '{expected}'");
        }
    }

    /// <summary>
    /// A Strike aimed at the opponent after Bash, hovering them the way a player does while targeting: the card shows the
    /// Vulnerable damage while the bars stay still (<see cref="WatchHeldBars"/> reads them every frame).
    /// </summary>
    private static async Task CheckHeldAimAsync(IAdapterSession s, Player me)
    {
        await GenerateAsync(me, "STRIKE_DEFECT", PileType.Hand, CardPilePosition.Bottom);
        await Task.Delay(1000);
        var card = InHand(me, "STRIKE_DEFECT");
        if (card == null || NPlayerHand.Instance?.GetCard(card) is not { } drawn
            || NCombatRoom.Instance?.GetCreatureNode(DuelBridge.Opponent) is not { } node)
        {
            Wrong(s, "no Strike to aim at the opponent");
            return;
        }
        var targets = NTargetManager.Instance;
        var hovered = Callable.From<NCreature>(c => drawn.SetPreviewTarget(c.Entity));
        targets.Connect(NTargetManager.SignalName.CreatureHovered, hovered);
        targets.StartTargeting(TargetType.AnyEnemy, drawn, TargetMode.Controller, () => false, null);
        AccessTools.Method(typeof(NCreature), "OnFocus").Invoke(node, null);
        await Task.Delay(700);
        var text = Regex.Replace(Part<RichTextLabel>(drawn, "_descriptionLabel").Text, @"\[[^\]]*\]", "");
        Log($"turn {s.Turn}: aimed Strike reads '{text}'");
        if (!Regex.IsMatch(text, @"\b9\b")) Wrong(s, $"the aimed Strike reads '{text}', should deal 9 to a Vulnerable opponent");
        Shot($"turn{s.Turn}-aim", 0);
        await Task.Delay(300);
        targets.CancelTargeting();
        targets.Disconnect(NTargetManager.SignalName.CreatureHovered, hovered);
        AccessTools.Method(typeof(NCreature), "OnUnfocus").Invoke(node, null);
        drawn.SetPreviewTarget(null);
        await CardPileCmd.Add(card, PileType.Discard);
    }

    /// <summary>Hovering Bash in hand while a turn is held shows its Vulnerable tip. Card tips read the game's shared power models.</summary>
    private static async Task CheckHeldCardTipAsync(IAdapterSession s, Player me)
    {
        if (HeldDisplay.Opponent == null) { Wrong(s, "nothing is held when Bash is hovered"); return; }
        var card = InHand(me, "BASH");
        if (card == null || NPlayerHand.Instance?.GetCardHolder(card) is not { } holder) { Wrong(s, "no Bash in hand to hover"); return; }
        _ = ModelDb.Power<VulnerablePower>().HoverTips.ToList();
        AccessTools.Method(typeof(NHandCardHolder), "OnFocus").Invoke(holder, null);
        await Task.Delay(700);
        var title = ModelDb.Power<VulnerablePower>().Title.GetFormattedText();
        var shown = (System.Collections.IDictionary)AccessTools.Field(typeof(NHoverTipSet), "_activeHoverTips").GetValue(null)!;
        if (!shown.Contains(holder) || !card.HoverTips.OfType<HoverTip>().Any(t => t.Title == title))
            Wrong(s, "hovering Bash shows no Vulnerable tip");
        Shot($"turn{s.Turn}-card-hover", 0);
        await Task.Delay(300);
        AccessTools.Method(typeof(NHandCardHolder), "OnUnfocus").Invoke(holder, null);
    }

    /// <summary>The hover texts of the opponent name no power they did not start the turn with.</summary>
    private static void CheckHeldTips(IAdapterSession s)
    {
        if (HeldDisplay.Opponent is not { } opp || DuelBridge.Opponent is not { } enemy) return;
        var tips = enemy.HoverTips.OfType<HoverTip>().ToList();
        Log($"turn {s.Turn}: opponent hover tips: {(tips.Count == 0 ? "none" : string.Join(" | ", tips.Select(t => $"{t.Title}: {t.Description}")))}");
        foreach (var power in enemy.Powers)
        {
            int? start = power switch { StrengthPower => opp.Strength, VulnerablePower => opp.Vulnerable, PoisonPower => opp.Poison, DoomPower => opp.Doom, _ => null };
            if (start == 0 && tips.Any(t => t.Title == power.Title.GetFormattedText()))
                Wrong(s, $"the opponent's hover tips list {power.GetType().Name}, which they did not start the turn with");
        }
    }

    /// <summary>With every card queued: the total, the block number, and the creature's hover texts for a look by eye.</summary>
    private static async Task CheckHeldPlannedAsync(IAdapterSession s, RunRecord record)
    {
        await Task.Delay(500);
        if (ReadoutDisplay.Forecast is not { } forecast) { Wrong(s, "no forecast is shown"); return; }
        int want = Scenario!.HeldDamage![s.Turn - 1];
        if (forecast.Damage != want) Wrong(s, $"damage total {forecast.Damage}, should be {want}");
        if (Bar(DuelBridge.Local) is { } mine)
        {
            var drawn = Part<Control>(mine, "_blockContainer").Visible ? Part<Label>(mine, "_blockLabel").Text : "0";
            if (drawn != forecast.Block.ToString()) Wrong(s, $"my block shield reads {drawn}, the forecast is {forecast.Block}");
            Log($"turn {s.Turn}: my block shield reads {drawn}; it must equal block0 + blocked0 on the AFTER line");
            _plannedBlock = forecast.Block;
        }
        if (NCombatRoom.Instance?.GetCreatureNode(DuelBridge.Opponent) is { } node)
        {
            AccessTools.Method(typeof(NCreature), "OnFocus").Invoke(node, null);
            await Task.Delay(700);
            CheckHeldTips(s);
            Shot($"turn{s.Turn}-hover", 0);
            await Task.Delay(300);
            AccessTools.Method(typeof(NCreature), "OnUnfocus").Invoke(node, null);
        }
    }

    private static int? _plannedBlock;

    /// <summary>The block number shown while planning was what I really had when the attacks landed.</summary>
    private static void CheckHeldBlock(DuelState state, TurnResult result)
    {
        if (Scenario?.HeldDamage == null || _plannedBlock is not { } planned || DuelBridge.Session is not { } s) return;
        _plannedBlock = null;
        int had = state[DuelBridge.Me].Block + result.Events.Where(e => e.Kind == EventKind.DamageBlocked && e.Player == DuelBridge.Me).Sum(e => e.Amount);
        if (had != planned) Wrong(s, $"the block number was {planned}, I had {had} when the attacks landed");
    }
}
