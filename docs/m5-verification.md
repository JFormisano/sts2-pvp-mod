# M5 in-game verification checklist (full match)

For Jacob's PC, STABLE v0.111.1. **Run this only once the match hooks exist** (they are not written yet). Automated rule tests are in `tests/MatchFlow.Tests`; this list covers what only the real game can show. API: `docs/match-flow-api.md`.
Log: `%APPDATA%\SlayTheSpire2\logs\godot.log`.

The hooks thread must fill these in before this list can be run:
- How to start a match as host and as client (two separate solo runs, not base co-op).
- The log lines for: match phase changes, the seed, each duel result, `RewardEarned`, and the final `Verdict` and `Reason`.
- How to reach each act boss quickly. A test-only autoplay or skip is fine, as long as the boss kill goes through the real hook.

Before starting: check the game version (not public beta), and ask Jacob before touching any saved run. Both instances write the same log file, so copy each log aside before the next launch.

## A. Start and waiting
- [ ] Both connect and ready up. Neither run starts until both are ready.
- [ ] Both logs show the same seed, and both runs show the same map, first rewards and boss.
- [ ] The opponent's act and floor are shown and update as they climb.
- [ ] Finish the act 1 boss in one instance first. It waits, and can't move on into act 2.
- [ ] Leave it waiting for 5 minutes. Nothing times out.
- [ ] The second boss kill starts the duel in both, without either player pressing anything extra.
- [ ] Loading screens and act transitions never report a lost connection (20 s without a tick counts as one).

## B. Each duel
- [ ] Both fighters start at their own current max HP, not the run's current HP. Check with two different max HP values.
- [ ] Necrobinder: Osty comes into the duel with the HP it had.
- [ ] After the duel, run HP, deck, gold, relics and potions are as before it, apart from the reward and any potion used in the duel (note what happens to used potions).
- [ ] Nothing carries over from the last duel: no block, powers or turn count.
- [ ] Act 1 and 2 winner gets gold, a relic **and** a card choice, once. The loser gets nothing.
- [ ] Act 1 or 2 draw: neither gets anything and both runs continue.
- [ ] Both runs continue into the next act after the result screen, even if one player closes it much later than the other.

## C. Act 3 and the tiebreaker
- [ ] The act 3 duel winner wins the match. Both screens agree, and no reward is offered.
- [ ] Draw the act 3 duel: both return to max HP, the whole deck is in hand, and energy is the normal amount (not refilled beyond it).
- [ ] One turn only. More HP after it wins; equal HP draws the match.
- [ ] A large late-game hand is usable: every card can be seen and picked.
- [ ] Letting the 120 s timer expire during the tiebreaker still resolves it.

## D. Deaths in the run
- [ ] Die in one instance. It shows a waiting or spectating state, and the other keeps playing.
- [ ] The survivor wins on entering a floor past the death floor, not on reaching the same floor.
- [ ] Die on an act boss that the other player then beats: the survivor wins at the boss kill and no duel starts.
- [ ] Die further than a survivor who is behind: they skip the duel for that act, get no reward, and keep climbing.
- [ ] Both die on the same floor: draw. Both die on different floors: the further one wins.
- [ ] A death in a duel is not treated as a death in the run.
- [ ] Lizard Tail or Fairy in a Bottle saving you in the run does not report a death.

## E. Quitting and lost connections
- [ ] Quit from the game menu (abandon the run or leave the match): the quitter loses, the other wins. Try it while climbing, while waiting at the boss and mid-duel.
- [ ] Close the game window: same as quitting. If the game can't tell this apart from a crash, report what it records.
- [ ] End the task in Task Manager: the other side gets no result (connection lost), not a win.
- [ ] Suspend one game (Resource Monitor, Suspend Process) for 30 s, then resume: both end with no result.
- [ ] Suspend for 5 s: the match carries on.
- [ ] Two PCs: pull the network cable for 30 s mid-duel. Both get no result.
- [ ] Save and quit, then Continue: note what happens. There is no reconnect yet, so it must not crash or leave the other side waiting.
- [ ] After any ending, the run can be abandoned and a new match started without restarting the game.

## F. One whole match
- [ ] Play all three acts start to finish. Both logs agree on every duel result, the rewards and the final verdict.
