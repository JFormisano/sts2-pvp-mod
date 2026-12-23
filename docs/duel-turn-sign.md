# Duel Turn sign: build notes

Approved by Jacob on 2026-12-22, 4:06 PM ET. The picture is `duel-turn-text/stone-sign-with-clock.png` in the project files, not here, because it contains game art. Figma: https://www.figma.com/design/ccHLJNjU7aL0fwFIARfmI3?node-id=15-2878 (option F).

Measured on a 1920 x 1080 screen. Everything below is relative to the sign's top left.

## Sign
- 540 x 132 at `690,76`, centered, hanging from the game's top bar.
- Outer shape: `M6 0 L534 0 L529 44 L536 78 L516 116 L452 112 L430 126 L300 121 L276 127 L150 120 L96 125 L26 114 L5 84 L12 40 Z`, fill `#2B4453`, 6 px outline `#182833`.
- Inner line, 3 px, no fill, `#41616F`: `M20 0 L519 0 L515 45 L521 74 L508 102 L449 98 L427 112 L301 107 L277 113 L151 106 L95 111 L35 102 L19 80 L26 41 Z`.
- Sudden death: fill `#6E2224`, outline black, inner line `#A63A38`.

## Clock
- 94 px circle at `60,8`, the same place in every state. Fill `#182833`, 4 px black outline.
- Ring: 84 px across, about 8 px thick. Starts at 12 o'clock and runs clockwise for (time left / 120 s). Gold `#EFC851`; red `#F0705A` under 10 seconds and in sudden death.
- Time centered as `1:27`, Kreon Bold 31, cream `#FFF6E2`; red under 10 seconds.

## Text
- Left aligned at x 172. Both lines have the usual black shadow (3 px down, 3 px soft, 85%).
- Title: 50 px, gold `#EFC851`, 3 px outline `#10202B`, line top at y 4 (the picture's title sits 45 px above the second line's centre). Drawn in Spectral Bold, which is a guess: use the font resource of the game's own "Player Turn" banner.
- Second line: Kreon Bold 28, cream, line top at y 67.

| State | Title | Second line | Clock |
|---|---|---|---|
| Planning | Duel Turn 6 | Play your cards | 1:27, gold ring |
| Under 10 seconds | Duel Turn 6 | Hurry! (red) | 0:09, red |
| Waiting for the opponent | Duel Turn 6 | Waiting for your opponent | "…", no ring |
| Turn 15 and later | Duel Turn 15 | Sudden Death | 1:27, red ring, red sign |
| Tiebreaker | Tiebreaker | One turn decides it | 1:27, gold ring |

## Not drawn, so the builder's call (tell Jacob what was chosen)
- Sudden death while under 10 seconds or waiting. Suggestion: the sign stays red and "Waiting for your opponent" or "Hurry!" replaces the second line.
- While a turn resolves there is no timer. Suggestion: title only, empty clock, no second line.

## In the code
- The stone, lettering and placement are `StoneSign`; `DuelSign` and `OpponentSign` (`src/Game/Match/Ui`) add what each says.
- The passing notice box sits at `510,120 900x76` and would overlap the sign. During a duel, move it below (y 220 or lower).
- The Label must not catch the mouse, and the game's own "Player Turn" banner stays.

## Where it sits

The sign is a child of the game's run UI (`NGlobalUi`), placed before the top bar, so tooltips, potion popups, card
screens, the map and the pause menu are all drawn over it. When the relic row reaches under it, it slides down to clear
the relics, at most to y 240, which fits two rows. With a third row the relics are drawn over it.

## Opponent sign

Outside duels the same stone hangs in the same place with one line in the title lettering, 40 px: `Opponent: Act 3 Floor 15`
(also `Opponent: starting`, and `(died)` or `(beat the boss)` at the end). It is 72 high and as wide as its text plus 40 px
each side. It has no clock. Like the duel sign it is hidden on the map, the deck and the pause menu, and the game's card
screens are drawn over it. Only one of the two signs ever shows.

With two rows of relics the opponent sign hangs low enough to cover a room's own things, so it is hidden at a rest site,
in an event (not an Ancient's) and over the open shop. It stays up everywhere else, and the duel sign is unchanged.
