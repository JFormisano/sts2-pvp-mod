using System;
using System.Collections.Generic;
using System.Linq;

namespace Sts2Pvp.DuelCore
{
    public enum EventKind
    {
        TurnStart, BlockCleared, PoisonTick, GainBlock, PowerChanged, LoseHp, Heal, OstySummoned,
        DamageBlocked, DamageToHp, DamageToOsty, DoomKill, SuddenDeathHpLoss, PowerExpired, Death, DuelEnded
    }

    /// <summary>One thing that happened during resolution, in order. For animation and for tests.</summary>
    public sealed record DuelEvent(EventKind Kind, int Player, int Amount = 0, string? Detail = null, Phase Phase = Phase.None);

    public sealed class TurnResult
    {
        public IReadOnlyList<DuelEvent> Events { get; }
        public DuelOutcome Outcome { get; }
        public string StateHash { get; }
        public TurnResult(IReadOnlyList<DuelEvent> events, DuelOutcome outcome, string hash) { Events = events; Outcome = outcome; StateHash = hash; }
    }

    public sealed class TiebreakResult
    {
        public DuelOutcome Outcome { get; }
        public int Hp0 { get; }
        public int Hp1 { get; }
        public IReadOnlyList<DuelEvent> Events { get; }
        public TiebreakResult(DuelOutcome o, int hp0, int hp1, IReadOnlyList<DuelEvent> ev) { Outcome = o; Hp0 = hp0; Hp1 = hp1; Events = ev; }
    }

    /// <summary>
    /// A duel between player 0 and player 1. Turn loop: BeginTurn() -> (planning, outside the engine) -> ResolveTurn(plays0, plays1).
    /// Pure and deterministic: same state + same plays always gives the same result and hash.
    /// </summary>
    public sealed class Duel
    {
        public DuelRules Rules { get; }
        public DuelState State { get; }

        public Duel(Fighter player0, Fighter player1, DuelRules? rules = null)
            : this(new DuelState(player0, player1), rules) { }

        public Duel(DuelState state, DuelRules? rules = null) { State = state; Rules = rules ?? new DuelRules(); }

        public DuelOutcome Outcome => State.Outcome;
        public string StateHash => State.ComputeHash();

        /// <summary>Start of turn: turn counter +1, block clears (unless Barricade), Poison ticks (unblockable) and counts down by 1, then death check.</summary>
        public TurnResult BeginTurn()
        {
            if (State.Outcome != DuelOutcome.Ongoing) throw new InvalidOperationException("Duel is over.");
            var ev = new List<DuelEvent>();
            State.Turn++;
            ev.Add(new DuelEvent(EventKind.TurnStart, -1, State.Turn));
            for (int p = 0; p < 2; p++)
            {
                var f = State[p];
                if (f.Block > 0 && f.Get(Powers.Barricade) <= 0 && f.Get(Powers.Blur) <= 0) { ev.Add(new DuelEvent(EventKind.BlockCleared, p, f.Block)); f.Block = 0; }
                if (f.Get(Powers.Blur) > 0) f.Set(Powers.Blur, f.Get(Powers.Blur) - 1);
                int summon = f.Get(Powers.SummonNextTurn);
                if (summon > 0) { ApplySelf(f, p, new SummonOsty(summon), ev); f.Set(Powers.SummonNextTurn, 0); }
            }
            for (int p = 0; p < 2; p++)
            {
                var f = State[p];
                int start = f.Get(Powers.Metallicize) + f.Get(Powers.Plating) + f.Get(Powers.BlockNextTurn);
                if (start > 0) { f.Block += start; ev.Add(new DuelEvent(EventKind.GainBlock, p, start)); }
                if (f.Get(Powers.Plating) > 0) f.Set(Powers.Plating, f.Get(Powers.Plating) - 1);
                f.Set(Powers.BlockNextTurn, 0);
            }
            for (int p = 0; p < 2; p++)
            {
                var f = State[p];
                int ticks = Math.Min(f.Poison, 1 + State[1 - p].Get(Powers.Accelerant));
                for (int t = 0; t < ticks; t++)
                {
                    int poison = f.Poison;
                    int dmg = Rules.SuddenDeathDoublesPoison && Rules.IsSuddenDeath(State.Turn) ? poison * Rules.SuddenDeathDamageMultiplier : poison;
                    dmg = CapHpLoss(f, dmg);
                    f.Hp = Math.Max(0, f.Hp - dmg);
                    f.Set(Powers.Poison, poison - 1);
                    ev.Add(new DuelEvent(EventKind.PoisonTick, p, dmg));
                }
            }
            for (int p = 0; p < 2; p++)
            {
                var f = State[p];
                int str = f.Get(Powers.DemonForm) + f.Get(Powers.Ritual);
                if (str > 0) ApplyPowerTo(f, p, Powers.Strength, str, ev, Phase.None);
                if (f.Get(Powers.WraithForm) > 0) ApplyPowerTo(f, p, Powers.Dexterity, -f.Get(Powers.WraithForm), ev, Phase.None);
                if (f.Get(Powers.NoxiousFumes) > 0) ApplyPowerTo(State[1 - p], 1 - p, Powers.Poison, f.Get(Powers.NoxiousFumes), ev, Phase.None);
            }
            DeathCheck(ev);
            return Finish(ev);
        }

