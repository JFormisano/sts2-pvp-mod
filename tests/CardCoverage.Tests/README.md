# M3 card coverage tests

Independent tests for card, power, potion and relic coverage in duels. Run: `dotnet test tests/CardCoverage.Tests`.

## Layout
- `Support/CardSource.cs`: the seam (`ICardSource`, `CardInfo`). Tests only see the catalog through it.
- `Support/ReferenceCardSource.cs`: the tests' own reference table (base-game values; "(test)" names are stand-ins for Doom/Osty mechanics).
- `Support/Harness.cs`: runs catalog plays through the real DuelCore engine.
- `Unit/`: table-driven now/later classification and single-item resolution.
- `EndToEnd/SignatureScenarios.cs`: Ironclad, Silent, Necrobinder, potion and relic scenarios.
- `Features/CardInteractions.feature` + `Steps/`: Gherkin (Reqnroll), player-facing.

## Status (builder commit 1d2da01)
CardCoverage 1991 tests, 1 fails: the Ambergris table row heals a flat 50 instead of 50% of max HP. DuelCore 280, GameAdapter.Core 96, GameAdapter 135, MatchFlow 115, NetLink 75 and NetLink.Specs 19 all pass.
`Real/CalculatedCardTests.cs` plays each calculated card after one that changes its number (Stack and Squeeze use the game's number). `Real/AmbergrisTests.cs` covers the extra turn; It comes right after the drink turn (Jacob); those timing tests fail until the engine changes.

`Real/BuiltItemsTests.cs` checks new relics and powers against `docs/data/v0.111.1-rules.json`. `Real/NewRulingsTests.cs` holds the latest rulings.

## The five kept items
`Real/KeptItemsTests.cs` covers Lizard Tail, Beating Remnant, Pael's Legion, Undying Sigil (half damage from a doomed opponent, as in the base game; fails until built) and Helical Dart. Not testable yet: Ambergris's extra turn (agreed: one turn alone after your next turn resolves, the opponent waits and keeps their block; not built), and marking Lizard Tail used after a duel (game layer, not built).

## Next steps
Rerun after the builder's fixes; open a test PR once the builder's work is ready.
