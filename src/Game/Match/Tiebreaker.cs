using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>The tiebreaker turn: the deck in hand (<see cref="TiebreakerHand"/>), normal energy, nothing left over from the drawn duel.</summary>
internal static class Tiebreaker
{
    public static bool Active => DuelBridge.Session is NetDuelSession { IsTiebreaker: true };
    private static readonly StringName NoShortcut = "sts2pvp_no_shortcut";

    public static async Task DealDeckAsync(Player player)
    {
        var combat = CombatManager.Instance.DebugOnlyGetState()!;
        var pcs = player.PlayerCombatState!;
        DuelBridge.Local!.RemoveAllPowersInternalExcept();
        DuelBridge.Opponent!.RemoveAllPowersInternalExcept();
        await ReviveOstyAsync(player);
        ExtendShortcuts(player.Deck.Cards.Count + 20); // cards can still create cards

        // Fresh copies from the deck: upgrades, costs and exhausted cards from the duel do not carry over.
        await CardPileCmd.RemoveFromCombat(pcs.AllCards.ToList());
        var cards = new List<CardModel>();
        foreach (var card in player.Deck.Cards.ToList())
        {
            var copy = combat.CloneCard(card);
            copy.DeckVersion = card;
            cards.Add(copy);
        }
        var shuffle = player.RunState.Rng.Shuffle;
        var (hand, draw) = TiebreakerHand.Deal(cards, MatchFlow.Current?.Match.Mode, n => shuffle.NextInt(n));
        await CardPileCmd.Add(hand, PileType.Hand);
        if (draw.Count > 0) await CardPileCmd.Add(draw, PileType.Draw); // the cards that draw still have something to draw
        // The pile's counter only moves as each card lands, and new cards fly nowhere: without this it reads 0.
        foreach (var _ in draw) pcs.DrawPile.InvokeCardAddFinished();
        pcs.ResetEnergy();
        DuelBridge.Log($"tiebreaker: {pcs.Hand.Cards.Count} of {cards.Count} deck cards in hand, {pcs.DrawPile.Cards.Count} in the draw pile, energy {pcs.Energy}");
        var dealt = draw.Count == 0 ? "your whole deck in hand" : $"{hand.Count} random cards from your deck in hand";
        MatchUi.Notice($"Tiebreaker! One turn, {dealt}, both at full HP. More HP after it wins the match.");
    }

    /// <summary>DuelCore starts the tiebreaker with the Osty each player brought, so one that died in the duel stands up again (as in OstyCmd.Summon).</summary>
    private static async Task ReviveOstyAsync(Player player)
    {
        var f = DuelBridge.Session!.State[DuelBridge.Me];
        if (!f.OstyAlive || player.IsOstyAlive) return;
        var osty = player.Creature.CombatState!.Allies.FirstOrDefault(c => c.Monster is Osty && c.PetOwner == player);
        if (osty == null)
        {
            osty = await PlayerCmd.AddPet<Osty>(player);
            await PowerCmd.Apply<DieForYouPower>(new ThrowingPlayerChoiceContext(), osty, 1m, null, null);
            NCombatRoom.Instance?.GetCreatureNode(osty)?.TrackBlockStatus(player.Creature);
        }
        else player.PlayerCombatState!.AddPetInternal(osty);
        await CreatureCmd.SetMaxHp(osty, f.OstyMaxHp);
        await CreatureCmd.Heal(osty, f.OstyHp!.Value, true);
        NCombatRoom.Instance?.GetCreatureNode(osty)?.OstyScaleToSize(osty.MaxHp, 0.75f);
        DuelBridge.Log($"tiebreaker: Osty is back with {osty.CurrentHp}/{osty.MaxHp} HP");
    }

    /// <summary>The hand indexes its number-key shortcuts by card position and has only ten, so give the rest one that no key triggers.</summary>
    private static void ExtendShortcuts(int cards)
    {
        var hand = NCombatRoom.Instance?.Ui?.Hand;
        if (hand == null) return;
        if (!InputMap.HasAction(NoShortcut)) InputMap.AddAction(NoShortcut);
        var field = AccessTools.FieldRefAccess<NPlayerHand, StringName[]>("_selectCardShortcuts");
        ref var keys = ref field(hand);
        if (keys.Length < cards) keys = keys.Concat(Enumerable.Repeat(NoShortcut, cards - keys.Length)).ToArray();
    }
}

[HarmonyPatch(typeof(CardPile), nameof(CardPile.MaxCardsInHand), MethodType.Getter)]
internal static class TiebreakerHandLimitPatch
{
    static void Postfix(ref int __result) { if (Tiebreaker.Active) __result = Math.Max(__result, 999); }
}

// The game has hand layouts for 1 to 10 cards and throws above that. Bigger hands get the same fan, squeezed.
[HarmonyPatch(typeof(HandPosHelper), nameof(HandPosHelper.GetPosition))]
internal static class BigHandPositionPatch
{
    static bool Prefix(int handSize, int cardIndex, ref Vector2 __result)
    {
        if (handSize <= 10) return true;
        float t = BigHand.Along(handSize, cardIndex);
        __result = new Vector2(t * 700f, -50f + t * t * 88f);
        return false;
    }
}

[HarmonyPatch(typeof(HandPosHelper), nameof(HandPosHelper.GetAngle))]
internal static class BigHandAnglePatch
{
    static bool Prefix(int handSize, int cardIndex, ref float __result)
    {
        if (handSize <= 10) return true;
        __result = BigHand.Along(handSize, cardIndex) * 15f;
        return false;
    }
}

[HarmonyPatch(typeof(HandPosHelper), nameof(HandPosHelper.GetScale))]
internal static class BigHandScalePatch
{
    static bool Prefix(int handSize, ref Vector2 __result)
    {
        if (handSize <= 10) return true;
        __result = Vector2.One * 0.8f * Math.Clamp(8.5f / handSize, 0.55f, 0.8f);
        return false;
    }
}

internal static class BigHand
{
    /// <summary>-1 for the leftmost card to 1 for the rightmost.</summary>
    public static float Along(int handSize, int cardIndex) => 2f * cardIndex / (handSize - 1) - 1f;
}
