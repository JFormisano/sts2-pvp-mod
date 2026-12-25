using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.Game;

internal sealed partial class MatchFlow
{
    // ---------------------------------------------------------------- act end, duel, reward

    /// <summary>Replaces RunManager.EnterNextAct: the next act starts only once the match lets the player go on.</summary>
    internal bool TryHoldNextAct(ref Task result)
    {
        if (_passThrough) return false;
        result = HoldAtActEndAsync();
        return true;
    }

    private async Task HoldAtActEndAsync()
    {
        _holding = true;
        try
        {
            ReportBoss();
            await WaitThenDuelAsync();
            if (_closed || Match.Phase != MatchPhase.InRun) return; // over: the result screen leads back to the menu
            Log($"entering the next act: {Describe(RunManager.Instance.DebugOnlyGetState()!.Players[0])}");
            _passThrough = true;
            try { await RunManager.Instance.EnterNextAct(); }
            finally { _passThrough = false; }
        }
        catch (Exception e) { Fail("act end", e); }
        finally { _holding = false; }
    }

    private async Task WaitThenDuelAsync()
    {
        if (Match.Phase == MatchPhase.WaitingAtBoss)
        {
            Log("waiting for the opponent");
            MatchUi.ShowWaiting(this);
            while (!_closed && Match.Phase == MatchPhase.WaitingAtBoss) await Task.Delay(50);
            if (_closed) return;
            if (Match.Phase != MatchPhase.Over) MatchUi.CloseModal();
        }
        if (Match.Phase == MatchPhase.DuelStarting) await PlayDuelAsync();
    }

    /// <summary>Called while the duel's combat room loads.</summary>
    internal void SetUpDuel() => DuelSetup.RunMatch(Match, _isHost);

    private async Task PlayDuelAsync()
    {
        var run = RunManager.Instance;
        var state = run.DebugOnlyGetState()!;
        var player = state.Players[0];
        var (hp, maxHp, gold) = (player.Creature.CurrentHp, player.Creature.MaxHp, player.Gold);
        var relics = RelicSnapshot.Take(player.Relics);

        Log($"run before the duel: {Describe(player)}");

        bool custom = Match.Mode == MatchMode.CustomDuel;
        if (!custom) await run.FadeOut(); // a custom duel is still black from the run loading
        if (_closed) return;
        NOverlayStack.Instance!.Clear();
        NCapstoneContainer.Instance!.Close();
        NMapScreen.Instance!.Close(animateOut: false);
        run.ActionExecutor.Pause();
        run.CombatStateSynchronizer.StartSync();
        await run.CombatStateSynchronizer.WaitForSync();
        if (_closed) return;
        InDuel = true;
        _duelRoomLoading = true;
        var room = new CombatRoom(ModelDb.Encounter<BowlbugsWeak>().ToMutable(), state); // its enemies are swapped for the opponent
        await run.EnterRoom(room);
        await run.FadeIn(showTransition: !custom);

        while (!_closed && !DuelBridge.Aborted
               && !(Match.Phase is MatchPhase.DuelFinished or MatchPhase.Over && !CombatManager.Instance.IsInProgress))
            await Task.Delay(50);
        if (_closed || Match.Phase != MatchPhase.DuelFinished) return; // the match is over: nothing to go back to

        await Task.Delay(1000); // let the last turn be seen
        if (_closed) return;
        var kills = DuelBridge.KillRewards.ToList();
        await RestoreRunAsync(room, player, hp, maxHp, gold, relics);
        if (_closed) return;
        // Feed, Hand of Greed: paid after the restore, or it would undo them. The Act 3 duel ends the match, so nothing is left to pay.
        if (Match.Phase == MatchPhase.DuelFinished) await PayKillsAsync(player, kills);

        if (Match.Phase == MatchPhase.DuelFinished)
        {
            bool closed = false;
            MatchUi.ShowDuelResult(this, Match.LastDuel!, () => closed = true);
            while (!_closed && !closed && Match.Phase == MatchPhase.DuelFinished) await Task.Delay(50);
            if (_closed || Match.Phase != MatchPhase.DuelFinished) return;
            MatchUi.CloseModal();
            Match.Continue();
        }
        if (Match.Phase != MatchPhase.InRun) return;
        bool elite = _rewardPending;
        _rewardPending = false;
        int hunts = kills.Count(k => k.Kind == KillReward.CardReward);
        if (elite || hunts > 0) await OfferRewardsAsync(player, elite, hunts);
    }

