using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

/// <summary>A card or potion doing its part of a beat.</summary>
/// <param name="Index">Its place in that player's plays, to tell two copies apart.</param>
public sealed record PlayCue(int Player, int Index, Play Play);

/// <summary>One visible step of a resolved turn.</summary>
/// <param name="Cues">The plays that begin with this beat; a play's later hits have none.</param>
/// <param name="Events">What changes in this beat.</param>
/// <param name="After">Both fighters as they stand once it has happened.</param>
public sealed record PlaybackBeat(IReadOnlyList<PlayCue> Cues, IReadOnlyList<DuelEvent> Events, DuelState After);

public sealed record PlaybackPhase(Phase Stage, IReadOnlyList<PlaybackBeat> Beats);

/// <summary>
/// A resolved turn taken apart for watching: block, then self powers, then the attacks one card at a time, yours first and then
/// alternating. Display only: the duel resolved both sides at once. The alternating order shows the right numbers because a side's
/// attack chain only touches the other side.
/// </summary>
/// <param name="Start">Both fighters as they stood when the turn was planned.</param>
/// <param name="Doomed">Players that Doom itself killed.</param>
/// <param name="Dead">Players dead once the turn is over.</param>
public sealed record DuelPlayback(DuelState Start, IReadOnlyList<PlaybackPhase> Phases, IReadOnlyList<int> Doomed, IReadOnlyList<int> Dead)
{
    /// <summary>A play card that the player played, not a relic or orb answering by itself.</summary>
    public static bool IsPlayed(Play p) => !p.TurnStart && !p.TurnEnd && !p.Has(PlayTraits.Trigger);

    /// <param name="end">The state the turn resolved to.</param>
    /// <returns>Null if the result doesn't carry what is needed to replay it.</returns>
    public static DuelPlayback? For(TurnResult result, DuelState end, int me)
    {
        if (result.Start is not { } start || result.Plays is not { } plays) return null;
        var board = start.Clone();
        var events = result.Events;
        var silent = new List<PlayCue>(); // the opponent's cards that change no number (draws, energy) still get shown
        for (int i = 0; i < plays[1 - me].Count; i++)
            if (IsPlayed(plays[1 - me][i]) && !events.Any(e => e.By == 1 - me && e.PlayIndex == i))
                silent.Add(new PlayCue(1 - me, i, plays[1 - me][i]));

        var phases = new List<PlaybackPhase>();
        foreach (var stage in new[] { Phase.Block, Phase.SelfPower, Phase.Chain })
        {
            var mine = new List<List<DuelEvent>>();
            var theirs = new List<List<DuelEvent>>();
            var before = new List<DuelEvent>(); // by no play: relics and powers that act by themselves
            var after = new List<DuelEvent>();
            (int By, int Index) last = (-1, -1);
            bool played = false;
            foreach (var e in events.Where(x => x.Stage == stage))
            {
                if (e.By < 0) { (played ? after : before).Add(e); continue; }
                played = true;
                var side = e.By == me ? mine : theirs;
                if ((e.By, e.PlayIndex) != last) { side.Add(new()); last = (e.By, e.PlayIndex); }
                side[^1].Add(e);
            }

            var beats = new List<PlaybackBeat>();
            void Add(IReadOnlyList<PlayCue> cues, IReadOnlyList<DuelEvent> changes)
            {
                foreach (var e in changes) Apply(board, e);
                beats.Add(new PlaybackBeat(cues, changes, board.Clone()));
            }
            PlayCue Cue(List<DuelEvent> group) => new(group[0].By, group[0].PlayIndex, plays[group[0].By][group[0].PlayIndex]);

            if (before.Count > 0) Add(Array.Empty<PlayCue>(), before);
            for (int i = 0; i < Math.Max(mine.Count, theirs.Count); i++)
            {
                var pair = new[] { i < mine.Count ? mine[i] : null, i < theirs.Count ? theirs[i] : null }.OfType<List<DuelEvent>>().ToList();
                if (stage != Phase.Chain) { Add(pair.Select(Cue).ToList(), pair.SelectMany(g => g).ToList()); continue; }
                foreach (var group in pair) // one card at a time, hit by hit
                {
                    var cues = new[] { Cue(group) };
                    bool first = true;
                    foreach (var hit in Hits(group))
                    {
                        Add(first ? cues : Array.Empty<PlayCue>(), hit);
                        first = false;
                    }
                }
            }
            if (after.Count > 0)
                foreach (var hit in Hits(after)) Add(Array.Empty<PlayCue>(), hit);
            if (stage == Phase.SelfPower)
                foreach (var cue in silent) Add(new[] { cue }, Array.Empty<DuelEvent>());
            if (beats.Count > 0) phases.Add(new PlaybackPhase(stage, beats));
        }

        var doomed = events.Where(e => e.Kind == EventKind.DoomKill && end[e.Player].IsDead).Select(e => e.Player).Distinct().ToList();
        var dead = new[] { 0, 1 }.Where(p => end[p].IsDead).ToList();
        return new DuelPlayback(start.Clone(), phases, doomed, dead);
    }

