# M0 findings: STS2 PVP mod

Written 2026-12-21. Decompiled output lives in `C:\Users\ftopi\SLS2\decompiled` (never commit or upload it). Class names below are from the **stable** build.

## Design decisions recorded from Jacob (not code)
- Act 3 duel draw (both players tie on the final duel): both players get max HP, replay the match with **one turn each**, full decks, and **whoever has more HP after that turn wins**. If the tiebreaker also ends tied, the match is a **draw** (Jacob agreed).
- Sudden death from turn 15: all damage is doubled, and every 3rd turn both players lose unblockable HP (5 on turn 15, 10 on turn 18, ...).
- Turn timer: 120 seconds.
- Mod targets the **stable** Steam branch (not public-beta).

## 1. Environment
- Windows 11 Home 10.0.26300. git 2.56.1, winget 1.30. .NET SDK 9.0.321 installed by me via winget.
- Game folder: `C:\Program Files (x86)\Steam\steamapps\common\Slay the Spire 2` (default Steam library).
- Originally on beta: v0.115.0 (commit 5b7e59a8), buildid 27301894, BetaKey public-beta. Jacob switched to stable.
- **Now on stable: v0.111.1, commit cc1f9462, buildid 26655341, BetaKey public.** Everything below was decompiled from these files.
  - Side effect: the stable build does not know the beta's new character (the Fool). Existing save progress is parsed with "Unknown character/card ID" warnings only.
