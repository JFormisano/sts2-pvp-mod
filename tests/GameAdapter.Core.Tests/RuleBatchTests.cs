using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;
using Xunit;

namespace GameAdapter.Core.Tests;

public class RuleBatchTests
{
    static Duel New() { var d = new Duel(new Fighter(80), new Fighter(80)); d.BeginTurn(); return d; }
    static Play Self(string p, int n) => new(p, new ApplyPower(PowerTarget.Self, p, n));
    static Play Foe(string p, int n) => new(p, new ApplyPower(PowerTarget.Opponent, p, n));
    static readonly Play[] None = Array.Empty<Play>();

    [Fact] public void Turn_start_powers_fire_next_turn()
    {
        var d = New(); d.ResolveTurn(new[] { Self(Powers.Countdown, 6), Self(Powers.PrepTime, 4), Self(Powers.RollingBoulder, 5), Self(Powers.CrimsonMantle, 7) }, None);
        d.BeginTurn();
        Assert.Equal(6, d.State[1].Doom); Assert.Equal(4, d.State[0].Get(Powers.Vigor)); Assert.Equal(75, d.State[1].Hp);
        Assert.Equal(10, d.State[0].Get(Powers.RollingBoulder)); Assert.Equal(79, d.State[0].Hp); Assert.Equal(7, d.State[0].Block);
    }

    [Fact] public void Damage_modifiers()
    {
        var d = New(); d.ResolveTurn(new[] { Self(Powers.Cruelty, 25), Foe(Powers.Vulnerable, 1), new Play("hit", new Damage(8)) }, None);
        Assert.Equal(80 - 14, d.State[1].Hp);   // 8 x 1.75
        d = New(); d.ResolveTurn(new[] { Self(Powers.Gigantification, 1), Cards.Strike(), Cards.Strike() }, None);
        Assert.Equal(80 - 18 - 6, d.State[1].Hp);
    }

    [Fact] public void Strangle_bites_on_later_cards_only_and_ends_with_the_turn()
    {
        var d = New(); d.ResolveTurn(new[] { Foe(Powers.Strangle, 2), Cards.Strike(), Cards.Defend() }, None);
        Assert.Equal(80 - 2 - 6 - 2, d.State[1].Hp); Assert.Equal(0, d.State[1].Get(Powers.Strangle));
    }

    [Fact] public void Orichalcum_only_without_block_and_Parrying_Shield_only_with_ten()
    {
        var d = New(); d.ResolveTurn(RelicTriggers.For(new[] { "ORICHALCUM" }, 1), None); Assert.Equal(6, d.State[0].Block);
        d = New(); d.ResolveTurn(RelicTriggers.For(new[] { "ORICHALCUM" }, 1).Append(Cards.Defend()).ToArray(), None); Assert.Equal(5, d.State[0].Block);
        d = New(); d.ResolveTurn(RelicTriggers.For(new[] { "PARRYING_SHIELD" }, 1).Append(Cards.Defend()).Append(Cards.Defend()).ToArray(), None);
        Assert.Equal(74, d.State[1].Hp);
    }

    [Fact] public void Every_relic_trigger_survives_the_codec()
    {
        foreach (var e in CoverageCatalog.Of(EntryKind.Relic).Where(e => RelicTriggers.Covers(e.Id)))
            for (int turn = 1; turn <= 7; turn++)
                foreach (var play in RelicTriggers.For(new[] { e.Id }, turn))
                {
                    var back = PlayCodec.FromItem(PlayCodec.ToItem(play));
                    Assert.Equal(play.Effects, back.Effects); Assert.Equal((play.TurnStart, play.TurnEnd), (back.TurnStart, back.TurnEnd));
                }
    }

    [Fact] public void Only_listed_items_are_banned_and_multiplayer_cards_never_matter()
    {
        Assert.Equal(Disposition.ProposedBan, CoverageCatalog.Find(EntryKind.Relic, "LIZARD_TAIL")!.Disposition);
        Assert.Equal(Disposition.NoDuelEffect, CoverageCatalog.Find(EntryKind.Card, "TANK")!.Disposition);
    }
}

public class IntangibleAndSignTests
{
    [Fact] public void Intangible_caps_sudden_death_hp_loss()
    {
        var d = new Duel(new Fighter(80), new Fighter(80)); d.State.Turn = 14; d.BeginTurn();
        d.ResolveTurn(new[] { new Play("a", new ApplyPower(PowerTarget.Self, Powers.Intangible, 1)) }, Array.Empty<Play>());
        Assert.Equal(79, d.State[0].Hp); Assert.Equal(75, d.State[1].Hp);
    }

    [Fact] public void Friendship_costs_two_Strength()
    {
        var d = new Duel(new Fighter(80), new Fighter(80)); d.BeginTurn();
        d.ResolveTurn(new[] { CoverageCatalog.Mapped(CoverageCatalog.Find(EntryKind.Card, "FRIENDSHIP")!).Play }, Array.Empty<Play>());
        Assert.Equal(-2, d.State[0].Strength);
    }
}

public class OstyOverkillTests
{
    static Duel With5HpOsty(Play[]? attack) { var d = new Duel(new Fighter(80), new Fighter(80)); d.BeginTurn(); return d; }

    [Theory]
    [InlineData(DamageTarget.Opponent, 0, 73)]
    [InlineData(DamageTarget.OpponentOsty, 0, 80)]
    public void Twelve_damage_on_a_5_hp_Osty(DamageTarget target, int ostyLeft, int hpLeft)
    {
        var d = With5HpOsty(null);
        d.ResolveTurn(new[] { new Play("s", new SummonOsty(5)) }, new[] { new Play("hit", new Damage(12, Target: target)) });
        Assert.Equal(ostyLeft, d.State[0].OstyHp); Assert.Equal(hpLeft, d.State[0].Hp);
    }

    [Fact] public void Owner_block_is_spent_before_a_direct_Osty_hit()
    {
        var d = With5HpOsty(null);
        d.ResolveTurn(new[] { new Play("s", new SummonOsty(5)), Cards.Defend() }, new[] { new Play("hit", new Damage(7, Target: DamageTarget.OpponentOsty)) });
        Assert.Equal(3, d.State[0].OstyHp); Assert.Equal(0, d.State[0].Block);
    }
}
