# M3 card coverage tests

Independent tests for card, power, potion and relic coverage in duels. Run: `dotnet test tests/CardCoverage.Tests`.

## Layout
- `Support/CardSource.cs`: the seam (`ICardSource`, `CardInfo`). Tests only see the catalog through it.
- `Support/ReferenceCardSource.cs`: the tests' own reference table (base-game values; "(test)" names are stand-ins for Doom/Osty mechanics).
- `Support/Harness.cs`: runs catalog plays through the real DuelCore engine.
- `Unit/`: table-driven now/later classification and single-item resolution.
- `EndToEnd/SignatureScenarios.cs`: Ironclad, Silent, Necrobinder, potion and relic scenarios.
- `Features/CardInteractions.feature` + `Steps/`: Gherkin (Reqnroll), player-facing.

## Status (builder commit 9a1c550, tests updated for Jacob's rulings of 2026-12-21)
CardCoverage: 1939 tests, 17 fail. DuelCore: 280 tests, 7 fail. GameAdapter.Core, GameAdapter, NetLink and NetLink.Specs all pass.
- Waiting on the builder (rulings not built yet): Plating block at end of turn (5 CardCoverage, 1 DuelCore); area attacks hit only the Necrobinder (6 DuelCore).
- Bugs reported (12 CardCoverage): Shadowmeld does nothing; player order changes results (Colossus, Shroud); Strangle bites on potions; Inferno and Self-Forming Clay ignore your own HP loss; Rupture ignores Poison; Hand Drill ignores relic damage; Shroud ignores Countdown; Sleight of Flesh ignores Strangle; Red Mask and Philosopher's Stone miss the opponent's first turn.

`Real/BuiltItemsTests.cs` checks new relics and powers against `docs/data/v0.111.1-rules.json`. `Real/NewRulingsTests.cs` holds the latest rulings.

## Planned tests for the five kept items (Jacob: keep them, none banned; build not started)
- Lizard Tail: first death revives at 50% max HP (at least 1), then used up for the rest of the match run; works against attacks, Poison, Doom and sudden-death loss; both players dying on the same turn with one Tail (holder wins) and with two (duel continues); used in an earlier duel means gone later.
- Undying Sigil: the opponent's Doom triggers at the start of your turn instead of the end; a foe at or below its Doom deals half powered attack damage to you.
- Beating Remnant: at most 20 HP lost per turn across attacks, Poison, Doom, self damage and sudden death; block not counted; resets each turn; Doom interaction needs checking.
- Pael's Legion: doubles the next card block gain only, then 2 turns of cooldown; unpowered block does not use it.
- Ambergris: heals 50% max HP, then an extra turn after the next one. How an extra turn works with simultaneous turns needs a design and Jacob's answer before tests.

## Next steps
Rerun after the builder's fixes; open a test PR once the builder's work is ready.
