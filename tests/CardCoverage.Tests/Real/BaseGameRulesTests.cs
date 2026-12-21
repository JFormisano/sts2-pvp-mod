using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;
using Xunit;

namespace CardCoverage.Tests.Real;

/// <summary>Agreed rules (Jacob 2026-12-21): copy the base game; change timing only where simultaneous turns force it.
/// Intangible, Vigor and Accelerant behaviour is as read from the v0.111.1 game. Sudden death doubles CARD damage only.</summary>
public class BaseGameRulesTests
{
    static Play C(string id, EntryKind k = EntryKind.Card) => CoverageCatalog.Mapped(CoverageCatalog.Find(k, id)!).Play;
    static Play Potion(string id) => C(id, EntryKind.Potion);
    static Play Strike => C("STRIKE_IRONCLAD");
    static Play Defend => C("DEFEND_IRONCLAD");
    static Play[] None => new Play[0];
    static Play Orb(int damage = 0, int block = 0) => new CommandMapper().Map(new CardInfo("ORB", "orb",
        new[]
        {
            damage > 0 ? new GameCommand(CommandKind.Damage, damage, Unpowered: true) : null,
            block > 0 ? new GameCommand(CommandKind.GainBlock, block, Target: CommandTarget.Self, Unpowered: true) : null,
        }.OfType<GameCommand>().ToList(), TurnEnd: true)).Play;

    static Duel New(int turn = 1)
    {
        var d = new Duel(new Fighter(80), new Fighter(80)); d.State.Turn = turn - 1; d.BeginTurn(); return d;
    }

    // ---- Intangible: cuts an attack to 1 before block, and all other HP loss to 1; not Doom (checked in game code)
    static Play AtOsty(int n) => new CommandMapper().Map(new CardInfo("OSTYHIT", "osty hit",
        new[] { new GameCommand(CommandKind.Damage, n, Target: CommandTarget.OpponentOsty) })).Play;

    [Fact] public void Intangible_cuts_the_attack_before_block()
    {
        var d = New(); d.ResolveTurn(new[] { C("APPARITION"), Defend }, new[] { Strike });
        Assert.Equal(80, d.State[0].Hp); Assert.Equal(4, d.State[0].Block);
    }
    [Fact] public void Redirected_attack_is_cut_to_1_before_Osty_takes_it()
    {
        var d = New(); d.ResolveTurn(new[] { C("BODYGUARD"), C("APPARITION") }, new[] { Strike });
        Assert.Equal(4, d.State[0].OstyHp); Assert.Equal(80, d.State[0].Hp);
    }
    [Fact] public void Attack_aimed_at_Osty_is_not_capped_by_the_owners_Intangible()
    {
        var d = New(); d.ResolveTurn(new[] { C("BODYGUARD"), C("APPARITION") }, new[] { AtOsty(6) });
        Assert.False(d.State[0].OstyAlive); Assert.Equal(80, d.State[0].Hp);
    }
    [Fact] public void Attack_aimed_at_Osty_is_absorbed_by_the_owners_block_first()
    {
        var d = New(); d.ResolveTurn(new[] { C("BODYGUARD"), Defend }, new[] { AtOsty(6) });
        Assert.Equal(4, d.State[0].OstyHp); Assert.Equal(0, d.State[0].Block);
    }
    [Fact] public void Intangible_caps_self_HP_loss()
    {
        var d = New(); d.ResolveTurn(new[] { C("APPARITION"), C("OFFERING") }, None);
        Assert.Equal(79, d.State[0].Hp);
    }
    [Fact] public void Intangible_caps_Poison_ticks()
    {
        var d = New(); d.ResolveTurn(new[] { C("WRAITH_FORM") }, new[] { C("DEADLY_POISON") }); d.BeginTurn();
        Assert.Equal(79, d.State[0].Hp); Assert.Equal(4, d.State[0].Poison);
    }
    [Fact] public void Intangible_caps_sudden_death_HP_loss()
    {
        var d = New(15); d.ResolveTurn(new[] { C("APPARITION") }, None);
        Assert.Equal(79, d.State[0].Hp); Assert.Equal(75, d.State[1].Hp);
    }
    [Fact] public void Intangible_does_not_stop_Doom()
    {
        var d = New(); d.State[0].Hp = 10; d.State[0].Set(Powers.Doom, 10);
        Assert.Equal(DuelOutcome.Player1Wins, d.ResolveTurn(new[] { C("APPARITION") }, None).Outcome);
    }

    // ---- excess damage past Osty (checked in game code)
    [Fact] public void Excess_from_a_redirected_attack_hits_the_owner()
    {
        var d = New(); d.ResolveTurn(new[] { C("BODYGUARD") }, new[] { C("STRIKE_IRONCLAD"), Strike });
        Assert.False(d.State[0].OstyAlive); Assert.Equal(73, d.State[0].Hp);   // 12 damage against 5 HP costs 7
    }
    [Fact] public void Excess_from_one_big_redirected_hit_hits_the_owner()
    {
        var d = New(); d.ResolveTurn(new[] { C("BODYGUARD") }, new[] { C("BASH") });
        Assert.Equal(77, d.State[0].Hp);
    }
    [Fact] public void Block_is_spent_once_before_the_redirect()
    {
        var d = New(); d.ResolveTurn(new[] { C("BODYGUARD"), Defend }, new[] { C("BASH"), Strike });
        // Bash 8: block takes 5, Osty takes 3 (2 left). Bash's Vulnerable makes Strike 9: Osty takes 2, the owner 7.
        Assert.Equal(73, d.State[0].Hp);
    }
    [Fact] public void Excess_from_an_attack_aimed_at_Osty_is_dropped()
    {
        var d = New(); d.ResolveTurn(new[] { C("BODYGUARD") }, new[] { AtOsty(12) });
        Assert.False(d.State[0].OstyAlive); Assert.Equal(80, d.State[0].Hp);
    }

