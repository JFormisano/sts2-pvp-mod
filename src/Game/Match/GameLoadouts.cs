using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.PotionPools;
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

    private static readonly Dictionary<string, LoadoutDraft> Drafts = new();
    private static Dictionary<string, CardModel>? _byId;

    /// <summary>The deck being built for this character against this opponent; the starter deck until it is changed. Each
    /// character keeps its own, so looking at another one loses nothing. Null for an id the game does not know.</summary>
    public static LoadoutDraft? Draft(string characterId)
    {
        if (!Drafts.TryGetValue(characterId, out var draft) && Pool(characterId) is { } pool)
            Drafts[characterId] = draft = new LoadoutDraft(pool);
        return draft;
    }

    /// <summary>A new connection starts over. A rematch over the same one does not.</summary>
    public static void ForgetDrafts() => Drafts.Clear();

    public static CardModel? Card(string id)
    {
        _byId ??= ModelDb.AllCards.DistinctBy(c => c.Id.Entry).ToDictionary(c => c.Id.Entry);
        return _byId.GetValueOrDefault(id);
    }

    public static string CardName(string id) => Card(id)?.Title ?? id;
    public static RelicModel? Relic(string id) => ModelDb.AllRelics.FirstOrDefault(r => r.Id.Entry == id);
    public static PotionModel? Potion(string id) => ModelDb.AllPotions.FirstOrDefault(p => p.Id.Entry == id);

    /// <summary>What to call a card, relic or potion in a loadout problem.</summary>
    public static string Name(string id) =>
        Card(id)?.Title ?? Relic(id)?.Title.GetFormattedText() ?? Potion(id)?.Title.GetFormattedText() ?? id;

    /// <summary>What the builder lists for a character: its own cards, then colorless, each by rarity and name.</summary>
    public static IReadOnlyList<CardModel> Cards(CharacterModel character, LoadoutPool pool)
    {
        var own = character.CardPool.AllCards.Select(c => c.Id).ToHashSet();
        return pool.Cards.Keys.Select(Card).OfType<CardModel>()
            .OrderBy(c => own.Contains(c.Id) ? 0 : 1).ThenBy(c => c.Rarity).ThenBy(c => c.Title, StringComparer.CurrentCulture).ToList();
    }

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
            // Rarity None is the game's placeholders (Circlet, the deprecated ones); the mock pool is its own test data.
            ModelDb.AllRelics.Where(r => r.Rarity != RelicRarity.None).Select(r => r.Id.Entry).ToHashSet(),
            ModelDb.AllPotions.Where(p => p.Rarity != PotionRarity.None && p.Pool is not MockPotionPool).Select(p => p.Id.Entry).ToHashSet());
    }

    /// <summary>
    /// Replaces the deck and adds the potions. The relics come after, in <see cref="PickUps"/>. Anything that does not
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
        if (rules.MaxPotions > player.MaxPotionCount) player.AddToMaxPotionCount(rules.MaxPotions - player.MaxPotionCount);
        foreach (var id in build.Potions)
        {
            if (ModelDb.AllPotions.FirstOrDefault(p => p.Id.Entry == id) is not { } model) { Skip("potion", id); continue; }
            if (!player.AddPotionInternal(model.ToMutable()).success) Skip("potion (no slot)", id);
        }
    }

    private static void Skip(string what, string id) => MatchFlow.Log($"loadout: left out {what} {id}");
}
