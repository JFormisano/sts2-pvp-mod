using MegaCrit.Sts2.Core.Models;

namespace Sts2Pvp.Game;

/// <summary>The game's card or potion behind an id in an opponent's play, for showing it. Null if this game has none of that id.</summary>
internal static class PlayedModels
{
    public static PotionModel? Potion(string id) => ModelDb.AllPotions.FirstOrDefault(p => p.Id.Entry == id);

    /// <summary>A copy of its own, so it can be upgraded.</summary>
    public static CardModel? Card(string id) => ModelDb.AllCards.FirstOrDefault(c => c.Id.Entry == id)?.ToMutable();

    public static void Upgrade(CardModel card)
    {
        card.UpgradeInternal();
        card.FinalizeUpgradeInternal();
    }
}