        /// <summary>
        /// Resolves one simultaneous turn: (1) block, (2) self powers and self HP changes, (3) attack chains, (4) death check,
        /// (5) end of turn: Doom, sudden-death HP loss, debuff countdown, final death check.
        /// Each list is that player's plays in play order. "Now" effects in plays are ignored here (already applied by the game).
        /// </summary>
        public TurnResult ResolveTurn(IReadOnlyList<Play> plays0, IReadOnlyList<Play> plays1)
        {
            if (State.Outcome != DuelOutcome.Ongoing) throw new InvalidOperationException("Duel is over.");
            if (State.Turn < 1) throw new InvalidOperationException("Call BeginTurn() first.");
            var ev = new List<DuelEvent>();
            ResolveCore(State, Rules, new[] { plays0 ?? Array.Empty<Play>(), plays1 ?? Array.Empty<Play>() }, ev, stopOnDeath: true, endOfTurn: true);
            return Finish(ev);
        }

        /// <summary>
        /// Act 3 tiebreaker: both fighters reset to max HP, no block or powers (Osty and max HP kept), one turn with the whole deck as plays;
        /// more HP afterwards wins, equal HP is a draw. Does not touch this duel's state.
        /// </summary>
        public static TiebreakResult RunTiebreaker(Fighter player0, Fighter player1, IReadOnlyList<Play> plays0, IReadOnlyList<Play> plays1, DuelRules? rules = null)
        {
            rules ??= new DuelRules();
            var s = new DuelState(ResetForTiebreak(player0), ResetForTiebreak(player1)) { Turn = 1 };
            var ev = new List<DuelEvent>();
            ResolveCore(s, rules, new[] { plays0 ?? Array.Empty<Play>(), plays1 ?? Array.Empty<Play>() }, ev, stopOnDeath: false, endOfTurn: true);
            int h0 = s[0].Hp, h1 = s[1].Hp;
            var o = h0 > h1 ? DuelOutcome.Player0Wins : h1 > h0 ? DuelOutcome.Player1Wins : DuelOutcome.Draw;
            return new TiebreakResult(o, h0, h1, ev);
        }

        private static Fighter ResetForTiebreak(Fighter f)
        {
            var c = new Fighter(f.MaxHp, f.OstyHp.HasValue ? Math.Max(f.OstyHp.Value, 0) : (int?)null);
            return c;
        }

        // ---------------------------------------------------------------- internals

        private TurnResult Finish(List<DuelEvent> ev)
        {
            if (State.Outcome != DuelOutcome.Ongoing) ev.Add(new DuelEvent(EventKind.DuelEnded, -1, (int)State.Outcome));
            return new TurnResult(ev, State.Outcome, State.ComputeHash());
        }

        private void DeathCheck(List<DuelEvent> ev) => State.Outcome = CheckDeaths(State, ev);

        private static DuelOutcome CheckDeaths(DuelState s, List<DuelEvent> ev)
        {
            bool d0 = s[0].IsDead, d1 = s[1].IsDead;
            if (d0) ev.Add(new DuelEvent(EventKind.Death, 0));
            if (d1) ev.Add(new DuelEvent(EventKind.Death, 1));
            if (d0 && d1) return DuelOutcome.Draw;
            if (d0) return DuelOutcome.Player1Wins;
            if (d1) return DuelOutcome.Player0Wins;
            return DuelOutcome.Ongoing;
        }

