using System.Text.Json;
using Sts2Pvp.DuelCore;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.GameAdapter;

/// <summary>Carries a DuelCore <see cref="Play"/> inside a NetLink <see cref="PlayItem"/> (Extra holds the effect list as JSON), so the opponent resolves exactly what was played.</summary>
public static class PlayCodec
{
    private sealed record E(string K, int A = 0, int B = 0, int C = 0, int D = 0, int M = 1, string? S = null, bool U = false, bool P = false, int R = 0, int N = 0);

    public static PlayItem ToItem(Play play, int handIndex = -1, int targetIndex = -1)
    {
        var es = play.Effects.Select(Encode).ToList();
        if (play.TurnStart) es.Insert(0, new E("turnstart"));
        if (play.TurnEnd) es.Insert(0, new E("turnend"));
        if (play.Traits != PlayTraits.None) es.Insert(0, new E("traits", (int)play.Traits));
        if (play.CardId != null) es.Insert(0, new E("card", S: play.CardId));
        return new PlayItem(play.Label, handIndex, targetIndex, false, JsonSerializer.Serialize(es));
    }

    public static Play FromItem(PlayItem item)
    {
        var es = JsonSerializer.Deserialize<List<E>>(item.Extra ?? "[]") ?? new();
        return new Play(item.Id, es.Where(e => e.K is not ("turnstart" or "turnend" or "traits" or "card")).Select(Decode).ToList())
        { TurnStart = es.Any(e => e.K == "turnstart"), TurnEnd = es.Any(e => e.K == "turnend"),
          Traits = (PlayTraits)(es.FirstOrDefault(e => e.K == "traits")?.A ?? 0),
          CardId = es.FirstOrDefault(e => e.K == "card")?.S };
    }

    private static E Encode(Effect e) => e switch
    {
        NowEffect n => new E("now", (int)n.Kind, n.Amount),
        GainBlock g => new E("block", g.Amount, P: g.Unpowered),
        Damage d => new E("dmg", d.Base, d.Hits, (int)d.Target, (int)d.Source, d.StrengthMultiplier,
            d.Then == DamageRider.None ? null : d.Then.ToString(), d.Unblockable, d.Unpowered, (int)d.OnKill, d.OnKillAmount),
        ApplyPower p => new E("pow", p.Amount, (int)p.Target, S: p.Power),
        LoseHp l => new E("lose", l.Amount),
        Heal h => new E("heal", h.Amount),
        HealOsty h => new E("healosty", h.Amount),
        BlockIfNone b => new E("blockifnone", b.Amount),
        BlockIfNoAttack b => new E("blockifnoattack", b.Amount),
        DamageIfBlock c => new E("dmgifblock", c.MinBlock, c.Amount),
        SummonOsty s => new E("osty", s.Hp),
        KillOsty => new E("killosty"),
        _ => throw new NotSupportedException(e.GetType().Name),
    };

    private static Effect Decode(E e) => e.K switch
    {
        "now" => new NowEffect((NowKind)e.A, e.B),
        "block" => new GainBlock(e.A, e.P),
        "dmg" => new Damage(e.A, e.B, (DamageTarget)e.C, e.U, (DamageSource)e.D, e.M, e.P,
            e.S == null ? DamageRider.None : Enum.Parse<DamageRider>(e.S), (KillReward)e.R, e.N),
        "pow" => new ApplyPower((PowerTarget)e.B, e.S ?? "", e.A),
        "lose" => new LoseHp(e.A),
        "heal" => new Heal(e.A),
        "healosty" => new HealOsty(e.A),
        "blockifnone" => new BlockIfNone(e.A),
        "blockifnoattack" => new BlockIfNoAttack(e.A),
        "dmgifblock" => new DamageIfBlock(e.A, e.B),
        "osty" => new SummonOsty(e.A),
        "killosty" => new KillOsty(),
        _ => throw new FormatException("unknown effect " + e.K),
    };
}
