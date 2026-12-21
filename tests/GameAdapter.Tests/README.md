# GameAdapter.Tests (M2, independent tester)

Written from the agreed rules (project bible, build plan), **not** from the adapter code.

## What is here
| Folder | What |
|---|---|
| `Support/Contract.cs` | The seam: `ICommandMapper` (game commands to DuelCore `Play`) and `IAdapterSession` (same-screen duel: handoff, hidden planning, 120 s timer, preview, resolution, end of duel, run HP restore). |
| `Support/ReferenceAdapter.cs` | A reference implementation on DuelCore. It exists to prove the tests are internally consistent. It is not the code under test. |
| `Unit/` | Command mapping, hot-seat flow, resolution through the adapter, timer. |
| `EndToEnd/` | Whole duels: win, loss, draw, sudden-death stalemate, random legal play, deterministic replay. |
| `Features/` + `Steps/` | Gherkin (Reqnroll) features describing in-game duel behaviour. |

Run: `dotnet test tests/GameAdapter.Tests` (net8.0, no game needed).

## Binding the real adapter
1. The builder keeps the game-free logic in a net8.0 project (suggested `src/GameAdapter.Core`, no `sts2.dll` reference) and wraps it with thin Harmony patches.
2. Implement `IAdapterSession` and `ICommandMapper` over that core (or have the core implement them directly) and return them from `AdapterBinding.Create()` / `CreateMapper()`.
3. Run the same suite. A failure on the real adapter that passes on the reference is an adapter bug.

## Assumptions (marked so they can be confirmed)
* Starter card numbers are base-game values (Strike 6, Defend 5, Bash 8 + 2 Vulnerable, Neutralize 3 + 1 Weak, Survivor 8 block). Check against the real card text in game.
* Hot-seat timer: each seat gets its own 120 s window that starts when the keyboard is taken, and the clock does not run on the handoff screen. **Open question for Jacob.**
* After a resolution the next turn opens on a handoff to seat 0.
* Self damage that is not unblockable HP loss is rejected by the mapper (no such card is known yet).
* Unknown game commands reject the whole card rather than half-applying it (M3 tracks these as "needs a PVP rule or a ban").
* Undo of a play is not required.
