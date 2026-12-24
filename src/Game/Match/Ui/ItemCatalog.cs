using Godot;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>Every relic and potion the builder offers one character, with what its tile, search and tip show.</summary>
internal static class ItemCatalog
{
    /// <param name="Group">Where its rarity comes in the tab's headings.</param>
    public sealed record Item(string Id, int Group, string Name, string Text, bool Own, Texture2D Icon, Texture2D? Outline,
        Color OutlineColor, Func<IEnumerable<IHoverTip>> Tips);

    private static readonly RelicRarity[] RelicGroups =
    {
        RelicRarity.Common, RelicRarity.Uncommon, RelicRarity.Rare, RelicRarity.Shop, RelicRarity.Event, RelicRarity.Ancient, RelicRarity.Starter,
    };

    private static readonly PotionRarity[] PotionGroups =
        { PotionRarity.Common, PotionRarity.Uncommon, PotionRarity.Rare, PotionRarity.Event, PotionRarity.Token };

    /// <summary>The names of a tab's rarity groups, in the order of <see cref="Item.Group"/>.</summary>
    public static string[] Headings(bool relics) => relics
        ? new[] { "Common", "Uncommon", "Rare", "Shop", "Event", "Ancient", "Starter" }
        : new[] { "Common", "Uncommon", "Rare", "Event", "Token" };

    public static List<Item> Relics(CharacterModel character, LoadoutPool pool)
    {
        var own = character.RelicPool.AllRelicIds.ToHashSet();
        return pool.Relics.Where(id => !pool.StartingRelics.Contains(id))
            .Select(GameLoadouts.Relic).OfType<RelicModel>()
            .Select(r =>
            {
                var color = ModelDb.AllCharacterRelicPools.FirstOrDefault(p => p.AllRelicIds.Contains(r.Id))?.LabOutlineColor;
                return new Item(r.Id.Entry, Array.IndexOf(RelicGroups, r.Rarity), r.Title.GetFormattedText(),
                    Plain(() => r.DynamicDescription.GetFormattedText()), own.Contains(r.Id), r.Icon, r.IconOutline,
                    Outline(color), () => RelicTips(r));
            }).Where(i => i.Group >= 0).ToList();
    }

    public static List<Item> Potions(CharacterModel character, LoadoutPool pool)
    {
        var own = character.PotionPool.AllPotionIds.ToHashSet();
        return pool.Potions.Select(GameLoadouts.Potion).OfType<PotionModel>()
            .Select(p =>
            {
                var color = ModelDb.AllCharacterPotionPools.FirstOrDefault(c => c.AllPotionIds.Contains(p.Id))?.LabOutlineColor;
                return new Item(p.Id.Entry, Array.IndexOf(PotionGroups, p.Rarity), p.Title.GetFormattedText(),
                    Plain(() => p.DynamicDescription.GetFormattedText()), own.Contains(p.Id), p.Image, p.Outline,
                    Outline(color), () => p.HoverTips);
            }).Where(i => i.Group >= 0).ToList();
    }

    private static Color Outline(Color? pool) => pool is { } c ? new Color(c, 0.66f) : new Color(0, 0, 0, 0.5f);

    /// <summary>For the search. A description that needs more than the model has is left out of it.</summary>
    private static string Plain(Func<string> text)
    {
        try { return text().StripBbCode(); }
        catch (Exception e) { MatchFlow.Log($"loadout: no description to search: {e.Message}"); return ""; }
    }

    /// <summary>The game's own tips, with a green line on a relic whose pick-up effect runs before the duel.</summary>
    private static IEnumerable<IHoverTip> RelicTips(RelicModel relic)
    {
        if (!PickUps.HasPickUp(relic)) return relic.HoverTips;
        var tip = new HoverTip(relic.Title, relic.DynamicDescription.GetFormattedText() + "\n[green]This happens right before the fight.[/green]");
        tip.SetCanonicalModel(relic);
        return relic.HoverTipsExcludingRelic.Prepend(tip);
    }
}
