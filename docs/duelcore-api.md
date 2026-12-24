# DuelCore API (M1)

Pure C# rules engine for simultaneous-turn duels. No game dependency, deterministic.

* Project: `src/DuelCore/DuelCore.csproj` (net8.0, assembly `Sts2Pvp.DuelCore`)
* Namespace: `Sts2Pvp.DuelCore`
* Layout: `Duel.cs` (public calls), `Duel.TurnStart.cs`, `Duel.Resolution*.cs` (one file per group of steps), `Duel.Hits.cs` (damage), `Duel.Changes.cs` and `Duel.CountDown.cs` (block, powers, HP loss, end of turn).
* The mod project (`Sts2Pvp.csproj`) references it; `Compile Remove` keeps `src/DuelCore/**` and `tests/**` out of the mod build.

## Turn loop

```csharp
var duel = new Duel(new Fighter(80), new Fighter(80));   // player 0, player 1; optional DuelRules
duel.BeginTurn();                                         // turn++, block clears, Poison ticks, death check
// planning happens outside the engine (each client may use OpponentPreview)
TurnResult r = duel.ResolveTurn(plays0, plays1);          // IReadOnlyList<Play>, in play order
// r.Outcome, r.Events, r.StateHash; duel.State[0|1] for HP, Block, Powers, OstyHp
```

`ResolveTurn` throws if the duel is over or `BeginTurn` wasn't called. Call `BeginTurn` again for the next turn while `Outcome == Ongoing`.

## Building cards (no game needed)

A `Play` is one card or potion: `new Play("Bash", new Damage(8), new ApplyPower(PowerTarget.Opponent, Powers.Vulnerable, 2))`.
`Cards.*` has ready-made primitives (Strike, Defend, Bash, Inflame, BodySlam, LegSweep, DeadlyPoison, Offering).

| Effect | Timing | Step | Notes |
|---|---|---|---|
| `NowEffect(NowKind, amount)` | Now | none | draw, energy, discard, exhaust, create card, X count. Engine ignores it; the game applies it at play time |
| `GainBlock(n)` | Later | 1 Block | `floor((n + Dex) * (Frail ? 0.75 : 1))`, min 0 |
| `ApplyPower(Self, power, n)` | Later | 2 Self | also `LoseHp`, `Heal`, `SummonOsty` |
| `LoseHp(n)` | Later | 2 Self | unblockable, not soaked by Osty |
| `Damage(Base, Hits, Target, Unblockable, Source, StrengthMultiplier)` | Later | 3 Chain | play order |
| `ApplyPower(Opponent, power, n)` | Later | 3 Chain | debuff rides in play order with the card's damage; debuff-only skills too |

`Effect.Timing` / `Effect.Phase` expose the classification.

## Resolution (order is exact)

1. **Block** for both players, in play order. Your own Dexterity changes (gains, losses, temporary Dexterity) apply here too, at their place in that order, so each block uses the Dexterity you had when you played it, as in the base game. Dexterity the opponent changes on you applies in step 3, after your block.
2. **Self effects**: the other self powers, HP loss, heal, Osty summon, each player in play order.
3. **Attack chains**: Juggernaut's hits for the block gained (card block, end-of-turn block, Shroud) and Inferno's answer to the HP lost in steps 1 and 2 land first (hits, so it comes after all block and self effects; one that answers Thorns lands after both chains). Then each player's Damage and opponent-targeting ApplyPower, in play order. Inside a card, effects run in the order listed (Bash: damage, then Vulnerable).
   * Damage per hit: `floor((Base + Str * StrengthMultiplier) * (Weak ? 0.75 : 1) * (target Vulnerable ? 1.5 : 1))`, min 0, then x2 in sudden death.
   * `Source = OwnBlock` (Body Slam) uses your block after steps 1 and 2.
   * Your Strength and Weak are read once at the start of step 3, so Weak or Strength loss the opponent applies this turn only bites from next turn. Target Vulnerable is read live, so your own earlier debuffs boost your later hits.
   * Block absorbs first (not for `Unblockable`). With a live Osty (summoning Osty or constructing a Fighter with `ostyHp` gives `DieForYou`), the unblocked rest of powered (not `Unpowered`) card damage goes to Osty, `Unblockable` or not, and what Osty can't take goes to the owner's HP; otherwise to HP. `Target = OpponentOsty` spends the owner's block, then hits Osty (excess lost). `Both` (an area attack) hits the player only, as in the base game, so Osty soaks it once.
   * The two chains can't affect each other, so engine order between players doesn't matter.
