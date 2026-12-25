using System.Collections;
using HarmonyLib;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// Answers the card choice on screen when the planning timer runs out. The game holds the card, and every end turn behind it,
/// until the choice is made. Only this side makes it: the opponent receives the resulting plays.
/// </summary>
internal static class CardChoices
{
    internal static bool IsOpen =>
        NCombatRoom.Instance?.Ui.Hand is { IsInCardSelection: true } || NOverlayStack.Instance?.Peek() is NChooseACardSelectionScreen or NCardGridSelectionScreen;

    internal static void AnswerOpen(Player player)
    {
        if (NCombatRoom.Instance?.Ui.Hand is { IsInCardSelection: true } hand) AnswerHand(hand, player);
        else if (NOverlayStack.Instance?.Peek() is NChooseACardSelectionScreen choose) AnswerChooseOne(choose);
        else if (NOverlayStack.Instance?.Peek() is NCardGridSelectionScreen grid) AnswerGrid(grid);
    }

    private static T Get<T>(object target, string field) => (T)AccessTools.Field(target.GetType(), field).GetValue(target)!;

    private static void AnswerHand(NPlayerHand hand, Player player)
    {
        var done = Get<TaskCompletionSource<IEnumerable<CardModel>>?>(hand, "_selectionCompletionSource");
        if (done == null || done.Task.IsCompleted) return;
        var filter = Get<Func<CardModel, bool>?>(hand, "_currentSelectionFilter");
        var options = player.PlayerCombatState!.Hand.Cards.Where(c => filter?.Invoke(c) ?? true);
        Submit(done, ChoiceTimeout.Pick(Get<List<CardModel>>(hand, "_selectedCards"), options, Get<CardSelectorPrefs>(hand, "_prefs").MinSelect));
    }

    private static void AnswerChooseOne(NChooseACardSelectionScreen screen)
    {
        var done = Get<TaskCompletionSource<IEnumerable<CardModel>>>(screen, "_completionSource");
        if (done.Task.IsCompleted) return;
        var cards = Get<IReadOnlyList<CardModel>>(screen, "_cards");
        Submit(done, ChoiceTimeout.Pick(Array.Empty<CardModel>(), cards, Get<bool>(screen, "_canSkip") ? 0 : 1)); // the screen closes itself
    }

    private static void AnswerGrid(NCardGridSelectionScreen screen)
    {
        var done = Get<TaskCompletionSource<IEnumerable<CardModel>>>(screen, "_completionSource");
        if (done.Task.IsCompleted) return;
        var cards = Get<NCardGrid>(screen, "_grid").CurrentlyDisplayedCards;
        var selected = ((IEnumerable)Get<object>(screen, "_selectedCards")).Cast<CardModel>();
        var picks = ChoiceTimeout.Pick(selected, cards, Get<CardSelectorPrefs>(screen, "_prefs").MinSelect);
        AccessTools.Method(screen.GetType(), "UnsubscribeFromPile")?.Invoke(screen, null);
        Submit(done, picks);
        NOverlayStack.Instance!.Remove(screen);
    }

    private static void Submit(TaskCompletionSource<IEnumerable<CardModel>> done, List<CardModel> picks)
    {
        DuelBridge.Log($"planning timer almost out: chose {(picks.Count == 0 ? "no card" : string.Join(", ", picks.Select(c => c.Id.Entry)))} for the open card choice");
        done.TrySetResult(picks);
    }
}
