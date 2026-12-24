using System;
using System.Collections.Generic;
using System.Linq;

namespace Sts2Pvp.DuelCore
{
    public enum EventKind
    {
        TurnStart, BlockCleared, PoisonTick, GainBlock, PowerChanged, LoseHp, Heal, OstySummoned,
        DamageBlocked, DamageToHp, DamageToOsty, DoomKill, SuddenDeathHpLoss, PowerExpired, Death, DuelEnded, KillReward,
        /// <summary>Died without damage saying so: Sacrifice on Osty (Detail "Osty"), or The Gambit. Amount is the HP left, above 0 after Lizard Tail.</summary>
        Felled
        }

    /// <summary>One thing that happened during resolution, in order. For animation and for tests.</summary>
    public sealed record DuelEvent(EventKind Kind, int Player, int Amount = 0, string? Detail = null, Phase Phase = Phase.None)
    {
        /// <summary>The resolution step it happened in, for playing a turn back: block, self powers or attacks; None for the rest.</summary>
        public Phase Stage { get; init; }
        /// <summary>Whose play caused it, or -1 if none in particular.</summary>
        public int By { get; init; } = -1;
        /// <summary>That play's place in <see cref="TurnResult.Plays"/>.</summary>
        public int PlayIndex { get; init; } = -1;
    }

