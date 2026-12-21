# M3 card coverage tests

Independent tests for card, power, potion and relic coverage in duels. Run: `dotnet test tests/CardCoverage.Tests`.

## Layout
- `Support/CardSource.cs`: the seam (`ICardSource`, `CardInfo`). Tests only see the catalog through it.
- `Support/ReferenceCardSource.cs`: the tests' own reference table (base-game values; "(test)" names are stand-ins for Doom/Osty mechanics).
- `Support/Harness.cs`: runs catalog plays through the real DuelCore engine.
- `Unit/`: table-driven now/later classification and single-item resolution.
- `EndToEnd/SignatureScenarios.cs`: Ironclad, Silent, Necrobinder, potion and relic scenarios.
- `Features/CardInteractions.feature` + `Steps/`: Gherkin (Reqnroll), player-facing.

## Status (at builder commit 828338e)
All tests pass. `Real/` runs on the builder's real catalog (1207 rows). `Real/ProposedTimingTests.cs` covers timings Jacob has not confirmed (`--filter "Rules=Proposed"`).

## Next steps
1. After PR #9 is merged, merge main into this branch, rerun, then squash-merge PR #10.
2. For the follow-up branch (claude/project-thread-pyolxl-m3b): its docs no longer list every pass-through power, so classify them from the rules (own hand/deck/energy = now).