    /// <summary>A death that no cap holds back, unlike a hit.</summary>
    private static void Fell(Fighter f, int hpLeft)
    {
        if (hpLeft > 0) f.Set(Powers.LizardTail, 0); // it has been used
        int cap = f.Get(Powers.BeatingRemnant), tail = f.Get(Powers.LizardTail);
        f.Set(Powers.BeatingRemnant, 0);
        f.Set(Powers.LizardTail, 0);
        f.Hp = hpLeft;
        f.Set(Powers.BeatingRemnant, cap);
        f.Set(Powers.LizardTail, tail);
    }

    private static bool Lands(EventKind k) => k is EventKind.DamageBlocked or EventKind.DamageToHp or EventKind.DamageToOsty or EventKind.LoseHp;

    /// <summary>A beat for each time damage lands, so block takes its share before HP does. Other changes ride along.</summary>
    private static IEnumerable<List<DuelEvent>> Hits(IReadOnlyList<DuelEvent> events)
    {
        var hit = new List<DuelEvent>();
        foreach (var e in events)
        {
            if (Lands(e.Kind) && hit.Any(x => Lands(x.Kind))) { yield return hit; hit = new(); }
            hit.Add(e);
        }
        if (hit.Count > 0) yield return hit;
    }

    private static void Apply(DuelState board, DuelEvent e)
    {
        if (e.Player < 0) return;
        var f = board[e.Player];
        switch (e.Kind)
        {
            case EventKind.GainBlock: f.Block += e.Amount; break;
            case EventKind.DamageBlocked: f.Block = Math.Max(0, f.Block - e.Amount); break;
            // The setter caps (Beating Remnant) and revives (Lizard Tail) as it did when the turn resolved.
            case EventKind.DamageToHp or EventKind.LoseHp: f.Hp = Math.Max(0, f.Hp - e.Amount); break;
            case EventKind.Felled when e.Detail == "Osty": f.OstyHp = 0; break;
            case EventKind.Felled: Fell(f, e.Amount); break;
            case EventKind.Heal when e.Detail == "Osty": f.OstyHp += e.Amount; break;
            case EventKind.Heal: f.Hp = Math.Min(f.MaxHp, f.Hp + e.Amount); break;
            case EventKind.DamageToOsty when f.OstyHp is { } osty: f.OstyHp = Math.Max(0, osty - e.Amount); break;
            case EventKind.OstySummoned:
                f.OstyMaxHp = f.OstyAlive ? f.OstyMaxHp + e.Amount : e.Amount;
                f.OstyHp = f.OstyAlive ? f.OstyHp!.Value + e.Amount : e.Amount;
                break;
            case EventKind.PowerChanged when e.Detail != null: f.Set(e.Detail, f.Get(e.Detail) + e.Amount); break;
        }
    }
}
