using Sts2Pvp.NetLink;
using Sts2Pvp.GameAdapter;
using Xunit;

namespace Sts2Pvp.GameAdapter.Tests;

public class TiebreakerHandTests
{
    private static int[] Deck(int cards) => Enumerable.Range(0, cards).ToArray();

    private static (List<int> Hand, List<int> Draw) Deal(int cards, MatchMode? mode, int seed = 1) =>
        TiebreakerHand.Deal(Deck(cards), mode, new Random(seed).Next);

    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    public void A_custom_duel_deck_of_30_or_fewer_is_all_in_hand(int cards)
    {
        var (hand, draw) = TiebreakerHand.Deal(Deck(cards), MatchMode.CustomDuel, _ => throw new InvalidOperationException("no roll needed"));
        Assert.Equal(Deck(cards), hand);
        Assert.Empty(draw);
    }

    [Theory]
    [InlineData(31)]
    [InlineData(300)]
    public void A_bigger_custom_duel_deck_gives_30_cards_in_deck_order_and_the_rest_to_draw(int cards)
    {
        var (hand, draw) = Deal(cards, MatchMode.CustomDuel);
        Assert.Equal(30, hand.Count);
        Assert.Equal(hand.Order(), hand);
        Assert.Equal(Deck(cards), hand.Concat(draw).Order());
    }

    [Fact]
    public void The_30_cards_are_random()
    {
        var first = Deal(300, MatchMode.CustomDuel, seed: 1).Hand;
        Assert.NotEqual(Deck(30), first);
        Assert.NotEqual(first, Deal(300, MatchMode.CustomDuel, seed: 2).Hand);
    }

    [Theory]
    [InlineData(MatchMode.Full)]
    [InlineData(null)]
    public void Outside_a_custom_duel_the_whole_deck_is_in_hand(MatchMode? mode)
    {
        var (hand, draw) = Deal(80, mode);
        Assert.Equal(Deck(80), hand);
        Assert.Empty(draw);
    }
}
