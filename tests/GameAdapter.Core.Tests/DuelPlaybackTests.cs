using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

public class DuelPlaybackTests
{
    private static (DuelPlayback Playback, DuelState End, TurnResult Result) Play(Play[] mine, Play[] theirs,
        Action<Fighter>? me = null, Action<Fighter>? them = null, int? ostyHp = null)
    {
        var (a, b) = (new Fighter(50), new Fighter(50, ostyHp));
        me?.Invoke(a); them?.Invoke(b);
        var duel = new Duel(a, b);
        duel.BeginTurn();
        var r = duel.ResolveTurn(mine, theirs);
        return (DuelPlayback.For(r, duel.State, 0)!, duel.State, r);
    }

    private static PlaybackPhase Stage(DuelPlayback p, Phase stage) => p.Phases.Single(x => x.Stage == stage);

    /// <summary>What the last beat shows is what the turn resolved to, apart from what the end of the turn does.</summary>
    private static void EndsOnTheTruth(DuelPlayback p, DuelState end)
    {
        var last = p.Phases[^1].Beats[^1].After;
        for (int i = 0; i < 2; i++)
            Assert.Equal((end[i].Hp, end[i].Block, end[i].OstyHp), (last[i].Hp, last[i].Block, last[i].OstyHp));
    }

    [Fact]
    public void Block_comes_first_then_powers_then_attacks_and_empty_phases_are_skipped()
    {
        var (p, end, _) = Play(new[] { Cards.Strike(), Cards.Inflame() }, new[] { Cards.Defend() });
        Assert.Equal(new[] { Phase.Block, Phase.SelfPower, Phase.Chain }, p.Phases.Select(x => x.Stage));
        EndsOnTheTruth(p, end);
        Assert.Equal(new[] { Phase.Chain }, Play(new[] { Cards.Strike() }, Array.Empty<Play>()).Playback.Phases.Select(x => x.Stage));
    }

    [Fact]
    public void Attacks_alternate_starting_with_the_viewers()
    {
        var (p, _, r) = Play(new[] { Cards.Strike(1), Cards.Strike(2), Cards.Strike(3) }, new[] { Cards.Strike(4) });
        var beats = Stage(p, Phase.Chain).Beats;
        Assert.Equal(new[] { (0, 0), (1, 0), (0, 1), (0, 2) }, beats.Select(b => (b.Cues[0].Player, b.Cues[0].Index)));
        var other = DuelPlayback.For(r, r.Start!, 1)!;
        Assert.Equal(1, Stage(other, Phase.Chain).Beats[0].Cues[0].Player);
    }

    [Fact]
    public void Each_hit_takes_block_before_hp()
    {
        var (p, end, _) = Play(new[] { new Play("Twin", new Damage(4, Hits: 2)) }, new[] { Cards.Defend() });
        var beats = Stage(p, Phase.Chain).Beats;
        Assert.Equal(new[] { (1, 50), (0, 50), (0, 47) }, beats.Select(b => (b.After[1].Block, b.After[1].Hp)));
        Assert.Single(beats[0].Cues);
        Assert.Empty(beats[1].Cues);
        EndsOnTheTruth(p, end);
    }

    [Fact]
    public void Osty_thorns_and_heals_end_on_the_truth()
    {
        var (p, end, _) = Play(new[] { Cards.Strike(10), new Play("Aimed", new Damage(3, Target: DamageTarget.OpponentOsty)) },
            new[] { Cards.Defend(), Cards.Strike() }, me: f => f.Hp = 20, them: f => f.Set(Powers.Thorns, 3), ostyHp: 4);
        EndsOnTheTruth(p, end);
    }

    [Fact]
    public void A_card_that_changes_no_number_is_still_shown_for_the_opponent_only()
    {
        var draw = new Play("Draw", Array.Empty<Effect>());
        var (p, _, _) = Play(new[] { draw }, new[] { draw });
        var cue = Assert.Single(Assert.Single(Stage(p, Phase.SelfPower).Beats).Cues);
        Assert.Equal(1, cue.Player);
    }

    [Fact]
    public void Doom_that_kills_is_told_apart_from_other_deaths()
    {
        var (p, _, _) = Play(new[] { new Play("Doom", new ApplyPower(PowerTarget.Opponent, Powers.Doom, 60)) }, Array.Empty<Play>());
        Assert.Equal(new[] { 1 }, p.Doomed);
        Assert.Equal(new[] { 1 }, p.Dead);
        var (hit, _, _) = Play(new[] { Cards.Strike(60) }, Array.Empty<Play>());
        Assert.Empty(hit.Doomed);
        Assert.Equal(new[] { 1 }, hit.Dead);
    }

    [Fact]
    public void Playing_back_leaves_the_result_alone()
    {
        var (p, end, r) = Play(new[] { Cards.Bash() }, new[] { Cards.Defend() });
        Assert.Equal(r.StateHash, end.ComputeHash());
        Assert.Equal(50, p.Start[1].Hp);
        Assert.Equal(50, r.Start![1].Hp);
    }

