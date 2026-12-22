# GameAdapter API (M2)

Two layers:

* **`src/GameAdapter.Core`** (net8.0, assembly `Sts2Pvp.GameAdapter.Core`, namespace `Sts2Pvp.GameAdapter`). Game-free: references only DuelCore and NetLink. All decisions live here and are unit-tested (`tests/GameAdapter.Core.Tests`).
* **`src/Game`** (compiled into `Sts2Pvp.dll`, namespace `Sts2Pvp.Game`). Thin Harmony patches and the proxy monster. No logic beyond translating game objects.

The mod's `Sts2Pvp.csproj` compiles DuelCore, NetLink and GameAdapter.Core **from source into `Sts2Pvp.dll`**. The game's mod loader does not resolve sibling dlls (found in a live run: `FileNotFoundException` for `Sts2Pvp.DuelCore`), so one dll is required.

## Seams

```csharp
interface ICommandMapper { MappedPlay Map(CardInfo card); string? MapPower(string gamePowerId); }
record CardInfo(string Id, string Label, IReadOnlyList<GameCommand> Commands);
record GameCommand(CommandKind Kind, int Amount, int Hits=1, CommandTarget Target=Opponent, string? PowerId=null,
                   bool Unblockable=false, NowKind NowKind=Other, DamageSource Source=Fixed, int StrengthMultiplier=1);
record MappedPlay(Play Play, IReadOnlyList<string> Warnings);
```
`CommandMapper` is the implementation. Amounts are base values (DuelCore applies Strength, Weak, Vulnerable, Dexterity, Frail). Consecutive identical single hits merge into one `Damage(Hits: n)`. Power ids are matched ignoring a `POWER.` prefix, a trailing `Power`, underscores and case (`VULNERABLE_POWER` becomes `Vulnerable`). Unmodelled powers are dropped with a warning; damage aimed at self becomes `LoseHp`.

```csharp
interface IAdapterSession {
  AdapterPhase Phase; int ActivePlayer; int Turn; DuelState State; DuelOutcome Outcome; TurnResult? LastResult;
  TimeSpan TimeRemaining; OpponentPreview? Preview; IReadOnlyList<Play> PendingPlays(int viewer);
  void Start(); void AddPlay(Play); bool UndoLast(); void EndPlanning(); void ConfirmHandoff(); void Continue(); void Tick(TimeSpan);
  event PhaseChanged, TurnResolved, DuelEnded; }
enum AdapterPhase { NotStarted, Planning, Handoff, WaitingForOpponent, TurnResolved, Over }
```

### `HotSeatSession(Fighter p0, Fighter p1, DuelRules? rules)`
`Start` gives `Planning` (player 0). `EndPlanning` gives `Handoff` (screen hidden). `ConfirmHandoff` gives `Planning` (player 1). `EndPlanning` resolves both turns: `TurnResolved` (or `Over`). `Continue` starts the next turn and goes to `Handoff` with `ActivePlayer` 0 (player 1 held the seat, so the screen is covered before player 0 plans); turn 1 opens straight in `Planning`.
* Each planner gets a fresh 120 s window (`DuelRules.TurnTimerSeconds`). The clock runs only in `Planning`: it is paused during `Handoff` and `TurnResolved`. Expiry calls `EndPlanning` and keeps the queued plays.
* `PendingPlays(viewer)` returns only the active planner's own plays, and nothing in `Handoff`. `Preview` is the preview opponent (DuelCore `OpponentPreview`) for the active player only.
* Wrong-phase calls throw `InvalidOperationException`.

### `NetDuelSession(NetSession net, int act, Fighter hostFighter, Fighter clientFighter, DuelRules? rules)`
Player 0 is the host. `net` must be in `DuelStarting`. `Start` sends the initial state hash; on `DuelBegan` the session starts turn 1. Plays travel as `PlayItem`s with the whole `Play` encoded by `PlayCodec` in `Extra`, so the opponent resolves exactly what was played. `EndPlanning` commits; `TurnRevealed` resolves with DuelCore and reports the state hash; the duel result string is `win:0`, `win:1` or `draw`. `Tick` pumps NetLink. `Faulted` fires on desync, disconnect or unresponsive opponent. The 120 s timer is NetLink's; on expiry it commits the pending plays.

