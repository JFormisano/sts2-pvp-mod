using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

/// <summary>Independent tests for the Vicious / Defect orb power / orb relic change.</summary>
public class DuelCardReviewTests
{
    private static readonly CommandMapper Mapper = new();
    private static readonly Play[] Nothing = Array.Empty<Play>();

    [Theory]
    [InlineData("VICIOUS", "ViciousPower")]
    [InlineData("LOOP", "LoopPower")]
    [InlineData("STORM", "StormPower")]
    [InlineData("HAILSTORM", "HailstormPower")]
    [InlineData("THUNDER", "ThunderPower")]
    [InlineData("SPINNER", "SpinnerPower")]
    [InlineData("COOLANT", "CoolantPower")]
    [InlineData("LIGHTNING_ROD", "LightningRodPower")]
    [InlineData("CONSUMING_SHADOW", "ConsumingShadowPower")]
    [InlineData("TRASH_TO_TREASURE", "TrashToTreasurePower")]
    public void Playing_the_power_card_maps_without_a_warning(string card, string power)
    {
        var mapped = Mapper.Map(new CardInfo(card, card, new[] { new GameCommand(CommandKind.ApplyPower, 1, PowerId: power, Target: CommandTarget.Self) }));
        Assert.Empty(mapped.Warnings);
        Assert.IsType<NowEffect>(Assert.Single(mapped.Play.Effects));
    }

    // The game runs these relics itself; a duel-side trigger as well would count them twice.
    [Theory]
    [InlineData("EMOTION_CHIP")]
    [InlineData("INFUSED_CORE")]
    [InlineData("METRONOME")]
    public void Orb_relics_add_no_duel_side_plays(string relic)
    {
        for (int turn = 1; turn <= 8; turn++) Assert.Empty(RelicTriggers.For(new[] { relic }, turn));
        Assert.Empty(RelicTriggers.ForTurnEnd(new[] { relic }, 0));
    }

    [Fact]
    public void Emotion_chip_hears_of_thorns_damage_to_the_attacker()
    {
        var thorny = new Fighter(50); thorny.AddPower(Powers.Thorns, 3);
        var s = Orbs.Resolve(new Fighter(50), thorny, new[] { Cards.Strike() }, Nothing);
        Assert.Contains(s.LastResult!.Events, e => e.Player == 0 && e.Kind == EventKind.DamageToHp); // the thorns
        Assert.True(DuelSignals.LostHp(s.LastResult!, 0));
    }

    [Fact]
    public void Emotion_chip_ignores_a_hit_Osty_took()
    {
        var owner = new Fighter(50, 20); owner.AddPower(Powers.DieForYou, 1);
        var s = Orbs.Resolve(owner, new Fighter(50), Nothing, new[] { Cards.Strike() });
        Assert.False(DuelSignals.LostHp(s.LastResult!, 0));
    }

    // Coolant's block is recorded as a turn-start play: it has to be there before this turn's attacks.
    [Fact]
    public void Turn_start_block_protects_against_the_same_turns_attack()
    {
        var s = Orbs.Resolve(new Fighter(50), new Fighter(50), new[] { Orbs.TurnStart(Orbs.Block(6)) }, new[] { Cards.Strike() });
        Assert.Equal(50, s.State[0].Hp);
        Assert.False(DuelSignals.LostHp(s.LastResult!, 0));
    }

    // Card text: "if they lost HP during the previous turn". Poison ticks at the start of a turn are part of that turn.
    [Fact]
    public void Emotion_chip_hears_of_hp_lost_to_poison()
    {
        var poisoned = new Fighter(50); poisoned.AddPower(Powers.Poison, 5);
        var tick = new Duel(poisoned, new Fighter(50)).BeginTurn();
        Assert.True(DuelSignals.LostHp(tick, 0));
    }
}

public class DuelCardFollowUpTests
{
    private static readonly Play[] Nothing = Array.Empty<Play>();
    private static Play[] RedSkullThen(params Play[] cards) =>
        RelicTriggers.For(new[] { "RED_SKULL" }, 1).Concat(cards).ToArray();

    // The game relic is off in duels, so DuelCore alone has to give the Strength and take it away again.
    [Fact]
    public void A_heal_across_half_HP_removes_Red_Skulls_Strength_the_same_turn()
    {
        var hurt = new Fighter(80) { Hp = 40 };
        var s = Orbs.Resolve(hurt, new Fighter(80), RedSkullThen(new Play("Heal", new Heal(2)), Cards.Strike()), Nothing);
        Assert.Equal(80 - 6, s.State[1].Hp);
        Assert.Equal(0, s.State[0].Strength);
    }

    [Fact]
    public void Red_Skull_applies_once_HP_drops_to_half_and_never_stacks()
    {
        var s = Orbs.Resolve(new Fighter(80) { Hp = 42 }, new Fighter(80), RedSkullThen(Cards.Strike()), new[] { new Play("Hit", new Damage(2)) });
        Assert.Equal(74, s.State[1].Hp); // above half when the turn resolved
        s.Continue(); s.ConfirmHandoff();
        s.AddPlay(Cards.Strike()); s.EndPlanning(); s.ConfirmHandoff(); s.EndPlanning();
        Assert.Equal(74 - 9, s.State[1].Hp);
        Assert.Equal(0, s.State[0].Strength);
    }

    [Fact]
    public void A_Poison_tick_shows_in_the_turn_start_of_the_turn_it_happens_in()
    {
        var poisoned = new Fighter(50); poisoned.AddPower(Powers.Poison, 1);
        var s = new HotSeatSession(poisoned, new Fighter(50));
        Assert.Null(s.LastTurnStart);
        s.Start();
        Assert.True(DuelSignals.LostHp(s.LastTurnStart!, 0));
        Assert.False(DuelSignals.LostHp(s.LastTurnStart!, 1));
        s.EndPlanning(); s.ConfirmHandoff(); s.EndPlanning(); s.Continue();
        Assert.False(DuelSignals.LostHp(s.LastTurnStart!, 0)); // the Poison has run out
    }
}