    [Fact]
    public void Net_duel_waits_for_the_other_side_to_watch_each_turn_and_the_card_ids_arrive()
    {
        var clock = new ManualClock();
        var (a, b) = LoopbackTransport.CreatePair();
        SessionOptions O(string n) => new() { PlayerName = n, Seed = "S", Clock = clock };
        var h = new NetSession(a, true, O("h")); var c = new NetSession(b, false, O("c"));
        void Pump() { for (int i = 0; i < 10; i++) { h.Pump(); c.Pump(); } }
        c.Start(); h.Start(); Pump(); h.SetReady(); c.SetReady(); Pump(); h.FinishAct(1, 16); c.FinishAct(1, 16); Pump();
        var hs = new NetDuelSession(h, 1, new Fighter(50), new Fighter(50)); var cs = new NetDuelSession(c, 1, new Fighter(50), new Fighter(50));
        hs.Start(); cs.Start(); Pump();

        for (int turn = 1; turn <= 2; turn++)
        {
            hs.AddPlay(Cards.Strike() with { CardId = "STRIKE_IRONCLAD" });
            hs.EndPlanning(); cs.EndPlanning(); Pump();
            Assert.Equal("STRIKE_IRONCLAD", cs.LastResult!.Plays![0][0].CardId);
            Assert.False(hs.OpponentWatched);
            cs.ReportWatched(); Pump();
            Assert.True(hs.OpponentWatched);
            Assert.False(cs.OpponentWatched);
            hs.ReportWatched(); Pump();
            Assert.True(cs.OpponentWatched);
            hs.Continue(); cs.Continue(); Pump();
        }
    }

    [Fact]
    public void Inferno_answering_your_own_card_hits_in_the_attack_step_after_the_opponents_powers()
    {
        var (p, end, _) = Play(new[] { Cards.Offering() }, new[] { new Play("Buffer", new ApplyPower(PowerTarget.Self, Powers.Buffer, 1)), Cards.Strike() },
            me: f => f.Set(Powers.Inferno, 6));
        Assert.Equal(44, Stage(p, Phase.SelfPower).Beats[^1].After[1].Hp); // 44: Inferno already hit at turn start
        Assert.Equal((0, 44), (end[1].Get(Powers.Buffer), end[1].Hp));
        var hit = Stage(p, Phase.Chain).Beats[0]; // the Inferno answer lands before any card
        Assert.Empty(hit.Cues);
        Assert.Contains(hit.Events, e => e.Player == 1 && e.Detail == Powers.Buffer && e.Amount < 0);
        EndsOnTheTruth(p, end);
    }

    /// <summary>Any mix of effects must leave the last beat on the result's numbers. Left out, as known gaps: what only the
    /// end of a turn does (Demise, The Bomb, Regen).</summary>
    [Fact]
    public void Random_turns_end_on_the_truth()
    {
        var skip = new[] { Powers.Demise, Powers.TheBomb, Powers.Regen };
        var powers = typeof(Powers).GetFields().Select(f => (string)f.GetRawConstantValue()!).Where(x => !skip.Contains(x)).ToArray();
        int checkedTurns = 0;
        for (int seed = 0; seed < 5000; seed++)
        {
            var r = new Random(seed);
            Effect Any() => r.Next(8) switch
            {
                0 => new Damage(r.Next(1, 12), r.Next(1, 3), r.Next(5) == 0 ? DamageTarget.OpponentOsty : DamageTarget.Opponent),
                1 => new GainBlock(r.Next(1, 9)),
                2 => new ApplyPower(r.Next(2) == 0 ? PowerTarget.Self : PowerTarget.Opponent, powers[r.Next(powers.Length)], r.Next(1, 4)),
                3 => new LoseHp(r.Next(1, 4)), 4 => new Heal(r.Next(1, 9)), 5 => new SummonOsty(r.Next(1, 6)),
                6 => new HealOsty(r.Next(1, 4)), _ => new KillOsty(),
            };
            Play[] Turn() => Enumerable.Range(0, r.Next(0, 4))
                .Select(i => new Play("c" + i, Enumerable.Range(0, r.Next(1, 3)).Select(_ => Any()).ToArray())
                    { Traits = r.Next(2) == 0 ? PlayTraits.Attack : PlayTraits.None }).ToArray();
            var a = new Fighter(60, r.Next(2) == 0 ? 5 : null); var b = new Fighter(60, r.Next(2) == 0 ? 5 : null);
            foreach (var f in new[] { a, b }) for (int i = r.Next(0, 3); i > 0; i--) f.Set(powers[r.Next(powers.Length)], r.Next(1, 4));
            a.Hp = r.Next(3, 61); b.Hp = r.Next(3, 61);
            var duel = new Duel(a, b); duel.BeginTurn();
            if (duel.State.Outcome != DuelOutcome.Ongoing) continue;
            var res = duel.ResolveTurn(Turn(), Turn());
            if (res.Events.Any(e => e.Kind is EventKind.DoomKill or EventKind.SuddenDeathHpLoss)) continue;
            var p = DuelPlayback.For(res, duel.State, 0)!;
            if (p.Phases.Count == 0) continue;
            EndsOnTheTruth(p, duel.State);
            checkedTurns++;
        }
        Assert.True(checkedTurns > 4000, $"only {checkedTurns} turns checked");
    }

