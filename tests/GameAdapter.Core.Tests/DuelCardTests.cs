using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

public class DuelCardTests
{
    [Theory]
    [InlineData("VICIOUS_POWER")]
    [InlineData("LOOP_POWER")]
    [InlineData("STORM_POWER")]
    [InlineData("HAILSTORM_POWER")]
    [InlineData("THUNDER_POWER")]
    [InlineData("SPINNER_POWER")]
    [InlineData("COOLANT_POWER")]
    [InlineData("LIGHTNING_ROD_POWER")]
    [InlineData("CONSUMING_SHADOW_POWER")]
    [InlineData("TRASH_TO_TREASURE_POWER")]
    public void The_game_runs_these_powers_itself(string id) => Assert.True(CommandMapper.IsPassThroughPower(id));

    [Fact]
    public void Emotion_chip_hears_of_hp_lost_to_an_attack_only_by_the_one_hit()
    {
        var s = Orbs.Resolve(new Fighter(50), new Fighter(50), Array.Empty<Play>(), new[] { Cards.Strike() });
        Assert.True(DuelSignals.LostHp(s.LastResult!, 0));
        Assert.False(DuelSignals.LostHp(s.LastResult!, 1));
    }

    [Fact]
    public void Emotion_chip_ignores_a_fully_blocked_hit()
    {
        var s = Orbs.Resolve(new Fighter(50), new Fighter(50), new[] { Orbs.TurnEnd(Orbs.Block(20)) }, new[] { Cards.Strike() });
        Assert.False(DuelSignals.LostHp(s.LastResult!, 0));
    }

    [Fact]
    public void Emotion_chip_hears_of_hp_the_player_spent()
    {
        var s = Orbs.Resolve(new Fighter(50), new Fighter(50), new[] { new Play("Offering", new LoseHp(6)) }, Array.Empty<Play>());
        Assert.True(DuelSignals.LostHp(s.LastResult!, 0));
    }
}
