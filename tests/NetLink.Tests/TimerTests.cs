using NetLink.Tests.Support;
using Sts2Pvp.NetLink;
using Xunit;
using static NetLink.Tests.Support.Match;

namespace NetLink.Tests;

public class TimerTests
{
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(5);

    private static void Run(Match m, TimeSpan total)
    {
        for (var t = TimeSpan.Zero; t < total; t += Step) m.Advance(Step);
    }

    [Fact]
    public void Remaining_time_counts_down_with_the_clock()
    {
        var m = new Match().StartRunning().StartDuel();
        Run(m, TimeSpan.FromSeconds(30));
        Assert.Equal(TimeSpan.FromSeconds(90), m.Host.S.TurnTimeRemaining);
    }

    [Fact]
    public void Remaining_time_is_null_outside_planning()
    {
        var m = new Match().StartRunning();
        Assert.Null(m.Host.S.TurnTimeRemaining);
        m.StartDuel();
        m.Host.S.EndTurn(Array.Empty<PlayItem>());
        Assert.Null(m.Host.S.TurnTimeRemaining);
    }

    [Fact]
    public void Charged_time_brings_the_timer_and_the_unresponsive_deadline_forward()
    {
        var m = new Match().StartRunning().StartDuel();
        m.Host.S.Charge(TimeSpan.FromSeconds(115));
        Assert.Equal(TimeSpan.FromSeconds(5), m.Host.S.TurnTimeRemaining);
        Run(m, TimeSpan.FromSeconds(10));
        Assert.Equal(new[] { 1 }, m.Host.TimerExpired);
    }

    [Fact]
    public void Timer_does_not_fire_before_120_seconds()
    {
        var m = new Match().StartRunning().StartDuel();
        Run(m, TimeSpan.FromSeconds(115));
        Assert.Empty(m.Host.TimerExpired);
        Assert.Equal(SessionPhase.DuelPlanning, m.Host.S.Phase);
    }

    [Fact]
    public void Timer_expiry_auto_ends_the_turn_with_the_pending_plays()
    {
        var m = new Match().StartRunning().StartDuel();
        m.Host.S.SetPlays(new[] { Card("Strike_R", 0, 0), Card("Defend_R", 1) });
        m.Client.S.EndTurn(new[] { Card("Neutralize", 0, 0) }); // opponent finished early
        Run(m, TimeSpan.FromSeconds(125));
        Assert.Equal(new[] { 1 }, m.Host.TimerExpired);
        var reveal = Assert.Single(m.Client.Reveals);
        Assert.Equal(new[] { "Strike_R", "Defend_R" }, reveal.OpponentPlays.Select(p => p.Id));
        Assert.Single(m.Host.Reveals);
        Assert.Equal(SessionPhase.DuelResolving, m.Host.S.Phase);
    }

    [Fact]
    public void Plays_set_after_the_last_SetPlays_are_not_lost_when_player_ends_normally()
    {
        var m = new Match().StartRunning().StartDuel();
        m.Host.S.SetPlays(new[] { Card("A") });
        m.Host.S.EndTurn(); // no explicit list: uses pending plays
        m.Client.S.EndTurn(Array.Empty<PlayItem>()); m.Pump();
        Assert.Equal("A", m.Client.Reveals.Single().OpponentPlays.Single().Id);
    }

    [Fact]
    public void Both_timers_expiring_with_no_plays_resolves_an_empty_turn()
    {
        var m = new Match().StartRunning().StartDuel();
        Run(m, TimeSpan.FromSeconds(125));
        Assert.Equal(new[] { 1 }, m.Host.TimerExpired);
        Assert.Equal(new[] { 1 }, m.Client.TimerExpired);
        Assert.Empty(m.Host.Reveals.Single().LocalPlays);
        Assert.Empty(m.Host.Reveals.Single().OpponentPlays);
    }

    [Fact]
    public void Timer_fires_only_once_per_turn()
    {
        var m = new Match().StartRunning().StartDuel();
        Run(m, TimeSpan.FromSeconds(300));
        Assert.Single(m.Host.TimerExpired);
    }

    [Fact]
    public void Timer_restarts_for_each_turn()
    {
        var m = new Match().StartRunning().StartDuel();
        Run(m, TimeSpan.FromSeconds(100));
        m.PlayTurn(new[] { Card("A") }, new[] { Card("B") }, "H1");
        m.Host.S.StartTurn(2); m.Client.S.StartTurn(2);
        Assert.Equal(TimeSpan.FromSeconds(120), m.Host.S.TurnTimeRemaining);
        Run(m, TimeSpan.FromSeconds(100));
        Assert.Empty(m.Host.TimerExpired);
    }

    [Fact]
    public void Custom_turn_time_is_honored()
    {
        var m = new Match(turnTime: TimeSpan.FromSeconds(30)).StartRunning().StartDuel();
        Run(m, TimeSpan.FromSeconds(35));
        Assert.Equal(new[] { 1 }, m.Host.TimerExpired);
    }