    private static (NetSession Host, NetSession Client, NetDuelSession HostDuel, NetDuelSession ClientDuel, Action Pump) NetDuel(bool tiebreak, int hp)
    {
        var clock = new ManualClock();
        var (a, b) = LoopbackTransport.CreatePair();
        SessionOptions O(string n) => new() { PlayerName = n, Seed = "S", Clock = clock };
        var h = new NetSession(a, true, O("h")); var c = new NetSession(b, false, O("c"));
        void Pump() { for (int i = 0; i < 10; i++) { h.Pump(); c.Pump(); } }
        c.Start(); h.Start(); Pump(); h.SetReady(); c.SetReady(); Pump(); h.FinishAct(3, 48); c.FinishAct(3, 48); Pump();
        var hs = new NetDuelSession(h, 3, new Fighter(hp), new Fighter(hp), tiebreakOnDraw: tiebreak);
        var cs = new NetDuelSession(c, 3, new Fighter(hp), new Fighter(hp), tiebreakOnDraw: tiebreak);
        hs.Start(); cs.Start(); Pump();
        return (h, c, hs, cs, Pump);
    }

    private static void BothWatch(NetDuelSession hs, NetDuelSession cs, Action pump)
    {
        Assert.False(hs.OpponentWatched); Assert.False(cs.OpponentWatched);
        hs.ReportWatched(); cs.ReportWatched(); pump();
        Assert.True(hs.OpponentWatched); Assert.True(cs.OpponentWatched);
    }

    [Fact]
    public void A_drawn_duel_waits_for_both_before_the_tiebreaker_and_the_tiebreaker_plays_back_to_its_hp()
    {
        var (_, _, hs, cs, pump) = NetDuel(tiebreak: true, hp: 6);
        hs.AddPlay(Cards.Strike()); cs.AddPlay(Cards.Strike()); hs.EndPlanning(); cs.EndPlanning(); pump();
        Assert.True(hs.TiebreakerPending);
        BothWatch(hs, cs, pump);

        hs.Continue(); cs.Continue(); pump();
        hs.AddPlay(Cards.Strike(2)); hs.EndPlanning(); cs.EndPlanning(); pump();
        var p = DuelPlayback.For(hs.LastResult!, hs.State, 0)!;
        var last = p.Phases[^1].Beats[^1].After;
        Assert.Equal((hs.State[0].Hp, hs.State[1].Hp), (last[0].Hp, last[1].Hp));
        BothWatch(hs, cs, pump); // a new network turn, so the last turn's messages do not count
    }

    [Fact]
    public void An_extra_turn_is_watched_by_both_like_any_other()
    {
        var (_, _, hs, cs, pump) = NetDuel(tiebreak: false, hp: 50);
        hs.AddPlay(new Play("Ambergris", new ApplyPower(PowerTarget.Self, Powers.ExtraTurnLater, 1)) { Traits = PlayTraits.Potion });
        hs.EndPlanning(); cs.EndPlanning(); pump();
        BothWatch(hs, cs, pump);
        hs.Continue(); cs.Continue(); pump();
        Assert.Equal(AdapterPhase.Planning, hs.Phase);
        hs.AddPlay(Cards.Strike()); hs.EndPlanning(); pump(); // the other side sits this one out
        Assert.Equal(AdapterPhase.TurnResolved, cs.Phase);
        BothWatch(hs, cs, pump);
    }

    [Fact]
    public void An_opponent_who_leaves_while_you_watch_is_reported_not_waited_for()
    {
        var (_, c, hs, cs, pump) = NetDuel(tiebreak: false, hp: 50);
        string? fault = null;
        hs.Faulted += why => fault = why;
        hs.EndPlanning(); cs.EndPlanning(); pump();
        hs.ReportWatched();
        c.Dispose(); pump();
        Assert.False(hs.OpponentWatched);
        Assert.NotNull(fault);
    }

    [Fact]
    public void Sacrifice_drops_Osty_in_its_own_step()
    {
        var (p, end, _) = Play(new[] { Cards.Strike() }, new[] { new Play("Sacrifice", new KillOsty()) }, ostyHp: 7);
        Assert.Equal(0, Stage(p, Phase.SelfPower).Beats[^1].After[1].OstyHp);
        EndsOnTheTruth(p, end);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 25)]
    public void The_Gambit_drops_the_bar_on_the_hit_that_kills(bool lizardTail, int hp)
    {
        var (p, end, _) = Play(new[] { Cards.Strike() }, Array.Empty<Play>(), them: f =>
        {
            f.Set(Powers.TheGambit, 1);
            f.Set(Powers.BeatingRemnant, 1); // caps hits, not this
            if (lizardTail) f.Set(Powers.LizardTail, 1);
        });
        Assert.Equal(hp, Stage(p, Phase.Chain).Beats[^1].After[1].Hp);
        EndsOnTheTruth(p, end);
    }
}
