using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.Unit;

public class LizardTailHitTests
{
    [Fact] public void The_hit_Lizard_Tail_answers_still_counts_as_damage_done()
    {
        var d = NewDuel(80, 80);
        d.B().Set(Powers.LizardTail, 1);
        d.B().Hp = 10;
        d.A().Set(Powers.ReaperForm, 1);
        Resolve(d, L(Hit(30)), None);
        Assert.Equal(40, d.B().Hp);
        Assert.Equal(10, d.B().Doom);
    }

    [Fact] public void It_does_not_take_block_away_from_Fisticuffs()
    {
        var d = NewDuel(80, 80);
        d.B().Set(Powers.LizardTail, 1);
        d.B().Hp = 10;
        Resolve(d, L(new Play("Fisticuffs", new Damage(30, Then: DamageRider.Block))), None);
        Assert.Equal(30, d.A().Block);
    }
}
