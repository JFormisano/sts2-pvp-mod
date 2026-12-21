# Card coverage (M3)

Status: work in progress. Catalog API is in `src/GameAdapter.Core/Coverage`.

## API
* `CoverageCatalog.All / Of(kind) / Find(kind, id)`: rows of `CatalogEntry(Id, Kind, Character, Status, Notes, Commands)`.
  `Kind` is Card, Power, Relic or Potion. `Status` is Full, Partial or Unsupported.
* `CoverageCatalog.Mapped(entry, mapper?)`: runs a card or potion row's `Commands` through `CommandMapper` to get a DuelCore `Play` plus warnings.
* `Classification.Of(GameCommand)` gives `(Timing, Phase)`; `Classification.Of(Effect)` gives `Timing`; `IsAllNow(Play)`.
  Now: draw, energy, discard, exhaust, create card, X count (own hand/deck/energy). Later: block (phase Block), self powers, HP loss, heal, Osty summon (phase SelfPower), opponent damage and debuffs (phase Chain).
* Rows are registered in `CatalogData` (currently seed rows only; per-character tables follow from the decompiled game data).

## Coverage table
| Id | Kind | Character | Status | Notes |
|---|---|---|---|---|
| STRIKE_IRONCLAD | Card | Ironclad | Full | |
| DEFEND_IRONCLAD | Card | Ironclad | Full | |
| BASH | Card | Ironclad | Full | |

## M3 status / next steps (for a fresh session)
Done so far: catalog + classification API skeleton, three seed rows, project builds.
Blocked on data: the full list of cards, powers, relics and potions for stable v0.111.1 exists only in the decompile on Jacob's PC (C:\Users\ftopi\SLS2\decompiled; never commit it). Ask the coordinator to pull a compact dump (id, character, rarity, OnPlay commands, power ids) from it.
Next:
1. Fill `CatalogData` per character from that dump; generate the table above.
2. Mapper gaps: more powers in `CommandMapper.PowerNames` (currently 9), Heal and Osty summon interception in `src/Game`, end-of-turn effects (Metallicize-style), intent-reading cards.
3. Table-driven tests (tester thread) over `CoverageCatalog.All`.
4. Update the bible, squash-merge after the tester verifies.

## Effects table schema (input for the catalog)
`EffectsTable.Parse(json)` reads `docs/data/v0.111.1-effects.json`: `{ "version", "entries": [ { "id", "kind": Card|Power|Relic|Potion, "character", "rarity", "notes", "commands": [ { "kind": Damage|GainBlock|ApplyPower|LoseHp|Heal|SummonOsty|Now, "amount", "hits", "target": Self|Opponent|OpponentOsty|Both, "powerId", "unblockable", "nowKind", "source": Fixed|OwnBlock, "strengthMultiplier" } ] } ] }`.
Amounts are base values. Status is computed: Partial when the mapper warns, Unsupported when nothing maps.
