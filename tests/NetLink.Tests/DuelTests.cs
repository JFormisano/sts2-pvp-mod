using NetLink.Tests.Support;
using Sts2Pvp.NetLink;
using Xunit;
using static NetLink.Tests.Support.Match;

namespace NetLink.Tests;

public class DuelStartTests
{
    [Fact]
    public void Equal_initial_hashes_begin_the_duel()
    {
        var m = new Match().StartRunning();
        m.Host.S.FinishAct(1, 16); m.Client.S.FinishAct(1, 16); m.Pump();
        m.Host.S.BeginDuel(1, "H0"); m.Client.S.BeginDuel(1, "H0"); m.Pump();
        Assert.Equal(1, m.Host.DuelBeganAct);
        Assert.Equal(1, m.Client.DuelBeganAct);
        Assert.Empty(m.Host.Desyncs);
    }

    [Fact]
    public void Different_initial_hashes_are_a_desync()
    {
        var m = new Match().StartRunning();
        m.Host.S.FinishAct(1, 16); m.Client.S.FinishAct(1, 16); m.Pump();
        m.Host.S.BeginDuel(1, "H0"); m.Client.S.BeginDuel(1, "OTHER"); m.Pump();
        Assert.Single(m.Host.Desyncs);
        Assert.Single(m.Client.Desyncs);
        Assert.Equal(SessionPhase.Desynced, m.Host.S.Phase);
        Assert.Equal(-1, m.Host.DuelBeganAct);
    }

    [Fact]
    public void BeginDuel_outside_duel_starting_throws()
    {
        var m = new Match().StartRunning();
        Assert.Throws<InvalidOperationException>(() => m.Host.S.BeginDuel(1, "H0"));
    }

    [Fact]
    public void StartTurn_before_both_hashes_agree_throws()
    {
        var m = new Match().StartRunning();
        m.Host.S.FinishAct(1, 16); m.Client.S.FinishAct(1, 16); m.Pump();
        m.Host.S.BeginDuel(1, "H0"); m.Pump(); // client has not begun yet
        Assert.Throws<InvalidOperationException>(() => m.Host.S.StartTurn(1));
    }
}

public class HiddenPlaysTests
{
    [Fact]
    public void Starting_a_turn_enters_planning_with_a_full_timer()
    {
        var m = new Match().StartRunning().StartDuel();
        Assert.Equal(SessionPhase.DuelPlanning, m.Host.S.Phase);
        Assert.Equal(1, m.Host.S.CurrentTurn);
        Assert.Equal(TimeSpan.FromSeconds(120), m.Host.S.TurnTimeRemaining);
    }

    [Fact]
    public void Turn_numbers_must_be_consecutive()
    {
        var m = new Match().StartRunning();
        m.Host.S.FinishAct(1, 16); m.Client.S.FinishAct(1, 16); m.Pump();
        m.Host.S.BeginDuel(1, "H"); m.Client.S.BeginDuel(1, "H"); m.Pump();
        Assert.ThrowsAny<ArgumentException>(() => m.Host.S.StartTurn(2));
    }

    [Fact]
    public void Plays_stay_hidden_until_both_players_end_turn()
    {
        var m = new Match().StartRunning().StartDuel();
        m.Host.S.EndTurn(new[] { Card("Strike_R", 0, 0), Card("Bash", 1, 0) });
        m.Pump();
        Assert.Equal(SessionPhase.DuelWaitingForOpponent, m.Host.S.Phase);
        Assert.Equal(SessionPhase.DuelPlanning, m.Client.S.Phase);
        Assert.Empty(m.Client.Reveals);
        Assert.Empty(m.Host.Reveals);

        // Many frames later, still hidden.
        for (int i = 0; i < 5; i++) m.Advance(TimeSpan.FromSeconds(3));
        Assert.Empty(m.Client.Reveals);
        Assert.Empty(m.Host.Reveals);
    }

    [Fact]
    public void Nothing_on_the_wire_before_both_ended_contains_the_plays()
    {
        var m = new Match().StartRunning().StartDuel();
        var frames = new List<string>();
        // Tap what the host sends to the client by draining the client's inbox ourselves.
        m.Host.S.EndTurn(new[] { Card("SECRET_CARD_NAME", 0, 0) });
        while (m.ClientLink.TryReceive(out var f)) frames.Add(System.Text.Encoding.UTF8.GetString(f));
        Assert.NotEmpty(frames);
        Assert.DoesNotContain(frames, f => f.Contains("SECRET_CARD_NAME"));
    }