4. **Death check**: HP <= 0. Both dead = `Draw`; one dead = other wins; the duel ends here.
5. **End of turn** (only if both alive): Doom kills anyone with `Doom > 0 && Hp <= Doom` (block ignored), then sudden-death HP loss, then Demise for both, then hits (Inferno answering it, The Bomb), then Weak/Vulnerable/Frail/Shrink/Debilitate count down 1 (stacks applied this turn don't count down yet), then final death check.

`BeginTurn` takes each step for both players before the next: block clears (unless Barricade) and turn-start block arrives (next-turn block, Toric Toughness, Crimson Mantle, Shroud), Poison deals its stacks as unblockable HP loss and drops by 1, self powers and their HP loss, hits (Juggernaut, Inferno, Rolling Boulder), then death check.

**Answering lost HP.** A power's or relic's hit, like any HP loss from it, sets off Self-Forming Clay (sudden-death HP loss does not). On your own turn (your cards and powers, Poison, and the opponent's Thorns and Reflect) Rupture, Inferno and Demon Tongue answer too; Demon Tongue once a turn. They go by the HP really lost: not what Beating Remnant stopped, and all of it when Lizard Tail revives.

**Seat fairness.** Swapping the two players must swap the result (`SeatFairnessTests`). Anything that touches the other player waits until both sides' own effects of that step are in.

Sudden death (turn >= 15): card damage x2 (not Unpowered relic, potion or orb damage; Poison not doubled, `DuelRules.SuddenDeathDoublesPoison`); end-of-turn unblockable HP loss for both of 5 on turn 15, 10 on 18, 15 on 21, ...

## Other APIs

* `OpponentPreview(startOfTurnState, me)`: `Add(play)`, `RemoveLast()`, `Clear()`; `Opponent`, `Self`, `State` show the result of only your plays (end-of-turn kills not applied; use `Fighter.DoomLethal`). `OpponentIntendsToAttack` is always true. `DamageDealt` is the damage your plays send at the opponent before their block; `BlockWhenAttacksStart(turnEnd)` is your block once end-of-turn block and Plating are in. The screen does not draw the preview opponent: the game layer's `HeldDisplay` keeps bars and icons at the start-of-turn numbers, and `GameAdapter.TurnForecast` says what to show beside them.
* `Duel.RunTiebreaker(f0, f1, plays0, plays1)` (static): resets both to max HP, no block/powers, resolves one turn; more HP wins, equal = `Draw`. Returns `TiebreakResult`.
* `DuelState.ComputeHash()`: 16 hex chars, for desync checks. `TurnResult.StateHash` is the hash after resolution.
* `DuelState.Clone()`, `Fighter.Clone()`.
* `MatchRules.BothDied(a, b)` and `SurvivorHasWon(deadAt, survivor)` with `RunProgress(Act, Floor)`.
* `DuelRules`: `TurnTimerSeconds = 120` (constant), sudden-death knobs, Weak/Vulnerable/Frail multipliers.

## Assumptions to confirm (PROPOSED)

* Sudden-death doubling covers card damage only, not Poison, Doom or HP loss.
* Confirmed by Jacob: Osty soaks only card damage (never `LoseHp`, Poison, Doom or sudden-death HP loss). As in the base game, blockability doesn't matter: only powered attacks are soaked. Every unblockable card damage in v0.111.1 (Capture Spirit, the lose-HP cards) is also `Unpowered`, so none of it is soaked. Redirected overkill reaches the owner's HP (base game).
* Metallicize and Plating give block after the self powers and before the attack chains.