        /// <summary>
        /// Shared resolution used by real turns, the tiebreaker and the preview.
        /// stopOnDeath: step 4 ends the duel immediately if someone is dead. endOfTurn: run step 5.
        /// </summary>
        internal static void ResolveCore(DuelState s, DuelRules rules, IReadOnlyList<Play>[] plays, List<DuelEvent> ev, bool stopOnDeath, bool endOfTurn)
        {
            // Step 0: self effects of turn-start triggers, so e.g. a relic's Dexterity counts for this turn's block.
            // Temporary Dexterity is here too: applied after block it would never do anything.
            for (int p = 0; p < 2; p++)
                foreach (var play in plays[p])
                    foreach (var e in play.Effects.Where(x => x.Phase == Phase.SelfPower && (play.TurnStart || IsTempDexterity(x))))
                        ApplySelf(s[p], p, e, ev);

            // Step 1: block, both players (independent, so order between players is irrelevant).
            for (int p = 0; p < 2; p++)
                foreach (var e in Flatten(plays[p].Where(x => !x.TurnEnd).ToList(), Phase.Block))
                    if (e is GainBlock gb) ApplyBlock(s[p], p, gb, rules, ev);

            // Step 2: self powers, self HP loss/heal, Osty summon, in play order.
            for (int p = 0; p < 2; p++)
                foreach (var e in Flatten(plays[p].Where(x => !x.TurnStart).ToList(), Phase.SelfPower))
                    if (!IsTempDexterity(e)) ApplySelf(s[p], p, e, ev);

            // Step 3: attack chains. Offense (Strength, Weak) and Body Slam block are read once, now: debuffs the opponent applies
            // this turn only bite from next turn, and the two chains don't affect each other, so they can run one after the other.
            var offense = new (int Str, int Weak, int Block)[2];
            for (int p = 0; p < 2; p++) offense[p] = (s[p].Strength, s[p].Weak, s[p].Block);
            // End-of-turn block still protects against this turn's attacks, as in the base game.
            for (int p = 0; p < 2; p++)
                foreach (var e in Flatten(plays[p].Where(x => x.TurnEnd).ToList(), Phase.Block))
                    if (e is GainBlock late) ApplyBlock(s[p], p, late, rules, ev);
            for (int p = 0; p < 2; p++)
            foreach (var play in plays[p].OrderBy(x => x.TurnEnd)) // stable: cards keep their order
            {
                // Vigor covers every hit of one card: the next one with a powered attack.
                bool attack = play.Effects.Any(x => x is Damage { Unpowered: false });
                int vigor = attack ? s[p].Get(Powers.Vigor) : 0;
                if (vigor > 0) s[p].Set(Powers.Vigor, 0);
                foreach (var e in Flatten(new[] { play }, Phase.Chain))
                {
                    int o = 1 - p;
                    if (e is ApplyPower { Power: Powers.StrengthSap } sap)
                    {
                        ApplyPowerTo(s[o], o, Powers.Strength, -sap.Amount, ev, Phase.Chain);
                        s[o].AddPower(Powers.StrengthSap, sap.Amount);
                        s[o].Fresh[Powers.StrengthSap] = (s[o].Fresh.TryGetValue(Powers.StrengthSap, out var had) ? had : 0) + sap.Amount;
                    }
                    else if (e is ApplyPower ap) ApplyPowerTo(s[o], o, ap.Power, ap.Amount, ev, Phase.Chain);
                    else if (e is Damage d) ApplyDamageEffect(s, p, o, d, offense[p], d.Unpowered ? 0 : vigor, rules, ev);
                }
            }

            // Step 4: death check.
            var outcome = CheckDeaths(s, ev);
            var deadAfterChains = new[] { s[0].IsDead, s[1].IsDead };
            if (outcome != DuelOutcome.Ongoing && stopOnDeath) { s.Outcome = outcome; return; }
            if (!endOfTurn) { return; }

            // Step 5: end of turn. Doom first, then sudden-death HP loss, then debuffs count down, then final death check.
            for (int p = 0; p < 2; p++)
            {
                var f = s[p];
                if (f.DoomLethal) { ev.Add(new DuelEvent(EventKind.DoomKill, p, f.Doom)); f.Hp = 0; }
            }
            int sd = rules.SuddenDeathHpLoss(s.Turn);
            if (sd > 0)
                for (int p = 0; p < 2; p++)
                {
                    s[p].Hp = Math.Max(0, s[p].Hp - sd);
                    ev.Add(new DuelEvent(EventKind.SuddenDeathHpLoss, p, sd));
                }
            for (int p = 0; p < 2; p++) CountDown(s[p], p, ev);
            var final = CheckDeaths(s, new List<DuelEvent>(0));
            // Step 4 already reported anyone dead by then; report only new deaths from step 5.
            for (int p = 0; p < 2; p++)
                if (s[p].IsDead && !deadAfterChains[p]) ev.Add(new DuelEvent(EventKind.Death, p));
            if (stopOnDeath) s.Outcome = final;
        }

        /// <summary>Intangible: no single hit or HP loss takes more than 1.</summary>
        private static int CapHpLoss(Fighter f, int amount) => f.Get(Powers.Intangible) > 0 && amount > 1 ? 1 : amount;

