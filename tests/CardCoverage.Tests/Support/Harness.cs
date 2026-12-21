using Sts2Pvp.DuelCore;

namespace CardCoverage.Tests.Support;

/// <summary>Runs catalog items through the real DuelCore engine. Plays are built from the catalog, never from engine helpers.</summary>
public sealed class Harness
{
    public ICardSource Cards { get; } = CardSources.Create();
    public Duel Duel { get; }
    readonly List<Play>[] plays = { new(), new() };
    public Fighter A => Duel.State[0];
    public Fighter B => Duel.State[1];
    public TurnResult? Last { get; private set; }

    public Harness(int hpA = 80, int hpB = 80, int turn = 1)
    {
        Duel = new Duel(new Fighter(hpA), new Fighter(hpB));
        Duel.State.Turn = turn - 1;
        Duel.BeginTurn();
    }

    public Harness Play(int who, params string[] names)
    {
        foreach (var n in names) plays[who].Add(Cards.Get(n).ToPlay());
        return this;
    }
    public Harness PlayA(params string[] names) => Play(0, names);
    public Harness PlayB(params string[] names) => Play(1, names);

    /// <summary>Apply a relic's duel-start effects (self powers on the owner, opponent powers on the other side) before turn 1.</summary>
    public Harness Relic(int who, string name)
    {
        var me = Duel.State[who]; var other = Duel.State[1 - who];
        foreach (var e in Cards.Get(name).Effects)
            if (e is ApplyPower ap) (ap.Target == PowerTarget.Self ? me : other).AddPower(ap.Power, ap.Amount);
        return this;
    }

    public TurnResult Resolve()
    {
        Last = Duel.ResolveTurn(plays[0].ToList(), plays[1].ToList());
        plays[0].Clear(); plays[1].Clear();
        return Last;
    }
    public Harness Next() { Duel.BeginTurn(); return this; }
}
