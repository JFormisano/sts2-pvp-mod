using Sts2Pvp.NetLink;

namespace Sts2Pvp.GameAdapter;

/// <summary>Which deck cards a tiebreaker turn starts with in hand.</summary>
public static class TiebreakerHand
{
    /// <summary>The most cards a Custom Duel tiebreaker deals: its decks go up to <see cref="CustomDuelRules.MostCards"/>.</summary>
    public const int MostInCustomDuel = 30;

    /// <summary>
    /// A Custom Duel deck above <see cref="MostInCustomDuel"/> cards gives that many at random, in deck order, and the rest
    /// shuffled into the draw pile. Every other tiebreaker hand is the whole deck, and takes nothing from <paramref name="next"/>.
    /// Only this player's own game deals the hand: the opponent gets the plays made from it, so the two games need not agree on it.
    /// </summary>
    /// <param name="next">A random number from 0 up to, not including, the one given.</param>
    public static (List<T> Hand, List<T> Draw) Deal<T>(IReadOnlyList<T> deck, MatchMode? mode, Func<int, int> next)
    {
        if (mode != MatchMode.CustomDuel || deck.Count <= MostInCustomDuel) return (deck.ToList(), new List<T>());
        var order = Enumerable.Range(0, deck.Count).ToArray();
        for (int i = order.Length - 1; i > 0; i--)
        {
            int j = next(i + 1);
            (order[i], order[j]) = (order[j], order[i]);
        }
        return (order.Take(MostInCustomDuel).Order().Select(i => deck[i]).ToList(),
            order.Skip(MostInCustomDuel).Select(i => deck[i]).ToList());
    }
}