    [Fact]
    public void Plays_reveal_to_both_once_both_end_turn_in_original_order()
    {
        var m = new Match().StartRunning().StartDuel();
        var hostPlays = new[] { Card("Inflame", 2), Card("Strike_R", 0, 0), Card("Bash", 1, 0) };
        var clientPlays = new[] { Card("Defend_G", 3), Card("Neutralize", 1, 0) };
        m.Host.S.EndTurn(hostPlays); m.Pump();
        m.Client.S.EndTurn(clientPlays); m.Pump();

        Assert.Single(m.Host.Reveals);
        Assert.Single(m.Client.Reveals);
        Assert.Equal(new[] { "Inflame", "Strike_R", "Bash" }, m.Host.Reveals[0].LocalPlays.Select(p => p.Id));
        Assert.Equal(new[] { "Defend_G", "Neutralize" }, m.Host.Reveals[0].OpponentPlays.Select(p => p.Id));
        Assert.Equal(new[] { "Defend_G", "Neutralize" }, m.Client.Reveals[0].LocalPlays.Select(p => p.Id));
        Assert.Equal(new[] { "Inflame", "Strike_R", "Bash" }, m.Client.Reveals[0].OpponentPlays.Select(p => p.Id));
        Assert.Equal(SessionPhase.DuelResolving, m.Host.S.Phase);
        Assert.Equal(SessionPhase.DuelResolving, m.Client.S.Phase);
        Assert.Equal(1, m.Host.Reveals[0].Turn);
        Assert.Equal(1, m.Host.Reveals[0].Act);
    }

    [Fact]
    public void Play_fields_survive_the_wire()
    {
        var m = new Match().StartRunning().StartDuel();
        var p = new PlayItem("Potion_Fire", 2, 1, true, "extra-data");
        m.Host.S.EndTurn(new[] { p }); m.Client.S.EndTurn(Array.Empty<PlayItem>()); m.Pump();
        Assert.Equal(p, m.Client.Reveals[0].OpponentPlays.Single());
    }

    [Fact]
    public void An_empty_turn_still_exchanges()
    {
        var m = new Match().StartRunning().StartDuel();
        m.Host.S.EndTurn(Array.Empty<PlayItem>()); m.Client.S.EndTurn(Array.Empty<PlayItem>()); m.Pump();
        Assert.Empty(m.Host.Reveals[0].OpponentPlays);
        Assert.Empty(m.Client.Reveals[0].OpponentPlays);
    }

    [Fact]
    public void Who_ends_first_does_not_matter()
    {
        var m = new Match().StartRunning().StartDuel();
        m.Client.S.EndTurn(new[] { Card("A") }); m.Pump();
        m.Host.S.EndTurn(new[] { Card("B") }); m.Pump();
        Assert.Equal("A", m.Host.Reveals[0].OpponentPlays.Single().Id);
        Assert.Equal("B", m.Client.Reveals[0].OpponentPlays.Single().Id);
    }

    [Fact]
    public void Ending_turn_twice_throws()
    {
        var m = new Match().StartRunning().StartDuel();
        m.Host.S.EndTurn(new[] { Card("A") });
        Assert.Throws<InvalidOperationException>(() => m.Host.S.EndTurn(new[] { Card("A") }));
    }

    [Fact]
    public void SetPlays_after_ending_turn_throws_so_plays_cannot_change()
    {
        var m = new Match().StartRunning().StartDuel();
        m.Host.S.EndTurn(new[] { Card("A") });
        Assert.Throws<InvalidOperationException>(() => m.Host.S.SetPlays(new[] { Card("B") }));
    }

