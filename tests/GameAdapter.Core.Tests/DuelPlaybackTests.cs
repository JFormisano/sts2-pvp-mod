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
}
