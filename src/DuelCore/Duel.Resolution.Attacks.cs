using System;
using System.Collections.Generic;
using System.Linq;

namespace Sts2Pvp.DuelCore
{
    public sealed partial class Duel
    {
        private sealed partial class Resolution
        {
            private readonly Offense[] offense = new Offense[2];
            private readonly int[] gains = new int[2]; // block gains, for Juggernaut

            private void ReadOffense()
            {
                for (int p = 0; p < 2; p++)
                    offense[p] = new Offense
                    {
                        Str = s[p].Strength, Weak = s[p].Weak, Block = s[p].Block, Vulnerable = s[p].Vulnerable,
                        Debilitate = s[p].Get(Powers.Debilitate), Shrink = s[p].Get(Powers.Shrink),
                    };
            }

            private void EndOfTurnBlock()
            {
                int from = ev.Count;
                // End-of-turn block still protects against this turn's attacks, as in the base game.
                for (int p = 0; p < 2; p++)
                    foreach (var e in Flatten(plays[p].Where(x => x.TurnEnd).ToList(), Phase.Block))
                        if (e is GainBlock late) ApplyBlock(s[p], p, late, rules, ev);
                        else if (e is BlockIfNone none && s[p].Block == 0) ApplyBlock(s[p], p, new GainBlock(none.Amount, true), rules, ev);
                        else if (e is BlockIfNoAttack calm && !plays[p].Any(IsAttack)) ApplyBlock(s[p], p, new GainBlock(calm.Amount, true), rules, ev);
                // Metallicize and Plating: block at the end of your turn, after Orichalcum has looked, before the attacks land.
                for (int p = 0; p < 2; p++)
                {
                    if (!endOfTurn && atAttacks == null) break;
                    if (!s.Takes(p)) continue;
                    int armor = s[p].Get(Powers.Metallicize) + s[p].Get(Powers.Plating);
                    if (armor > 0) ApplyBlock(s[p], p, new GainBlock(armor, true), rules, ev);
                    if (s[p].Get(Powers.Plating) > 0) s[p].AddPower(Powers.Plating, -1);
                }
                Mark(ev, from, Phase.Block);
            }

            private void HitsBeforeAttacks()
            {
                // Juggernaut answers every block gain; its hits wait until Shroud's block below is in too.
                for (int p = 0; p < 2; p++) gains[p] = ev.Count(x => x.Kind == EventKind.GainBlock && x.Player == p && x.Amount > 0 && x.Phase == Phase.Block);
                // Shroud: the block for this turn's Doom is there before either chain, so neither player goes first.
                for (int p = 0; p < 2; p++)
                {
                    int applications = plays[p].Where(x => !x.TurnStart).SelectMany(x => x.Effects).OfType<ApplyPower>().Count(x => x.Power == Powers.Doom)
                        + Enumerable.Range(0, plays[p].Count).Count(i => Measured(p, i, DamageRider.Doom) > 0);
                    int shroud = applications * s[p].Get(Powers.Shroud);
                    s[p].Block += shroud;
                    if (shroud > 0) { ev.Add(new DuelEvent(EventKind.GainBlock, p, shroud, null, Phase.Block) { Stage = Phase.Block }); gains[p] += applications; }
                }
                // Juggernaut and Inferno are hits, so they wait until all block is in.
                int from = ev.Count;
                JuggernautHits(s, gains, ev);
                AnswerLosses(s, ev);
                Mark(ev, from, Phase.Chain);
                for (int p = 0; p < 2; p++)
                    if (s[p].Get(Powers.RedSkull) > 0 && s[p].Hp * 2 <= s[p].MaxHp) offense[p].Str += 3;
                ReadSigil();
            }

            private void ReadSigil()
            {
                // Undying Sigil: whether each side is doomed is read before either chain, counting the Doom coming this turn.
                for (int p = 0; p < 2; p++)
                {
                    if (s[p].Get(Powers.UndyingSigil) <= 0) continue;
                    var foe = s[1 - p];
                    int doom = foe.Doom + plays[p].SelectMany(x => x.Effects).OfType<ApplyPower>()
                        .Where(x => x.Target == PowerTarget.Opponent && x.Power == Powers.Doom).Sum(x => x.Amount)
                        + Enumerable.Range(0, plays[p].Count).Sum(i => Measured(p, i, DamageRider.Doom));
                    offense[1 - p].Halved = foe.Hp <= doom;
                }
            }
        }
    }
}
