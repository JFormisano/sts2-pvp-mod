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
| `emotionchip` | passives after a hit and after a Poison tick, none otherwise. The Poison goes on both players, so two copies stay in step |
| `redskull` | heal above half HP leaves Strength at 0. A Strike a turn until then, so that two copies hurt each other too |
| `infused` | orbs published while each of turns 1-3 is planned; run with `-Net -NetScenario infused` to compare the opponent's label |
| `readout` | screenshots for the power icons and the opponent's list; needs a look by eye, as does mouse targeting |
| `aimosty` | two Strikes aimed at the opponent's Osty (a creature with its own health bar) go to Osty, and the bot loses no HP |
| `ostytank` | Strikes aimed at the player while their Osty lives: Osty takes them, both while planning (never below 1 HP) and after the turn, and only the overkill reaches the player. Single run only: it checks the bot's numbers, so it fails in a two-copy run |
| `ostycycle` | the opponent's Osty dies, is summoned and dies again while turns resolve |
| `ostydebuffs` | Bouncing Flask, Thunderclap and Sword Boomerang against an opponent with Osty all reach the player |
| `heldpreview` | the opponent's HP, block and Osty bars hold still (checked every frame) and their icons keep the start-of-turn numbers while a turn is planned; the damage total, block number and no poison or doom overlay; a screenshot after every card and on hover, where the tips name no power the turn did not start with; hovering Bash in hand shows its Vulnerable tip; after Bash, a Strike aimed at the opponent reads the Vulnerable damage. Single run only: `run-scenarios.ps1 -Scenarios heldpreview -SkipNet`, with `STS2PVP_SHOTS` set. The faded icons and the look need the screenshots |
| `opponent` | screenshots of the opponent's character, facing you, with Osty for a Necrobinder. `powershell -File tests\autoplay\run-opponents.ps1` runs it once per character (`STS2PVP_OPPONENT_CHARACTER`); needs a look by eye |

All of these but `ostytank` passed in the game on game version 0.111.1, on a test build of this branch merged with the power icons change. `ostytank` passed later as a single run, on combined build 430ab2f.

With `STS2PVP_TIMING=1`, the log also gets `[duel] TIMING readout ...` lines: what the duel screen's per-frame update costs (average, worst, memory).

