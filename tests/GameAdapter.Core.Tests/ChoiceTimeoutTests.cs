using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Xunit;

namespace GameAdapter.Core.Tests;

public class ChoiceTimeoutTests
{
    private static readonly string[] Hand = { "a", "b", "c" };

    [Theory]
    [InlineData(1, "a")]
    [InlineData(2, "a,b")]
    [InlineData(0, "")]
    [InlineData(9, "a,b,c")]
    public void Takes_the_fewest_cards_allowed_from_the_front(int min, string expected) =>
        Assert.Equal(expected, string.Join(",", ChoiceTimeout.Pick(Array.Empty<string>(), Hand, min)));

    [Theory]
    [InlineData(1, "c")]
    [InlineData(2, "c,a")]
    [InlineData(0, "c")]
    public void Keeps_what_was_already_selected(int min, string expected) =>
        Assert.Equal(expected, string.Join(",", ChoiceTimeout.Pick(new[] { "c" }, Hand, min)));

    private static TimeSpan Seconds(int s) => TimeSpan.FromSeconds(s);

    [Fact]
    public void Turn_start_choice_is_due_after_the_turn_time_less_the_lead()
    {
        var clock = new TurnStartClock();
        Assert.False(clock.Spend(2, Seconds(114)));
        Assert.True(clock.Spend(2, Seconds(1)));
    }

    [Fact]
    public void Turn_start_time_adds_up_over_choices_and_starts_again_each_turn()
    {
        var clock = new TurnStartClock();
        clock.Spend(2, Seconds(100));
        Assert.True(clock.Spend(2, Seconds(20)));
        Assert.False(clock.Spend(3, Seconds(20)));
        Assert.Equal(Seconds(20), clock.Take(3));
        Assert.Equal(TimeSpan.Zero, clock.Take(3));
    }

    [Fact]
    public void Turn_start_charge_leaves_the_lead_to_plan_in()
    {
        var clock = new TurnStartClock();
        clock.Spend(2, Seconds(300));
        Assert.Equal(Seconds(115), clock.Take(2));
    }

    [Fact]
    public void Time_from_a_turn_one_choice_is_not_charged_to_turn_two()
    {
        var clock = new TurnStartClock();
        clock.Spend(1, Seconds(100));
        Assert.Equal(TimeSpan.Zero, clock.Take(2));
    }

    [Fact]
    public void Charged_time_comes_off_the_hot_seat_planning_timer()
    {
        var s = new HotSeatSession(new Fighter(50), new Fighter(50));
        s.Start();
        s.Charge(Seconds(100));
        Assert.Equal(Seconds(20), s.TimeRemaining);
    }

    [Theory]
    [InlineData("choicetimeout", 1, "SURVIVOR", StepKind.WaitForTimer)]
    [InlineData("idletimeout", 2, null, StepKind.WaitForTimer)]
    [InlineData("idletimeout", 3, "SURVIVOR", StepKind.EndTurn)]
    [InlineData("startchoice", 1, "TOOLS_OF_THE_TRADE", StepKind.EndTurn)]
    public void Game_check_scenarios_wait_for_the_timer_where_they_should(string name, int turn, string? card, StepKind last)
    {
        var hand = new[] { new HandCard(card ?? "STRIKE_SILENT", 1) };
        var steps = AutoplayScripts.PlanTurn(AutoplayScripts.Find(name)!, turn, hand, 3, false);
        Assert.Equal(last, steps[^1].Kind);
        Assert.Equal(card == null ? 1 : turn == 3 ? 1 : 2, steps.Count);
    }

    [Theory]
    [InlineData(6, false)]
    [InlineData(5, true)]
    [InlineData(0, true)]
    public void Is_due_shortly_before_expiry(int seconds, bool due) => Assert.Equal(due, ChoiceTimeout.Due(TimeSpan.FromSeconds(seconds)));
}