    public sealed class TurnResult
    {
        public IReadOnlyList<DuelEvent> Events { get; }
        public DuelOutcome Outcome { get; }
        public string StateHash { get; }
        /// <summary>The state the turn was resolved from, and both players' plays; null for a turn start.</summary>
        public DuelState? Start { get; init; }
        public IReadOnlyList<Play>[]? Plays { get; init; }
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
                int summon = f.Get(Powers.SummonNextTurn);
                if (summon > 0) { ApplySelf(State, p, new SummonOsty(summon), ev); f.Set(Powers.SummonNextTurn, 0); }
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
            var start = State.Clone();
            var plays = new[] { plays0 ?? Array.Empty<Play>(), plays1 ?? Array.Empty<Play>() };
            ResolveCore(State, Rules, plays, ev, stopOnDeath: true, endOfTurn: true);
            // Max HP from a kill is the killer's at once, as in the base game: it counts if a drawn duel goes to the tiebreaker.
            // Done here and not in ResolveCore, so a planning preview never raises it.
            foreach (var kill in ev.Where(x => x.Kind == EventKind.KillReward && x.Detail == KillReward.MaxHp.ToString()).ToList())
                State[kill.Player].MaxHp += kill.Amount;
            var r = Finish(ev);
            return new TurnResult(r.Events, r.Outcome, r.StateHash) { Start = start, Plays = plays };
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
        internal static void ResolveCore(DuelState s, DuelRules rules, IReadOnlyList<Play>[] plays, List<DuelEvent> ev, bool stopOnDeath, bool endOfTurn,
            Dictionary<(int Player, int Play), int>? measure = null, int[]? atAttacks = null)
        {
            // atAttacks: stop just before the attack chains and report each side's block there (the planning preview's block number).
            if (s.IsExtraTurn) plays = new[] { s.Takes(0) ? plays[0] : Array.Empty<Play>(), s.Takes(1) ? plays[1] : Array.Empty<Play>() };
            // Some cards turn the damage they deal into block or Doom, and block (and Undying Sigil) must know the number before
            // the chains run. A dry run on a copy of the board measures it; "measure" is set only inside that dry run.
            var dealtBy = new Dictionary<(int Player, int Play), int>();
            if (measure == null && plays.Any(side => side.Any(x => x.Effects.Any(e => e is Damage { Then: not DamageRider.None }))))
                ResolveCore(s.Clone(), rules, plays, new List<DuelEvent>(), stopOnDeath: false, endOfTurn: false, dealtBy);
            int Measured(int p, int i, DamageRider rider) =>
                plays[p][i].Effects.Any(e => e is Damage d && d.Then == rider) && dealtBy.TryGetValue((p, i), out var n) ? n : 0;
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

            // Step 1: block, both players (independent, so order between players is irrelevant).
            // Dexterity and the powers that change block (Fasten, Parry, Unmovable) apply here, in play order, so they cover only
            // what comes after them, as in the base game.
            for (int p = 0; p < 2; p++)
            {
                var f = s[p];
                int cardBlocks = 0;
                for (int i = 0; i < plays[p].Count; i++)
                {
                    var play = plays[p][i];
                    if (play.TurnEnd) continue;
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
            }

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

            // Step 3: attack chains. Juggernaut goes first, once all block is in, so the order between players doesn't matter. Offense (Strength, Weak) and Body Slam block are read once, now: debuffs the opponent applies
            // this turn only bite from next turn, and the two chains don't affect each other, so they can run one after the other.
            var offense = new Offense[2];
            for (int p = 0; p < 2; p++) offense[p] = new Offense { Str = s[p].Strength, Weak = s[p].Weak, Block = s[p].Block, Vulnerable = s[p].Vulnerable, Debilitate = s[p].Get(Powers.Debilitate), Shrink = s[p].Get(Powers.Shrink) };
            from = ev.Count;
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
            // Juggernaut answers every block gain; its hits wait until Shroud's block below is in too.
            var gains = new int[2];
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
            from = ev.Count;
            JuggernautHits(s, gains, ev);
            AnswerLosses(s, ev);
            Mark(ev, from, Phase.Chain);
            for (int p = 0; p < 2; p++)
            if (s[p].Get(Powers.RedSkull) > 0 && s[p].Hp * 2 <= s[p].MaxHp) offense[p].Str += 3;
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
            if (atAttacks != null) { atAttacks[0] = s[0].Block; atAttacks[1] = s[1].Block; return; }
            // What an attack sets off against the attacker (Thorns, Reflect, Sic Em) waits until both chains are done, for the same reason.
            var later = new List<Action>();
            var endBlock = new[] { s[0].Block, s[1].Block };
            var attacked = new bool[2];
            var shivved = new bool[2];
            var monologue = new int[2];
            from = ev.Count;
            SettleOsty(s, ev);
            Mark(ev, from, Phase.Chain);
            for (int p = 0; p < 2; p++)
            foreach (var (play, index) in plays[p].Select((x, i) => (x, i)).OrderBy(x => x.x.TurnEnd)) // stable: cards keep their order
            {
                int mark = ev.Count;
                // Strangle and Oblivion bite on every card played after the one that applied them.
                var victim = s[1 - p];
                if (!play.TurnStart && !play.TurnEnd && !play.Has(PlayTraits.Potion | PlayTraits.Trigger))
                {
                    if (victim.Get(Powers.Strangle) > 0) LoseHpNow(s, 1 - p, victim.Get(Powers.Strangle), false, ev);
                    if (victim.Get(Powers.Oblivion) > 0) ApplyPowerTo(victim, 1 - p, Powers.Doom, victim.Get(Powers.Oblivion), ev, Phase.Chain);
                }
                // Vigor covers every hit of one card: the next one with a powered attack.
                bool attack = play.Effects.Any(x => x is Damage { Unpowered: false });
                bool isCard = !play.TurnStart && !play.TurnEnd && !play.Has(PlayTraits.Potion | PlayTraits.Trigger);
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
                int lamp = 1;
                if (isCard && s[p].Get(Powers.UnsettlingLamp) > 0 && play.Effects.Any(x => x is ApplyPower { Target: PowerTarget.Opponent } a && IsDebuff(a.Power) || x is Damage { Then: DamageRider.Doom }))
                { lamp = 2; s[p].Set(Powers.UnsettlingLamp, 0); }
                foreach (var cond in play.Effects.OfType<DamageIfBlock>())
                    if (endBlock[p] >= cond.MinBlock) PowerHit(s, 1 - p, cond.Amount, ev);
                foreach (var e in Flatten(new[] { play }, Phase.Chain))
                {
                    int o = 1 - p;
                    if (e is ApplyPower { Power: Powers.StrengthSap } sap)
                    {
                        ApplyPowerTo(s[o], o, Powers.Strength, -sap.Amount, ev, Phase.Chain);
                        s[o].AddPower(Powers.StrengthSap, sap.Amount);
                        s[o].Fresh[Powers.StrengthSap] = (s[o].Fresh.TryGetValue(Powers.StrengthSap, out var had) ? had : 0) + sap.Amount;
                    }
                    else if (e is ApplyPower { Target: PowerTarget.Opponent } && play.TurnStart) continue; // done in step 0
                    else if (e is ApplyPower ap)
                    {
                        // Hang doubles what is already there, and is at least 2.
                        int amount = ap.Power == Powers.Hang ? Math.Max(2, s[o].Get(Powers.Hang)) : ap.Amount * (IsDebuff(ap.Power) ? lamp : 1);
                        ApplyPowerTo(s[o], o, ap.Power, amount, ev, Phase.Chain);
                        if (IsDebuff(ap.Power) && s[p].Get(Powers.SleightOfFlesh) > 0) PowerHit(s, o, s[p].Get(Powers.SleightOfFlesh), ev);
                    }
                    else if (e is Damage d)
                    {
                        int hurtOsty = s[o].OstyHp ?? 0;
                        bool wasAlive = !s[o].IsDead;
                        var (dealt, over) = ApplyDamageEffect(s, p, o, d, offense[p], d.Unpowered ? 0 : vigor + extra, d.Unpowered ? 1 : boost, rules, ev, later);
                        // Only the hit that takes them from alive to dead: not a later one, a relic, Doom or a revived Lizard Tail.
                        if (d.OnKill != KillReward.None && wasAlive && s[o].IsDead)
                            ev.Add(new DuelEvent(EventKind.KillReward, p, d.OnKillAmount, d.OnKill.ToString(), Phase.Chain));
                        if (measure != null && d.Then != DamageRider.None)
                            measure[(p, index)] = (measure.TryGetValue((p, index), out var sofar) ? sofar : 0) + dealt
                                + (d.Then == DamageRider.Block ? over : 0); // Fisticuffs counts overkill too; Blight Strike doesn't
                        if (d.Then == DamageRider.Doom && dealt > 0)
                        {
                            ApplyPowerTo(s[o], o, Powers.Doom, dealt * lamp, ev, Phase.Chain);
                            if (s[p].Get(Powers.SleightOfFlesh) > 0) PowerHit(s, o, s[p].Get(Powers.SleightOfFlesh), ev);
                        }
                        int summon = play.Has(PlayTraits.OstyAttack) ? s[o].Get(Powers.SicEm) : 0, who = p;
                        if (summon > 0) later.Add(() => ApplySelf(s, who, new SummonOsty(summon), ev));
                    }
                }
                // Monologue: the cards after it each add Strength for the rest of this turn.
                if (isCard && monologue[p] > 0) offense[p].Str += monologue[p];
                monologue[p] += play.Effects.OfType<ApplyPower>().Where(x => x.Power == Powers.Monologue).Sum(x => x.Amount);
                Mark(ev, mark, Phase.Chain, p, index);
            }

            from = ev.Count;
            foreach (var backlash in later) backlash();
            AnswerLosses(s, ev); // both sides' Thorns and Reflect land before either Inferno answers
            SettleOsty(s, ev);
            Mark(ev, from, Phase.Chain);

            // Step 4: death check.
            var outcome = CheckDeaths(s, ev);
            var deadAfterChains = new[] { s[0].IsDead, s[1].IsDead };
            if (outcome != DuelOutcome.Ongoing && stopOnDeath) { s.Outcome = outcome; return; }
            if (!endOfTurn) { return; }

            // Step 5: end of turn. Doom first, then sudden-death HP loss, then debuffs count down, then final death check.
            for (int p = 0; p < 2; p++)
            {
                var f = s[p];
                if (s.Takes(p) && f.DoomLethal) { ev.Add(new DuelEvent(EventKind.DoomKill, p, f.Doom)); f.Kill(); }
            }
            int sd = s.IsExtraTurn ? 0 : rules.SuddenDeathHpLoss(s.ClockTurn);
            if (sd > 0)
                for (int p = 0; p < 2; p++)
                {
                    int loss = CapHpLoss(s[p], sd); // Intangible caps every HP loss, sudden death included
                    s[p].Hp = Math.Max(0, s[p].Hp - loss);
                    ev.Add(new DuelEvent(EventKind.SuddenDeathHpLoss, p, loss));
                }
            for (int p = 0; p < 2; p++)
            {
                if (!s.Takes(p)) continue;
                var f = s[p];
                if (f.Get(Powers.Demise) > 0) LoseHpNow(s, p, f.Get(Powers.Demise), true, ev);
            }
            // Both sides' Demise comes before any hit, so a revive or heal between them can't depend on the seat.
            AnswerLosses(s, ev);
            for (int p = 0; p < 2; p++)
            {
                if (!s.Takes(p)) continue;
                var f = s[p];
                if (f.Get(Powers.TheBomb) == 1) PowerHit(s, 1 - p, 40, ev);
                if (f.Get(Powers.TheBomb) > 0) f.AddPower(Powers.TheBomb, -1);
            }
            SettleOsty(s, ev);
            // Extra turns (Ambergris): what was drunk this turn is owed now, and one owed turn is played next, as in the base game.
            for (int p = 0; p < 2; p++)
            {
                var f = s[p];
                f.AddPower(Powers.ExtraTurnDue, f.Get(Powers.ExtraTurnLater));
                f.Set(Powers.ExtraTurnLater, 0);
                if (f.Get(Powers.ExtraTurnDue) > 0 && !f.IsDead) { s.OweExtraTurn(p); f.AddPower(Powers.ExtraTurnDue, -1); }
            }
            // Weak, Vulnerable and Frail tick once a round, so not between a turn and the extra turn that follows it.
            bool roundOver = !s.ExtraNext(0) && !s.ExtraNext(1);
            for (int p = 0; p < 2; p++)
                if (s.Takes(p)) CountDown(s[p], p, ev, roundOver);
                else
                {
                    // Their turn didn't happen: only what ends with the other side's turn goes.
                    foreach (var gone in new[] { Powers.Strangle, Powers.Oblivion, Powers.SicEm }) s[p].Set(gone, 0);
                    if (roundOver) { CountDownDebuffs(s[p], p, ev); s[p].Fresh.Clear(); }
                }
            var final = CheckDeaths(s, new List<DuelEvent>(0));
            // Step 4 already reported anyone dead by then; report only new deaths from step 5.
            for (int p = 0; p < 2; p++)
                if (s[p].IsDead && !deadAfterChains[p]) ev.Add(new DuelEvent(EventKind.Death, p));
            if (stopOnDeath) s.Outcome = final;
        }

        /// <summary>Notes the step, and the play, behind the events added since <paramref name="from"/>.</summary>
        private static void Mark(List<DuelEvent> ev, int from, Phase stage, int by = -1, int play = -1)
        {
            for (int i = from; i < ev.Count; i++)
                if (ev[i].Stage == Phase.None) ev[i] = ev[i] with { Stage = stage, By = by, PlayIndex = play };
        }

        /// <summary>Intangible: no single hit or HP loss takes more than 1.</summary>
        private static int CapHpLoss(Fighter f, int amount) => f.Get(Powers.Intangible) > 0 && amount > 1 ? 1 : amount;

        private struct Offense { public int Str, Weak, Block, Vulnerable, Debilitate, Shrink; public bool Halved; }

        private static void LoseHpNow(DuelState s, int p, int amount, bool ownTurn, List<DuelEvent> ev)
        {
            var f = s[p];
            int lost = CapHpLoss(f, amount);
            int through = f.Lose(lost);
            if (!ownTurn) f.Incoming += lost;
            ev.Add(new DuelEvent(EventKind.LoseHp, p, lost));
            OnHpLost(s, p, through, ownTurn, ev);
        }

        /// <summary>Powers that answer lost HP. <paramref name="ownTurn"/>: the owner's own cards, powers or Poison, not the opponent's.</summary>
        private static void OnHpLost(DuelState s, int p, int lost, bool ownTurn, List<DuelEvent> ev)
        {
            var f = s[p];
            if (lost <= 0) return;
            if (f.Get(Powers.SelfFormingClay) > 0) f.AddPower(Powers.BlockNextTurn, 3);
            if (!ownTurn) return;
            if (f.Get(Powers.Rupture) > 0) f.AddPower(Powers.Strength, f.Get(Powers.Rupture));
            if (f.Get(Powers.Inferno) > 0) f.InfernoDue.Add(f.Get(Powers.Inferno));
            Tongue(f, p, lost, ev);
        }

        private static void Tongue(Fighter f, int p, int lost, List<DuelEvent> ev)
        {
            if (lost <= 0 || f.TongueUsed || f.Hp <= 0 || f.Get(Powers.DemonTongue) <= 0) return;
            f.TongueUsed = true;
            int healed = Math.Min(lost, f.MaxHp - f.Hp);
            f.Hp += healed;
            ev.Add(new DuelEvent(EventKind.Heal, p, healed));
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

        private static void JuggernautHits(DuelState s, int[] gains, List<DuelEvent> ev)
        {
            for (int p = 0; p < 2; p++)
                for (int g = 0; g < gains[p] && s[p].Get(Powers.Juggernaut) > 0; g++) PowerHit(s, 1 - p, s[p].Get(Powers.Juggernaut), ev);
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

        private static bool IsAttack(Play play) => play.Has(PlayTraits.Attack) || play.Effects.Any(x => x is Damage { Unpowered: false });

        private static bool IsBlockPower(ApplyPower ap) => ap.Target == PowerTarget.Self &&
            ap.Power is Powers.Shadowmeld or Powers.Fasten or Powers.Parry or Powers.Unmovable or Powers.ToricToughness;

        private static bool IsDebuff(string power) =>
            power is Powers.Vulnerable or Powers.Weak or Powers.Frail or Powers.Poison or Powers.Doom or Powers.Strangle
                or Powers.Oblivion or Powers.Hang or Powers.Conqueror or Powers.Demise or Powers.SicEm or Powers.Debilitate or Powers.Shrink;

        private static bool IsDexterity(Effect e) =>
            e is ApplyPower { Power: Powers.Dexterity or Powers.TempDexterity or Powers.BeltBuckle, Target: PowerTarget.Self };

        private static IEnumerable<Effect> Flatten(IReadOnlyList<Play> plays, Phase phase)
        {
            foreach (var play in plays)
                foreach (var e in play.Effects)
                    if (e.Timing == Timing.Later && e.Phase == phase) yield return e;
        }

        private static void ApplyBlock(Fighter f, int p, GainBlock block, DuelRules rules, List<DuelEvent> ev, int times = 1)
        {
            double v = block.Amount + (block.Unpowered ? 0 : f.Dexterity);
            if (f.Frail > 0 && !block.Unpowered) v *= rules.FrailMultiplier;
            if (!block.Unpowered)
            {
                if (f.Get(Powers.NoBlock) > 0) v = 0;
                v *= 1 << Math.Min(f.Get(Powers.Shadowmeld), 8);
            }
            int gained = Math.Max(0, (int)Math.Floor(v)) * times;
            f.Block += gained;
            ev.Add(new DuelEvent(EventKind.GainBlock, p, gained, null, Phase.Block));
        }

        private static void ApplySelf(DuelState s, int p, Effect e, List<DuelEvent> ev)
        {
            var f = s[p];
            switch (e)
            {
                case ApplyPower ap when ap.Power == Powers.FlexPotion:
                    ApplyPowerTo(f, p, Powers.Strength, ap.Amount, ev, Phase.SelfPower);
                    f.AddPower(Powers.FlexPotion, ap.Amount); break;
                case ApplyPower ap when ap.Power == Powers.BeltBuckle:
                    if (f.Get(Powers.BeltBuckle) > 0) break;
                    f.Set(Powers.BeltBuckle, 1);
                    ApplySelf(s, p, ap with { Power = Powers.TempDexterity }, ev); break;
                case ApplyPower ap when ap.Power == Powers.TempDexterity:
                    ApplyPowerTo(f, p, Powers.Dexterity, ap.Amount, ev, Phase.SelfPower);
                    f.AddPower(Powers.TempDexterity, ap.Amount); break;
                case ApplyPower ap: ApplyPowerTo(f, p, ap.Power, ap.Amount, ev, Phase.SelfPower); break;
                case LoseHp l:
                    int lost = CapHpLoss(f, Math.Max(0, l.Amount));
                    int through = f.Lose(lost);
                    ev.Add(new DuelEvent(EventKind.LoseHp, p, lost, null, Phase.SelfPower));
                    OnHpLost(s, p, through, ownTurn: true, ev);
                    break;
                case Heal { Formula: { Source: FormulaSource.OwnMaxHp } share }: // a percentage heal that was never fixed
                    ApplySelf(s, p, new Heal(share.Base + share.Per * (f.MaxHp / share.Step)), ev); break;
                case Heal h:
                    int healed = Math.Max(0, Math.Min(h.Amount, f.MaxHp - f.Hp));
                    f.Hp += healed;
                    ev.Add(new DuelEvent(EventKind.Heal, p, healed, null, Phase.SelfPower)); break;
                case HealOsty ho when f.OstyAlive:
                    int mended = Math.Max(0, Math.Min(ho.Amount, f.OstyMaxHp - f.OstyHp!.Value));
                    f.OstyHp += mended;
                    ev.Add(new DuelEvent(EventKind.Heal, p, mended, "Osty", Phase.SelfPower)); break;
                case KillOsty when f.OstyAlive:
                    f.OstyHp = 0;
                    ev.Add(new DuelEvent(EventKind.Felled, p, 0, "Osty", Phase.SelfPower)); break;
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

        /// <returns>
        /// As the base game counts a hit: Total is what block, Osty and HP took; Overkill is what was left over after a death.
        /// What spills over from a dying Osty onto the owner is in Total and in Overkill, as in the base game.
        /// </returns>
        private static (int Total, int Overkill) ApplyDamageEffect(DuelState s, int attackerIdx, int defIdx, Damage d, Offense off, int vigor, double boost, DuelRules rules, List<DuelEvent> ev, List<Action> later)
        {
            var def = s[defIdx];
            int total = 0, overkill = 0;
            for (int hit = 0; hit < Math.Max(1, d.Hits); hit++)
            {
                int baseDmg = d.Source == DamageSource.OwnBlock ? off.Block : d.Base;
                var atk = s[attackerIdx];
                baseDmg += vigor;
                double v = baseDmg + (d.Unpowered ? 0 : off.Str * d.StrengthMultiplier);
                var attacker = s[attackerIdx];
                if (!d.Unpowered)
                {
                    if (off.Weak > 0) v *= off.Debilitate > 0 ? 2 * rules.WeakMultiplier - 1 : rules.WeakMultiplier;
                    if (off.Shrink > 0) v *= 0.7;
                    if (off.Halved && d.Target != DamageTarget.OpponentOsty) v *= 0.5;
                    if (d.Target != DamageTarget.OpponentOsty && def.Vulnerable > 0)
                        v *= (def.Get(Powers.Debilitate) > 0 ? 2 * rules.VulnerableMultiplier - 1 : rules.VulnerableMultiplier) + attacker.Get(Powers.Cruelty) / 100.0;
                    if (def.Weak > 0) v *= 1 + attacker.Get(Powers.Tracking) / 100.0;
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
                            def.AddPower(Powers.Strength, -n); def.AddPower(Powers.StrengthSap, n);
                            def.Fresh[Powers.StrengthSap] = (def.Fresh.TryGetValue(Powers.StrengthSap, out var had) ? had : 0) + n;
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

        /// <summary>The HP one hit took. Lizard Tail leaves more than the hit found, so then it is all there was.</summary>
        private static int HpTaken(Fighter f, int hpBefore, bool tailUsedBefore) =>
            f.LizardTailUsed && !tailUsedBefore ? hpBefore : hpBefore - f.Hp;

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

        private static void CountDownDebuffs(Fighter f, int p, List<DuelEvent> ev)
        {
            foreach (var name in new[] { Powers.Weak, Powers.Vulnerable, Powers.Frail, Powers.Conqueror, Powers.Shrink, Powers.Debilitate })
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
        }

        private static void CountDown(Fighter f, int p, List<DuelEvent> ev, bool roundOver)
        {
            if (roundOver) CountDownDebuffs(f, p, ev);
            int regen = f.Get(Powers.Regen);
            if (regen > 0 && !f.IsDead)
            {
                int healed = Math.Max(0, Math.Min(regen, f.MaxHp - f.Hp));
                f.Hp += healed;
                ev.Add(new DuelEvent(EventKind.Heal, p, healed));
                f.Set(Powers.Regen, regen - 1);
            }
            f.Set(Powers.FlameBarrier, 0);
            f.Set(Powers.Shadowmeld, 0);
            f.Set(Powers.Strangle, 0);
            f.Set(Powers.Oblivion, 0);
            f.Set(Powers.SicEm, 0);
            f.Set(Powers.Monologue, 0);
            foreach (var timed in new[] { Powers.Colossus, Powers.NoBlock, Powers.Reflect })
                if (f.Get(timed) > 0) f.AddPower(timed, -1);
            int dex = f.Get(Powers.TempDexterity);
            if (dex > 0) { f.AddPower(Powers.Dexterity, -dex); f.Set(Powers.TempDexterity, 0); }
            f.Set(Powers.BeltBuckle, 0);
            f.Fresh.TryGetValue(Powers.StrengthSap, out int newSap);
            int oldSap = f.Get(Powers.StrengthSap) - newSap;
            if (oldSap > 0) { f.AddPower(Powers.Strength, oldSap); f.Set(Powers.StrengthSap, newSap); }
            int flex = f.Get(Powers.FlexPotion);
            if (flex > 0) { f.AddPower(Powers.Strength, -flex); f.Set(Powers.FlexPotion, 0); }
            if (f.Get(Powers.Intangible) > 0) f.Set(Powers.Intangible, f.Get(Powers.Intangible) - 1);
            if (roundOver) f.Fresh.Clear();
            else foreach (var other in f.Fresh.Keys.Where(k => !Powers.IsDurationDebuff(k)).ToList()) f.Fresh.Remove(other);
        }
    }
}
