using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;

namespace GameAdapter.Tests.Unit;

/// <summary>
/// Independent checks on the test-only autoplay scripts. The "off unless STS2PVP_AUTOPLAY is set" switch is in src/Game
/// (needs the game DLLs), so it is covered by review and by the in-game run, not here.
/// </summary>
public class AutoplayTests
{
    static readonly HandCard[] Hand =
    {
        new("BASH", 2), new("STRIKE_IRONCLAD", 1), new("STRIKE_IRONCLAD", 1), new("DEFEND_IRONCLAD", 1), new("DEFEND_IRONCLAD", 1),
    };

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("0")] [InlineData("1")] [InlineData("true")]
    public void Values_that_are_not_a_scenario_name_select_nothing(string? value) => Assert.Null(AutoplayScripts.Find(value));

    [Fact]
    public void Every_plan_stays_within_energy_uses_only_held_cards_and_ends_the_turn_once()
    {
        foreach (var sc in AutoplayScripts.All)
        for (int turn = 1; turn <= 2; turn++)
        for (int energy = 0; energy <= 3; energy++)
        {
            var steps = AutoplayScripts.PlanTurn(sc, turn, Hand, energy, potionAvailable: true);
            var left = Hand.ToList(); int spent = 0;
            foreach (var st in steps.Where(s => s.Kind == StepKind.Card))
            {
                var card = left.First(c => c.Id == st.Id); left.Remove(card); spent += card.Cost;
            }
            Assert.True(spent <= energy, $"{sc.Name} turn {turn} spent {spent} of {energy}");
            Assert.True(steps[^1].Kind is StepKind.EndTurn or StepKind.WaitForTimer);
            Assert.Single(steps, s => s.Kind is StepKind.EndTurn or StepKind.WaitForTimer);
        }
    }

    [Fact]
    public void A_fault_or_an_unfinished_duel_never_passes_any_scenario()
    {
        foreach (var sc in AutoplayScripts.All)
        {
            var outcome = sc.ExpectedOutcome ?? DuelOutcome.Player0Wins;
            Assert.False(AutoplayScripts.Check(sc, outcome, 30, sc.Hp, sc.Hp - 15, 0, true, true, "desync").Pass);
            Assert.False(AutoplayScripts.Check(sc, DuelOutcome.Ongoing, 30, sc.Hp, sc.Hp - 15, 0, true, true, null).Pass);
        }
    }

    [Fact]
    public void Timer_scenario_fails_if_the_timer_never_fired()
        => Assert.False(AutoplayScripts.Check(AutoplayScripts.Find("timer")!, DuelOutcome.Player0Wins, 3, 20, 14, 1, false, false, null).Pass);
}
