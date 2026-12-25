using Sts2Pvp.GameAdapter;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

public class ObjectSnapshotTests
{
    [AttributeUsage(AttributeTargets.Property)]
    private sealed class SavedAttribute : Attribute { }

    /// <summary>Keeps its cards the way the game's Pael's Tooth does: the setter empties its own list and fills it again.</summary>
    private sealed class Tooth
    {
        private List<string> _cards = new();
        private int _uncounted = 1;

        [Saved]
        public List<string> Cards
        {
            get => _cards;
            private set { _cards.Clear(); _cards.AddRange(value); }
        }

        [Saved] public int[] Counts { get; set; } = { 1, 2 };

        public int Uncounted { get => _uncounted; set => _uncounted = value; }
    }

    [Fact]
    public void A_stored_card_list_survives_the_restore()
    {
        var tooth = new Tooth();
        tooth.Cards.AddRange(new[] { "STRIKE", "DEFEND" });

        new ObjectSnapshot(tooth, typeof(SavedAttribute)).Restore();

        Assert.Equal(new[] { "STRIKE", "DEFEND" }, tooth.Cards);
    }

    [Fact]
    public void Changes_made_in_place_are_undone()
    {
        var tooth = new Tooth();
        tooth.Cards.Add("STRIKE");
        var snapshot = new ObjectSnapshot(tooth, typeof(SavedAttribute));

        tooth.Cards.Add("BASH");
        tooth.Counts[0] = 9;
        tooth.Uncounted = 9;
        snapshot.Restore();

        Assert.Equal(new[] { "STRIKE" }, tooth.Cards);
        Assert.Equal(new[] { 1, 2 }, tooth.Counts);
        Assert.Equal(1, tooth.Uncounted);
    }
}