        private static bool IsTempDexterity(Effect e) => e is ApplyPower { Power: Powers.TempDexterity, Target: PowerTarget.Self };

        private static IEnumerable<Effect> Flatten(IReadOnlyList<Play> plays, Phase phase)
        {
            foreach (var play in plays)
                foreach (var e in play.Effects)
                    if (e.Timing == Timing.Later && e.Phase == phase) yield return e;
        }

        private static void ApplyBlock(Fighter f, int p, GainBlock block, DuelRules rules, List<DuelEvent> ev)
        {
            double v = block.Amount + (block.Unpowered ? 0 : f.Dexterity);
            if (f.Frail > 0 && !block.Unpowered) v *= rules.FrailMultiplier;
            int gained = Math.Max(0, (int)Math.Floor(v));
            f.Block += gained;
            ev.Add(new DuelEvent(EventKind.GainBlock, p, gained, null, Phase.Block));
        }

        private static void ApplySelf(Fighter f, int p, Effect e, List<DuelEvent> ev)
        {
            switch (e)
            {
                case ApplyPower ap when ap.Power == Powers.FlexPotion:
                    ApplyPowerTo(f, p, Powers.Strength, ap.Amount, ev, Phase.SelfPower);
                    f.AddPower(Powers.FlexPotion, ap.Amount); break;
                case ApplyPower ap when ap.Power == Powers.TempDexterity:
                    ApplyPowerTo(f, p, Powers.Dexterity, ap.Amount, ev, Phase.SelfPower);
                    f.AddPower(Powers.TempDexterity, ap.Amount); break;
                case ApplyPower ap: ApplyPowerTo(f, p, ap.Power, ap.Amount, ev, Phase.SelfPower); break;
                case LoseHp l:
                    int lost = CapHpLoss(f, Math.Max(0, l.Amount));
                    f.Hp = Math.Max(0, f.Hp - lost);
                    ev.Add(new DuelEvent(EventKind.LoseHp, p, lost, null, Phase.SelfPower)); break;
                case Heal h:
                    int healed = Math.Max(0, Math.Min(h.Amount, f.MaxHp - f.Hp));
                    f.Hp += healed;
                    ev.Add(new DuelEvent(EventKind.Heal, p, healed, null, Phase.SelfPower)); break;
                case HealOsty ho when f.OstyAlive:
                    int mended = Math.Max(0, Math.Min(ho.Amount, f.OstyMaxHp - f.OstyHp!.Value));
                    f.OstyHp += mended;
                    ev.Add(new DuelEvent(EventKind.Heal, p, mended, "Osty", Phase.SelfPower)); break;
                case SummonOsty so:
                    f.OstyMaxHp = f.OstyAlive ? f.OstyMaxHp + so.Hp : so.Hp;
                    f.OstyHp = f.OstyAlive ? f.OstyHp!.Value + so.Hp : so.Hp;
                    f.Set(Powers.DieForYou, 1);
                    ev.Add(new DuelEvent(EventKind.OstySummoned, p, so.Hp, null, Phase.SelfPower)); break;
            }
        }

        private static void ApplyPowerTo(Fighter f, int p, string power, int amount, List<DuelEvent> ev, Phase phase)
        {
            f.AddPower(power, amount);
            ev.Add(new DuelEvent(EventKind.PowerChanged, p, amount, power, phase));
        }

        private static void ApplyDamageEffect(DuelState s, int attackerIdx, int defIdx, Damage d, (int Str, int Weak, int Block) off, int vigor, DuelRules rules, List<DuelEvent> ev)
        {
            var def = s[defIdx];
            for (int hit = 0; hit < Math.Max(1, d.Hits); hit++)
            {
                int baseDmg = d.Source == DamageSource.OwnBlock ? off.Block : d.Base;
                var atk = s[attackerIdx];
                baseDmg += vigor;
                double v = baseDmg + (d.Unpowered ? 0 : off.Str * d.StrengthMultiplier);
                if (!d.Unpowered && off.Weak > 0) v *= rules.WeakMultiplier;
                if (!d.Unpowered && d.Target != DamageTarget.OpponentOsty && def.Vulnerable > 0) v *= rules.VulnerableMultiplier;
                int dmg = Math.Max(0, (int)Math.Floor(v));
                // Card damage only: relic, potion and orb damage (all Unpowered) is not doubled.
                if (rules.IsSuddenDeath(s.Turn) && !d.Unpowered) dmg *= rules.SuddenDeathDamageMultiplier;

                if (d.Target == DamageTarget.Opponent || d.Target == DamageTarget.Both)
                {
                    int hpBefore = def.Hp;
                    HitFighter(def, defIdx, dmg, d.Unblockable, d.Unpowered, ev);
                    if (!d.Unpowered && def.Hp < hpBefore && atk.Get(Powers.Envenom) > 0)
                        ApplyPowerTo(def, defIdx, Powers.Poison, atk.Get(Powers.Envenom), ev, Phase.Chain);
                    int thorns = def.Get(Powers.Thorns) + def.Get(Powers.FlameBarrier);
                    if (thorns > 0 && dmg > 0 && !d.Unblockable && !d.Unpowered) HitFighter(atk, attackerIdx, thorns, false, true, ev);
                }
                if (d.Target == DamageTarget.OpponentOsty || d.Target == DamageTarget.Both) HitOsty(def, defIdx, dmg, ev);
            }
        }

