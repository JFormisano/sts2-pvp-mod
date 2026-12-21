# M3 card coverage tests

Independent tests for card, power, potion and relic coverage in duels. Run: `dotnet test tests/CardCoverage.Tests`.

## Layout
- `Support/CardSource.cs`: the seam (`ICardSource`, `CardInfo`). Tests only see the catalog through it.
- `Support/ReferenceCardSource.cs`: the tests' own reference table (base-game values; "(test)" names are stand-ins for Doom/Osty mechanics).
- `Support/Harness.cs`: runs catalog plays through the real DuelCore engine.
- `Unit/`: table-driven now/later classification and single-item resolution.
- `EndToEnd/SignatureScenarios.cs`: Ironclad, Silent, Necrobinder, potion and relic scenarios.
- `Features/CardInteractions.feature` + `Steps/`: Gherkin (Reqnroll), player-facing.

## Status (builder commit 4e70b61)
CardCoverage: 1954 tests, 12 fail. DuelCore 280, GameAdapter.Core 78, GameAdapter 127, NetLink 75 and NetLink.Specs 19 all pass.
The 12 failures are reported bugs: Shadowmeld does nothing; player order changes results (Colossus, Shroud); Strangle bites on potions; Inferno and Self-Forming Clay ignore your own HP loss; Rupture ignores Poison; Hand Drill ignores relic damage; Shroud ignores Countdown; Sleight of Flesh ignores Strangle; Red Mask and Philosopher's Stone miss the opponent's first turn.

`Real/BuiltItemsTests.cs` checks new relics and powers against `docs/data/v0.111.1-rules.json`. `Real/NewRulingsTests.cs` holds the latest rulings.

## The five kept items
`Real/KeptItemsTests.cs` covers Lizard Tail, Beating Remnant, Pael's Legion, Undying Sigil (half damage from a doomed opponent, as in the base game; fails until built) and Helical Dart. Not testable yet: Ambergris's extra turn (agreed: one turn alone after your next turn resolves, the opponent waits and keeps their block; not built), and marking Lizard Tail used after a duel (game layer, not built).

## Next steps
Rerun after the builder's fixes; open a test PR once the builder's work is ready.
