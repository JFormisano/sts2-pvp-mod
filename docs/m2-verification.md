# M2 in-game verification checklist (same-screen duel)

For Jacob's PC, STABLE v0.111.1. Automated rule tests are in `tests/GameAdapter.Tests` and `tests/GameAdapter.Core.Tests`; this list covers what only the real game can show.
Log: `%APPDATA%\SlayTheSpire2\logs\godot.log`. Each resolved turn logs one line: `[duel] RESOLVED turn=<n> hp0=<..> hp1=<..> hash=<16 hex> outcome=<..>`.

Known gaps (do not fail the run for these, but note what you see): no handoff cover UI (the session reaches Handoff, nothing draws it), heal and Osty-summon are not intercepted, the opponent proxy is named "Big Dummy" with placeholder visuals, the game's own start-of-turn Poison/Doom/block-clear run before the sync overwrites them.

## A. One instance, bot duel (`STS2PVP_DUEL=1`)
Set the variable, start the game with the mod, start a normal run and enter any combat. Optional: `STS2PVP_HP=40` for shorter duels (default 80).

Start
- [ ] The game is on the stable branch (v0.111.1), not public beta, and the mod is turned on.
- [ ] Log shows `Sts2Pvp loaded`, then the duel starting. No exception in the log.
- [ ] Entering combat does not log "CombatState must already contain creature".
- [ ] The encounter's own enemies are gone (no leftover model on screen) and one opponent proxy stands on the enemy side.
- [ ] You and the proxy both show the same max HP (80, or the `STS2PVP_HP` value). The proxy's intent is hidden.
- [ ] Your normal hand, 3 energy and deck work as in a normal combat.

Planning (now vs later)
- [ ] Play Strike: the proxy's HP bar shows 6 less as a preview. Your own HP is unchanged.
- [ ] Play Defend: your block shows as a preview (5). Play Bash: the proxy shows 8 less and Vulnerable 2.
- [ ] Cards that draw or give energy change hand and energy immediately.
- [ ] Use a damage potion: its damage shows in the preview like a card and is dealt at resolution in play order. A debuff potion (Vulnerable) does the same. Potions cost no energy.
- [ ] A card you play is not shown to the opponent in any way (there is nothing to show for a bot, so check the log only has your own plays).
- [ ] Queue lethal damage on the proxy (or take self damage past your HP): the preview stops at 1 HP and nobody dies until the turn resolves.

Resolution
- [ ] End turn: the proxy's move runs, then both HP bars and block settle on the numbers in the `[duel] RESOLVED` line. The numbers on screen equal the log line.
- [ ] The bot plays Strike and Defend every turn: check your HP drops by 6 minus any block you held.
- [ ] Order checks, each in one turn: Defend after Strike still blocks; Bash then Strike hits the second for 9 (Strike then Bash: 6 then 8); Inflame before or after an attack boosts it.
- [ ] Block is cleared at the start of your next turn. Vulnerable and Weak count down by 1 per turn.
- [ ] Next turn starts normally with a fresh hand and 3 energy; the turn number in the log goes up by 1.

Timer
- [ ] Do nothing for 120 seconds: your turn ends by itself, any cards already played still count.

Ending (Jacob's "done when": a win, a loss and a draw)
- [ ] Win: reduce the proxy to 0 (use `STS2PVP_HP` small). The combat ends as a win and the log shows `outcome=Player0Wins`.
- [ ] Loss: do nothing and let the bot kill you (small HP). Log shows `Player1Wins`.
- [ ] Draw: find a way to bring both to 0 in the same turn (low HP, trade Strikes). Log shows `Draw`. If a draw cannot be reached with real cards, say so.
- [ ] Sudden death: play only End turn for 14 turns with block cards. From turn 15 damage is doubled and both lose 5 HP at the end of turn 15, 10 on turn 18, 15 on turn 21.
- [ ] After the duel (win or loss) your run's HP, gold, deck and relics are as before the duel. (Known risk: the duel may leave the run unchanged only if the combat is discarded. Report what you see.)
- [ ] Three duels in a row without restarting the game: no leftover block, powers or HP from the previous one.

## B. Two instances with `--fastmp` and a network duel
`steam_appid.txt` is already in the game folder. Use two launches from the game folder.
1. Instance 1: set `STS2PVP_DUEL=host`, launch `SlayTheSpire2.exe --fastmp host_standard`.
2. Instance 2: set `STS2PVP_DUEL=join:127.0.0.1`, launch `SlayTheSpire2.exe --fastmp join --clientId 1001`. (The duel link uses TCP port 33772 and is separate from the game's own ENet link.)
3. Enter combat in both with the same seed.
- [ ] Both logs show `Sts2Pvp loaded` and a connected duel (copy each log aside before the next launch, since both write the same file).
- [ ] Play different cards in each instance for 3 turns. The `hash=` on every `[duel] RESOLVED` line is identical in both logs, turn by turn.
- [ ] Each screen shows the other player's resolved result only after both ended turn; during planning neither shows the other's plays.
- [ ] Closing instance 2 mid-duel: instance 1 reports a disconnect (log), does not crash or hang.
- [ ] Letting a turn time out in one instance (120 s) lets the duel continue with the plays made so far.
