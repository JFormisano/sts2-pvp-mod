# Match flow API (M5, game-free part)

Source: `src/GameAdapter.Core/Match/` (`IMatchSession`, `NetMatchSession`, types). No game dependency. The game side is `src/Game/Match/` (`MatchFlow` drives the session, `MatchPatches` reports the run, `MatchUi` draws the screens, `Tiebreaker` deals the tiebreaker hand). How to launch a match: `docs/m5-verification.md`.

```csharp
var net = new NetSession(transport, isHost, new SessionOptions { Seed = seed /* host */, ... });
IMatchSession match = new NetMatchSession(net /*, duelRules */);
match.Start();          // then call match.Tick() every frame
```

## Custom Duel

`SessionOptions.Mode` is the host's choice. It reaches the guest in the welcome message (protocol 6 and later), and `IMatchSession.Mode` reports it. The host's limits (`CustomDuelRules`) reach the guest the same way; the host changes them in the lobby with `SetRules`, which takes the guest's Ready back. A `StartingHealth` other than Normal replaces both loadouts' max HP when the duel is set up, plus each one's `MaxHpBonus` (what its relics added when picked up). `MaxCopies` and `MaxUpgrades` may be `CustomDuelRules.Unlimited` (`int.MaxValue`). In `CustomDuel` there is no climb: once the run is loaded the game calls `BossDefeated(1, 1, loadout, runHp)`, and that duel is the final one, so a draw goes to the tiebreaker and there is no reward or return to the run. `MatchFlow` loads the run without entering Act 1, so the opening event and the map never show. In a custom duel each `DuelLoadout` carries what the player built (`Build`, null for the starter deck). When both are in, each game checks both against the limits (`LoadoutCheck`, with the character data the game passes to `NetMatchSession` as `pools`), and one that breaks them ends the match with `BadLoadout` before any duel starts. Relics' pick-up effects run in each player's own game after the run is loaded and before `BossDefeated` (`PickUps`), including card choices and rewards; what they give may go over the limits, which are for the build as chosen. If the match ends while a player is choosing, the screens are closed and no duel starts. Fur Coat and Golden Compass only change the map, so their effects are left out.

## What the game hooks call

| Game moment | Call | Valid in phase |
|---|---|---|
| Player picks a character in the lobby | `PickCharacter(id)` (ignored while ready) | `Lobby` |
| Player presses ready (`CanReady`) | `Ready()` | `Lobby` |
| Player takes ready back | `Unready()` (ignored once the other is ready) | `Lobby` |
| Entered a floor | `FloorEntered(act, floor)` | `InRun` |
| Beat the act's last boss **and took its rewards** | `BossDefeated(act, floor, new DuelLoadout(maxHp, ostyHp), runHp)` | `InRun` |
| Died in the run | `PlayerDied(act, floor)` | `InRun` |
| Duel combat is set up | `StartDuel()` | `DuelStarting` |
| Result screen closed | `Continue()` | `DuelFinished` (or `Over`, to drop the duel) |
| Player quits | `Forfeit()` | any |
| The mod or game broke on this side | `Abort(detail)` | any |

Acts are 1, 2, 3 and bosses must be reported in order. Floors must be numbered the same way on both sides and never go backwards.
A call in the wrong phase throws `InvalidOperationException`. Once the match is `Over`, the run calls above and `Ready` do nothing.

## What it tells the game

| Event | Do |
|---|---|
| `MatchStarted(seed)` | Start the run with this seed. |
| `OpponentProgressChanged` | Update the opponent's act and floor. |
| `DuelReady(info)` | Set up the duel combat using `match.Duel` (an `IAdapterSession`), then `StartDuel()`. |
| `DuelFinished(report)` | Show the result. Put the run's HP back to `report.RunHp`. |
| `RewardEarned(act)` | Grant a full elite reward: gold, a relic and a card choice. Raised by `Continue()`, only for the winner of the Act 1 or 2 duel. |
| `OpponentUnresponsive(turn)` | Tell the player. The match goes on. |
| `MatchEnded(result)` | Show `Verdict` and `Reason`. Stop calling the duel session. |

