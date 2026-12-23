using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Runs;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>Custom duel loadouts on the game's side: what each character can build from, and putting a build on the player.</summary>
internal static class GameLoadouts
{
    /// <summary>TEST-ONLY. STS2PVP_LOADOUT, read by <see cref="TestLoadout"/>: what this copy takes into a custom duel. Unset: the starter deck.</summary>
    private static string? Setting => System.Environment.GetEnvironmentVariable("STS2PVP_LOADOUT");
    public static bool TestSwitchOn => !string.IsNullOrWhiteSpace(Setting);
    public static CustomLoadout? FromSetting() => TestSwitchOn ? TestLoadout.Parse(Setting!) : null;

    public static LoadoutPool? Pool(string characterId)
    {
        var character = ModelDb.AllCharacters.FirstOrDefault(c => c.Id.Entry == characterId);
        if (character == null) return null;
        var cards = character.CardPool.AllCards.Concat(ModelDb.CardPool<ColorlessCardPool>().AllCards)
            // An allow list: curses, statuses, event, quest and token cards are not for building.
            .Where(c => c.Rarity is CardRarity.Basic or CardRarity.Common or CardRarity.Uncommon or CardRarity.Rare or CardRarity.Ancient
                        && c.Type is CardType.Attack or CardType.Skill or CardType.Power)
            .DistinctBy(c => c.Id)
            .ToDictionary(c => c.Id.Entry, c => c.IsUpgradable);
        var basics = character.StartingDeck.Where(c => c.Tags.Contains(CardTag.Strike) || c.Tags.Contains(CardTag.Defend));
        return new LoadoutPool(cards,
            character.StartingDeck.Select(c => c.Id.Entry).ToList(),
            basics.Select(c => c.Id.Entry).ToHashSet(),
            character.StartingRelics.Select(r => r.Id.Entry).ToHashSet(),
            ModelDb.AllRelics.Select(r => r.Id.Entry).ToHashSet(),
            ModelDb.AllPotions.Select(p => p.Id.Entry).ToHashSet());
    }

    /// <summary>
    /// Replaces the deck and adds the relics and potions. Nothing here runs a pick-up effect or a hook. Anything that does not
    /// exist is left out: the build also goes to both games as declared, and their check refuses it.
    /// </summary>
    public static void Apply(CustomLoadout build, CustomDuelRules rules, RunState state, Player player)
    {
        foreach (var card in player.Deck.Cards.ToList())
        {
            card.RemoveFromCurrentPile();
            state.RemoveCard(card);
        }
        foreach (var wanted in build.Cards)
        {
            if (ModelDb.AllCards.FirstOrDefault(c => c.Id.Entry == wanted.Id) is not { } model) { Skip("card", wanted.Id); continue; }
            var card = state.CreateCard(model, player);
            if (wanted.Upgraded) CardCmd.Upgrade(card, CardPreviewStyle.None);
            player.Deck.AddInternal(card);
        }
        player.Deck.InvokeCardAddFinished(); // the top bar's deck count recounts on this, not on the adds above
        foreach (var id in build.Relics)
        {
            if (ModelDb.AllRelics.FirstOrDefault(r => r.Id.Entry == id) is not { } model) { Skip("relic", id); continue; }
            // Not RelicCmd.Obtain: that runs the pick-up effect (and marks the relic as seen in the profile).
            var relic = model.ToMutable();
            relic.FloorAddedToDeck = 1;
            player.AddRelicInternal(relic);
        }
        ShowRelics();
        if (rules.MaxPotions > player.MaxPotionCount) player.AddToMaxPotionCount(rules.MaxPotions - player.MaxPotionCount);
        foreach (var id in build.Potions)
        {
            if (ModelDb.AllPotions.FirstOrDefault(p => p.Id.Entry == id) is not { } model) { Skip("potion", id); continue; }
            if (!player.AddPotionInternal(model.ToMutable()).success) Skip("potion (no slot)", id);
        }
    }

    /// <summary>The relic bar adds a relic invisible and waits for the pick-up animation, which these never get.</summary>
    private static void ShowRelics()
    {
        foreach (var holder in NRun.Instance?.GlobalUi.RelicInventory.RelicNodes ?? [])
            holder.Relic.Icon.Modulate = holder.Relic.Icon.Modulate with { A = 1f };
    }

    private static void Skip(string what, string id) => MatchFlow.Log($"loadout: left out {what} {id}");
}
