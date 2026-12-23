using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Runs;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>TEST-ONLY. The scripted scenarios: exact cards turn by turn, checked against what the run saw.</summary>
public static partial class Autoplay
{
    private static RunRecord? _record;
    private static RunRecord? Record => Scenario?.Script == null ? null : _record ??= new RunRecord();

    internal static void NoteHook(string name) { Record?.Hooks.Add(name); Log($"hook ran outside a card: {name} (turn {DuelBridge.Session?.Turn})"); }
    internal static void NoteMyOrbs(int turn, List<string> orbs) { if (Record != null) Record.Turn(turn).MyOrbs ??= orbs.ToList(); }
    private static void NoteOpponentOrbIds(IAdapterSession s)
    {
        if (Record != null && s.OpponentOrbs.Count > 0) Record.Turn(s.Turn).OpponentOrbs = s.OpponentOrbs.ToList();
    }

    /// <summary>Two patches name private members as text, so a game update would only break them at run time.</summary>
    private static void CheckPatchedByName()
    {
        foreach (var (what, method) in new[]
        {
            ("EmotionChip.LostHpInPreviousTurn", AccessTools.PropertyGetter(typeof(EmotionChip), "LostHpInPreviousTurn")),
            ("RedSkull.ModifyStrengthIfNecessary", AccessTools.Method(typeof(RedSkull), "ModifyStrengthIfNecessary")),
        })
        {
            bool patched = method != null && Harmony.GetPatchInfo(method)?.Owners.Contains(ModEntry.ModId) == true;
            Log($"patched {what}: {patched.ToString().ToLowerInvariant()}");
            if (!patched) NoteFault(what + " is not patched");
        }
        CheckHeldPatches();
    }

    /// <summary>"STRIKE_IRONCLAD+" is the upgraded card.</summary>
    private static (string Id, bool Upgraded) Split(string id) => id.EndsWith("+") ? (id[..^1], true) : (id, false);

    private static CardModel? InHand(Player me, string idPlus)
    {
        var (id, up) = Split(idPlus);
        return me.PlayerCombatState!.Hand.Cards.FirstOrDefault(c => c.Id.Entry == id && c.IsUpgraded == up);
    }

    private static async Task GenerateAsync(Player me, string idPlus, PileType pile, CardPilePosition position)
    {
        var (id, up) = Split(idPlus);
        var model = ModelDb.AllCards.FirstOrDefault(c => c.Id.Entry == id);
        if (model == null) { NoteFault("unknown card " + id); return; }
        var card = me.Creature.CombatState!.CreateCard(model, me);
        if (up) CardCmd.Upgrade(card, CardPreviewStyle.None);
        await CardPileCmd.AddGeneratedCardToCombat(card, pile, me, position);
    }

    /// <summary>The creatures on screen must show what the duel says. HP and block are compared with the duel's preview (the state with my queued plays) as each turn opens.</summary>
    private static void CheckMirror(IAdapterSession s, RunRecord record)
    {
        var p = s.Preview;
        var me = DuelBridge.Local;
        var opp = DuelBridge.Opponent;
        if (p == null || me == null || opp == null) return;
        void Same(string who, Creature c, Fighter f)
        {
            int hp = Math.Max(f.Hp, 1); // a lethal preview shows 1 HP, never dead
            if (c.CurrentHp != hp) record.Mismatches.Add($"turn {s.Turn}: {who} HP on screen {c.CurrentHp}, duel {hp}");
            if (c.Block != f.Block) record.Mismatches.Add($"turn {s.Turn}: {who} block on screen {c.Block}, duel {f.Block}");
        }
        Same("my", me, p.Self);
        Same("the opponent's", opp, p.Opponent);
        if (record.Mismatches.Count > 0) Log("MISMATCH " + record.Mismatches[^1]);
    }

