using System;
using System.Collections.Generic;

namespace Sts2Pvp.DuelCore
{
    public sealed partial class Duel
    {
        private struct Offense { public int Str, Weak, Block, Vulnerable, Debilitate, Shrink; public bool Halved; }

        /// <returns>
        /// As the base game counts a hit: Total is what block, Osty and HP took; Overkill is what was left over after a death.
        /// What spills over from a dying Osty onto the owner is in Total and in Overkill, as in the base game.
        /// </returns>
        private static (int Total, int Overkill) ApplyDamageEffect(DuelState s, int attackerIdx, int defIdx, Damage d, Offense off, int vigor, double boost, DuelRules rules, List<DuelEvent> ev, List<Action> later)
        {
            var def = s[defIdx];
            var atk = s[attackerIdx];
            int total = 0, overkill = 0;
            for (int hit = 0; hit < Math.Max(1, d.Hits); hit++)
            {
                int baseDmg = d.Source == DamageSource.OwnBlock ? off.Block : d.Base;
                baseDmg += vigor;
                double v = baseDmg + (d.Unpowered ? 0 : off.Str * d.StrengthMultiplier);
                if (!d.Unpowered)
                {
                    if (off.Weak > 0) v *= off.Debilitate > 0 ? 2 * rules.WeakMultiplier - 1 : rules.WeakMultiplier;
                    if (off.Shrink > 0) v *= 0.7;
                    if (off.Halved && d.Target != DamageTarget.OpponentOsty) v *= 0.5;
                    if (d.Target != DamageTarget.OpponentOsty && def.Vulnerable > 0)
                        v *= (def.Get(Powers.Debilitate) > 0 ? 2 * rules.VulnerableMultiplier - 1 : rules.VulnerableMultiplier) + atk.Get(Powers.Cruelty) / 100.0;
                    if (def.Weak > 0) v *= 1 + atk.Get(Powers.Tracking) / 100.0;
                    if (off.Vulnerable > 0 && def.Get(Powers.Colossus) > 0) v *= 0.5;
                    v *= boost;
                }
                int dmg = Math.Max(0, (int)Math.Floor(v));
                // Card damage only: relic, potion and orb damage (all Unpowered) is not doubled.
                if (rules.IsSuddenDeath(s.ClockTurn) && !d.Unpowered) dmg *= rules.SuddenDeathDamageMultiplier;

                if (d.Target == DamageTarget.Opponent || d.Target == DamageTarget.Both)
                {
                    int hpBefore = def.Hp, blockBefore = def.Block, ostyBefore = def.OstyHp ?? 0;
                    bool tailBefore = def.LizardTailUsed;
                    overkill += HitFighter(def, defIdx, dmg, d.Unblockable, d.Unpowered, ev);
                    int hurt = HpTaken(def, hpBefore, tailBefore);
                    total += blockBefore - def.Block + ostyBefore - (def.OstyHp ?? 0) + hurt;
                    // Breaking block counts whatever did it, relic damage included.
                    if (blockBefore > 0 && def.Block == 0 && atk.Get(Powers.HandDrill) > 0) ApplyPowerTo(def, defIdx, Powers.Vulnerable, 2, ev, Phase.Chain);
                    if (d.Unpowered) OnHpLost(s, defIdx, hurt, ownTurn: false, ev);
                    if (!d.Unpowered)
                    {
                        int blocked = blockBefore - def.Block, dealt = hurt + ostyBefore - (def.OstyHp ?? 0);
                        if (blocked > 0 && def.Get(Powers.Reflect) > 0) later.Add(() => HitBack(s, attackerIdx, blocked, ev));
                        if (def.Hp < hpBefore && def.Get(Powers.TheGambit) > 0 && def.Hp > 0)
                        {
                            def.Kill();
                            ev.Add(new DuelEvent(EventKind.Felled, defIdx, def.Hp, null, Phase.Chain));
                        }
                        OnHpLost(s, defIdx, hurt, ownTurn: false, ev);
                        if (dealt > 0 && atk.Get(Powers.ReaperForm) > 0) ApplyPowerTo(def, defIdx, Powers.Doom, dealt * atk.Get(Powers.ReaperForm), ev, Phase.Chain);
                        if (dealt > 0 && atk.Get(Powers.MonarchsGaze) > 0)
                        {
                            int n = atk.Get(Powers.MonarchsGaze);
                            def.AddPower(Powers.Strength, -n);
                            NoteSap(def, n);
                        }
                    }
                    if (!d.Unpowered && hurt > 0 && atk.Get(Powers.Envenom) > 0)
                        ApplyPowerTo(def, defIdx, Powers.Poison, atk.Get(Powers.Envenom), ev, Phase.Chain);
                    int thorns = def.Get(Powers.Thorns) + def.Get(Powers.FlameBarrier);
                    if (thorns > 0 && dmg > 0 && !d.Unblockable && !d.Unpowered)
                        later.Add(() => HitBack(s, attackerIdx, thorns, ev));
                }
                if (d.Target == DamageTarget.OpponentOsty) def.Incoming += dmg;
                if (d.Target == DamageTarget.OpponentOsty && def.OstyAlive && !d.Unblockable && def.Block > 0)
                {
                    // An attack aimed at Osty still meets the owner's block first.
                    int absorbed = Math.Min(def.Block, dmg);
                    def.Block -= absorbed;
                    ev.Add(new DuelEvent(EventKind.DamageBlocked, defIdx, absorbed, null, Phase.Chain));
                    HitOsty(def, defIdx, dmg - absorbed, ev);
                }
                else if (d.Target == DamageTarget.OpponentOsty) HitOsty(def, defIdx, dmg, ev);
            }
            return (total, overkill);
        }

