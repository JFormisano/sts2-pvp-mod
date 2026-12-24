using System;
using System.Collections.Generic;
using System.Linq;

namespace Sts2Pvp.DuelCore
{
    public sealed partial class Duel
    {
        private sealed partial class Resolution
        {
            private void TurnStartTriggers()
            {
                int from = ev.Count;
                // Step 0: self effects of turn-start triggers, so e.g. a relic's Dexterity counts for this turn's block.
                for (int p = 0; p < 2; p++)
                    foreach (var play in plays[p].Where(x => x.TurnStart))
                        foreach (var e in play.Effects.Where(x => x.Phase == Phase.SelfPower))
                            ApplySelf(s, p, e, ev);
                // Turn-start triggers that hit the opponent's powers (Red Mask, Bag of Marbles) are there before anyone plays.
                for (int p = 0; p < 2; p++)
                    foreach (var ap in plays[p].Where(x => x.TurnStart).SelectMany(x => x.Effects).OfType<ApplyPower>().Where(x => x.Target == PowerTarget.Opponent))
                    {
                        s[1 - p].AddStartingPower(ap.Power, ap.Amount);
                        ev.Add(new DuelEvent(EventKind.PowerChanged, 1 - p, ap.Amount, ap.Power, Phase.SelfPower));
                    }

                Mark(ev, from, Phase.SelfPower);
            }

            private void BlockStep()
            {
                // Step 1: block, both players (independent, so order between players is irrelevant).
                // Dexterity and the powers that change block (Fasten, Parry, Unmovable) apply here, in play order, so they cover only
                // what comes after them, as in the base game.
                for (int p = 0; p < 2; p++)
                {
                    int cardBlocks = 0;
                    for (int i = 0; i < plays[p].Count; i++)
                        if (!plays[p][i].TurnEnd) BlockPlay(p, i, ref cardBlocks);
                }
            }

            /// <summary>One play's block and block powers.</summary>
            private void BlockPlay(int p, int i, ref int cardBlocks)
            {
                var f = s[p];
                var play = plays[p][i];
                int mark = ev.Count;
                bool card = !play.TurnStart && !play.Has(PlayTraits.Potion | PlayTraits.Trigger);
                var blocks = play.Effects.OfType<GainBlock>().ToList();
                // This card's block and Dexterity, in the order it lists them. A turn-start trigger's Dexterity is already in.
                var steps = play.Effects.Where(x => x is GainBlock || (!play.TurnStart && x.Timing == Timing.Later && IsDexterity(x))).ToList();
                // Fisticuffs: block for the damage its attack deals this turn.
                int earned = Measured(p, i, DamageRider.Block);
                if (earned > 0) { var paid = new GainBlock(earned); blocks.Add(paid); steps.Add(paid); }
                if (play.Has(PlayTraits.SovereignBlade) && f.Get(Powers.Parry) > 0)
                {
                    var parry = new GainBlock(f.Get(Powers.Parry));
                    blocks.Add(parry);
                    steps.Add(parry);
                }
                foreach (var step in steps)
                {
                    if (step is not GainBlock gb) { ApplySelf(s, p, step, ev); continue; }
                    int bonus = 0, times = 1;
                    if (card && !gb.Unpowered)
                    {
                        if (play.Has(PlayTraits.Defend)) bonus += f.Get(Powers.Fasten);
                        if (play.Has(PlayTraits.Minion) && f.Get(Powers.Vitruvian) > 0) times *= 2;
                        if (cardBlocks < f.Get(Powers.Unmovable)) times *= 2;
                        if (f.Get(Powers.PaelsLegion) == 1) { times *= 2; f.Set(Powers.PaelsLegion, 3); }
                        if (f.Get(Powers.Vambrace) > 0) { times *= 2; f.Set(Powers.Vambrace, 0); }
                        cardBlocks++;
                    }
                    ApplyBlock(f, p, gb with { Amount = gb.Amount + bonus }, rules, ev, times);
                }
                // A card's own block comes before the next card's powers; Toric Toughness repeats this card's block.
                foreach (var ap in play.Effects.OfType<ApplyPower>().Where(IsBlockPower))
                    if (ap.Power == Powers.ToricToughness)
                    {
                        int repeat = blocks.Sum(b => b.Amount);
                        f.AddPower(Powers.ToricToughness, repeat);
                        if (ap.Amount > 1) f.AddPower(Powers.ToricToughnessLater, repeat);
                    }
                    else ApplyPowerTo(f, p, ap.Power, ap.Amount, ev, Phase.Block);
                if (card && play.Has(PlayTraits.Shiv) && f.Get(Powers.HelicalDart) > 0)
                    ApplySelf(s, p, new ApplyPower(PowerTarget.Self, Powers.TempDexterity, f.Get(Powers.HelicalDart)), ev);
                Mark(ev, mark, Phase.Block, p, i);
            }

            private void SelfStep()
            {
                // Step 2: self powers, self HP loss/heal, Osty summon, in play order.
                for (int p = 0; p < 2; p++)
                    for (int i = 0; i < plays[p].Count; i++)
                    {
                        var play = plays[p][i];
                        if (play.TurnStart) continue;
                        int mark = ev.Count;
                        foreach (var e in Flatten(new[] { play }, Phase.SelfPower))
                            // Block powers were applied in step 1, and so was Dexterity from anything but an end-of-turn play.
                            if (!(e is ApplyPower ap && IsBlockPower(ap)) && !(IsDexterity(e) && !play.TurnEnd)) ApplySelf(s, p, e, ev);
                        Mark(ev, mark, Phase.SelfPower, p, i);
                    }

                // Reptile Trinket: each potion used gives temporary Strength.
                for (int p = 0; p < 2; p++)
                    for (int i = 0; i < plays[p].Count; i++)
                        if (plays[p][i].Has(PlayTraits.Potion) && s[p].Get(Powers.ReptileTrinket) > 0)
                        {
                            int mark = ev.Count;
                            ApplySelf(s, p, new ApplyPower(PowerTarget.Self, Powers.FlexPotion, s[p].Get(Powers.ReptileTrinket)), ev);
                            Mark(ev, mark, Phase.SelfPower, p, i);
                        }
            }
        }
    }
}
