# M5 in-game verification checklist (full match)

For Jacob's PC, STABLE v0.111.1. Automated rule tests are in `tests/MatchFlow.Tests`; this list covers what only the real game can show. API: `docs/match-flow-api.md`.
Status (2026-12-21): six full hands-free matches passed in the game, with equal hashes on both sides and no save file changed. Win/lose ran before the merge with main and again after it; draw/draw, die/win, a client stopped mid-duel, and Necrobinder draw/draw with a 25-card tiebreaker hand ran on the merged build. Ticked items below were seen in those runs.
Not run in the game yet: an exception at a duel turn start (bug 21), a lost link during the opponent's Ambergris turn (bug 28), quitting from the menu, two PCs, and a match played by hand.

## How to run it

**By hand.** Main menu, "PVP". One player opens Host and presses Host by IP; the other opens Join, enters the host's address and presses Join by IP; in the lobby both pick a character and press the check mark. Port 33772 (TCP). Two copies on one PC: join `127.0.0.1`.

**From the environment** (connects and readies up without clicks). Set these before starting `SlayTheSpire2.exe`:

| Variable | Value |
|---|---|
| `STS2PVP_MATCH` | `host` or `join:<ip>` |
| `STS2PVP_CHARACTER` | optional: `IRONCLAD` (default), `SILENT`, ... |
| `STS2PVP_SEED` | optional, host only |
| `STS2PVP_LOGFILE` | full path; a second log with only the `[match]`, `[duel]` lines. Two copies share `godot.log`, so give each its own |
| `STS2PVP_BOSS_SKIP` | `1` turns on F9 and F10 (test only) |
| `STS2PVP_AUTOMATCH` | `win`, `lose`, `draw` or `die`: plays the whole match hands-free (test only) |
| `STS2PVP_DECK` | with `STS2PVP_AUTOMATCH`: fill the deck up to this many cards (at most 60), for big tiebreaker hands |
| `STS2PVP_RULES` | the Custom Duel limits the host starts with, as JSON (`{"MaxDeck":300}`); what it leaves out keeps the starting value |
| `STS2PVP_SHOTS` | with `STS2PVP_AUTOMATCH`: an existing folder for screenshots of each phase and reward screen |

**Reaching a boss quickly** (`STS2PVP_BOSS_SKIP=1`, window focused). F9 outside a fight travels to the act boss. F9 in the fight puts every enemy on 1 HP: finish it with any attack. F10 in the fight puts you on 1 HP, for the death checks. The kill or death itself is played out, so it goes through the real hooks.

Both switches (`STS2PVP_BOSS_SKIP`, `STS2PVP_AUTOMATCH`) change the version a copy sends, so it can only connect to another copy that has one of them on, never to a normal player.

**Hands-free match.** `powershell -File tests\autoplay\run-match.ps1 -HostMode win -ClientMode lose` starts two copies, plays all three acts and prints both sides' results. Use `-HostMode draw -ClientMode draw` for the tiebreaker, and `-HostMode die -ClientMode win` for a run death. `-DropClientAt 2` stops the client after two duel turns, to test a lost link. `STS2PVP_CHARACTER` and `STS2PVP_DECK` set beforehand apply to both copies.

**Log lines** (`%APPDATA%\SlayTheSpire2\logs\godot.log`, or `STS2PVP_LOGFILE`):

| Line | When |
|---|---|
| `[match] phase <phase>` | every phase change |
| `[match] seed <seed>` | match started; must be equal on both sides |
| `[match] floor entered: act A floor F` / `opponent act A floor F` | your progress / theirs |
| `[match] boss beaten: act A ..` | last boss of the act killed, rewards next |
| `[match] boss defeated: act A ... max HP .. run HP .. Osty ..` | its rewards taken; the opponent is told now |
| `[match] duel ready: act A final=.. max HP X (Osty ..) vs Y (Osty ..)` | both bosses beaten |
| `[duel] RESOLVED turn=N hp0=.. hp1=.. hash=..` | each duel turn; hashes must be equal on both sides |
| `[duel] tiebreaker: N of N deck cards in hand, energy E` | tiebreaker turn dealt |
| `[match] duel result: act A Verdict=.. final=.. tiebreaker=.. reward=..` | each duel |
| `[match] run before the duel: ..` / `run restored: ..` | HP, gold, deck, relics and potions around an act 1 or 2 duel |
| `[match] relics restored: NAME(counters) ..` | relic counters put back after an act 1 or 2 duel |
| `[match] ERROR <what>: ..` | the mod broke; the match ends with no result for both |
| `[match] RewardEarned act A` | elite reward offered |
| `[match] match over: Verdict=.. Reason=.. Detail=..` | final result |

