# Orbs (game side, branch feat/orbs-game)

* **Evoke and channel overflow made by a card:** orb damage and block carry no card source, so the card's own recording captures them (`IsRecordingFor` accepts source-less commands while a card records). They map to **Unpowered** damage or block with Focus already applied by the game.
* **End-of-turn passives:** `OrbQueue.BeforeTurnEnd` is patched (local player only). Its commands are recorded into one play, `ORB_PASSIVES_END`, flagged `TurnEnd` (block protects this turn, damage is last in the chain). Empty passives queue nothing.
* **Turn-start passives:** `OrbQueue.AfterTurnStart` is patched the same way (`ORB_PASSIVES_START`, `TurnStart`). They can fire before planning opens, so they are buffered and queued when `BeginNextTurnAsync` opens planning (after relic plays).
* **Timer:** `DuelBridge.Frame` ends the game turn when 2 s of the 120 s planning window remain, so end-of-turn orb passives are recorded while planning is still open; the resolve step then closes planning. Before this the session closed planning itself on expiry and end-of-turn passives were lost. Verified in the game: log shows `planning timer almost out: ending the game turn first`, then `queued Orb passives (end of turn)`, then `RESOLVED`.
* **What the opponent sees (Jacob's decision):** the orbs the player held at the START of the turn. Changes made during the turn stay hidden until the turn resolves. `IAdapterSession.PublishOrbs(player, orbs)` is called once per turn, after `OrbQueue.AfterTurnStart`, the last step of the turn start (so Infused Core's turn-1 channels are included), and once the duel is on that turn (a turn-start card choice can put the two out of order); `OpponentOrbs` returns the other player's snapshot. Networked: new NetLink message `orbs` (`OrbsMsg`, once per turn start; `NetSession.SendOrbs` and `OpponentOrbsAt(turn)`). On screen: a text line under the opponent proxy (`OrbDisplay`).
* **Autoplay:** scenarios `defect` (Zap, Dualcast, passives) and `necro` (Bodyguard summon, Unleash). `STS2PVP_AUTOPLAY_CHARACTER=DEFECT` runs any scenario as another character (used for `timer` as Defect).

## Verified in the real game (bot duel)
defect PASS (turn 1: two Lightning orbs, passive `Damage 3 x2 Unpowered`; turn 2: Dualcast evoke `Damage 8 x2 Unpowered`). necro PASS (Bodyguard `SummonOsty 5`). timer as Defect PASS. Save folders byte-identical after the runs.

## Not verified in the game
The on-screen orb text under the opponent and the `orbs` message in a two-instance network duel (core tests cover the snapshot logic and the loopback exchange). Turn-start orb passives (no starter deck triggers one). Dark, Frost, Glass and Plasma orbs. Plasma energy stays with the game.

## Known bugs and gaps (keep current)
* Orb display and network message: written and unit-tested, not yet seen in a real two-instance run.
* Cards that only channel an orb (Zap) record an empty play: harmless, the orb's effect arrives at turn end.
* Finished autoplay fights used to write progress stats and replays to the modded profile. Fixed by patches that are active only with `STS2PVP_AUTOPLAY` (saves verified byte-identical).
* The game's mod loader does not load sibling dlls, so every library is compiled into `Sts2Pvp.dll`.
* The opponent proxy still shows the placeholder name "Big Dummy" and Defect visuals.