Phases: `NotStarted, Lobby, InRun, WaitingAtBoss, DuelStarting, Dueling, DuelFinished, Spectating, Over`.

## Rules as implemented

* **Duel HP.** Each duel starts at each player's max HP after the boss's rewards, so report the boss once they are taken. Both loadouts are exchanged with the "act finished" message. Duel damage is never written to the run.
* **Act 1 and 2.** Winner gets `RewardEarned`. A draw gives nothing.
* **Act 3.** The winner wins the match. On a draw the duel does not end: `Duel.TiebreakerPending` is true, the turn result is shown, and the next `Duel.Continue()` starts one more turn with both at max HP (`Duel.IsTiebreaker`: the game puts the whole deck in hand, with normal energy; a `CustomDuel` deck above 30 cards gives a random 30 and keeps the rest as the draw pile). More HP wins; equal HP draws the match.
  While the tiebreaker is pending, `Duel.Outcome` is `Ongoing` although `LastResult.Outcome` is `Draw`.
* **Death in the run.** Both dead: further act, then floor, wins; same floor draws. One dead: the survivor wins on reaching a later floor, or on beating the boss on the death floor. Until then the dead player is `Spectating`.
  A survivor who is behind a dead opponent skips the duel for any act the opponent did not get past; no reward.
* **Quitting.** `Forfeit()`, or disposing the match while it is running, is a loss for the caller and a win for the opponent (`Forfeit`). Before the match starts it is `Abandoned`.
* **Lost connection.** A link that drops with nobody quitting, including a game that crashed or hung past the 20 s link timeout, is `Abandoned` with reason `ConnectionLost`: no winner on either side, unless a side had already worked out the result (below).
* **Error.** `Abort(detail)` is no winner on both sides: `Error` for the caller, `ConnectionLost` for the opponent. Use it for exceptions, never `Forfeit()`.
* **Desync.** `Abandoned`, no winner, on both sides.
* **The deciding moment.** Once a side has everything it needs to work out the result (both players' plays for the last duel turn, including a Poison death at the next turn start; or the run positions for the death rule), it tells the opponent and waits for the opponent to say the same before ending, one round trip. While waiting:
  * the link drops, or the opponent's game hangs or crashes: the result stands;
  * this side quits or breaks: the result stands, and the opponent is told before the goodbye;
  * the opponent quits without having it: they take the loss;
  * the games turn out to disagree: no result.
  The run hooks do nothing while waiting.

* Rematch: `CanRematch` is true after a win, loss or draw while the link is open (not after a quit or with no result). `TakeRematchLink()` gives the link for a new `NetMatchSession`; dispose the old one as usual.

## Limits

* There is no server. If the link breaks while the last message one side needs (the opponent's plays, or the message that settles the death rule) is still in flight, that side has `ConnectionLost` and the other has the result. No protocol can remove this window; it lasts one message.
* For the same reason, if a quit and a link break happen together, the quitter's loss may not reach the other side.
* `Tick()` must be called every frame, including on loading screens: 20 s of silence counts as a lost connection.
* `OpponentUnresponsive` does not forfeit anyone (slow animations on their side could trigger it).

## Changes to existing code

* NetLink: `FinishAct` takes an optional opaque `loadout`, exposed as `Opponent.Loadout`. Progress in a new act now clears `Opponent.ActFinished` (before, a later `FinishAct` could start a duel before the opponent had beaten that boss).
* `NetDuelSession`: optional `tiebreakOnDraw`; reveals from other acts are ignored (before, the act 1 session threw when act 2 was revealed); `Detach()` unsubscribes a finished duel.
* NetLink: a turn's state hashes are compared even if a side has already started the next turn (before, such a desync went unnoticed).
* NetLink: `Leave(reason)`, `IsLinkOpen`, and a duel result only counts if it could still be sent.
* NetLink (protocol 2): `ReportDecided()` / `OpponentDecided` (message `decided`) and `OpponentReportedResult`.
