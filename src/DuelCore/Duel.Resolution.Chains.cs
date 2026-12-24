using System;
using System.Collections.Generic;
using System.Linq;

namespace Sts2Pvp.DuelCore
{
    public sealed partial class Duel
    {
        private sealed partial class Resolution
        {
            // What an attack sets off against the attacker (Thorns, Reflect, Sic Em) waits until both chains are done, for the same reason.
            private readonly List<Action> later = new List<Action>();
            private readonly int[] endBlock = new int[2];
            private readonly bool[] attacked = new bool[2];
            private readonly bool[] shivved = new bool[2];
            private readonly int[] monologue = new int[2];

            private void AttackChains()
            {
                for (int p = 0; p < 2; p++) endBlock[p] = s[p].Block;
                int from = ev.Count;
                SettleOsty(s, ev);
                Mark(ev, from, Phase.Chain);
                for (int p = 0; p < 2; p++)
                    foreach (var (play, index) in plays[p].Select((x, i) => (x, i)).OrderBy(x => x.x.TurnEnd)) // stable: cards keep their order
                        AttackPlay(p, play, index);

                from = ev.Count;
                foreach (var backlash in later) backlash();
                AnswerLosses(s, ev); // both sides' Thorns and Reflect land before either Inferno answers
                SettleOsty(s, ev);
                Mark(ev, from, Phase.Chain);
            }

            /// <summary>One play's place in its player's attack chain.</summary>
            private void AttackPlay(int p, Play play, int index)
            {
                int mark = ev.Count;
                int o = 1 - p;
                bool isCard = !play.TurnStart && !play.TurnEnd && !play.Has(PlayTraits.Potion | PlayTraits.Trigger);
                // Strangle and Oblivion bite on every card played after the one that applied them.
                var victim = s[o];
                if (isCard)
                {
                    if (victim.Get(Powers.Strangle) > 0) LoseHpNow(s, o, victim.Get(Powers.Strangle), false, ev);
                    if (victim.Get(Powers.Oblivion) > 0) ApplyPowerTo(victim, o, Powers.Doom, victim.Get(Powers.Oblivion), ev, Phase.Chain);
                }
                var (bonus, boost) = Boosts(p, play, isCard);
                int lamp = 1;
                if (isCard && s[p].Get(Powers.UnsettlingLamp) > 0 && play.Effects.Any(x => x is ApplyPower { Target: PowerTarget.Opponent } a && IsDebuff(a.Power) || x is Damage { Then: DamageRider.Doom }))
                { lamp = 2; s[p].Set(Powers.UnsettlingLamp, 0); }
                foreach (var cond in play.Effects.OfType<DamageIfBlock>())
                    if (endBlock[p] >= cond.MinBlock) PowerHit(s, o, cond.Amount, ev);
                foreach (var e in Flatten(new[] { play }, Phase.Chain))
                {
                    if (e is ApplyPower { Power: Powers.StrengthSap } sap)
                    {
                        ApplyPowerTo(s[o], o, Powers.Strength, -sap.Amount, ev, Phase.Chain);
                        NoteSap(s[o], sap.Amount);
                    }
                    else if (e is ApplyPower { Target: PowerTarget.Opponent } && play.TurnStart) continue; // done in step 0
                    else if (e is ApplyPower ap)
                    {
                        // Hang doubles what is already there, and is at least 2.
                        int amount = ap.Power == Powers.Hang ? Math.Max(2, s[o].Get(Powers.Hang)) : ap.Amount * (IsDebuff(ap.Power) ? lamp : 1);
                        Inflict(p, ap.Power, amount, IsDebuff(ap.Power));
                    }
                    else if (e is Damage d) Attack(p, play, index, d, d.Unpowered ? 0 : bonus, d.Unpowered ? 1 : boost, lamp);
                }
                // Monologue: the cards after it each add Strength for the rest of this turn.
                if (isCard && monologue[p] > 0) offense[p].Str += monologue[p];
                monologue[p] += play.Effects.OfType<ApplyPower>().Where(x => x.Power == Powers.Monologue).Sum(x => x.Amount);
                Mark(ev, mark, Phase.Chain, p, index);
            }

