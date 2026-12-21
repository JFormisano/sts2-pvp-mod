using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter.Coverage;
using Xunit;

namespace CardCoverage.Tests.Real;

/// <summary>Osty summon rows, by real id. Base game: Summon X on a living Osty raises his Max HP by X.</summary>
public class OstyRowTests
{
    static Play P(string id, EntryKind k = EntryKind.Card) => CoverageCatalog.Mapped(CoverageCatalog.Find(k, id)!).Play;

    [Theory]
    [InlineData("BODYGUARD", 5)]
    [InlineData("AFTERLIFE", 6)]
    [InlineData("PULL_AGGRO", 4)]
    [InlineData("REANIMATE", 20)]
    public void Summon_row_gives_Osty_its_amount(string id, int hp)
    {
        var d = new Duel(new Fighter(80), new Fighter(80)); d.BeginTurn();
        d.ResolveTurn(new[] { P(id) }, new Play[0]);
        Assert.Equal(hp, d.State[0].OstyHp);
    }

    [Fact] public void Summoning_again_while_Osty_lives_adds_HP()
    {
        var d = new Duel(new Fighter(80), new Fighter(80)); d.BeginTurn();
        d.ResolveTurn(new[] { P("BODYGUARD"), P("BODYGUARD") }, new Play[0]);
        Assert.Equal(10, d.State[0].OstyHp);
    }

    [Fact] public void Spur_heals_Osty_and_not_the_player()
    {
        var d = new Duel(new Fighter(80), new Fighter(80)); d.BeginTurn();
        d.State[0].Hp = 70;
        d.ResolveTurn(new[] { P("SPUR") }, new Play[0]);
        Assert.Equal(70, d.State[0].Hp);
    }

    [Fact] public void Spur_adds_max_hp_then_heals_a_damaged_Osty_and_survives_clone_and_codec()
    {
        var d = new Duel(new Fighter(80), new Fighter(80)); d.BeginTurn();
        d.ResolveTurn(new[] { P("BODYGUARD") }, new[] { P("NEUTRALIZE") });
        Assert.Equal(2, d.State[0].OstyHp);
        d.BeginTurn();
        var spur = Sts2Pvp.GameAdapter.PlayCodec.FromItem(Sts2Pvp.GameAdapter.PlayCodec.ToItem(P("SPUR")));
        Assert.Equal(P("SPUR").Effects, spur.Effects);
        d.ResolveTurn(new[] { spur }, new Play[0]);
        Assert.Equal(8, d.State[0].OstyHp);
        Assert.Equal(8, d.State[0].OstyMaxHp);
        Assert.Equal(8, d.State[0].Clone().OstyMaxHp);
        Assert.Equal(80, d.State[0].Hp);
    }

    [Fact] public void Summon_after_Osty_dies_starts_from_the_new_amount()
    {
        var d = new Duel(new Fighter(80), new Fighter(80)); d.BeginTurn();
        d.ResolveTurn(new[] { P("BODYGUARD") }, new[] { P("STRIKE_IRONCLAD") });
        d.BeginTurn(); d.ResolveTurn(new[] { P("AFTERLIFE") }, new Play[0]);
        Assert.Equal(6, d.State[0].OstyHp); Assert.Equal(6, d.State[0].OstyMaxHp);
    }
}
