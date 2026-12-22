using Sts2Pvp.DuelCore;
using Xunit;

namespace CardCoverage.Tests.Real;

/// <summary>Cards that give something equal to the damage they dealt, which is only known when the turn resolves.</summary>
public class DamageDealtCardTests : SessionPlays
{
    static Play[] P(string ids) => ids.Split(' ').Select(id => C(id)).ToArray();

    [Fact] public void Blight_Strike_applies_Doom_equal_to_the_damage_dealt()
    {
        var s = Start(); Turn(s, P("BLIGHT_STRIKE"), None);
        Assert.Equal((72, 8), (s.State[1].Hp, s.State[1].Doom));
    }

    [Fact] public void Blight_Strike_counts_Vulnerable_from_an_earlier_card()
    {
        var s = Start(); Turn(s, P("BASH BLIGHT_STRIKE"), None);
        Assert.Equal(12, s.State[1].Doom);
    }

    [Fact] public void Blight_Strike_counts_damage_the_opponent_blocked()
    {
        var s = Start(); Turn(s, P("BLIGHT_STRIKE"), P("DEFEND_IRONCLAD"));
        Assert.Equal((77, 8), (s.State[1].Hp, s.State[1].Doom));
    }

    [Fact] public void Blight_Strike_counts_damage_Osty_took()
    {
        var s = Start(); Turn(s, P("BLIGHT_STRIKE"), P("BODYGUARD"));
        Assert.Equal(8, s.State[1].Doom);
    }

    [Fact] public void Blight_Strike_can_Doom_the_opponent_to_death()
    {
        var s = Start(); s.State[1].Hp = 16; Turn(s, P("BLIGHT_STRIKE"), None);
        Assert.True(s.State[1].IsDead);
    }

    [Fact] public void Fisticuffs_blocks_the_opponents_attack_that_turn_on_either_side()
    {
        var s = Start(); Turn(s, P("FISTICUFFS"), P("FISTICUFFS"));
        Assert.Equal((80, 80), (s.State[0].Hp, s.State[1].Hp));
    }

    [Fact] public void Fisticuffs_block_is_there_for_Body_Slam()
    {
        var s = Start(); Turn(s, P("FISTICUFFS BODY_SLAM"), None);
        Assert.Equal(80 - 7 - 7, s.State[1].Hp);
    }

    [Fact] public void Two_Fisticuffs_block_twice()
    {
        var s = Start(); Turn(s, P("FISTICUFFS FISTICUFFS"), None);
        Assert.Equal(14, s.State[0].Block);
    }

    [Fact] public void Blight_Strike_does_not_count_overkill_and_Fisticuffs_does()
    {
        var s = Start(); s.State[1].Hp = 3; Turn(s, P("BLIGHT_STRIKE"), None);
        Assert.Equal(3, s.State[1].Doom);
        s = Start(); s.State[1].Hp = 3; Turn(s, P("FISTICUFFS"), None);
        Assert.Equal(7, s.State[0].Block);
    }

    [Fact] public void Damage_spilling_over_from_Osty_counts_once_for_Doom_and_twice_for_Fisticuffs()
    {
        var s = Start(); s.State[1].OstyHp = s.State[1].OstyMaxHp = 3; s.State[1].Set(Powers.DieForYou, 1);
        Turn(s, P("BLIGHT_STRIKE"), None);
        Assert.Equal((75, 8), (s.State[1].Hp, s.State[1].Doom));
        s = Start(); s.State[1].OstyHp = s.State[1].OstyMaxHp = 3; s.State[1].Set(Powers.DieForYou, 1);
        Turn(s, P("FISTICUFFS"), None);
        Assert.Equal(7 + 4, s.State[0].Block);
    }

    [Fact] public void A_replayed_Blight_Strike_pays_out_for_both_attacks()
    {
        var hit = new Sts2Pvp.GameAdapter.GameCommand(Sts2Pvp.GameAdapter.CommandKind.Damage, 8);
        var empty = new Sts2Pvp.GameAdapter.GameCommand(Sts2Pvp.GameAdapter.CommandKind.ApplyPower, 0, PowerId: "DOOM_POWER");
        var play = new Sts2Pvp.GameAdapter.CommandMapper().Map(new("BLIGHT_STRIKE", "Blight Strike", new[] { hit, empty, hit, empty })).Play;
        var s = Start(); Turn(s, new[] { play }, None);
        Assert.Equal(16, s.State[1].Doom);
    }

    [Fact] public void The_rider_survives_the_trip_to_the_opponent()
    {
        foreach (var id in new[] { "BLIGHT_STRIKE", "FISTICUFFS" })
        {
            var sent = Sts2Pvp.GameAdapter.PlayCodec.FromItem(Sts2Pvp.GameAdapter.PlayCodec.ToItem(C(id)));
            Assert.Equal(C(id).Effects, sent.Effects);
        }
    }
}
