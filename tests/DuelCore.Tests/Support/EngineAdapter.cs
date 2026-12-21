using Sts2Pvp.DuelCore;
using EngDamage = Sts2Pvp.DuelCore.Damage;
using EngGainBlock = Sts2Pvp.DuelCore.GainBlock;
using EngApplyPower = Sts2Pvp.DuelCore.ApplyPower;
using EngLoseHp = Sts2Pvp.DuelCore.LoseHp;

namespace DuelCore.Tests.Support;

/// <summary>Maps IDuelDriver onto the real DuelCore engine. This is the only file that touches engine types for scenario tests.</summary>
public sealed class EngineAdapter : IDuelDriver
{
    Duel? duel;
    readonly List<Play>[] pending = { new(), new() };
    bool turnBegun;
    int startTurn = 1;
    DuelOutcome? tbOutcome;
    (int hp0, int hp1)? tbHp;

    static int I(Who w) => w == Who.A ? 0 : 1;
    Duel Dl => duel ?? throw new InvalidOperationException("Start() was not called");
    Fighter F(Who w) => Dl.State[I(w)];

    public void Start(DuelSetup s)
    {
        duel = new Duel(new Fighter(s.MaxHpA), new Fighter(s.MaxHpB));
        pending[0].Clear(); pending[1].Clear(); turnBegun = false; startTurn = 1;
    }

    void EnsureBegun()
    {
        if (turnBegun) return;
        Dl.State.Turn = startTurn - 1;
        Dl.BeginTurn();
        turnBegun = true;
    }

    public void SetHp(Who w, int hp) => F(w).Hp = hp;
    public void SetTurn(int turn) { startTurn = turn; if (turnBegun) Dl.State.Turn = turn; }
    public void SetPower(Who w, string power, int stacks) => F(w).Set(power, stacks);
    public void SetOsty(Who w, int hp) { F(w).OstyHp = hp; F(w).Set(Powers.DieForYou, 1); }

    public bool Play(Who w, CardSpec card, Target target, bool isPotion = false)
    {
        EnsureBegun();
        var effects = new List<Sts2Pvp.DuelCore.Effect>();
        foreach (var e in card.Effects)
        {
            switch (e)
            {
                case Support.Damage d:
                    effects.Add(new EngDamage(d.Amount, Target: target == Target.OpponentOsty ? DamageTarget.OpponentOsty : DamageTarget.Opponent)); break;
                case AreaDamage a: effects.Add(new EngDamage(a.Amount, Target: DamageTarget.Both)); break;
                case DamageEqualToOwnBlock: effects.Add(new EngDamage(0, Source: DamageSource.OwnBlock)); break;
                case Support.GainBlock g: effects.Add(new EngGainBlock(g.Amount)); break;
                case Support.ApplyPower p: effects.Add(new EngApplyPower(p.OnSelf ? PowerTarget.Self : PowerTarget.Opponent, p.Power, p.Stacks)); break;
                case Support.LoseHp l: effects.Add(new EngLoseHp(l.Amount)); break;
                case Draw d: effects.Add(new NowEffect(NowKind.Draw, d.Count)); break;
                case GainEnergy g: effects.Add(new NowEffect(NowKind.GainEnergy, g.Amount)); break;
                case GainStrengthIfOpponentIntendsAttack s:
                    // The opponent always counts as intending to attack, so the adapter resolves the condition to a plain effect.
                    effects.Add(new EngApplyPower(PowerTarget.Self, Powers.Strength, s.Amount)); break;
                default: throw new NotSupportedException(e.GetType().Name);
            }
        }
        pending[I(w)].Add(new Play(card.Name, effects));
        return true;
    }

    public void ResolveTurn()
    {
        EnsureBegun();
        Dl.ResolveTurn(pending[0].ToList(), pending[1].ToList());
        pending[0].Clear(); pending[1].Clear();
    }

    public void BeginNextTurn() { EnsureBegun(); Dl.BeginTurn(); }

    public int Hp(Who w) => tbHp is { } t ? (w == Who.A ? t.hp0 : t.hp1) : F(w).Hp;
    public int Block(Who w) => F(w).Block;
    public int Power(Who w, string power) => F(w).Get(power);
    public int? OstyHp(Who w) => F(w).OstyAlive ? F(w).OstyHp : null;
    public int Turn => Dl.State.Turn;
    public Outcome Outcome => Map(Dl.Outcome);

    static Outcome Map(DuelOutcome o) => o switch
    {
        DuelOutcome.Ongoing => Outcome.InProgress,
        DuelOutcome.Player0Wins => Outcome.AWins,
        DuelOutcome.Player1Wins => Outcome.BWins,
        _ => Outcome.Draw
    };

    public Outcome RunTiebreaker(int maxHp, int strikesA, int strikesB)
    {
        var plays0 = Enumerable.Range(0, strikesA).Select(_ => new Play("Strike", new EngDamage(6))).ToList();
        var plays1 = Enumerable.Range(0, strikesB).Select(_ => new Play("Strike", new EngDamage(6))).ToList();
        var r = Duel.RunTiebreaker(new Fighter(maxHp), new Fighter(maxHp), plays0, plays1);
        tbHp = (r.Hp0, r.Hp1);
        tbOutcome = r.Outcome;
        return Map(r.Outcome);
    }

    public string StateHash() => Dl.StateHash;
}