            /// <summary>What this play's powered hits get on top: extra damage and a multiplier. Spends Vigor and the once-only powers.</summary>
            private (int Extra, double Boost) Boosts(int p, Play play, bool isCard)
            {
                // Vigor covers every hit of one card: the next one with a powered attack.
                bool attack = play.Effects.Any(x => x is Damage { Unpowered: false });
                int vigor = attack ? s[p].Get(Powers.Vigor) : 0;
                if (vigor > 0) s[p].Set(Powers.Vigor, 0);
                double boost = 1;
                if (attack)
                {
                    if (!attacked[p] && s[p].Get(Powers.Lethality) > 0) boost *= 1 + s[p].Get(Powers.Lethality) / 100.0;
                    if (s[p].Get(Powers.Gigantification) > 0) { boost *= 3; s[p].AddPower(Powers.Gigantification, -1); }
                    if (s[p].Get(Powers.DoubleDamage) > 0) { boost *= 2; s[p].AddPower(Powers.DoubleDamage, -1); }
                    attacked[p] = true;
                }
                int extra = 0;
                if (attack && isCard)
                {
                    int nib = s[p].Get(Powers.PenNib);
                    if (nib > 0) { if (nib == 10) boost *= 2; s[p].Set(Powers.PenNib, nib == 10 ? 1 : nib + 1); }
                    if (play.Has(PlayTraits.Strike)) extra += s[p].Get(Powers.StrikeDummy);
                    if (play.Has(PlayTraits.Upgraded)) extra += s[p].Get(Powers.MiniatureCannon);
                    if (play.Has(PlayTraits.Enchanted)) extra += s[p].Get(Powers.MysticLighter);
                    if (play.Has(PlayTraits.OstyAttack)) extra += s[p].Get(Powers.Calcify);
                    if (play.Has(PlayTraits.Shiv) && !shivved[p]) { extra += s[p].Get(Powers.PhantomBlades); shivved[p] = true; }
                    if (play.Has(PlayTraits.Minion) && s[p].Get(Powers.Vitruvian) > 0) boost *= 2;
                    if (play.Has(PlayTraits.Hang) && s[1 - p].Get(Powers.Hang) > 0) boost *= s[1 - p].Get(Powers.Hang);
                    if (play.Has(PlayTraits.SovereignBlade) && s[1 - p].Get(Powers.Conqueror) > 0) boost *= 2;
                }
                return (vigor + extra, boost);
            }

            /// <summary>A power put on the opponent; a debuff sets off Sleight of Flesh.</summary>
            private void Inflict(int p, string power, int amount, bool debuff)
            {
                int o = 1 - p;
                ApplyPowerTo(s[o], o, power, amount, ev, Phase.Chain);
                if (debuff && s[p].Get(Powers.SleightOfFlesh) > 0) PowerHit(s, o, s[p].Get(Powers.SleightOfFlesh), ev);
            }

            /// <summary>One damage effect of a play, and what follows from what it dealt.</summary>
            private void Attack(int p, Play play, int index, Damage d, int bonus, double boost, int lamp)
            {
                int o = 1 - p;
                bool wasAlive = !s[o].IsDead;
                var (dealt, over) = ApplyDamageEffect(s, p, o, d, offense[p], bonus, boost, rules, ev, later);
                // Only the hit that takes them from alive to dead: not a later one, a relic, Doom or a revived Lizard Tail.
                if (d.OnKill != KillReward.None && wasAlive && s[o].IsDead)
                    ev.Add(new DuelEvent(EventKind.KillReward, p, d.OnKillAmount, d.OnKill.ToString(), Phase.Chain));
                if (measure != null && d.Then != DamageRider.None)
                    measure[(p, index)] = (measure.TryGetValue((p, index), out var sofar) ? sofar : 0) + dealt
                        + (d.Then == DamageRider.Block ? over : 0); // Fisticuffs counts overkill too; Blight Strike doesn't
                if (d.Then == DamageRider.Doom && dealt > 0) Inflict(p, Powers.Doom, dealt * lamp, debuff: true);
                int summon = play.Has(PlayTraits.OstyAttack) ? s[o].Get(Powers.SicEm) : 0, who = p;
                if (summon > 0) later.Add(() => ApplySelf(s, who, new SummonOsty(summon), ev));
            }
        }
    }
}
