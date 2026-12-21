using GameAdapter.Tests.Support;

namespace GameAdapter.Tests.Unit;

/// <summary>120-second planning timer. ASSUMPTION for hot-seat (open question): each seat gets its own 120s window that starts when the handoff is confirmed.</summary>
public class TimerTests
{
    [Fact]
    public void Window_is_120_seconds_and_starts_when_the_keyboard_is_taken()
    {
        var a = Fx.Started();
        Assert.Equal(120, a.TimeLeft);
        a.AdvanceClock(30); Assert.Equal(90, a.TimeLeft, 3);
        a.EndTurn(0);
        a.AdvanceClock(300);                                   // handoff screen up: nobody is planning, the clock must not run
        Assert.Equal(Screen.Handoff, a.Screen);
        a.ConfirmHandoff();
        Assert.Equal(120, a.TimeLeft);
    }

    [Fact]
    public void Just_before_expiry_nothing_happens()
    {
        var a = Fx.Started(); a.ConfirmHandoff(); a.AdvanceClock(119.9);
        Assert.Equal(Screen.Planning, a.Screen); Assert.Equal(0, a.ActiveSeat);
    }

    [Fact]
    public void Expiry_ends_the_active_seats_turn_and_keeps_the_plays_made_so_far()
    {
        var a = Fx.Started(); a.DebugSetHand(0, "Strike", "Strike"); a.ConfirmHandoff(); a.Play(0, "Strike");
        a.AdvanceClock(120);
        Assert.Equal(Screen.Handoff, a.Screen); Assert.Equal(1, a.ActiveSeat);
        a.ConfirmHandoff(); a.EndTurn(1);
        Assert.Equal(74, a.Hp(1));                              // the one Strike made it to resolution
    }

    [Fact]
    public void Second_seats_expiry_triggers_resolution()
    {
        var a = Fx.Started(); a.DebugSetHand(1, "Strike"); a.ConfirmHandoff(); a.EndTurn(0); a.ConfirmHandoff(); a.Play(1, "Strike");
        a.AdvanceClock(150);
        Assert.NotNull(a.LastResolution); Assert.Equal(74, a.Hp(0)); Assert.Equal(2, a.Turn);
    }

    [Fact]
    public void Both_seats_timing_out_with_no_plays_changes_nothing_and_the_duel_goes_on()
    {
        var a = Fx.Started(); a.ConfirmHandoff(); a.AdvanceClock(120); a.ConfirmHandoff(); a.AdvanceClock(120);
        Assert.Equal((80, 80), (a.Hp(0), a.Hp(1))); Assert.Equal(DuelResult.Ongoing, a.Result); Assert.Equal(2, a.Turn);
    }

    [Fact]
    public void Clock_resets_to_120_for_each_new_window()
    {
        var a = Fx.Started(); a.AdvanceClock(100); a.EndTurn(0);
        a.ConfirmHandoff(); Assert.Equal(120, a.TimeLeft);
    }

    [Fact]
    public void Clock_does_nothing_once_the_duel_is_over()
    {
        var a = Fx.Started(); a.DebugSetHp(1, 5); a.PlayTurn(new[] { "Strike" }, Array.Empty<string>());
        a.AdvanceClock(1000); Assert.Equal(Screen.Over, a.Screen); Assert.Equal(DuelResult.Seat0Wins, a.Result);
    }
}
