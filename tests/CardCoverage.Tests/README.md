# M3 card coverage tests

Independent tests for card, power, potion and relic coverage in duels. Run: `dotnet test tests/CardCoverage.Tests`.

## Layout
- `Support/CardSource.cs`: the seam (`ICardSource`, `CardInfo`). Tests only see the catalog through it.
- `Support/ReferenceCardSource.cs`: the tests' own reference table (base-game values; "(test)" names are stand-ins for Doom/Osty mechanics).
- `Support/Harness.cs`: runs catalog plays through the real DuelCore engine.
- `Unit/`: table-driven now/later classification and single-item resolution.
- `EndToEnd/SignatureScenarios.cs`: Ironclad, Silent, Necrobinder, potion and relic scenarios.
- `Features/CardInteractions.feature` + `Steps/`: Gherkin (Reqnroll), player-facing.

## Status (89 tests, all pass against DuelCore on main)
Written against the tests' own reference catalog because the builder's M3 catalog had not landed yet.

## Next steps
1. When the builder's catalog PR lands, add an `ICardSource` adapter over it and switch `CardSources.Create()`. Every test then runs on real data.
2. Add table rows for every card the builder lists (classification table in `Unit/ClassificationTests.cs`, expectations from the bible rules, not from the catalog).
3. Add Silent/Necrobinder/Ironclad cards the catalog covers that the reference table lacks (Defect/Regent if present).
4. Report every bug to the coordinator with failing test, expected, actual and commit. Squash-merge once all pass on main.
