using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

/// <summary>More stacks of a power that is already there. The game-side hook is not testable here; its rule and the result are.</summary>
public class StackedPowerTests
{
    private static readonly CommandMapper Mapper = new();

    private static Play Bash() => Mapper.Map(new CardInfo("BASH", "Bash", new[]
    {
        new GameCommand(CommandKind.Damage, 8),
        new GameCommand(CommandKind.ApplyPower, 2, PowerId: "VULNERABLE_POWER"),
    })).Play;

    private static Play Inflame() => Mapper.Map(new CardInfo("INFLAME", "Inflame", new[]
    {
        new GameCommand(CommandKind.ApplyPower, 2, PowerId: "STRENGTH_POWER", Target: CommandTarget.Self),
    })).Play;

    [Theory]
    [InlineData("VULNERABLE_POWER", 2, true, true)]
    [InlineData("STRENGTH_POWER", 2, true, true)]
    [InlineData("STRENGTH_POWER", -2, true, true)]
    [InlineData("VULNERABLE_POWER", -1, false, false)] // ticking down
    [InlineData("POISON_POWER", -1, false, false)]
    [InlineData("VIGOR_POWER", -8, false, false)] // used up by an attack
    [InlineData("LOOP_POWER", 1, true, false)] // the game runs it
    public void Only_stacks_from_a_source_on_a_modelled_power_are_recorded(string id, int offset, bool hasSource, bool recorded) =>
        Assert.Equal(recorded, CommandFilters.IsAddedStack(Mapper, id, offset, hasSource));

    [Fact]
    public void A_second_bash_in_a_later_turn_adds_to_the_vulnerable()
    {
        var s = Orbs.Resolve(new Fighter(80), new Fighter(80), new[] { Bash() }, Array.Empty<Play>());
        s.Continue(); s.ConfirmHandoff();
        int left = s.State[1].Vulnerable;
        s.AddPlay(Bash()); s.EndPlanning(); s.ConfirmHandoff(); s.EndPlanning();
        Assert.Equal(left + 2 - 1, s.State[1].Vulnerable); // +2, then the end-of-turn countdown
        Assert.Equal(80 - 8 - 12, s.State[1].Hp);
    }

    [Fact]
    public void Two_bashes_in_one_turn_stack()
    {
        var s = Orbs.Resolve(new Fighter(80), new Fighter(80), new[] { Bash(), Bash() }, Array.Empty<Play>());
        Assert.Equal(80 - 8 - 12, s.State[1].Hp);
        Assert.True(s.State[1].Vulnerable >= 3);
    }

    [Fact]
    public void Two_inflames_in_one_turn_stack()
    {
        var s = Orbs.Resolve(new Fighter(80), new Fighter(80), new[] { Inflame(), Inflame(), Cards.Strike() }, Array.Empty<Play>());
        Assert.Equal(4, s.State[0].Strength);
        Assert.Equal(80 - 10, s.State[1].Hp);
    }

    [Fact]
    public void A_second_inflame_in_a_later_turn_adds_to_the_strength()
    {
        var s = Orbs.Resolve(new Fighter(80), new Fighter(80), new[] { Inflame() }, Array.Empty<Play>());
        s.Continue(); s.ConfirmHandoff();
        s.AddPlay(Inflame()); s.EndPlanning(); s.ConfirmHandoff(); s.EndPlanning();
        Assert.Equal(4, s.State[0].Strength);
    }
}

public class ScriptedAutoplayTests
{
    [Fact]
    public void Every_scripted_card_and_relic_exists_in_the_game_data()
    {
        var ids = Coverage.CoverageCatalog.All.Select(e => e.Id).ToHashSet();
        foreach (var sc in AutoplayScripts.All.Where(s => s.Script != null))
        {
            Assert.NotNull(sc.Verify);
            var used = sc.Script!.SelectMany(t => t.Give.Concat(t.Play).Concat(t.TopOfDraw).Concat(t.GivePotions)).Select(id => id.TrimEnd('+')).Concat(sc.StartRelics).Concat(sc.RemoveRelics).Concat(sc.StartPotions);
            Assert.All(used, id => Assert.Contains(id, ids));
        }
    }
}

public class AimAtOstyScenarioTests
{
    private static RunRecord Run(DamageTarget aim)
    {
        var duel = new Duel(new Fighter(200), new Fighter(200, 10));
        duel.BeginTurn();
        Play Strike() => new("Strike", new Damage(6, Target: aim));
        var record = new RunRecord();
        record.Turn(1).Plays.AddRange(new[] { Strike(), Strike() });
        duel.ResolveTurn(record.Turn(1).Plays, new[] { Cards.Strike(), Cards.Defend() });
        record.Turn(1).After = duel.State;
        return record;
    }

    [Fact]
    public void Passes_when_both_strikes_hit_Osty() => Assert.Null(AutoplayChecks.AimOsty(Run(DamageTarget.OpponentOsty)));

    [Fact]
    public void Fails_when_the_strikes_went_at_the_player() => Assert.NotNull(AutoplayChecks.AimOsty(Run(DamageTarget.Opponent)));
}
