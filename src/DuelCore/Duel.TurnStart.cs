using System;
using System.Collections.Generic;

namespace Sts2Pvp.DuelCore
{
    public sealed partial class Duel
    {
        /// <summary>
        /// Start of turn: turn counter +1, then, each step for both players before the next: block clears (unless Barricade) and
        /// turn-start block arrives, Poison ticks (unblockable) and counts down by 1, self powers, turn-start hits. Then death check.
        /// </summary>
        public TurnResult BeginTurn()
        {
            if (State.Outcome != DuelOutcome.Ongoing) throw new InvalidOperationException("Duel is over.");
            var ev = new List<DuelEvent>();
            State.StartTurn();
            ev.Add(new DuelEvent(EventKind.TurnStart, -1, State.Turn));
            for (int p = 0; p < 2; p++)
            {
                var f = State[p];
                f.LostThisTurn = 0;
                if (!State.Takes(p)) continue;
                if (f.Get(Powers.PaelsLegion) > 1) f.AddPower(Powers.PaelsLegion, -1);
                if (f.Block > 0 && f.Get(Powers.Barricade) <= 0 && f.Get(Powers.Blur) <= 0) { ev.Add(new DuelEvent(EventKind.BlockCleared, p, f.Block)); f.Block = 0; }
                if (f.Get(Powers.Blur) > 0) f.Set(Powers.Blur, f.Get(Powers.Blur) - 1);
                // Part of the start-of-turn state, so both screens show it at once. Turn 1's is in the starting Osty.
                int summon = f.Get(Powers.SummonNextTurn) + (State.OwnTurn(p) > 1 ? f.Get(Powers.SummonEachTurn) : 0);
                if (summon > 0) ApplySelf(State, p, new SummonOsty(summon), ev);
                f.Set(Powers.SummonNextTurn, 0);
            }
            var gains = new int[2]; // block gains, for Juggernaut
            for (int p = 0; p < 2; p++)
            {
                if (!State.Takes(p)) continue;
                var f = State[p];
                int start = f.Get(Powers.BlockNextTurn);
                if (start > 0) { f.Block += start; ev.Add(new DuelEvent(EventKind.GainBlock, p, start)); gains[p]++; }
                f.Set(Powers.BlockNextTurn, 0);
                int toric = f.Get(Powers.ToricToughness);
                if (toric > 0) { f.Block += toric; ev.Add(new DuelEvent(EventKind.GainBlock, p, toric)); gains[p]++; }
                f.Set(Powers.ToricToughness, f.Get(Powers.ToricToughnessLater));
                f.Set(Powers.ToricToughnessLater, 0);
                f.TongueUsed = false;
                if (f.Get(Powers.CrimsonMantle) > 0) { f.Block += f.Get(Powers.CrimsonMantle); gains[p]++; }
                // Shroud answers each of this turn start's Doom (Countdown's and Neurosurge's).
                if (f.Get(Powers.Countdown) > 0 && f.Get(Powers.Shroud) > 0) { f.Block += f.Get(Powers.Shroud); gains[p]++; }
                if (f.Get(Powers.Neurosurge) > 0 && f.Get(Powers.Shroud) > 0) { f.Block += f.Get(Powers.Shroud); gains[p]++; }
            }
            for (int p = 0; p < 2; p++)
            {
                if (!State.Takes(p)) continue;
                var f = State[p];
                int ticks = Math.Min(f.Poison, 1 + State[1 - p].Get(Powers.Accelerant));
                for (int t = 0; t < ticks; t++)
                {
                    int poison = f.Poison;
                    int dmg = Rules.SuddenDeathDoublesPoison && Rules.IsSuddenDeath(State.ClockTurn) ? poison * Rules.SuddenDeathDamageMultiplier : poison;
                    dmg = CapHpLoss(f, dmg);
                    int through = f.Lose(dmg);
                    f.Set(Powers.Poison, poison - 1);
                    ev.Add(new DuelEvent(EventKind.PoisonTick, p, dmg));
                    OnHpLost(State, p, through, ownTurn: true, ev);
                }
            }
            for (int p = 0; p < 2; p++)
            {
                if (!State.Takes(p)) continue;
                var f = State[p];
                int str = f.Get(Powers.DemonForm) + f.Get(Powers.Ritual);
                if (str > 0) ApplyPowerTo(f, p, Powers.Strength, str, ev, Phase.None);
                if (f.Get(Powers.WraithForm) > 0) ApplyPowerTo(f, p, Powers.Dexterity, -f.Get(Powers.WraithForm), ev, Phase.None);
                if (f.Get(Powers.NoxiousFumes) > 0) ApplyPowerTo(State[1 - p], 1 - p, Powers.Poison, f.Get(Powers.NoxiousFumes), ev, Phase.None);
                var foe = State[1 - p];
                if (f.Get(Powers.Countdown) > 0) ApplyPowerTo(foe, 1 - p, Powers.Doom, f.Get(Powers.Countdown), ev, Phase.None);
                if (f.Get(Powers.PrepTime) > 0) ApplyPowerTo(f, p, Powers.Vigor, f.Get(Powers.PrepTime), ev, Phase.None);
                if (f.Get(Powers.Neurosurge) > 0) ApplyPowerTo(f, p, Powers.Doom, f.Get(Powers.Neurosurge), ev, Phase.None);
                if (f.Get(Powers.CrimsonMantle) > 0) LoseHpNow(State, p, 1, true, ev);
                if (f.Get(Powers.Inferno) > 0) LoseHpNow(State, p, 1, true, ev); // the loss sets off the hit
                if (f.Get(Powers.ShadowStep) > 0) { f.AddPower(Powers.DoubleDamage, f.Get(Powers.ShadowStep)); f.Set(Powers.ShadowStep, 0); }
            }
            // Hits: Juggernaut for the block above, what the HP lost above set off, then Rolling Boulder.
            JuggernautHits(State, gains, ev);
            AnswerLosses(State, ev);
            for (int p = 0; p < 2; p++)
            {
                var f = State[p];
                if (!State.Takes(p) || f.Get(Powers.RollingBoulder) <= 0) continue;
                PowerHit(State, 1 - p, f.Get(Powers.RollingBoulder), ev);
                f.AddPower(Powers.RollingBoulder, 5);
            }
            SettleOsty(State, ev);
            DeathCheck(ev);
            return Finish(ev);
        }
    }
}
