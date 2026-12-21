# M3 card coverage tests

Independent tests for card, power, potion and relic coverage in duels. Run: `dotnet test tests/CardCoverage.Tests`.

## Layout
- `Support/CardSource.cs`: the seam (`ICardSource`, `CardInfo`). Tests only see the catalog through it.
- `Support/ReferenceCardSource.cs`: the tests' own reference table (base-game values; "(test)" names are stand-ins for Doom/Osty mechanics).
- `Support/Harness.cs`: runs catalog plays through the real DuelCore engine.
- `Unit/`: table-driven now/later classification and single-item resolution.
- `EndToEnd/SignatureScenarios.cs`: Ironclad, Silent, Necrobinder, potion and relic scenarios.
- `Features/CardInteractions.feature` + `Steps/`: Gherkin (Reqnroll), player-facing.

## Status (follow-up branch, builder commit 5505a18)
1872 tests: 1865 pass, 7 fail (reported): sudden death doubles potion, relic and orb damage; Intangible is applied before block and Osty and not to sudden-death HP loss; Friendship gives +2 Strength instead of -2.
`Real/BaseGameRulesTests.cs` holds the agreed base-game rules. `Real/ProposedTimingTests.cs` holds timings that may still change (`--filter "Rules=Proposed"`).

## Next steps
Rerun after the builder's fixes; open a test PR once the builder has one.