    private static async Task ActScriptedAsync(IAdapterSession s, Player me)
    {
        var sc = Scenario!;
        if (s.Turn > sc.Script!.Length) return;
        var turn = sc.Script[s.Turn - 1];
        var record = Record!.Turn(s.Turn);
        Record.Networked = DuelBridge.Bot == null;
        Record.Start = sc.Hp;
        record.Extra = s.State.IsExtraTurn;
        if (s.Turn == 1 && !sc.StartRelics.Contains("BELT_BUCKLE"))
            foreach (var id in sc.StartPotions)
            {
                var potion = ModelDb.AllPotions.FirstOrDefault(p => p.Id.Entry == id);
                if (potion == null) { NoteFault("unknown potion " + id); continue; }
                await PotionCmd.TryToProcure(potion.ToMutable(), me);
            }
        foreach (var id in turn.GivePotions)
        {
            var potion = ModelDb.AllPotions.FirstOrDefault(p => p.Id.Entry == id);
            if (potion == null) { NoteFault("unknown potion " + id); continue; }
            await PotionCmd.TryToProcure(potion.ToMutable(), me);
        }
        await Task.Delay(1500); // turn-start hooks and channels finish
        record.HandAtStart = me.PlayerCombatState!.Hand.Cards.Count;
        CheckMirror(s, Record);
        if (turn.Poison > 0) s.State[DuelBridge.Me].AddPower(Powers.Poison, turn.Poison);
        // The turn's hand is exactly the cards listed (the natural draw would overflow the 10 card hand limit): the drawn cards go to the discard pile first.
        if (turn.Give.Length > 0 || turn.TopOfDraw.Length > 0)
        {
            var drawn = me.PlayerCombatState!.Hand.Cards.ToList();
            if (drawn.Count > 0) await CardPileCmd.Add(drawn, PileType.Discard);
        }
        foreach (var id in turn.TopOfDraw) await GenerateAsync(me, id, PileType.Draw, CardPilePosition.Top);
        foreach (var id in turn.Give) await GenerateAsync(me, id, PileType.Hand, CardPilePosition.Bottom);
        if (turn.Play.Length > 0) await PlayerCmd.GainEnergy(20, me);
        await Task.Delay(1000);
        record.OstyShown = OpponentLook.Osty != null;
        Log($"turn {s.Turn} script: {(turn.Play.Length == 0 ? "end turn" : string.Join(", ", turn.Play))}; hand {string.Join(", ", me.PlayerCombatState!.Hand.Cards.Select(c => c.Id.Entry + (c.IsUpgraded ? "+" : "")))}");
        foreach (var id in turn.Play)
        {
            int before = s.PendingPlays(DuelBridge.Me).Count;
            int hand = me.PlayerCombatState.Hand.Cards.Count;
            var potion = me.Potions.FirstOrDefault(p => p.Id.Entry == id);
            if (potion != null)
                potion.EnqueueManualUse(potion.TargetType == TargetType.AnyEnemy ? DuelBridge.Opponent : me.Creature);
            else
            {
                if (sc.HeldDamage != null && id == "BASH") await CheckHeldCardTipAsync(s, me);
                var card = InHand(me, id);
                if (card == null) { NoteFault($"{id} is not in hand on turn {s.Turn}"); continue; }
                if (!card.TryManualPlay(card.TargetType != TargetType.AnyEnemy ? null : sc.AimAtOsty ? OpponentLook.Osty : DuelBridge.Opponent)) { NoteFault($"could not play {id} on turn {s.Turn}"); continue; }
            }
            if (!await Until(() => s.PendingPlays(DuelBridge.Me).Count > before, 8)) { NoteFault($"{id} never queued on turn {s.Turn}"); continue; }
            await Task.Delay(800); // draws and channels finish
            if (potion == null) record.Hand.Add((id, me.PlayerCombatState.Hand.Cards.Count - hand));
            if (sc.HeldDamage != null) { CheckHeldIcons(s, Record, id); Shot($"turn{s.Turn}-after-{id}", 0); }
            if (sc.HeldDamage != null && id == "BASH") await CheckHeldAimAsync(s, me);
        }
        if (sc.HeldDamage != null) await CheckHeldPlannedAsync(s, Record);
        if (sc.ShowsPlayedList && s.Turn == 2) await TourPlayedListAsync(me);
        record.PlannedHp = DuelBridge.Opponent?.CurrentHp;
        record.PlannedOstyHp = OpponentLook.Osty?.CurrentHp;
        // The bot's preview of this turn is already made, so this shows from the next turn on.
        if (s.Turn == 1 && sc.BotStrength > 0) s.State[1 - DuelBridge.Me].AddPower(Powers.Strength, sc.BotStrength);
        Shot($"turn{s.Turn}-planned", 0);
        await Task.Delay(300);
        RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(me, me.PlayerCombatState.TurnNumber));
    }

    /// <summary>Focuses lines of the opponent's played list and takes a screenshot of each, then once more under many relics.</summary>
    private static async Task TourPlayedListAsync(Player me)
    {
        if (ReadoutDisplay.Tablet is not { } tablet || tablet.Count == 0) { NoteFault("no played list on screen"); return; }
        async Task Look(int line, string name)
        {
            tablet.FocusLine(line);
            await Task.Delay(1200);
            Shot(name, 0);
        }
        await Look(0, "list-first");
        if (tablet.PotionLine is var potion and >= 0) await Look(potion, "list-potion");
        await Look(tablet.Count - 1, "list-last");
        // Icons only: added this way no relic does anything on being obtained, and they are gone before the turn ends.
        var extra = ModelDb.AllRelics.Where(r => me.Relics.All(m => m.Id != r.Id)).Take(34).Select(r => r.ToMutable()).ToList();
        foreach (var relic in extra) me.AddRelicInternal(relic);
        await Task.Delay(1500);
        await Look(0, "list-under-relics");
        foreach (var relic in extra) me.RemoveRelicInternal(relic);
        tablet.FocusLine(-1);
    }

    private static void FinishScript(DuelOutcome? outcome)
    {
        string? wrong;
        if (outcome is { } o) Record!.Outcome = o;
        var tail = DuelBridge.Local?.Player?.Relics.FirstOrDefault(r => r.Id.Entry == "LIZARD_TAIL");
        if (tail != null) Record!.LizardTailUsed = (bool?)AccessTools.Property(tail.GetType(), "WasUsed")?.GetValue(tail);
        try { wrong = _fault ?? Scenario!.Verify!(Record!); }
        catch (Exception e) { wrong = "check failed: " + e.Message; }
        Finish(wrong == null, wrong ?? "ok", outcome);
    }

    /// <summary>With STS2PVP_SHOTS=&lt;folder&gt; set, saves what is on screen after a delay.</summary>
    internal static void Shot(string name, double delay)
    {
        if (Engine.GetMainLoop() is not SceneTree tree) return;
        if (delay <= 0) MatchAutoplay.Shot($"{Scenario!.Name}-{name}");
        else tree.CreateTimer(delay).Timeout += () => MatchAutoplay.Shot($"{Scenario!.Name}-{name}");
    }
}
