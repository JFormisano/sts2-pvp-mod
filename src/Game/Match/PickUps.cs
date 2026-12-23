using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Runs;

namespace Sts2Pvp.Game;

/// <summary>
/// A custom duel build's relics, obtained one at a time with their pick-up effects, as a run would: the run is loaded and
/// on screen, so a card choice or a reward screen works. Only this player's relics: the other game does its own.
/// </summary>
internal static class PickUps
{
    // Their effect only redraws a map this mode never shows, and Fur Coat's combat hooks would then look for a spot on it.
    private static readonly HashSet<string> MapOnly = new() { "FUR_COAT", "GOLDEN_COMPASS" };

    internal static bool HasPickUp(RelicModel relic) =>
        !MapOnly.Contains(relic.Id.Entry) && AccessTools.DeclaredMethod(relic.GetType(), nameof(RelicModel.AfterObtained)) != null;

    private static bool ScreenUp => NOverlayStack.Instance?.ScreenCount > 0 || NCapstoneContainer.Instance?.InUse == true;

    /// <param name="stillOn">False once the match is over, which closes whatever the player was choosing.</param>
    /// <returns>False if the match ended first.</returns>
    public static async Task<bool> ObtainAsync(IReadOnlyList<string> ids, RunState state, Player player, Func<bool> stillOn)
    {
        var relics = new List<RelicModel>();
        foreach (var id in ids)
        {
            if (ModelDb.AllRelics.FirstOrDefault(r => r.Id.Entry == id) is { } model) relics.Add(model.ToMutable());
            else MatchFlow.Log($"loadout: left out relic {id}");
        }
        // All out of the grab bags first: a relic that hands out random relics must not hand out a chosen one.
        foreach (var relic in relics)
        {
            player.RelicGrabBag.Remove(relic);
            state.SharedRelicGrabBag.Remove(relic);
        }

        // The screen is still black from loading the run. It stays so unless some relic does something to look at.
        bool shown = relics.Any(HasPickUp);
        if (shown)
        {
            NMapScreen.Instance?.Close(animateOut: false);
            ShowRoomIcons(false);
            await RunManager.Instance.FadeIn(showTransition: false);
        }
        var work = ObtainEachAsync(relics, player, stillOn);
        // Some screens are opened and not waited for (Pandora's Box shows its new cards), so wait for them to close too.
        while (stillOn() && (!work.IsCompleted || ScreenUp)) await Task.Delay(50);
        if (!stillOn())
        {
            // The opponent quit or dropped, or we forfeited: nothing is left to choose for. Closing a screen ends its wait.
            NOverlayStack.Instance?.Clear();
            NCapstoneContainer.Instance?.Close();
            return false;
        }
        await work;
        if (shown)
        {
            await Task.Delay(1500); // let the last card or relic be seen
            await RunManager.Instance.FadeOut();
            ShowRoomIcons(true); // the duel room's entry fills them in
        }
        return stillOn();
    }

    private static async Task ObtainEachAsync(List<RelicModel> relics, Player player, Func<bool> stillOn)
    {
        foreach (var relic in relics)
        {
            if (!stillOn()) return;
            try
            {
                // A duel starts at full HP, so damage from a pick-up is not carried, and it must never add up to a death.
                player.Creature.SetCurrentHpInternal(player.Creature.MaxHp);
                bool effect = !MapOnly.Contains(relic.Id.Entry) && SetUp(relic, player);
                // Not RelicCmd.Obtain: that also marks the relic as seen in the player's profile.
                relic.FloorAddedToDeck = 1;
                player.AddRelicInternal(relic);
                ShowRelics();
                if (effect) await relic.AfterObtained();
                MatchFlow.Log($"loadout: relic {relic.Id.Entry}{(effect ? "" : " (no pick-up effect)")}, max HP {player.Creature.MaxHp}, deck {player.Deck.Cards.Count}, relics {player.Relics.Count}, potions {player.Potions.Count()}");
                ShowRelics();
            }
            catch (Exception e)
            {
                if (!stillOn()) return; // its screen was closed under it
                ModEntry.Log.Error($"[match] pick-up of {relic.Id.Entry} failed: {e}");
                MatchFlow.Log($"ERROR pick-up of {relic.Id.Entry}: {e.Message}");
            }
        }
    }

    /// <summary>What an event does before it offers one of these: without it their text is blank and they can do nothing.</summary>
    /// <returns>False if the relic has nothing to work on in this build.</returns>
    private static bool SetUp(RelicModel relic, Player player)
    {
        bool can = true;
        switch (relic)
        {
            case DustyTome tome: tome.SetupForPlayer(player); break;
            case TouchOfOrobas touch: can = touch.SetupForPlayer(player); break;
            case ArchaicTooth tooth: can = tooth.SetupForPlayer(player); break;
            case SeaGlass glass: // another character's, at random, as Orobas offers it
                glass.CharacterId = player.PlayerRng.Rewards.NextItem(player.UnlockState.Characters.Where(c => c.Id != player.Character.Id))!.Id;
                break;
        }
        if (!can) MatchUi.Notice($"{relic.Title.GetFormattedText()} had no card to change in your deck.");
        return can;
    }

    /// <summary>The top bar fills in its room and floor when a room is entered. There is none yet, so both show placeholders.</summary>
    private static void ShowRoomIcons(bool show)
    {
        if (NRun.Instance?.GlobalUi.TopBar is not { } bar) return;
        bar.RoomIcon.Visible = bar.FloorIcon.Visible = show;
    }

    /// <summary>The relic bar adds a relic invisible and waits for the pick-up animation, which these never get.</summary>
    private static void ShowRelics()
    {
        foreach (var holder in NRun.Instance?.GlobalUi.RelicInventory.RelicNodes ?? [])
            holder.Relic.Icon.Modulate = holder.Relic.Icon.Modulate with { A = 1f };
    }
}
