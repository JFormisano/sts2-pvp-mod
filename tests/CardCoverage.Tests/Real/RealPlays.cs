using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter.Coverage;

namespace CardCoverage.Tests.Real;

/// <summary>Plays built from the builder's catalog and relic triggers.</summary>
public abstract class RealPlays
{
    protected static Play C(string id, EntryKind k = EntryKind.Card) => CoverageCatalog.Mapped(CoverageCatalog.Find(k, id)!).Play;
    protected static Play Potion(string id) => C(id, EntryKind.Potion);
    protected static Play Strike => C("STRIKE_IRONCLAD");
    protected static Play Defend => C("DEFEND_IRONCLAD");
    protected static Play[] None => new Play[0];
    protected static Play[] Relics(int turn, params string[] ids) => RelicTriggers.For(ids, turn).ToArray();

    protected static Duel New(int turn = 1)
    {
        var d = new Duel(new Fighter(80), new Fighter(80)); d.State.Turn = turn - 1; d.BeginTurn(); return d;
    }
}
