using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

/// <summary>What the game is told about lost HP, so Tear Asunder, Spite and Centennial Puzzle see it (bug 50).</summary>
public class HpLossTests
{
    private static Duel NewDuel(Fighter? me = null, Fighter? foe = null) => new(me ?? new Fighter(80), foe ?? new Fighter(80));
    private static Play Hit(int damage, int hits = 1) => new("hit", new Damage(damage, hits));
    private static Play Bleed(int amount) => new("bleed", new LoseHp(amount));

    private static int Preview(Duel duel, params Play[] plays)
    {
        var preview = new OpponentPreview(duel.State, 0, duel.Rules);
        foreach (var play in plays) preview.Add(play);
        return preview.SelfHpLosses;
    }

    [Fact]
    public void Each_self_loss_is_told_as_it_is_played_and_not_again_at_resolution()
    {
        var duel = NewDuel();
        var tracker = new HpLossTracker();
        Assert.Equal(0, tracker.TurnStart(duel.BeginTurn(), 0));
        Assert.Equal(1, tracker.Planned(Preview(duel, Bleed(3))));
        Assert.Equal(0, tracker.Planned(Preview(duel, Bleed(3), Hit(5))));
        Assert.Equal(1, tracker.Planned(Preview(duel, Bleed(3), Hit(5), Bleed(1))));
        var result = duel.ResolveTurn(new[] { Bleed(3), Hit(5), Bleed(1) }, new[] { Hit(4, hits: 3) });
        Assert.Equal(3, tracker.Resolved(result, 0)); // only the opponent's three hits are new
    }

    [Fact]
    public void Blocked_hits_are_not_losses()
    {
        var duel = NewDuel();
        duel.BeginTurn();
        var result = duel.ResolveTurn(new[] { new Play("defend", new GainBlock(5)) }, new[] { Hit(3, hits: 2) });
        Assert.Equal(1, new HpLossTracker().Resolved(result, 0)); // 3 blocked, then 1 of the second gets through
    }

    [Fact]
    public void The_opponents_thorns_are_seen_while_planning()
    {
        var foe = new Fighter(80);
        foe.Set(Powers.Thorns, 2);
        var duel = NewDuel(foe: foe);
        duel.BeginTurn();
        Assert.Equal(2, Preview(duel, Hit(5, hits: 2)));
    }

    [Fact]
    public void A_poison_tick_counts_once_however_often_the_turn_start_is_seen()
    {
        var me = new Fighter(80);
        me.Set(Powers.Poison, 4);
        var duel = NewDuel(me: me);
        var start = duel.BeginTurn();
        var tracker = new HpLossTracker();
        Assert.Equal(1, tracker.TurnStart(start, 0));
        Assert.Equal(0, tracker.TurnStart(start, 0));
        Assert.Equal(0, Preview(duel)); // the tick is not part of the plays
    }

    [Fact]
    public void A_new_turn_forgets_what_was_planned()
    {
        var duel = NewDuel();
        var tracker = new HpLossTracker();
        tracker.Planned(2);
        tracker.TurnStart(duel.BeginTurn(), 0);
        Assert.Equal(1, tracker.Planned(1));
    }
}
