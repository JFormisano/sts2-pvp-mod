using System.Reflection;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter.Coverage;
using Xunit;

namespace CardCoverage.Tests.Real;

/// <summary>Each relic must count exactly once: either modelled in RelicTriggers or recorded from the game, never both.
/// The in-game half (dropping what a modelled relic's own hook issues) is Harmony code and needs a check on the PC.</summary>
public class CountOnceTests : RealPlays
{
    static readonly string[] Covered = CoverageCatalog.Of(EntryKind.Relic).Select(r => r.Id).Where(RelicTriggers.Covers).ToArray();

    [Fact] public void No_modelled_relic_is_also_listed_as_run_by_the_game()
    {
        // Private list, read by reflection: it is the builder's record of which relics are counted from recording.
        var gameRun = (IEnumerable<string>)typeof(Dispositions).GetField("GameRun", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        Assert.Empty(Covered.Intersect(gameRun, StringComparer.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(0, 0)] [InlineData(5, 2)]
    public void A_relic_adds_at_most_one_play_a_turn_across_turn_start_and_turn_end(int inHand, int potions)
    {
        foreach (var id in Covered)
            for (int turn = 1; turn <= 12; turn++)
            {
                int plays = RelicTriggers.For(new[] { id }, turn, _ => 9, potions).Count + RelicTriggers.ForTurnEnd(new[] { id }, inHand).Count;
                Assert.True(plays <= 1, $"{id} added {plays} plays on turn {turn}");
            }
    }

    [Fact] public void Pen_Nib_doubles_one_attack_not_two()
    {
        var d = New(); d.ResolveTurn(RelicTriggers.For(new[] { "PEN_NIB" }, 1, _ => 9).Concat(new[] { Strike, Strike }).ToArray(), None);
        Assert.Equal(80 - 12 - 6, d.State[1].Hp);
    }

    [Fact] public void Pen_Nib_doubles_every_tenth_attack_across_turns()
    {
        var d = New(); d.ResolveTurn(RelicTriggers.For(new[] { "PEN_NIB" }, 1, _ => 0).Concat(Enumerable.Repeat(Strike, 5)).ToArray(), None);
        d.BeginTurn(); d.ResolveTurn(Enumerable.Repeat(Strike, 5).ToArray(), None);
        Assert.Equal(80 - 9 * 6 - 12, d.State[1].Hp);
    }

    [Fact] public void Hand_Drill_applies_2_Vulnerable_not_4()
    {
        var d = New(); d.ResolveTurn(Relics(1, "HAND_DRILL").Append(Strike).ToArray(), new[] { Defend });
        Assert.Equal(2, d.State[1].Vulnerable);
    }
}