### Other
* `PlayCodec.ToItem(Play)` and `FromItem(PlayItem)`.
* `ResolutionLog.Format(state, result)` gives `RESOLVED turn=3 hp0=41 hp1=37 hash=... outcome=Ongoing`, one line per resolved turn. The game layer logs it as `[duel] RESOLVED ...`.

## Game layer (`src/Game`)

Enabled by the environment variable **`STS2PVP_DUEL`**: `1` is a single-machine duel against a bot (plays Strike and Defend every turn); `host` or `join:<ip>` is a network duel on TCP port 33772. `STS2PVP_HP` sets both players' max HP (default 80, a placeholder until the bible fixes it). Nothing changes behavior when it is unset.

| Patch | What it does |
|---|---|
| `CombatManager.AfterCombatRoomLoaded` (prefix) | Injects `DuelOpponentMonster` into ModelDb, adds it on the enemy side in the first enemy's slot, removes the encounter's own enemies, creates the session. |
| `CardModel.OnPlayWrapper` (prefix and postfix) | Starts a recording before the card's `OnPlay`; afterwards maps it to a `Play` and queues it. Energy, draw and moving the card still run in the game as normal. |
| `CreatureCmd.Damage` (targets overload), `CreatureCmd.GainBlock`, `PowerCmd.Apply(PowerModel...)` (prefixes) | While a card is recording, record the command and skip it. |
| `PotionModel.OnUseWrapper` (prefix and postfix) | Same recording for potions: free, queued in the chain at the point of use, label is the potion id. |
| `Hook.AfterPlayerTurnStart` (postfix) | Begins the next DuelCore turn and shows its state. Turn 1 waits for the network connection. |
| `SceneTree.ProcessFrame` | Per-frame clock tick and net pump; ends the turn when the 120 s timer expires. |

`DuelOpponentMonster` is a `MonsterModel` with a hidden intent and one move. That move runs in the enemy phase (right after End Turn) and is the resolution step: finish planning, wait for the opponent (net), resolve with DuelCore, then `StateSync` shows the true HP, block and Strength/Dexterity/Vulnerable/Weak/Frail/Poison/Doom/Barricade on both creatures. DuelCore is the truth; the game only displays it. During planning the same sync shows your own queued plays on both creatures (preview). If the opponent is dead the proxy is killed (win); if you are dead, you are killed; a draw kills you.

## Status and known gaps
* Verified: Core unit tests (mapper, codec, hot-seat flow, hidden plans, handoff clock pause, timer, two `NetDuelSession`s over loopback). The mod builds, loads in the real game (v0.111.1) and applies all patches without error.
* **Not yet verified in an actual duel combat.** Setup (removing the encounter's enemies), proxy visuals, recording through real cards and `StateSync` still need the manual run in `docs/m2-verification.md` (tester PR).
* `OstyCmd.Summon` and `CreatureCmd.Heal` are recorded during a card or potion (never run against the game yet). Osty's HP on screen is not synced with the duel. Not intercepted: `GainMaxHp`. Potions are intercepted like cards. Unmodelled effects pass through to the game and are overwritten by the next sync.
* The game's own start-of-turn Poison, Doom and block clearing run too; the sync at turn start overwrites them with DuelCore's result (a lethal game-side Poison tick could kill you a moment before the sync).
* The proxy shows the placeholder name "Big Dummy" and Defect visuals. No handoff cover UI yet (the bot duel needs none); `HotSeatSession` exposes `Handoff` for it.
* A human second player on one screen needs a second hand and deck; M2 ships the bot and network opponents plus the hot-seat session logic.

See also docs/orbs.md (Defect orbs: capture, timer order, what the opponent sees, known gaps).
