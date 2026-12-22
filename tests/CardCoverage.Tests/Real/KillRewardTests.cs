using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Xunit;

namespace CardCoverage.Tests.Real;

/// <summary>Feed, Hand of Greed and The Hunt pay out only when their own hit is the one that kills.</summary>
public class KillRewardTests : SessionPlays
{
    static Play[] P(string ids) => ids.Split(' ').Select(id => C(id)).ToArray();

    static (KillReward, int)[] Turn1(int hp, string mine, string? theirs = null)
    {
        var s = Start(); s.State[1].Hp = hp; Turn(s, P(mine), theirs == null ? None : P(theirs));
        return DuelSignals.KillRewards(s.LastResult!, 0).ToArray();
    }

    [Theory]
    [InlineData("FEED", KillReward.MaxHp, 3)]
    [InlineData("HAND_OF_GREED", KillReward.Gold, 20)]
    [InlineData("THE_HUNT", KillReward.CardReward, 1)]
    public void A_killing_hit_pays(string card, KillReward kind, int amount) =>
        Assert.Equal(new[] { (kind, amount) }, Turn1(5, card));

    [Theory] [InlineData("FEED")] [InlineData("HAND_OF_GREED")] [InlineData("THE_HUNT")]
    public void A_hit_that_does_not_kill_pays_nothing(string card) => Assert.Empty(Turn1(80, card));

    [Fact] public void Nothing_when_an_earlier_card_made_the_kill() => Assert.Empty(Turn1(5, "STRIKE_IRONCLAD FEED"));

    [Fact] public void The_card_that_finishes_them_off_pays() =>
        Assert.Equal(new[] { (KillReward.MaxHp, 3) }, Turn1(10, "STRIKE_IRONCLAD FEED"));

    [Fact] public void A_blocked_hit_pays_nothing() => Assert.Empty(Turn1(10, "FEED", "DEFEND_IRONCLAD"));

    [Fact] public void Both_players_are_paid_when_they_kill_each_other()
    {
        var s = Start(); s.State[0].Hp = 5; s.State[1].Hp = 5; Turn(s, P("FEED"), P("HAND_OF_GREED"));
        Assert.Equal(DuelOutcome.Draw, s.State.Outcome);
        Assert.Equal(new[] { (KillReward.MaxHp, 3) }, DuelSignals.KillRewards(s.LastResult!, 0));
        Assert.Equal(new[] { (KillReward.Gold, 20) }, DuelSignals.KillRewards(s.LastResult!, 1));
    }

    [Fact] public void Feeds_max_HP_counts_in_the_duel_at_once()
    {
        var s = Start(); s.State[1].Hp = 5; Turn(s, P("FEED"), None);
        Assert.Equal(83, s.State[0].MaxHp);
        Assert.Equal(80, s.State[1].MaxHp);
    }

    [Fact] public void A_Lizard_Tail_revive_is_not_a_kill()
    {
        var s = Start(); s.State[1].Set(Powers.LizardTail, 1); s.State[1].Hp = 5; Turn(s, P("FEED"), None);
        Assert.Empty(DuelSignals.KillRewards(s.LastResult!, 0));
        Assert.Equal(80, s.State[0].MaxHp);
    }

    [Fact] public void The_upgraded_amount_travels_to_the_other_side()
    {
        var mapped = new CommandMapper().Map(new CardInfo("FEED", "Feed+", new[] { new GameCommand(CommandKind.Damage, 12) }, KillAmount: 4));
        var back = PlayCodec.FromItem(PlayCodec.ToItem(mapped.Play));
        var hit = Assert.IsType<Damage>(back.Effects.Single());
        Assert.Equal((KillReward.MaxHp, 4), (hit.OnKill, hit.OnKillAmount));
    }

    [Fact] public void The_Hunts_power_raises_no_warning()
    {
        var mapped = new CommandMapper().Map(new CardInfo("THE_HUNT", "The Hunt", new[]
        {
            new GameCommand(CommandKind.Damage, 10),
            new GameCommand(CommandKind.ApplyPower, 1, Target: CommandTarget.Self, PowerId: "TheHuntPower"),
        }));
        Assert.Empty(mapped.Warnings);
    }
}
