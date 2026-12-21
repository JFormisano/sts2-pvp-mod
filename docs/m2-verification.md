# M2 in-game verification checklist (same-screen duel)

For Jacob's PC, STABLE branch v0.111.1. Automated rule tests live in `tests/GameAdapter.Tests`; this list covers what only the real game can show.
Log file: `%APPDATA%\SlayTheSpire2\logs\godot.log`.

## Ask of the adapter (so the checks can be done from the log)
Every resolution should log one line: `[Sts2Pvp] duel resolved turn=<n> hp0=<..> hp1=<..> block0=<..> block1=<..> hash=<16 hex>`, and a final `duel over result=<Seat0Wins|Seat1Wins|Draw> turn=<n>`.

## A. One instance (hot-seat)
Launch Steam normally, mod enabled, start the duel from the debug button. Tick each box.

**Start**
- [ ] Debug button starts a duel without a crash; log shows `Sts2Pvp loaded` then a duel start.
- [ ] Both players start at full max HP (not the run's current HP).
- [ ] A "pass the keyboard" cover shows before each player's planning; neither hand is visible on it.
- [ ] Each player draws 5 cards and has 3 energy. Ironclad hand uses only Strike, Defend, Bash. Silent hand uses only Strike, Defend, Neutralize, Survivor.

**Hidden planning**
- [ ] While seat 1 plans, seat 0's played cards are not shown anywhere (hand, discard count, queue, log, tooltips).
- [ ] Seat 0 cannot act while seat 1 is planning, and cannot act after ending turn.
- [ ] Playing a card does not change the real opponent's HP or block on screen before resolution.

**Preview opponent**
- [ ] After you play Strike, the opponent preview shows 6 less HP. After Bash it shows Vulnerable 2.
- [ ] The preview never shows what the other player played.
- [ ] A card that reads "enemy intends to attack" behaves as if the opponent is attacking.

**Now vs later**
- [ ] Cards that draw or give energy (Offering if available) change hand and energy at once. HP loss waits for resolution.
- [ ] Defend shows block only after resolution.

**Resolution (play each with real cards, note HP before and after)**
- [ ] Both chains hit in the same resolution. Defend played after Strike still blocks.
- [ ] Bash then Strike hits the second for 9. Strike then Bash hits for 6 then 8.
- [ ] Inflame gives Strength before the attacks resolve, even when played after the Strike.
- [ ] Body Slam uses block gained this turn.
- [ ] Weak put on a player this turn does not shrink their attack until next turn.
- [ ] Resolution animation plays and the screen returns to the keyboard cover for the next turn. No double resolution.

**Timer**
- [ ] A 120 second countdown is visible while planning and does not run on the cover.
- [ ] Letting it run out ends that player's turn and keeps the cards already played.
- [ ] Both players timing out with nothing played moves to the next turn with no damage.

**Ending (Jacob's "done when": a win, a loss and a draw)**
- [ ] Win: reduce the opponent to 0 first. Result screen says seat 0 wins.
- [ ] Loss: the mirror case. Result screen says seat 1 wins.
- [ ] Draw: both at 0 in the same resolution (use debug HP). Result says draw.
- [ ] After the duel the run's HP, gold, deck and relics are exactly what they were before (nothing carried back).
- [ ] Passive stalemate: both only end turn. Turn 15 shows doubled damage and 5 HP loss each, turn 18 loses 10, turn 21 loses 15, ending in a draw on turn 24 at equal HP.
- [ ] Necrobinder: Osty soaks unblocked card damage, area attacks hit Osty and the owner's share is soaked too.

**Stability**
- [ ] Play 3 full duels back to back from the debug button with no leftover state (hand, block, powers) from the previous duel.
- [ ] No exceptions in `godot.log` during any of the above.

## B. Two instances with `--fastmp` (determinism cross-check)
Steam copy not required. `steam_appid.txt` (2868840) is in the game folder from M0.
1. Instance 1: `SlayTheSpire2.exe --fastmp host_standard`. Instance 2: `SlayTheSpire2.exe --fastmp join --clientId 1001`.
2. Confirm `Sts2Pvp loaded` in both logs (each instance may write the same log file, so copy or rename it between launches if needed).
3. In both, start the debug duel with the same seed and play the identical scripted turns: T1 seat 0 Strike, Strike, Defend; seat 1 Defend, Bash. T2 seat 0 Bash, Strike; seat 1 Strike.
4. [ ] The `hash=` values on each `duel resolved` line are identical in both instances for every turn.
5. [ ] HP, block and powers on screen match the log line in both.
6. [ ] Closing one instance mid-duel does not crash the other.
7. [ ] The duel code does not use or disturb the co-op session (no host/client messages caused by the duel).