    [Fact]
    public void A_cheating_reveal_that_differs_from_the_commitment_is_detected()
    {
        var m = new Match().StartRunning().StartDuel();
        // Both commit through the real API, then we swap the client's reveal for a forged one.
        m.Host.S.EndTurn(new[] { Card("Strike_R") });
        m.Client.S.EndTurn(new[] { Card("Defend_G") });
        // Deliver commits only: pump host once so it sees the client's commit and reveals.
        // Intercept the client's reveal by pumping only the client first, dropping its outgoing frames.
        m.ClientLink.DropOutgoing = true;
        m.Client.S.Pump();            // client sees host commit and "sends" reveal into the void
        m.ClientLink.DropOutgoing = false;
        var forged = System.Text.Encoding.UTF8.GetBytes(
            "{\"t\":\"reveal\",\"act\":1,\"turn\":1,\"playsJson\":\"[{\\\"id\\\":\\\"Hack\\\"}]\",\"nonce\":\"00\"}");
        m.ClientLink.Send(forged);
        m.Pump();
        Assert.NotEmpty(m.Host.Desyncs);
        Assert.Contains("commitment", m.Host.Desyncs[0].What);
        Assert.Equal(SessionPhase.Desynced, m.Host.S.Phase);
        Assert.Empty(m.Host.Reveals);
    }

    [Fact]
    public void Desynced_session_ignores_later_messages()
    {
        var m = new Match().StartRunning();
        m.Host.S.FinishAct(1, 1); m.Client.S.FinishAct(1, 1); m.Pump();
        m.Host.S.BeginDuel(1, "A"); m.Client.S.BeginDuel(1, "B"); m.Pump();
        var before = m.Host.Desyncs.Count;
        m.Client.S.ReportProgress(1, 99); m.Pump();
        Assert.Equal(before, m.Host.Desyncs.Count);
        Assert.NotEqual(99, m.Host.S.Opponent.Floor);
    }
}

public class LockstepTests
{
    [Fact]
    public void Matching_hashes_agree_and_next_turn_can_start()
    {
        var m = new Match().StartRunning().StartDuel();
        m.PlayTurn(new[] { Card("A") }, new[] { Card("B") }, "H1");
        Assert.Equal(new[] { 1 }, m.Host.HashAgreed);
        Assert.Equal(new[] { 1 }, m.Client.HashAgreed);
        m.Host.S.StartTurn(2); m.Client.S.StartTurn(2);
        Assert.Equal(SessionPhase.DuelPlanning, m.Host.S.Phase);
        Assert.Equal(2, m.Host.S.CurrentTurn);
        Assert.Empty(m.Host.S.PendingPlays);
    }

    [Fact]
    public void Mismatched_hash_is_a_desync_on_both_sides()
    {
        var m = new Match().StartRunning().StartDuel();
        m.Host.S.EndTurn(new[] { Card("A") }); m.Client.S.EndTurn(new[] { Card("B") }); m.Pump();
        m.Host.S.ReportTurnHash("X"); m.Client.S.ReportTurnHash("Y"); m.Pump();
        var h = Assert.Single(m.Host.Desyncs);
        var c = Assert.Single(m.Client.Desyncs);
        Assert.Equal("X", h.LocalHash); Assert.Equal("Y", h.RemoteHash); Assert.Equal(1, h.Turn);
        Assert.Equal("Y", c.LocalHash); Assert.Equal("X", c.RemoteHash);
        Assert.Equal(SessionPhase.Desynced, m.Host.S.Phase);
        Assert.Empty(m.Host.HashAgreed);
    }

    [Fact]
    public void Hash_arriving_before_the_local_hash_is_still_compared()
    {
        var m = new Match().StartRunning().StartDuel();
        m.Host.S.EndTurn(new[] { Card("A") }); m.Client.S.EndTurn(new[] { Card("B") }); m.Pump();
        m.Host.S.ReportTurnHash("H1"); m.Pump();
        Assert.Empty(m.Host.HashAgreed);
        m.Client.S.ReportTurnHash("H1"); m.Pump();
        Assert.Equal(new[] { 1 }, m.Host.HashAgreed);
        Assert.Equal(new[] { 1 }, m.Client.HashAgreed);
    }

    [Fact]
    public void Ten_turns_stay_in_lockstep_with_distinct_plays_each_turn()
    {
        var m = new Match().StartRunning().StartDuel();
        for (int t = 1; t <= 10; t++)
        {
            if (t > 1) { m.Host.S.StartTurn(t); m.Client.S.StartTurn(t); }
            var h = Enumerable.Range(0, t % 4).Select(i => Card($"H{t}_{i}", i)).ToArray();
            var c = Enumerable.Range(0, (t + 1) % 4).Select(i => Card($"C{t}_{i}", i)).ToArray();
            m.PlayTurn(h, c, "hash" + t);
            Assert.Equal(t, m.Host.Reveals.Count);
            Assert.Equal(h.Select(x => x.Id), m.Client.Reveals[t - 1].OpponentPlays.Select(x => x.Id));
            Assert.Equal(c.Select(x => x.Id), m.Host.Reveals[t - 1].OpponentPlays.Select(x => x.Id));
        }
        Assert.Equal(10, m.Host.HashAgreed.Count);
        Assert.Empty(m.Host.Desyncs);
        Assert.Empty(m.Client.Desyncs);
    }

