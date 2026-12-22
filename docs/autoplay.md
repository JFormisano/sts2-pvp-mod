# Autoplay (test-only scripted duels)

Off unless `STS2PVP_AUTOPLAY=<scenario>` is set. When on: from the main menu it starts a throwaway Ironclad run with `shouldSave: false` (the run is never saved, and progress and replay writes are skipped while armed), enters a fight, and plays a scripted duel through the real game actions (`TryManualPlay`, `EnqueueManualUse`, `EndPlayerTurnAction`), no clicks. **It refuses to start if the profile has a saved run** (single or multiplayer), so an existing run is never touched. Logic lives in `src/GameAdapter.Core/AutoplayScripts.cs` (unit-tested); `src/Game/Autoplay.cs` only executes the steps.

| Scenario | HP | What it does | Passes when |
|---|---|---|---|
| `win` | 20 | Bash, Strike, Defend by priority each turn | outcome Player0Wins |
| `loss` | 20 | only End turn | Player1Wins |
| `draw` | 6 | turn 1 Bash + Strike (kills the bot as its Strike kills you) | Draw |
| `sudden` | 40 | Defend only | duel ends on turn 15 or later (sudden death) |
| `timer` | 20 | one Strike, then waits for the 120 s timer; then attacks | the timer fired and the duel finished |
| `potion` | 40 | gets a Fire Potion, uses it, then Strikes (turn 1) | opponent HP after turn 1 is HP-15-6*strikes (potion free, queued in order, block spent first) |
| `relic` | 20 | Anchor + Bag of Marbles granted before the fight (uses the relic triggers from card coverage) | outcome Player0Wins and my HP after turn 1 is still full (Anchor's 10 block absorbed the bot's Strike) |
| `defect` | 20 | Defect: Zap, Dualcast, attacks; orb evokes and end-of-turn passives recorded | duel finishes and an orb effect was queued as a play |
| `necro` | 20 | Necrobinder: Bodyguard (summon), Unleash, attacks | duel finishes and an Osty summon was queued |
| `orbs` | 40 | Defect, turn 1: Darkness, Glasswork, Fusion, Chill generated into the hand (+10 energy) and played with Zap, so Dark, Glass, Plasma, Frost and Lightning orbs are all channeled, overflow-evoked or passively triggered | end-of-turn orb passives included Unpowered damage and block |
| `netorbs` | 20 | Two-instance Defect duel (`SCEN=netorbs ./runnet.sh` style: host + `join:<ip>`) | each side saw the other's start-of-turn orbs (`opponent orbs (start of turn): ...` in the log) |
| `net` | 20 | attack each turn; run with `STS2PVP_DUEL=host` / `join:<ip>` in two instances | no fault; compare `hash=` in both logs |

### Scripted scenarios
Exact cards turn by turn (`ScriptTurn`), checked against the duel state and the queued plays (`AutoplayChecks`); a mapper warning or an unqueued card fails the run. Every scenario also fails if the two patches that name private members are not applied. Set `STS2PVP_SHOTS=<folder>` for screenshots (each planned, ended and resolved turn, and the duel's end).

| Scenario | Checks |
|---|---|
| `stacks` | second Bash and Inflame in one turn and a later turn; Vicious draws on an already Vulnerable opponent |
| `orbpowers` | all nine Defect power cards; the hooks outside cards run. Read the logged plays for amounts |
| `metronome` | the 7th orb's 30 damage |
| `emotionchip` | passives after a hit and after a Poison tick, none otherwise |
| `redskull` | heal above half HP leaves Strength at 0 |
| `infused` | orbs published while each of turns 1-3 is planned; run with `-Net -NetScenario infused` to compare the opponent's label |
| `readout` | screenshots for the power icons and the opponent's list; needs a look by eye, as does mouse targeting |
| `aimosty` | two Strikes aimed at the opponent's Osty (a creature with its own health bar) go to Osty, and the bot loses no HP |
| `ostytank` | Strikes aimed at the player while their Osty lives: Osty takes them, both while planning (never below 1 HP) and after the turn, and only the overkill reaches the player. Single run only: it checks the bot's numbers, so it fails in a two-copy run |
| `ostycycle` | the opponent's Osty dies, is summoned and dies again while turns resolve |
| `ostydebuffs` | Bouncing Flask, Thunderclap and Sword Boomerang against an opponent with Osty all reach the player |
| `opponent` | screenshots of the opponent's character, facing you, with Osty for a Necrobinder. `powershell -File tests\autoplay\run-opponents.ps1` runs it once per character (`STS2PVP_OPPONENT_CHARACTER`); needs a look by eye |

All of these but `ostytank` passed in the game on game version 0.111.1, on a test build of this branch merged with the power icons change. `ostytank` passed later as a single run, on combined build 430ab2f.

Log lines: `[autoplay] turn N plan: ...`, `[duel] RESOLVED turn=N hp0=.. hp1=.. hash=.. outcome=..` (one per turn), and finally `[autoplay] RESULT scenario=.. pass=true|false outcome=.. turns=.. reason=..`. The game then quits (`STS2PVP_AUTOPLAY_QUIT=0` keeps it open; exit code 0 = pass, 1 = fail). A 240 s watchdog fails a stalled duel (the `timer` scenario's first turn idles 120 s by design, under the watchdog).

Run all: `powershell -File tests\autoplay\run-autoplay.ps1` (add `-Net` for two instances). The script copies each run's log to `tests\autoplay\out\`.

Status (2026-12-21, run on Jacob's PC): win, loss, draw, potion, sudden, timer and the two-copy net scenario passed in the real game with identical hashes on both net turns; relic passed on a merge with the card-coverage branch. While autoplay is armed, two patches skip `ProgressSaveManager.SaveProgress` and `CombatReplayWriter.WriteReplay`; the builder verified that the save folders stay byte-identical by hashing every file before and after.

`STS2PVP_AUTOPLAY_CHARACTER=DEFECT` (or NECROBINDER) runs any scenario as that character. Scenarios `defect`, `necro`, `orbs` and `netorbs` are written but not yet run in the game (the match session has it).
