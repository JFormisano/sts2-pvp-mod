using GameAdapter.Tests.Support;
using Sts2Pvp.DuelCore;

namespace GameAdapter.Tests.Unit;

/// <summary>The adapter's translation of what a card does in the base game into DuelCore effects. Rules: build plan "Now or later".</summary>
public class CommandMappingTests
{
    readonly ICommandMapper map = AdapterBinding.CreateMapper();

    Play Mapped(string name, params GameCommand[] cmds)
    {
        return map.Map(name, cmds).Play;
    }

    [Fact]
    public void Attack_on_opponent_becomes_chain_damage()
    {
        var p = Mapped("Strike", new DamageCmd(CmdTarget.Opponent, 6));
        var d = Assert.IsType<Damage>(Assert.Single(p.Effects));
        Assert.Equal(6, d.Base); Assert.Equal(1, d.Hits); Assert.Equal(DamageTarget.Opponent, d.Target); Assert.False(d.Unblockable);
        Assert.Equal(Timing.Later, d.Timing); Assert.Equal(Phase.Chain, d.Phase);
    }

    [Fact]
    public void Multi_hit_keeps_hit_count()
    {
        var d = Assert.IsType<Damage>(Assert.Single(Mapped("Twin", new DamageCmd(CmdTarget.Opponent, 5, Hits: 2)).Effects));
        Assert.Equal(2, d.Hits);
    }

    [Fact]
    public void Bash_is_damage_then_vulnerable_in_that_order()
    {
        var p = Mapped("Bash", new DamageCmd(CmdTarget.Opponent, 8), new PowerCmd(CmdTarget.Opponent, "VulnerablePower", 2));
        Assert.IsType<Damage>(p.Effects[0]);
        var v = Assert.IsType<ApplyPower>(p.Effects[1]);
        Assert.Equal((PowerTarget.Opponent, Powers.Vulnerable, 2), (v.Target, v.Power, v.Amount));
        Assert.Equal(Phase.Chain, v.Phase);
    }

    [Fact]
    public void Block_is_a_queued_block_effect()
    {
        var e = Assert.IsType<GainBlock>(Assert.Single(Mapped("Defend", new BlockCmd(5)).Effects));
        Assert.Equal(5, e.Amount); Assert.Equal(Phase.Block, e.Phase); Assert.Equal(Timing.Later, e.Timing);
    }

    [Fact]
    public void Power_on_self_resolves_in_the_self_step()
    {
        var e = Assert.IsType<ApplyPower>(Assert.Single(Mapped("Inflame", new PowerCmd(CmdTarget.Self, "StrengthPower", 2)).Effects));
        Assert.Equal((PowerTarget.Self, Powers.Strength, 2), (e.Target, e.Power, e.Amount));
        Assert.Equal(Phase.SelfPower, e.Phase);
    }

    [Fact]
    public void Debuff_only_skill_joins_the_chain()
    {
        var e = Assert.IsType<ApplyPower>(Assert.Single(Mapped("Trip", new PowerCmd(CmdTarget.Opponent, "VulnerablePower", 2)).Effects));
        Assert.Equal(Phase.Chain, e.Phase);
    }

    [Fact]
    public void Self_unblockable_damage_is_hp_loss_in_the_self_step()
    {
        var e = Assert.IsType<LoseHp>(Assert.Single(Mapped("Hurt", new DamageCmd(CmdTarget.Self, 6, Unblockable: true)).Effects));
        Assert.Equal(6, e.Amount); Assert.Equal(Phase.SelfPower, e.Phase);
    }

    [Fact]
    public void Attack_on_osty_targets_osty_and_area_hits_both()
    {
        var o = Assert.IsType<Damage>(Assert.Single(Mapped("Poke", new DamageCmd(CmdTarget.OpponentOsty, 6)).Effects));
        Assert.Equal(DamageTarget.OpponentOsty, o.Target);
        var b = Assert.IsType<Damage>(Assert.Single(Mapped("Quake", new DamageCmd(CmdTarget.OpponentAndOsty, 5)).Effects));
        Assert.Equal(DamageTarget.Both, b.Target);
    }

    [Fact]
    public void Unblockable_attack_keeps_its_flag()
    {
        var d = Assert.IsType<Damage>(Assert.Single(Mapped("Pierce", new DamageCmd(CmdTarget.Opponent, 7, Unblockable: true)).Effects));
        Assert.True(d.Unblockable);
    }

