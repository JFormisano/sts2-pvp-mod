# M3 card coverage tests

Independent tests for card, power, potion and relic coverage in duels. Run: `dotnet test tests/CardCoverage.Tests`.

## Layout
- `Support/CardSource.cs`: the seam (`ICardSource`, `CardInfo`). Tests only see the catalog through it.
- `Support/ReferenceCardSource.cs`: the tests' own reference table (base-game values; "(test)" names are stand-ins for Doom/Osty mechanics).
- `Support/Harness.cs`: runs catalog plays through the real DuelCore engine.
- `Unit/`: table-driven now/later classification and single-item resolution.
- `EndToEnd/SignatureScenarios.cs`: Ironclad, Silent, Necrobinder, potion and relic scenarios.
- `Features/CardInteractions.feature` + `Steps/`: Gherkin (Reqnroll), player-facing.

## Status (builder commit 6d0cd6f)
All suites pass: CardCoverage 1997, DuelCore 280, GameAdapter.Core 100, GameAdapter 135, MatchFlow 115, NetLink 75, NetLink.Specs 19. Nothing in src/Game is compiled or verified by these tests.
`Real/CalculatedCardTests.cs` plays each calculated card after one that changes its number. `Real/AmbergrisTests.cs` covers the extra turn, which comes right after the drink turn.

`Real/BuiltItemsTests.cs` checks new relics and powers against `docs/data/v0.111.1-rules.json`. `Real/NewRulingsTests.cs` holds the latest rulings.

## The five kept items
`Real/KeptItemsTests.cs` covers Lizard Tail, Beating Remnant, Pael's Legion, Undying Sigil (half damage from a doomed opponent, as in the base game; fails until built) and Helical Dart. Not testable yet: Ambergris's extra turn (agreed: one turn alone after your next turn resolves, the opponent waits and keeps their block; not built), and marking Lizard Tail used after a duel (game layer, not built).

## Next steps
These tests are newer than the copy on the builder's branch: bring this branch's tests in with, or right after, PR #15.