        /// <summary>A hit by a power or relic on the other side. What answers any lost HP (Self-Forming Clay) answers it.</summary>
        private static void PowerHit(DuelState s, int p, int dmg, List<DuelEvent> ev, bool unblockable = false) =>
            HitAndAnswer(s, p, dmg, unblockable, ownTurn: false, ev);

        /// <summary>Thorns and Reflect: they meet the attacker on their own turn, so Rupture, Inferno and Demon Tongue answer too.</summary>
        private static void HitBack(DuelState s, int attacker, int dmg, List<DuelEvent> ev) =>
            HitAndAnswer(s, attacker, dmg, false, ownTurn: true, ev);

        private static void HitAndAnswer(DuelState s, int p, int dmg, bool unblockable, bool ownTurn, List<DuelEvent> ev)
        {
            var f = s[p];
            int hpBefore = f.Hp;
            bool tailBefore = f.LizardTailUsed;
            HitFighter(f, p, dmg, unblockable, true, ev);
            OnHpLost(s, p, HpTaken(f, hpBefore, tailBefore), ownTurn, ev);
        }

        /// <summary>The HP one hit took. Lizard Tail leaves more than the hit found, so then it is all there was.</summary>
        private static int HpTaken(Fighter f, int hpBefore, bool tailUsedBefore) =>
            f.LizardTailUsed && !tailUsedBefore ? hpBefore : hpBefore - f.Hp;

        /// <summary>Block absorbs first (unless unblockable). The unblocked rest goes to Osty if the damage is a powered card attack (not Unpowered; whether it can be blocked doesn't matter) and the fighter has DieForYou and a live Osty (excess goes to the owner's HP), else to HP.</summary>
        /// <returns>Overkill: what was left of the hit after Osty or the owner died.</returns>
        private static int HitFighter(Fighter def, int idx, int dmg, bool unblockable, bool unpowered, List<DuelEvent> ev)
        {
            if (dmg <= 0) return 0;
            dmg = CapHpLoss(def, dmg);
            def.Incoming += dmg;
            int overkill = 0;
            if (!unblockable && def.Block > 0)
            {
                int absorbed = Math.Min(def.Block, dmg);
                def.Block -= absorbed; dmg -= absorbed;
                ev.Add(new DuelEvent(EventKind.DamageBlocked, idx, absorbed, null, Phase.Chain));
            }
            if (dmg <= 0) return 0;
            if (!unpowered && def.Get(Powers.DieForYou) > 0 && def.OstyAlive)
            {
                int excess = dmg - def.OstyHp!.Value;
                HitOsty(def, idx, dmg, ev);
                if (excess <= 0) return 0;
                overkill = excess;
                dmg = CapHpLoss(def, excess); // what Osty couldn't take reaches the owner, past block
            }
            if (def.Get(Powers.Buffer) > 0)
            {
                def.Set(Powers.Buffer, def.Get(Powers.Buffer) - 1);
                ev.Add(new DuelEvent(EventKind.PowerChanged, idx, -1, Powers.Buffer, Phase.Chain));
            }
            else
            {
                overkill += Math.Max(0, dmg - def.Hp);
                def.Hp = Math.Max(0, def.Hp - dmg);
                ev.Add(new DuelEvent(EventKind.DamageToHp, idx, dmg, null, Phase.Chain));
            }
            return overkill;
        }

        private static void HitOsty(Fighter def, int idx, int dmg, List<DuelEvent> ev)
        {
            if (dmg <= 0 || !def.OstyAlive) return;
            def.OstyLost += Math.Min(dmg, def.OstyHp!.Value);
            def.OstyHp = Math.Max(0, def.OstyHp!.Value - dmg);
            ev.Add(new DuelEvent(EventKind.DamageToOsty, idx, dmg, null, Phase.Chain));
        }

        private static void JuggernautHits(DuelState s, int[] gains, List<DuelEvent> ev)
        {
            for (int p = 0; p < 2; p++)
                for (int g = 0; g < gains[p] && s[p].Get(Powers.Juggernaut) > 0; g++) PowerHit(s, 1 - p, s[p].Get(Powers.Juggernaut), ev);
        }

        /// <summary>
        /// Inferno's hits for the HP lost since the last call. They wait for the step both players' HP losses are in, so neither
        /// seat's hit lands in the middle of the other's cards. A hit here sets off nothing, so the order between players is moot.
        /// </summary>
        private static void AnswerLosses(DuelState s, List<DuelEvent> ev)
        {
            for (int p = 0; p < 2; p++)
            {
                foreach (int hit in s[p].InfernoDue) PowerHit(s, 1 - p, hit, ev);
                s[p].InfernoDue.Clear();
            }
        }

        /// <summary>Necro Mastery: the HP Osty lost comes out of the opponent too.</summary>
        private static void SettleOsty(DuelState s, List<DuelEvent> ev)
        {
            for (int p = 0; p < 2; p++)
            {
                int lost = s[p].OstyLost;
                s[p].OstyLost = 0;
                int times = s[p].Get(Powers.NecroMastery);
                if (lost > 0 && times > 0) PowerHit(s, 1 - p, lost * times, ev, unblockable: true);
            }
        }
    }
}
