using NetLink.Tests.Support;
using Sts2Pvp.NetLink;
using Xunit;

namespace NetLink.Tests;

public class WaitingAndProgressTests
{
    [Fact]
    public void Progress_is_visible_to_the_opponent()
    {
        var m = new Match().StartRunning();
        m.Host.S.ReportProgress(1, 7); m.Pump();
        Assert.Equal(1, m.Client.S.Opponent.Act);
        Assert.Equal(7, m.Client.S.Opponent.Floor);
        Assert.False(m.Client.S.Opponent.ActFinished);
        Assert.False(m.Client.S.Opponent.Dead);
        Assert.NotEmpty(m.Client.OppProgress);
    }

    [Fact]
    public void Death_is_reported_with_act_and_floor()
    {
        var m = new Match().StartRunning();
        m.Client.S.ReportDeath(2, 31); m.Pump();
        Assert.True(m.Host.S.Opponent.Dead);
        Assert.Equal(2, m.Host.S.Opponent.Act);
        Assert.Equal(31, m.Host.S.Opponent.Floor);
    }

    [Fact]
    public void Finishing_the_boss_first_puts_the_faster_player_in_the_waiting_state()
    {
        var m = new Match().StartRunning();
        m.Host.S.FinishAct(1, 16); m.Pump();
        Assert.Equal(SessionPhase.WaitingForOpponentAct, m.Host.S.Phase);
        Assert.Equal(SessionPhase.Running, m.Client.S.Phase);
        Assert.True(m.Client.S.Opponent.ActFinished);
        Assert.Equal(-1, m.Host.DuelReadyAct);
    }

    [Fact]
    public void Waiting_player_stays_waiting_for_a_long_time_without_disconnecting()
    {
        var m = new Match().StartRunning();
        m.Host.S.FinishAct(1, 16); m.Pump();
        for (int i = 0; i < 40; i++) m.Advance(TimeSpan.FromSeconds(5)); // 200s of waiting, pings keep link alive
        Assert.Equal(SessionPhase.WaitingForOpponentAct, m.Host.S.Phase);
        Assert.Empty(m.Host.Disconnects);
        Assert.Empty(m.Client.Disconnects);
    }

    [Fact]
    public void Waiting_ends_and_duel_starts_when_the_slower_player_finishes()
    {
        var m = new Match().StartRunning();
        m.Host.S.FinishAct(1, 16); m.Pump();
        m.Client.S.FinishAct(1, 17); m.Pump();
        Assert.Equal(SessionPhase.DuelStarting, m.Host.S.Phase);
        Assert.Equal(SessionPhase.DuelStarting, m.Client.S.Phase);
        Assert.Equal(1, m.Host.DuelReadyAct);
        Assert.Equal(1, m.Client.DuelReadyAct);
    }

    [Fact]
    public void Both_finishing_at_once_never_gets_stuck_waiting()
    {
        var m = new Match().StartRunning();
        m.Host.S.FinishAct(1, 16);
        m.Client.S.FinishAct(1, 16);
        m.Pump();
        Assert.Equal(SessionPhase.DuelStarting, m.Host.S.Phase);
        Assert.Equal(SessionPhase.DuelStarting, m.Client.S.Phase);
    }

    [Fact]
    public void Finishing_a_different_act_than_the_opponent_does_not_start_a_duel()
    {
        var m = new Match().StartRunning();
        m.Host.S.FinishAct(1, 16); m.Pump();
        m.Client.S.ReportProgress(1, 10); m.Pump();
        Assert.Equal(SessionPhase.WaitingForOpponentAct, m.Host.S.Phase);
    }

    [Fact]
    public void FinishAct_before_match_start_throws()
    {
        var m = new Match().Connect();
        Assert.Throws<InvalidOperationException>(() => m.Host.S.FinishAct(1, 16));
    }

    [Fact]
    public void Opponent_leaving_while_we_wait_reports_disconnect()
    {
        var m = new Match().StartRunning();
        m.Host.S.FinishAct(1, 16); m.Pump();
        m.Client.S.Dispose(); m.Pump();
        Assert.Equal(SessionPhase.Disconnected, m.Host.S.Phase);
        Assert.Single(m.Host.Disconnects);
        Assert.Contains("opponent left", m.Host.Disconnects[0]);
    }
}