    [Fact]
    public void Body_slam_reads_own_block_at_resolution_time()
    {
        var d = Assert.IsType<Damage>(Assert.Single(Mapped("Body Slam", new DamageCmd(CmdTarget.Opponent, 0, AmountIsOwnBlock: true)).Effects));
        Assert.Equal(DamageSource.OwnBlock, d.Source);
    }

    [Theory]
    [InlineData("StrengthPower", "Strength")] [InlineData("DexterityPower", "Dexterity")]
    [InlineData("VulnerablePower", "Vulnerable")] [InlineData("WeakPower", "Weak")] [InlineData("FrailPower", "Frail")]
    [InlineData("PoisonPower", "Poison")] [InlineData("DoomPower", "Doom")]
    public void Game_power_types_map_to_engine_power_names(string gameType, string engineName)
    {
        var e = Assert.IsType<ApplyPower>(Assert.Single(Mapped("X", new PowerCmd(CmdTarget.Opponent, gameType, 3)).Effects));
        Assert.Equal(engineName, e.Power);
    }

    [Fact]
    public void Draw_energy_and_discard_are_now_effects_the_engine_does_not_queue()
    {
        var p = Mapped("Offering", new DamageCmd(CmdTarget.Self, 6, Unblockable: true), new EnergyCmd(2), new DrawCmd(3), new DiscardCmd(1));
        var now = p.Effects.OfType<NowEffect>().ToList();
        Assert.Equal(3, now.Count);
        Assert.All(now, e => Assert.Equal(Timing.Now, e.Timing));
        Assert.Contains(now, e => e is { Kind: NowKind.GainEnergy, Amount: 2 });
        Assert.Contains(now, e => e is { Kind: NowKind.Draw, Amount: 3 });
        Assert.Contains(now, e => e is { Kind: NowKind.Discard, Amount: 1 });
        Assert.Single(p.Effects, e => e.Timing == Timing.Later); // only the HP loss waits
    }

    [Fact]
    public void Effects_keep_the_order_the_card_issued_them()
    {
        var p = Mapped("Combo", new BlockCmd(4), new DamageCmd(CmdTarget.Opponent, 3), new PowerCmd(CmdTarget.Opponent, "WeakPower", 1), new DamageCmd(CmdTarget.Opponent, 2));
        Assert.Equal(new[] { typeof(GainBlock), typeof(Damage), typeof(ApplyPower), typeof(Damage) }, p.Effects.Select(e => e.GetType()).ToArray());
    }

    [Fact]
    public void Play_keeps_the_card_name_for_logs_and_hashes()
        => Assert.Equal("Bash", Mapped("Bash", new DamageCmd(CmdTarget.Opponent, 8)).Label);

    [Fact]
    public void Summoning_osty_maps_to_summon_effect()
    {
        var e = Assert.IsType<SummonOsty>(Assert.Single(Mapped("Summon", new SummonOstyCmd(7)).Effects));
        Assert.Equal(7, e.Hp);
    }

    [Fact]
    public void An_unmodelled_power_is_dropped_with_a_warning_and_the_rest_of_the_card_is_kept()
    {
        var r = map.Map("Mystery", new GameCommand[] { new DamageCmd(CmdTarget.Opponent, 5), new PowerCmd(CmdTarget.Opponent, "PanachePower", 3) });
        Assert.IsType<Damage>(Assert.Single(r.Play.Effects));
        Assert.NotEmpty(r.Warnings);
    }

    [Fact]
    public void A_fully_modelled_card_has_no_warnings()
        => Assert.Empty(map.Map("Bash", new GameCommand[] { new DamageCmd(CmdTarget.Opponent, 8), new PowerCmd(CmdTarget.Opponent, "VulnerablePower", 2) }).Warnings);

    [Fact]
    public void Mapping_is_pure_same_input_same_output()
    {
        var cmds = new GameCommand[] { new DamageCmd(CmdTarget.Opponent, 8), new PowerCmd(CmdTarget.Opponent, "VulnerablePower", 2) };
        var a = map.Map("Bash", cmds).Play; var b = map.Map("Bash", cmds).Play;
        Assert.Equal(a.Effects, b.Effects);
    }
}
