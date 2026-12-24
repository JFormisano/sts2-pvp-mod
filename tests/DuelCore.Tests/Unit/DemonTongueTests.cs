using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.Unit;

public class DemonTongueTests
{
    [Fact] public void Heals_only_the_first_loss_of_a_turn_when_it_came_at_the_turn_start()
    {
        var d = NewDuel(begin: false);
        d.A().Set(Powers.DemonTongue, 1);
        d.A().Set(Powers.CrimsonMantle, 3);
        d.A().Hp = 40;
        d.BeginTurn();                       // loses 1, healed back
        Assert.Equal(40, d.A().Hp);
        Resolve(d, L(Offering), None);       // same turn: not healed again
        Assert.Equal(34, d.A().Hp);
    }

    [Fact] public void Heals_again_on_the_next_turn()
    {
        var d = NewDuel();
        d.A().Set(Powers.DemonTongue, 1);
        d.A().Hp = 40;
        Turn(d, L(Offering), None);
        Resolve(d, L(Offering), None);
        Assert.Equal(40, d.A().Hp);
    }

    [Fact] public void The_preview_knows_the_heal_was_already_used()
    {
        var d = NewDuel(begin: false);
        d.A().Set(Powers.DemonTongue, 1);
        d.A().Set(Powers.CrimsonMantle, 3);
        d.A().Hp = 40;
        d.BeginTurn();
        var preview = new OpponentPreview(d.State, 0);
        preview.Add(Offering);
        Assert.Equal(34, preview.Self.Hp);
    }
}
