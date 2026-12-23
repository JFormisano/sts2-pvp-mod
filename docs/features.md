# Feature map

What the mod does, from the player's side, and how to get there. Used by people and by the [verify skill](../.claude/skills/verify/SKILL.md). **Every new or changed feature updates this file before its PR merges.**

Each entry: what it is, how a player reaches it, and the CLI route that gets there (`verify go <route>`, two copies unless noted). Keep it to a few lines; how it works belongs in its own doc.

## Menus

### PVP menu
What: the mod's own screen, with Host and Join banners and the build number at the bottom right.
Reach: main menu, PVP.
Route: `pvp` (one copy)

### Host
What: opens a match for one opponent. You choose a full match or a Custom Duel, invite a Steam friend or host by IP, and can type a seed.
Reach: PVP, Host, then Full match or Custom Duel.
Route: `pvp`, then `click "Host"` (one copy)

### Join
What: joins a match. Lists Steam friends who are hosting, and takes the host's IP.
Reach: PVP, Join.
Route: `pvp`, then `click "Join"` (one copy). Friends and invites need two Steam accounts, so they are checked by hand.

### Steam invite
What: a popup saying who invited you, with Join and Decline. During a run it is only a notice.
Reach: a friend hosts and invites you through Steam.
Route: none; by hand with two Steam accounts.

### Lobby
What: both players, their characters, the seed, and the check mark to be ready. Back takes Ready back first, then leaves.
Reach: host and wait for someone, or join.
Route: `lobby` or `custom-duel-lobby`

### Character pick
What: portraits at the bottom of the lobby. Your opponent's pick has a red frame. It locks once you are ready.
Reach: in the lobby, press a portrait.
Route: `lobby`, then `click SILENT`

### Builds that don't match
What: a popup showing both builds, or both game versions, when they differ.
Reach: join a host who has another build.
Route: none yet; the CLI starts both copies on one build.

## Matches

### Full match
What: both climb the same seed and duel after each act boss. The Act 3 duel decides it.
Reach: Host, Full match; both ready.
Route: `match`. For a boss: `skip boss`, then `skip enemies` and win the fight.

### Custom Duel
What: one duel and no climb. Both build a deck, relics and potions within limits the host sets.
Reach: Host, Custom Duel; both ready.
Route: `duel` (both keep the starter deck)

### Duel rules
What: the host's limits on deck size, copies, upgrades, relics and potions, and the starting health. The guest only reads them, and a change takes the guest's Ready back.
Reach: in a Custom Duel's lobby, on the right. Minus and plus (hold to go faster), or click the health and type it.
Route: `custom-duel-lobby`

### Build your loadout: cards
What: pick cards of your character and colorless ones, with search and filters. Your deck is on the right, where a card is removed or upgraded.
Reach: in a Custom Duel's lobby, press Build your loadout.
Route: `custom-duel-lobby`, then `click "Build your loadout"`

### Build your loadout: relics and potions
What: two more tabs in the builder, for any relic and potion. Your starting relic is free.
Reach: in the builder, press Relics or Potions.
Route: `custom-duel-lobby`, then `click "Build your loadout"` and `click "Relics"`

### Loadout that breaks the rules
What: the builder says in red what does not fit, and the lobby's check mark is dimmed until it does. Nothing is removed for you.
Reach: go over a limit in the builder, or the host lowers one.
Route: `custom-duel-lobby`, then the host changes a limit

### Relics with a pick-up effect
What: relics that do something when you get them, such as a card choice, do it before the duel starts.
Reach: put one in your loadout; both ready.
Route: `custom-duel-lobby`, pick the relic, then `go ready`

### Opponent sign
What: a stone sign with your opponent's act and floor. Hidden on the map and in duels.
Reach: in a full match, enter any room.
Route: `match`

### Waiting at the boss
What: a popup while your opponent is still climbing, with Forfeit (press it twice).
Reach: beat the act boss and take the rewards before your opponent does.
Route: `match`, then only the host beats the boss

### Duel rewards
What: the winner of an Act 1 or 2 duel gets gold, a relic and a card choice. Both go back to their own run.
Reach: win the Act 1 or 2 duel, press Continue.
Route: `match`, then both beat the boss

### Dying in the run
What: you watch while your opponent climbs on. They win by getting further than you did.
Reach: die in a normal fight of a full match.
Route: `match`, then `skip hp 1` in a fight and `click "End Turn"`

### Result and Rematch
What: Victory, Defeat, Draw or No result, and why. Rematch brings both back to the lobby, and in a Custom Duel keeps each loadout.
Reach: finish a match.
Route: `duel`, then play it out

### Quitting and lost connections
What: leaving forfeits, and the other player wins. A crash or lost connection is no result.
Reach: leave the run or close the window; or the game dies.
Route: `duel`, then `guest close` or `guest kill`

## Duels

### Planning at the same time
What: both play cards at once, and nobody sees the other's plays until both have ended the turn.
Reach: any duel.
Route: `duel`

### Duel Turn sign
What: a stone sign with the turn, what to do now and a clock from 120 seconds. Red under 10 seconds.
Reach: any duel; at the top of the screen.
Route: `duel`

### Turn preview
What: your opponent's health bar stays still while you plan. Beside them you see the damage you are sending, and faded icons for powers your cards add.
Reach: in a duel, play an attack or a card that gives a power.
Route: `duel`, then `drag "Strike#1" opponent`

### Turn playback
What: the finished turn plays out: block, powers, then attacks one card at a time. Skip jumps to the end.
Reach: both end their turn.
Route: `duel`, then both `click "End Turn"`

### Opponent played last turn
What: a stone tablet on the right listing their cards and potions. Hover a line to see the card. More than 6 lines scroll.
Reach: from turn 2, if they played anything.
Route: `duel`, the guest plays a card, then both `click "End Turn"`

### Fighters and power icons
What: your opponent's real character opposite you on the same line, with their Osty in front. Each fighter has one row of power icons under their health bar, the game's own first and then the duel's.
Reach: any duel. Osty needs a Necrobinder.
Route: `custom-duel-lobby`, then `guest click NECROBINDER` and `go ready`

### Opponent's orbs
What: a line under your opponent with the orbs they had when the turn began.
Reach: duel a Defect.
Route: `custom-duel-lobby`, then `guest click DEFECT` and `go ready`

### Sudden death
What: from turn 15 card damage doubles, and every third turn both lose HP. The sign turns red.
Reach: keep a duel going to turn 15.
Route: `duel`, then end 14 turns

### Tiebreaker
What: one last turn with your whole deck in hand. More HP wins. In a Custom Duel a deck above 30 cards gives a random 30, and the rest can be drawn.
Reach: draw the deciding duel: Act 3, or a Custom Duel.
Route: start with `--env STS2PVP_AUTOMATCH=draw --guest-env STS2PVP_AUTOMATCH=draw`, then `duel`