    // These count combats or act on the run itself when a fight ends; a duel is not one of the run's fights.
    private static readonly HashSet<string> RunCountingRelics = new()
    { "ChosenCheese", "FishingRod", "ToyBox", "PaelsTooth", "PumpkinCandle", "WongosMysteryTicket" };

    /// <summary>Take the duel's traces off the run. Potions used in the duel stay used.</summary>
    private static async Task RestoreRunAsync(CombatRoom room, Player player, int hp, int maxHp, int gold, List<RelicSnapshot> relics)
    {
        RunManager.Instance.ActionExecutor.Unpause();
        RunManager.Instance.ActionQueueSynchronizer.SetCombatState(ActionSynchronizerCombatState.NotInCombat);
        player.AfterCombatEnd();
        foreach (var relic in player.Relics.Where(r => !RunCountingRelics.Contains(r.GetType().Name)).ToList())
        {
            try { await relic.AfterCombatEnd(room); }
            catch (Exception e) { ModEntry.Log.Error($"[match] resetting {relic.Id.Entry} failed: {e}"); }
        }
        foreach (var relic in relics)
        {
            try { relic.Restore(); }
            catch (Exception e) { ModEntry.Log.Error($"[match] restoring {relic} failed: {e}"); }
        }
        Log("relics restored: " + string.Join(" ", relics));
        player.Creature.SetMaxHpInternal(maxHp);
        player.Creature.SetCurrentHpInternal(hp);
        player.Gold = gold;
        DuelBridge.ResetDuel();
        InDuel = false;
        Log($"run restored: {Describe(player)}");
    }

    private static string Describe(Player p) =>
        $"HP {p.Creature.CurrentHp}/{p.Creature.MaxHp}, gold {p.Gold}, deck {p.Deck.Cards.Count}, relics {p.Relics.Count}, potions {p.Potions.Count()}";

    private static async Task PayKillsAsync(Player player, List<(KillReward Kind, int Amount)> kills)
    {
        foreach (var (kind, amount) in kills)
        {
            try
            {
                if (kind == KillReward.MaxHp) await CreatureCmd.GainMaxHp(player.Creature, amount);
                else if (kind == KillReward.Gold) await PlayerCmd.GainGold(amount, player);
                Log($"kill reward: {kind} {amount}, {Describe(player)}");
            }
            catch (Exception e) { ModEntry.Log.Error($"[match] kill reward {kind} {amount} failed: {e}"); }
        }
    }

    /// <summary>The duel winner's elite reward, and The Hunt's extra card reward for a kill, on one screen.</summary>
    private static async Task OfferRewardsAsync(Player player, bool elite, int hunts)
    {
        try
        {
            var rewards = new List<Reward>();
            if (elite)
            {
                rewards.Add(new GoldReward(35, 45, player)); // the game's elite range
                rewards.Add(new RelicReward(player));
            }
            for (int i = 0; i < (elite ? 1 : 0) + hunts; i++)
                rewards.Add(new CardReward(CardCreationOptions.ForRoom(player, RoomType.Elite), 3, player));
            await new RewardsSet(player).WithCustomRewards(rewards).Offer();
            Log($"duel rewards done (elite {elite}, The Hunt {hunts}): {Describe(player)}");
        }
        catch (Exception e) { ModEntry.Log.Error("[match] duel rewards failed: " + e); }
    }
}