        /// <summary>Block absorbs first (unless unblockable). The unblocked rest goes to Osty if the damage is a powered card attack (not Unblockable or Unpowered) and the fighter has DieForYou and a live Osty (overkill on Osty is lost), else to HP.</summary>
        private static void HitFighter(Fighter def, int idx, int dmg, bool unblockable, bool unpowered, List<DuelEvent> ev)
        {
            if (dmg <= 0) return;
            dmg = CapHpLoss(def, dmg);
            if (!unblockable && def.Block > 0)
            {
                int absorbed = Math.Min(def.Block, dmg);
                def.Block -= absorbed; dmg -= absorbed;
                ev.Add(new DuelEvent(EventKind.DamageBlocked, idx, absorbed, null, Phase.Chain));
            }
            if (dmg <= 0) return;
            if (!unblockable && !unpowered && def.Get(Powers.DieForYou) > 0 && def.OstyAlive) HitOsty(def, idx, dmg, ev);
            else if (def.Get(Powers.Buffer) > 0)
            {
                def.Set(Powers.Buffer, def.Get(Powers.Buffer) - 1);
                ev.Add(new DuelEvent(EventKind.PowerChanged, idx, -1, Powers.Buffer, Phase.Chain));
            }
            else
            {
                def.Hp = Math.Max(0, def.Hp - dmg);
                ev.Add(new DuelEvent(EventKind.DamageToHp, idx, dmg, null, Phase.Chain));
            }
        }

        private static void HitOsty(Fighter def, int idx, int dmg, List<DuelEvent> ev)
        {
            if (dmg <= 0 || !def.OstyAlive) return;
            def.OstyHp = Math.Max(0, def.OstyHp!.Value - dmg);
            ev.Add(new DuelEvent(EventKind.DamageToOsty, idx, dmg, null, Phase.Chain));
        }

        private static void CountDown(Fighter f, int p, List<DuelEvent> ev)
        {
            foreach (var name in new[] { Powers.Weak, Powers.Vulnerable, Powers.Frail })
            {
                int stacks = f.Get(name);
                if (stacks <= 0) continue;
                f.Fresh.TryGetValue(name, out int fresh);
                if (stacks - fresh > 0)
                {
                    f.Set(name, stacks - 1);
                    ev.Add(new DuelEvent(EventKind.PowerChanged, p, -1, name));
                    if (stacks - 1 == 0) ev.Add(new DuelEvent(EventKind.PowerExpired, p, 0, name));
                }
            }
            int regen = f.Get(Powers.Regen);
            if (regen > 0 && !f.IsDead)
            {
                int healed = Math.Max(0, Math.Min(regen, f.MaxHp - f.Hp));
                f.Hp += healed;
                ev.Add(new DuelEvent(EventKind.Heal, p, healed));
                f.Set(Powers.Regen, regen - 1);
            }
            f.Set(Powers.FlameBarrier, 0);
            int dex = f.Get(Powers.TempDexterity);
            if (dex > 0) { f.AddPower(Powers.Dexterity, -dex); f.Set(Powers.TempDexterity, 0); }
            f.Fresh.TryGetValue(Powers.StrengthSap, out int newSap);
            int oldSap = f.Get(Powers.StrengthSap) - newSap;
            if (oldSap > 0) { f.AddPower(Powers.Strength, oldSap); f.Set(Powers.StrengthSap, newSap); }
            int flex = f.Get(Powers.FlexPotion);
            if (flex > 0) { f.AddPower(Powers.Strength, -flex); f.Set(Powers.FlexPotion, 0); }
            if (f.Get(Powers.Intangible) > 0) f.Set(Powers.Intangible, f.Get(Powers.Intangible) - 1);
            f.Fresh.Clear();
        }
    }
}