Log lines: `[autoplay] turn N plan: ...`, `[duel] RESOLVED turn=N hp0=.. hp1=.. hash=.. outcome=..` (one per turn), and finally `[autoplay] RESULT scenario=.. pass=true|false outcome=.. turns=.. reason=..`. The game then quits (`STS2PVP_AUTOPLAY_QUIT=0` keeps it open; exit code 0 = pass, 1 = fail). A 240 s watchdog fails a stalled duel (the `timer` scenario's first turn idles 120 s by design, under the watchdog).

Run all: `powershell -File tests\autoplay\run-autoplay.ps1` (add `-Net` for two instances). The script copies each run's log to `tests\autoplay\out\`.

Status (2026-12-21, run on Jacob's PC): win, loss, draw, potion, sudden, timer and the two-copy net scenario passed in the real game with identical hashes on both net turns; relic passed on a merge with the card-coverage branch. While autoplay is armed, two patches skip `ProgressSaveManager.SaveProgress` and `CombatReplayWriter.WriteReplay`; the builder verified that the save folders stay byte-identical by hashing every file before and after.

`STS2PVP_AUTOPLAY_CHARACTER=DEFECT` (or NECROBINDER) runs any scenario as that character. Scenarios `defect`, `necro`, `orbs` and `netorbs` are written but not yet run in the game (the match session has it).

## Real decks (scripted, worked out by hand)

Run with `powershell -File tests\autoplay\run-scenarios.ps1` (all of them, single and two-copy), or `-Scenarios deck-silent,potions`; `-Tiebreaker` adds the tiebreaker match. Source: `src/GameAdapter.Core/AutoplayDecks.cs` (scripts), `DeckWants.cs` (the numbers, with the arithmetic in comments), `AutoplayChecks.cs` (the special checks). A "+" after a card id is the upgraded card. Each turn's hand is exactly the cards listed (the drawn hand is moved to the discard pile first, so the 10 card hand limit is never hit), played with 20 extra energy, so the numbers depend on the cards alone.

Every run does two things:
* **single**: one game against the Strike+Defend bot. The scenario's numbers (HP, block, Strength, Vulnerable, Weak, Poison, Doom after each turn) are compared with the ones worked out from the decompiled card values and the base rules (Vulnerable x1.5, Weak x0.75, damage rounded down per hit, block before HP, Osty soaks). As each turn opens, the HP and block of both creatures on screen must also equal the duel's preview (`Mismatches`; this is what catches a native Poison tick or relic hit counted twice).
* **net**: two copies on this PC play the same script. Both must pass (no fault, screen = duel) and every `RESOLVED` hash must match turn by turn. The bot numbers do not apply (the opponent is the other copy), so only those checks run.

`tests/GameAdapter.Core.Tests/ScenarioSimTests.cs` plays the same scripts through DuelCore (a card book with the numbers the game records) against the same `Want`s, so a wrong hand calculation fails a unit test before any game run. Where only .NET 9 is installed: `DOTNET_ROLL_FORWARD=LatestMajor dotnet test tests/GameAdapter.Core.Tests`.

| Scenario | Character, relics | What it checks |
|---|---|---|
| `deck-ironclad` | Vajra, Bag of Marbles, Anchor | upgraded Inflame, Defend, Shrug It Off, Bash, Strike, Twin Strike (T1), Uppercut, Iron Wave, Thunderclap (T2), Flame Barrier (T3): HP, block, Strength 4, Vulnerable, Weak |
| `deck-silent` | Oddly Smooth Stone, Red Mask | upgraded Footwork, Defend, Leg Sweep, Neutralize, Deadly Poison, Backstab, Strike; Dexterity, Weak, Poison ticks |
| `deck-defect` | Cracked Core removed | Zap+, Defend, Strike, Beam Cell, Dualcast; block and Vulnerable (orb damage lands in the opponent's HP, not checked) |
| `deck-necro` | starter Bound Phylactery | Scourge, Countdown+, Fear+, Defend+, Strike+; Doom 13, 22, 31; Osty soaking |
| `deck-regent` | Vajra | upgraded Strike, Defend, Kingly Punch with Strength |
| `potions` | Block, Strength, Fire; Vulnerable given on turn 2 | potions free and queued in order; Fire's 20 first into the bot's block |
| `ambergris` | Defect | turn 2 is an extra turn (the bot does not act), turn 3 a normal one; the opponent's orbs match mine during it (net) |
| `calc-necro` | Necrobinder | No Escape then Time's Up: Doom 10 then 25, damage equal to the Doom when it is played |
| `calc-ironclad` | Ironclad | Bash, Bully (4 + 2 per Vulnerable), Uppercut, Rend (10 + 5 per debuff) |
| `nested` | Ironclad | Havoc plays the Strike+ on top of the draw pile: two plays, 9 damage counted once |
| `outside-abacus` | The Abacus | the shuffle block comes from a hook outside any card and absorbs a Strike |
| `outside-ethereal` | Charon's Ashes | an unplayed Ethereal card exhausts at turn end: 3 damage into the bot's block (5 becomes 2) |
| `lizard` | Lizard Tail, 12 HP | revive at 6, die on turn 3, the real relic is marked used afterwards |
| `stonecalendar` | Stone Calendar, 45 HP | its 52 on turn 7 kills through the duel (turn 7 resolved), not the game ahead of it |
| `beltbuckle` | Silent, Belt Buckle | Defend then Alchemize (gains a potion mid-card): no Dexterity left behind |
| `poisononce` | Silent | Poison 5: ticks 5 then 4, each once |
| `doomonce` | Necrobinder, 40 HP | three No Escapes (Doom 10, 25, 45): killed once at the end of turn 3 |

| `dealt-necro` | Necrobinder | Blight Strike's Doom equals the damage dealt (block and Vulnerable included): Doom 10, then 22 (PR #28) |
| `dealt-ironclad` | Ironclad, Vajra | Fisticuffs' block equals the damage it dealt: 8 (5 into block, 3 HP), 12 after a Bash, 15 upgraded (PR #28) |
| `buckle-last-potion` | Silent, Belt Buckle, 1 potion | Defend, drink the last potion, Defend: the second Defend gets +2 (7), and turn 2's does too (PR #26) |
| `osty-fresh` | Necrobinder, Phylactery Unbound | Osty starts the duel with 7 HP (Bound Phylactery: 1), soaks, and is summoned again with 2 a turn (PR #27) |
| `earlier-damage` | Ironclad | Spite (2 hits only if HP was lost this turn) and Tear Asunder (1 hit + 1 per HP loss this combat, own Bloodletting counted at once, the bot's Strike at resolution) (PR #29) |
| `beat-into-shape` | Regent | Strike, Beat Into Shape (Forge 5 + 5 per earlier hit this turn = 10), Sovereign Blade 10 + 10 (PR #29) |
| `puzzle-self` | Ironclad, Centennial Puzzle | the first Bloodletting draws 3 cards at once (hand +2), the second none (PR #29) |
| `puzzle-enemy` | Ironclad, Centennial Puzzle | the opponent's first hit draws 3 cards during its turn: turn 2 opens with 8 cards, turn 3 with 5 (PR #29) |

| `kusarigama-bodyslam` | Ironclad, Kusarigama | Body Slam as the third Attack: Block 10 damage + Kusarigama's unpowered 6 (turn 1: 177); with Strength 2 and Block 5: 7 + 6 (turn 2: 153) (PR #34) |

**Kill rewards in a match (PR #30):** `powershell -File tests\autoplay\run-kills.ps1` plays two matches with an 8 HP run (`STS2PVP_MAXHP`) and a card played first in each duel (`STS2PVP_DUELCARDS`): match 1 the host kills with Feed (act 1), The Hunt (act 2), Hand of Greed (act 3, nothing is paid); match 2 both players kill each other in act 1 (host Feed, client Hand of Greed: both paid), in act 2 only the host kills. The checks read the `[match] kill reward:` and `duel rewards done` log lines. About 30 minutes.

**Tiebreaker that one player wins:** `run-scenarios.ps1 -Tiebreaker` (or `run-match.ps1 -HostMode draw -ClientMode draw -HostRelic VAJRA`): both draw the act 3 duel, so the tiebreaker decides. The host holds Vajra (`STS2PVP_RELIC=VAJRA`, test only): +1 Strength, so its three Strikes hit for 21 against 18 (62 HP against 59). Deck size does not matter, because the tiebreaker hand is limited by energy (3); a first try with a 40 card host deck drew. Passed in the game: host `Verdict=Win Reason=Tiebreaker`, client `Verdict=Loss`, 91 duel turns with identical hashes on both sides.

Result of the first full run (build 58c22cd plus the hand-clearing fix, Jacob's PC, game 0.111.1): all 17 scenarios passed single and net (hashes equal on every turn, e.g. stonecalendar 7 of 7), and the tiebreaker above.

### What working the numbers out showed about the rules
* Dexterity gained by a card does not boost block played later in the same turn (the PROPOSED rule in `docs/duelcore-api.md`). The base game does. `deck-silent` expects the current engine; if the rule changes, update `DeckWants.Silent`.
* Blight Strike's Doom equals the damage it dealt; the duel records the damage and skips it, so that Doom is 0. Not covered by a scenario until fixed.

## Moving to the verification CLI

New features are tested with the CLI in `tools/Verify` (see `.claude/skills/verify/SKILL.md`), not with a new script here. Jacob's rule for the scripts that exist: calling one from the CLI is not a reason to delete it. Each one goes through four steps.

1. Its checks become part of the CLI (`tools/Verify/checks`).
2. The old and the new version run the same scenario on the same build.
3. Their results are the same.
4. The new one has proven reliable. Only then is the script retired.

| Script | Step reached |
|---|---|
| `run-custom-duel.ps1`, scenario `winloss` | 3: `checks/custom-duel-winloss.steps`. Same duels, verdicts, Rematch and matching turns on one build (2026-12-23). One clean run so far |
| every other scenario and script | not started |