**Known behaviour, not bugs.** Match runs are never saved and do not count towards the profile's progress. All content is unlocked for both players, at ascension 0. Potions used in a duel stay used. Duel max HP is taken after the boss rewards, so a relic picked there counts, and the opponent sees the boss as beaten only then. Relic counters are put back after a duel, except that a used Lizard Tail stays used. An error in the mod is no result for both players, not a loss. Closing the window or saving and quitting is a forfeit; a crash or lost link is no result.

**Known limits.** HP, max HP and gold are put back after a duel, but a duel card that changes the deck itself is not undone (Genetic Algorithm, The Scythe and the Goopy enchantment grow for good). Cards and relics seen in a match can still be marked as seen in the profile.

Before starting: check the game version (not public beta), and ask Jacob before touching any saved run. Both instances write the same log file, so copy each log aside before the next launch.

## A. Start and waiting
- [x] Both connect and ready up. Neither run starts until both are ready.
- [ ] Both logs show the same seed, and both runs show the same map, first rewards and boss.
- [x] The opponent's act and floor are shown and update as they climb.
- [ ] Finish the act 1 boss in one instance first. It waits, and can't move on into act 2.
- [ ] Leave it waiting for 5 minutes. Nothing times out.
- [x] The second boss kill starts the duel in both, without either player pressing anything extra.
- [x] Loading screens and act transitions never report a lost connection (20 s without a tick counts as one).

## B. Each duel
- [ ] Both fighters start at their own current max HP, not the run's current HP. Check with two different max HP values.
- [x] Necrobinder: Osty comes into the duel with the HP it had.
- [ ] After the duel, run HP, deck, gold, relics and potions are as before it, apart from the reward and any potion used in the duel (note what happens to used potions).
- [ ] Nothing carries over from the last duel: no block, powers or turn count.
- [x] Act 1 and 2 winner gets gold, a relic **and** a card choice, once. The loser gets nothing.
- [x] Act 1 or 2 draw: neither gets anything and both runs continue.
- [ ] Both runs continue into the next act after the result screen, even if one player closes it much later than the other.

## C. Act 3 and the tiebreaker
- [x] The act 3 duel winner wins the match. Both screens agree, and no reward is offered.
- [x] Draw the act 3 duel: both return to max HP, the whole deck is in hand, and energy is the normal amount (not refilled beyond it).
- [ ] One turn only. More HP after it wins; equal HP draws the match.
- [ ] A large late-game hand is usable: every card can be seen and picked.
- [ ] Letting the 120 s timer expire during the tiebreaker still resolves it.

## D. Deaths in the run
- [ ] Die in one instance. It shows a waiting or spectating state, and the other keeps playing.
- [ ] The survivor wins on entering a floor past the death floor, not on reaching the same floor.
- [x] Die on an act boss that the other player then beats: the survivor wins at the boss kill and no duel starts.
- [ ] Die further than a survivor who is behind: they skip the duel for that act, get no reward, and keep climbing.
- [ ] Both die on the same floor: draw. Both die on different floors: the further one wins.
- [ ] A death in a duel is not treated as a death in the run.
- [ ] Lizard Tail or Fairy in a Bottle saving you in the run does not report a death.

## E. Quitting and lost connections
- [ ] Quit from the game menu (abandon the run or leave the match): the quitter loses, the other wins. Try it while climbing, while waiting at the boss and mid-duel.
- [ ] Close the game window: same as quitting. If the game can't tell this apart from a crash, report what it records.
- [x] End the task in Task Manager: the other side gets no result (connection lost), not a win.
- [ ] Suspend one game (Resource Monitor, Suspend Process) for 30 s, then resume: both end with no result.
- [ ] Suspend for 5 s: the match carries on.
- [ ] Two PCs: pull the network cable for 30 s mid-duel. Both get no result.
- [ ] Save and quit, then Continue: note what happens. There is no reconnect yet, so it must not crash or leave the other side waiting.
- [ ] After any ending, the run can be abandoned and a new match started without restarting the game.

## F. One whole match
- [x] Play all three acts start to finish. Both logs agree on every duel result, the rewards and the final verdict.