    [Fact]
    public void One_player_acting_a_turn_ahead_of_the_other_does_not_break_the_exchange()
    {
        var m = new Match().StartRunning().StartDuel();
        // Turn 1 completes on the host only, host races ahead to turn 2 and commits.
        m.Host.S.EndTurn(new[] { Card("A") }); m.Client.S.EndTurn(new[] { Card("B") }); m.Pump();
        m.Host.S.ReportTurnHash("H1"); m.Pump();
        m.Client.S.ReportTurnHash("H1"); m.Pump();
        m.Host.S.StartTurn(2); m.Pump();
        m.Host.S.EndTurn(new[] { Card("A2") }); m.Pump();
        m.Client.S.StartTurn(2);
        m.Client.S.EndTurn(new[] { Card("B2") }); m.Pump();
        Assert.Equal(2, m.Host.Reveals.Count);
        Assert.Equal("A2", m.Client.Reveals[1].OpponentPlays.Single().Id);
        Assert.Equal("B2", m.Host.Reveals[1].OpponentPlays.Single().Id);
    }

    [Fact]
    public void ReportTurnHash_before_reveal_throws()
    {
        var m = new Match().StartRunning().StartDuel();
        Assert.Throws<InvalidOperationException>(() => m.Host.S.ReportTurnHash("H"));
    }

    [Fact]
    public void Matching_duel_result_ends_the_duel_and_returns_to_running()
    {
        var m = new Match().StartRunning().StartDuel();
        m.PlayTurn(new[] { Card("A") }, new[] { Card("B") }, "H1");
        m.Host.S.ReportDuelResult("win:host"); m.Client.S.ReportDuelResult("win:host"); m.Pump();
        Assert.Equal((1, "win:host"), Assert.Single(m.Host.Results));
        Assert.Equal((1, "win:host"), Assert.Single(m.Client.Results));
        Assert.Equal(SessionPhase.DuelOver, m.Host.S.Phase);
        m.Host.S.EndDuel(); m.Client.S.EndDuel();
        Assert.Equal(SessionPhase.Running, m.Host.S.Phase);
        Assert.Equal(SessionPhase.Running, m.Client.S.Phase);
    }

    [Fact]
    public void Different_duel_results_are_a_desync()
    {
        var m = new Match().StartRunning().StartDuel();
        m.PlayTurn(new[] { Card("A") }, new[] { Card("B") }, "H1");
        m.Host.S.ReportDuelResult("win:host"); m.Client.S.ReportDuelResult("draw"); m.Pump();
        Assert.Single(m.Host.Desyncs);
        Assert.Empty(m.Host.Results);
    }

    [Fact]
    public void A_second_duel_in_the_next_act_works_after_the_first()
    {
        var m = new Match().StartRunning().StartDuel(act: 1);
        m.PlayTurn(new[] { Card("A") }, new[] { Card("B") }, "H1");
        m.Host.S.ReportDuelResult("draw"); m.Client.S.ReportDuelResult("draw"); m.Pump();
        m.Host.S.EndDuel(); m.Client.S.EndDuel();

        m.Host.S.FinishAct(2, 33); m.Client.S.FinishAct(2, 33); m.Pump();
        Assert.Equal(SessionPhase.DuelStarting, m.Host.S.Phase);
        Assert.Equal(2, m.Host.DuelReadyAct);
        m.Host.S.BeginDuel(2, "N0"); m.Client.S.BeginDuel(2, "N0"); m.Pump();
        Assert.Empty(m.Host.Desyncs);
        Assert.Equal(2, m.Client.DuelBeganAct);
        m.Host.S.StartTurn(1); m.Client.S.StartTurn(1); // turn counter restarts each duel
        m.PlayTurn(new[] { Card("C") }, new[] { Card("D") }, "N1");
        Assert.Equal("C", m.Client.Reveals.Last().OpponentPlays.Single().Id);
        Assert.Equal(2, m.Client.Reveals.Last().Act);
    }
}
