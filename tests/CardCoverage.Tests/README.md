# M3 card coverage tests

Independent tests for card, power, potion and relic coverage in duels. Run: `dotnet test tests/CardCoverage.Tests`.

## Layout
- `Support/CardSource.cs`: the seam (`ICardSource`, `CardInfo`). Tests only see the catalog through it.
- `Support/ReferenceCardSource.cs`: the tests' own reference table (base-game values; "(test)" names are stand-ins for Doom/Osty mechanics).
- `Support/Harness.cs`: runs catalog plays through the real DuelCore engine.
- `Unit/`: table-driven now/later classification and single-item resolution.
- `EndToEnd/SignatureScenarios.cs`: Ironclad, Silent, Necrobinder, potion and relic scenarios.
- `Features/CardInteractions.feature` + `Steps/`: Gherkin (Reqnroll), player-facing.

## Status (at builder commit 366fe90)
1846 tests: 1844 pass, 2 fail (real bugs, in `Real/OstyRowTests.cs`): re-summoning a living Osty does not add HP, and Spur heals the player instead of Osty.
`Real/` runs on the builder's real catalog (1207 rows). `Real/ProposedTimingTests.cs` covers timings Jacob has not confirmed (`--filter "Rules=Proposed"`).
`src/Game` changes are not compiled against the game here.

## Next steps
1. Rerun after the builder fixes the two Osty bugs.
2. Once PR #9 is verified and built on Jacob's PC and merged, merge main into this branch, rerun, then squash-merge PR #10.