    // ---- Vigor: every hit of the next powered card attack
    [Fact] public void Potion_damage_neither_uses_nor_spends_Vigor()
    {
        var d = New(); d.ResolveTurn(new[] { C("PATTER"), Potion("FIRE_POTION"), C("TWIN_STRIKE") }, None);
        Assert.Equal(80 - 20 - 14, d.State[1].Hp);
    }
    [Fact] public void Vigor_waits_through_a_turn_without_attacks()
    {
        var d = New(); d.ResolveTurn(new[] { C("PATTER") }, None); d.BeginTurn();
        d.ResolveTurn(new[] { Strike, Strike }, None);
        Assert.Equal(80 - 8 - 6, d.State[1].Hp);
    }

    // ---- Accelerant: opposing Poison ticks 1 + Accelerant times, never more than its amount
    [Theory]
    [InlineData(5, 0, 5, 4)]
    [InlineData(5, 1, 9, 3)]
    [InlineData(5, 2, 12, 2)]
    [InlineData(1, 2, 1, 0)]
    public void Accelerant_adds_Poison_ticks(int poison, int accelerant, int lost, int left)
    {
        var d = New(); d.State[1].Set(Powers.Poison, poison); d.State[0].Set(Powers.Accelerant, accelerant);
        d.ResolveTurn(None, None); d.BeginTurn();
        Assert.Equal(80 - lost, d.State[1].Hp); Assert.Equal(left, d.State[1].Poison);
    }
    [Fact] public void Accelerant_card_applies_it_to_its_owner()
    {
        var d = New(); d.ResolveTurn(new[] { C("ACCELERANT") }, None);
        Assert.Equal(1, d.State[0].Get(Powers.Accelerant));
    }

    // ---- Potions are unpowered
    [Fact] public void Potion_damage_ignores_Strength_Weak_and_Vulnerable()
    {
        var d = New(); d.State[0].Set(Powers.Strength, 5); d.State[0].Set(Powers.Weak, 1); d.State[1].Set(Powers.Vulnerable, 1);
        d.ResolveTurn(new[] { Potion("FIRE_POTION") }, None);
        Assert.Equal(60, d.State[1].Hp);
    }
    [Fact] public void Potion_block_ignores_Dexterity_and_Frail()
    {
        var d = New(); d.State[0].Set(Powers.Dexterity, 3); d.State[0].Set(Powers.Frail, 1);
        d.ResolveTurn(new[] { Potion("BLOCK_POTION") }, None);
        Assert.Equal(12, d.State[0].Block);
    }

    // ---- Osty soaks only card damage
    [Fact] public void Osty_does_not_soak_potion_relic_or_orb_damage()
    {
        foreach (var hit in new[] { Potion("FIRE_POTION"), RelicTriggers.For(new[] { "MERCURY_HOURGLASS" }, 1)[0], Orb(damage: 3) })
        {
            var d = New(); d.ResolveTurn(new[] { C("BODYGUARD") }, new[] { hit });
            Assert.Equal(5, d.State[0].OstyHp); Assert.True(d.State[0].Hp < 80, hit.Label);
        }
    }

    // ---- sudden death doubles card damage only
    [Fact] public void Sudden_death_doubles_card_damage()
    {
        var d = New(16); d.ResolveTurn(new[] { Strike }, None);
        Assert.Equal(68, d.State[1].Hp);
    }
    [Fact] public void Sudden_death_does_not_double_potion_damage()
    {
        var d = New(16); d.ResolveTurn(new[] { Potion("FIRE_POTION") }, None);
        Assert.Equal(60, d.State[1].Hp);
    }
    [Fact] public void Sudden_death_does_not_double_relic_damage()
    {
        var d = New(16); d.ResolveTurn(RelicTriggers.For(new[] { "MERCURY_HOURGLASS" }, 16), None);
        Assert.Equal(77, d.State[1].Hp);
    }
    [Fact] public void Sudden_death_does_not_double_orb_damage()
    {
        var d = New(16); d.ResolveTurn(new[] { Orb(damage: 3) }, None);
        Assert.Equal(77, d.State[1].Hp);
    }

    // ---- orbs: end-of-turn passives
    [Fact] public void Orb_block_protects_this_turn_but_does_not_feed_Body_Slam()
    {
        var d = New(); d.ResolveTurn(new[] { Orb(block: 4), Defend, C("BODY_SLAM") }, new[] { Strike });
        Assert.Equal(75, d.State[1].Hp); Assert.Equal(80, d.State[0].Hp); Assert.Equal(3, d.State[0].Block);
    }
    [Fact] public void Orb_damage_lands_after_the_cards()
    {
        var d = New(); d.ResolveTurn(new[] { Orb(damage: 3), Strike }, new[] { C("BUFFER") });
        Assert.Equal(77, d.State[1].Hp);       // Buffer ate the Strike, not the orb
    }
    [Fact] public void Orb_plays_survive_the_network_codec()
    {
        var p = Orb(damage: 3, block: 2);
        var back = PlayCodec.FromItem(PlayCodec.ToItem(p));
        Assert.True(back.TurnEnd); Assert.Equal(p.Effects, back.Effects);
    }

    // ---- catalog data
    [Fact] public void Friendship_costs_2_Strength()
    {
        var d = New(); d.ResolveTurn(new[] { C("FRIENDSHIP") }, None);
        Assert.Equal(-2, d.State[0].Strength);   // card text: "Lose 2 Strength. Gain Energy at the start of each turn."
    }
}
