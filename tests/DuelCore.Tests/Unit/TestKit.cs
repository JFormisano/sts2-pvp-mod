using Sts2Pvp.DuelCore;

namespace DuelCore.Tests.Unit;

/// <summary>Small helpers. Card numbers are the base-game values written from the design, not read from the engine.</summary>
public static class Kit
{
    public static readonly IReadOnlyList<Play> None = Array.Empty<Play>();

    public static Duel NewDuel(int hp0 = 80, int hp1 = 80, DuelRules? rules = null, bool begin = true)
    {
        var d = new Duel(new Fighter(hp0), new Fighter(hp1), rules);
        if (begin) d.BeginTurn();
        return d;
    }

    public static Duel AtTurn(int turn, int hp0 = 200, int hp1 = 200)
    {
        var d = new Duel(new Fighter(hp0), new Fighter(hp1)) { };
        d.State.Turn = turn - 1;
        d.BeginTurn();
        return d;
    }

    public static Play[] L(params Play[] p) => p;

    public static Play Strike => new("Strike", new Damage(6));
    public static Play Defend => new("Defend", new GainBlock(5));
    public static Play Bash => new("Bash", new Damage(8), new ApplyPower(PowerTarget.Opponent, Powers.Vulnerable, 2));
    public static Play Inflame => new("Inflame", new ApplyPower(PowerTarget.Self, Powers.Strength, 2));
    public static Play Bludgeon => new("Bludgeon", new Damage(32));
    public static Play Trip => new("Trip", new ApplyPower(PowerTarget.Opponent, Powers.Vulnerable, 2));
    public static Play Neutralize => new("Neutralize", new Damage(3), new ApplyPower(PowerTarget.Opponent, Powers.Weak, 1));
    public static Play LegSweep => new("Leg Sweep", new ApplyPower(PowerTarget.Opponent, Powers.Weak, 2), new GainBlock(11));
    public static Play Poison(int n) => new("Poison " + n, new ApplyPower(PowerTarget.Opponent, Powers.Poison, n));
    public static Play Doom(int n) => new("Doom " + n, new ApplyPower(PowerTarget.Opponent, Powers.Doom, n));
    public static Play BodySlam => new("Body Slam", new Damage(0, Source: DamageSource.OwnBlock));
    public static Play Offering => new("Offering", new LoseHp(6), new NowEffect(NowKind.GainEnergy, 2), new NowEffect(NowKind.Draw, 3));
    public static Play Hit(int dmg) => new("Hit " + dmg, new Damage(dmg));
    public static Play Pwr(string power, int n) => new(power, new ApplyPower(PowerTarget.Self, power, n));

    public static TurnResult Resolve(Duel d, IReadOnlyList<Play>? p0, IReadOnlyList<Play>? p1) => d.ResolveTurn(p0 ?? None, p1 ?? None);

    /// <summary>Resolve then start the next turn if the duel is still going.</summary>
    public static void Turn(Duel d, IReadOnlyList<Play>? p0, IReadOnlyList<Play>? p1)
    {
        Resolve(d, p0, p1);
        if (d.Outcome == DuelOutcome.Ongoing) d.BeginTurn();
    }

    public static Fighter A(this Duel d) => d.State[0];
    public static Fighter B(this Duel d) => d.State[1];

    public static string Dump(Fighter f) => f.Hp + "/" + f.MaxHp + " B" + f.Block + " O" + (f.OstyHp?.ToString() ?? "-") + " " +
        string.Join(",", f.Powers.Select(kv => kv.Key + "=" + kv.Value));

    public static DuelOutcome Mirror(DuelOutcome o) => o switch
    {
        DuelOutcome.Player0Wins => DuelOutcome.Player1Wins,
        DuelOutcome.Player1Wins => DuelOutcome.Player0Wins,
        _ => o
    };
}
