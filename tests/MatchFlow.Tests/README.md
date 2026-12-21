# Match flow tests (M5, game-free part)

Written from the agreed rules, not from the implementation. `dotnet test tests/MatchFlow.Tests`.

* `Support/Contract.cs` is the surface the scenarios use.
* `Support/RealMatch.cs` binds it to two real `NetMatchSession`s and plays the game hooks' part (starting duels, closing result screens).
* `Unit/SessionEdgeTests.cs` covers timings only the real session has, including a whole match over a TCP socket.
* `EndToEnd/RandomOrderTests.cs` plays 3000 seeded random matches with messages left in flight.
* `ExistingCode/` checks that one link can be reused across the three duels.

## Not covered here
The Harmony hooks are not written, so nothing here runs in the game. The elite reward (gold, a relic and a card choice)
is granted by those hooks. These tests only check that `RewardEarned` fires once, for the winner.

## Rules the written design leaves open
* A boss kill on the opponent's death floor counts as passing it. The outcome is the same either way, only sooner.
* A lost connection is no result (agreed). If the very last message is lost, one side can still hold a result the other
  never heard. Without a server that cannot be closed, so the tests only forbid two different winners.
* A tiebreaker between different max HP can be won with no plays, because the rule is "more HP after resolution".
