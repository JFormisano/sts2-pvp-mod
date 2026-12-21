# Match flow tests (M5, game-free part)

Written from the agreed rules, not from the implementation. `dotnet test tests/MatchFlow.Tests`.

* `Support/Contract.cs` is the only surface the tests use.
* `Support/ReferenceMatch.cs` is a test-owned reference over the real NetLink and DuelCore. It only proves the
  scenarios are consistent. **A green run here says nothing about the real match flow** until `MatchFactory.Create`
  is switched to an adapter over the real code.
* `ExistingCode/` runs code already on main the way a 3-act match uses it, without the reference.

## Binding the real code
Implement `IMatchPair` / `IMatchPeer` over the real classes, with two peers, one shared `ManualClock` and a loopback
link, and return it from `MatchFactory.Create`.

## Rules the written design leaves open (the tests accept either reading unless said)
* Does clearing the boss on the floor where the opponent died already count as passing it? Only the next floor is required to win.
* Act 1/2 reward: the plan says "gold, a relic and a card choice", the bible says "gold or a relic". Only the number of grants is checked.
* If the link drops with neither player quitting, who forfeits? Only quitting and a hung peer are tested.
* A tiebreaker between different max HP can be won with no plays, because the rule is "more HP after resolution". The tests use it as written.