    [Fact]
    public void Opponent_who_never_ends_turn_is_reported_unresponsive_after_timer_plus_grace()
    {
        // Client stops pumping entirely (frozen game). Long link timeout so only the turn rules apply.
        var m = new Match(linkTimeout: TimeSpan.FromHours(1)).StartRunning().StartDuel();
        m.Host.S.EndTurn(new[] { Card("A") });
        for (int s = 0; s < 130; s += 5) { m.Clock.Advance(Step); m.Host.S.Pump(); }
        Assert.Empty(m.Host.Unresponsive);                // 130 < 120 + 15
        for (int s = 0; s < 10; s += 5) { m.Clock.Advance(Step); m.Host.S.Pump(); }
        Assert.Equal(new[] { 1 }, m.Host.Unresponsive);
        for (int s = 0; s < 100; s += 5) { m.Clock.Advance(Step); m.Host.S.Pump(); }
        Assert.Single(m.Host.Unresponsive);               // once
        Assert.Empty(m.Host.Reveals);                     // still never revealed
    }

    [Fact]
    public void Unresponsive_is_not_raised_if_the_opponent_did_end_turn()
    {
        var m = new Match().StartRunning().StartDuel();
        m.Client.S.EndTurn(new[] { Card("B") });
        m.Host.S.EndTurn(new[] { Card("A") });
        Run(m, TimeSpan.FromSeconds(200));
        Assert.Empty(m.Host.Unresponsive);
    }
}

public class DisconnectTests
{
    [Fact]
    public void Closed_link_disconnects_both_with_a_reason()
    {
        var m = new Match().StartRunning();
        m.HostLink.Close(); m.Pump();
        Assert.Equal(SessionPhase.Disconnected, m.Host.S.Phase);
        Assert.Equal(SessionPhase.Disconnected, m.Client.S.Phase);
        Assert.Single(m.Client.Disconnects);
        Assert.False(string.IsNullOrEmpty(m.Client.S.DisconnectReason));
    }

    [Fact]
    public void Disconnected_event_fires_once_even_when_pumped_repeatedly()
    {
        var m = new Match().StartRunning();
        m.HostLink.Close();
        m.Pump(50);
        Assert.Single(m.Host.Disconnects);
        Assert.Single(m.Client.Disconnects);
    }

    [Fact]
    public void Dispose_tells_the_opponent_the_player_left()
    {
        var m = new Match().StartRunning();
        m.Host.S.Dispose(); m.Pump();
        Assert.Equal(SessionPhase.Disconnected, m.Client.S.Phase);
        Assert.Contains("opponent left", m.Client.S.DisconnectReason);
    }

    [Fact]
    public void Disconnect_while_planning_leaves_no_reveal()
    {
        var m = new Match().StartRunning().StartDuel();
        m.Host.S.EndTurn(new[] { Card("A") }); m.Pump();
        m.Client.S.Dispose(); m.Pump();
        Assert.Equal(SessionPhase.Disconnected, m.Host.S.Phase);
        Assert.Empty(m.Host.Reveals);
    }

    [Fact]
    public void Disconnect_while_waiting_for_the_opponents_turn_is_reported_and_not_unresponsive()
    {
        var m = new Match().StartRunning().StartDuel();
        m.Host.S.EndTurn(new[] { Card("A") }); m.Pump();
        m.ClientLink.Close(); m.Pump();
        for (int i = 0; i < 40; i++) m.Advance(TimeSpan.FromSeconds(5));
        Assert.Single(m.Host.Disconnects);
        Assert.Empty(m.Host.Unresponsive);
    }

    [Fact]
    public void Silent_link_times_out_after_link_timeout_with_pings_keeping_a_healthy_link_alive()
    {
        var m = new Match().StartRunning();
        for (int i = 0; i < 20; i++) m.Advance(TimeSpan.FromSeconds(3)); // 60s healthy, pings flow
        Assert.Equal(SessionPhase.Running, m.Host.S.Phase);

        m.ClientLink.DropOutgoing = true; // client stops reaching the host, link still "connected"
        for (int i = 0; i < 4; i++) m.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(SessionPhase.Running, m.Host.S.Phase);   // 12s of silence
        for (int i = 0; i < 4; i++) m.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(SessionPhase.Disconnected, m.Host.S.Phase); // 24s > 20s
        Assert.Contains("timeout", m.Host.S.DisconnectReason);
    }

    [Fact]
    public void Disconnected_session_ignores_further_calls_to_pump_and_does_not_reconnect()
    {
        var m = new Match().StartRunning();
        m.HostLink.Close(); m.Pump();
        m.Pump(20);
        Assert.Equal(SessionPhase.Disconnected, m.Host.S.Phase);
        Assert.False(m.HostLink.IsConnected);
    }

    [Fact]
    public void Host_leaving_mid_duel_after_reveal_still_lets_the_client_see_the_disconnect()
    {
        var m = new Match().StartRunning().StartDuel();
        m.PlayTurn(new[] { Card("A") }, new[] { Card("B") }, "H1");
        m.Host.S.Dispose(); m.Pump();
        Assert.Equal(SessionPhase.Disconnected, m.Client.S.Phase);
        Assert.Single(m.Client.Reveals); // earlier reveal intact
    }

    [Fact]
    public void Constructing_over_an_already_closed_link_reports_it_on_the_first_pump()
    {
        var (a, b) = Sts2Pvp.NetLink.Transport.LoopbackTransport.CreatePair();
        a.Close();
        var s = new NetSession(b, false, new SessionOptions());
        string? reason = null;
        s.Disconnected += r => reason = r;

        s.Pump();

        Assert.Equal(SessionPhase.Disconnected, s.Phase);
        Assert.Equal("connection closed", reason);
    }
}