- Managed files are in `data_sts2_windows_x86_64\`: `sts2.dll` (main game assembly), `GodotSharp.dll`, `0Harmony.dll`, `Steamworks.NET.dll`, `SmartFormat*.dll`, `Sentry*.dll`. Target is net9.0 (bundled runtime 9.0.7). The engine is MegaDot 4.5.1 mono.
- No `mods` folder existed before this work.
- ilspycmd: only 9.1.0.7988 works here (latest needs a newer SDK, 10.1.1 is broken on NuGet). It needs the session-only variable `DOTNET_ROLL_FORWARD=Major` because it targets .NET 8. Command used: `ilspycmd -p -o <out> sts2.dll -r <game data dir>` which produced about 3,500 .cs files.

## 2. Hello-world mod
Project: `C:\Users\ftopi\SLS2\sts2-pvp-mod` (uncommitted, not pushed).
- `Sts2Pvp.csproj`: plain net9.0 library, no Godot SDK, no BaseLib. References `sts2.dll`, `0Harmony.dll`, `GodotSharp.dll` through `$(Sts2Path)` set in the local untracked `Directory.Build.props` (a `.example` is tracked). After build it copies files into the game's mods folder.
- `Sts2Pvp.json`: manifest. `id` Sts2Pvp, `has_dll` true, `has_pck` false, `min_game_version` 0.111.1, no dependencies.
- `src/ModEntry.cs`: `[ModInitializer("Initialize")]`, runs `Harmony.PatchAll` and logs `Sts2Pvp loaded` through the game's `Logger`.
- `src/EmptyPatch.cs`: a Harmony patch class that targets nothing.
- Installed to `...\Slay the Spire 2\mods\Sts2Pvp\`: `Sts2Pvp.dll`, `Sts2Pvp.pdb`, `Sts2Pvp.json`.
- **Load status:** the game's log (`%APPDATA%\SlayTheSpire2\logs\godot.log`) shows it found the manifest and sorted it in the mod list, but then: "Skipping loading mod Sts2Pvp, user has not yet seen the mods warning". The player must accept the game's mods warning once in-game; then it should load on the next launch. Not yet confirmed that "Sts2Pvp loaded" appears.
- Open item: whether a dll-only mod (no .pck) loads cleanly. The example mods ship a .pck built by MegaDot. We have not tested that yet.

## 3. Findings from the decompile (names are paraphrased; no code copied)

### (a) How a played card runs
- `PlayCardAction` (a `GameAction`) is the unit. Its `ExecuteAction` looks up the card and target by combat id, validates it is in hand, calls `CardModel.SpendResources()` for energy and stars, then `CardModel.OnPlayWrapper`, which calls the card's `OnPlay`.
- Actions are queued per player in `ActionQueueSet` and run in order by `ActionExecutor`. `ActionQueueSynchronizer` decides the global order across peers (see g). Cards queued early wait for the player-turn phase.
- A card's `OnPlay` calls command helpers directly. Examples seen: Strike Necrobinder uses `DamageCmd.Attack(n).FromCard(...).Targeting(target).WithHitFx(...).Execute(...)`.
- Command classes in `MegaCrit.Sts2.Core.Commands`:
  - Damage: `DamageCmd.Attack` returns an `AttackCommand` builder (`FromCard`, `FromOsty`, `FromMonster`, `Targeting`, `TargetingAllOpponents`, `TargetingRandomOpponents`, `Unpowered`, `WithHitCount`). Low-level: `CreatureCmd.Damage(choiceContext, target(s), amount, ValueProp, dealer, cardSource, cardPlay)`.
  - Gain block: `CreatureCmd.GainBlock(creature, amount or BlockVar, ValueProp, cardPlay)`.
  - Apply power: `PowerCmd.Apply<T>(choiceContext, target(s), amount, applier, cardSource)`.
  - Lose HP: there is no separate LoseHp command. HP loss is `CreatureCmd.Damage` with `ValueProp.Unblockable`. The enum documents Unblockable as "HP loss like Poison", Unpowered as damage from relics/potions/powers, Move as attack damage.
  - Others: `CreatureCmd.Heal`, `GainMaxHp`, `SetMaxHp`, `SetCurrentHp`, `Kill`; `OstyCmd.Summon`.
- Hooks (`Hook` static class and `AbstractModel` virtuals) let relics/powers modify damage, block, targets, etc.

### (b) Where Doom is checked
- `DoomPower` (counter debuff). A creature is doomed when `CurrentHp <= Amount`. It is **not** checked per hit.
- It fires on side turn end: `BeforeSideTurnEnd` (when the side is Enemy, kills doomed creatures on the enemy side) and `AfterSideTurnEnd` (when the side is Player, kills doomed creatures on the player side). Only one Doom power per side runs the batch kill (the first doomed creature). Skipped if combat is over or ending.
- Kill goes through `DoomPower.DoomKill`, which calls `CreatureCmd.Kill` for each creature then `Hook.AfterDiedToDoom`. The card End of Days also calls `DoomKill`.
- For PVP: a player whose HP is at or under their Doom amount dies at the end of their own side's turn, so the duel needs to run through the normal side-turn-end flow for this to work.

### (c) Osty and damage redirection
- Osty is a `MonsterModel` summoned by `OstyCmd.Summon` on the player's side as a pet (`Creature.PetOwner` is the player). He gets `DieForYouPower` when first created.
- `DieForYouPower.ModifyUnblockedDamageTarget` redirects damage aimed at the owner player to Osty, if Osty is alive and the damage is a powered attack (`ValueProp` Move and not Unpowered, via `IsPoweredAttack`; Unblockable is not checked). `CreatureCmd.Damage` calls `Hook.ModifyUnblockedDamageTarget` after block is applied to the original target, so Osty absorbs the HP part. Comments say this is the only redirect source in the game and that results can contain several `DamageResult`s.
- Osty's attacks come from `AttackCommand.FromOsty`. When Osty dies, the pet is kept and revived by `Summon`.

### (d) Targeting and putting a player on the enemy side
- `CombatState` has two lists: `Allies` (player side) and `Enemies`. `Creature.Side` (`CombatSide.Player` or `Enemy`) is a get-only property set in the constructor. `Creature(Player,...)` hard-codes `CombatSide.Player`. `Creature(MonsterModel, side, slot)` takes the side.
- Targeting is side-based: `GetOpponentsOf`/`GetTeammatesOf` use `Side.GetOppositeSide()`. `AttackCommand.TargetingAllOpponents` picks the opposite side of the attacker. `CardModel.IsValidTarget` and target types (AnyEnemy, AnyAlly...) are checked in `PlayCardAction`.
- So a player creature on the enemy side is **not supported directly**. Options for later: (1) a Harmony patch or reflection to set the backing field of `Side` and add the creature to `Enemies` via `CombatState.AddCreature`; (2) represent the opponent as a `MonsterModel` creature on the enemy side that mirrors the other player's state (the safer route). This needs a prototype in the next milestone.

### (e) How intents are read by cards
- Intents are data objects (`AbstractIntent`, `AttackIntent`, etc., in `MonsterMoves.Intents`). A monster's `NextMove` is a `MoveState` with `Intents`; `MonsterModel.IntendsToAttack` checks whether any intent is an attack. Damage preview comes from `AttackIntent.GetSingleDamage/GetTotalDamage`.
- Few cards read intents directly. The two hits for Intent-related names in cards/powers/relics are Whistle (shows the Stun intent tooltip) and Illusion (creates a Heal-intent revive move), so there is no general "read the enemy's intent" helper to reuse beyond `MonsterModel.NextMove.Intents`.

### (f) RNG
- `Rng` wraps a seeded `MegaRandom` with a counter, so state can be saved and restored. `Rng.Chaotic` is a non-gameplay one.
- `RunRngSet` holds one `Rng` per `RunRngType`, each seeded as run seed plus a deterministic hash of the snake-cased type name: UpFront, Shuffle, UnknownMapPoint, CombatCardGeneration, CombatPotionGeneration, CombatCardSelection, CombatEnergyCosts, CombatTargets, MonsterAi, Niche, CombatOrbs, TreasureRoomRelics.
- `PlayerRngSet` is per player (Rewards, Shops, Transformations), seeded from the player's seed.
- A content-specific `Rng(player, modelId, mixin)` mixes run seed, player slot index and the content id.
- Both players need the same run seed and their own copies for deterministic duels; shuffle and combat RNG are run-level, so for a fair PVP match we should give each duel its own seeded set.

### (g) How co-op sends actions (brief)
- Host-authoritative lockstep-style. `ActionQueueSynchronizer.RequestEnqueue`: the host enqueues the `GameAction` directly and tells clients (`ActionEnqueuedMessage`); a client sends `RequestEnqueueActionMessage` to the host instead of enqueueing. Hook actions (`GenericHookGameAction`) get incrementing ids and use `RequestEnqueueHookActionMessage`/`HookActionEnqueuedMessage`. Player choices have their own request/resume messages (`PlayerChoiceSynchronizer`).
- Net-prefixed action types (`NetPlayCardAction`, `NetEndPlayerTurnAction`, ...) are the wire forms of the actions.
- Every peer runs the same simulation. `ChecksumTracker` and `StateDivergenceMessage` detect desync.
- Transports: `INetGameService` with an ENet transport (direct) and a Steam transport (`SteamHost`/`SteamClient`). Messages are scoped to a run location with `RunLocationTargetedMessageBuffer`.

## 4. Two copies on one PC
- Launching `SlayTheSpire2.exe` directly a second time while the Steam copy was running **works**: no Steam or single-instance lock stopped it. The second process ran for 25 s and I then closed it.
- Caveat: a directly launched copy fails Steamworks init ("No appID found... launch from Steam or add steam_appid.txt"), so it runs with no Steam networking. The same Steam account could not be a second player over Steam anyway.
- **Useful for testing:** the game has a built-in local ENet path. Command-line `--fastmp host|host_standard|host_daily|host_custom|join|load`, plus `--clientId <n>` for the joining peer, sets up multiplayer without Steam. When Steam is not initialised the join screen uses `FastMpJoin` (netId defaults to 1000, overridable with `--clientId`). That should let us run host and client on one PC without a second computer. Untested; the next step is to try it with two launches.
- Jacob also offered a friend and a second PC if needed.

## 5. Open items and next steps
1. Jacob accepts the in-game mods warning, then relaunch and confirm "Sts2Pvp loaded" in the log. (The Steam copy was left running for this.)
2. Test whether a dll-only mod loads without a .pck.
3. Try two local instances with `--fastmp`.
4. Prototype putting an opponent on the enemy side (see d), and the Act 3 duel flow with doubled damage and the HP-drain schedule.
5. Decide whether the mod may depend on BaseLib or stays dependency-free.
