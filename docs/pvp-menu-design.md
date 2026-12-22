# PVP menu design

Approved by Jacob on 2026-12-22. The source is the Figma file "STS2 PVP menu"; this page and the pictures in [pvp-menu-design/](pvp-menu-design/) are enough to build from without it.

- Everything is measured on a **1920 x 1080** screen, written as `x,y wxh` from the top left. The pictures are exported at 1280 x 720, so multiply by 1.5.
- Outlines for the torn and chipped shapes are in [shapes.json](pvp-menu-design/shapes.json), in pixels from each shape's own top left. `polygons` can go straight into a `Polygon2D` or `DrawColoredPolygon`; `svg_paths` have curves.
- Where the game already has the real piece (banner, ribbon, stone pop-up, red and green button, portrait), prefer it over drawing ours. The drawings imitate the game, from screenshots.

## What to build when

**Part 1, the new look for what works today:** screens 1, 2, 3, 5 (see below), 6, 7, 8, 9 (see below), 10 to 18 without Rematch.

**Later, needs new code:**

| Feature | Screens | Until then |
|---|---|---|
| Friends hosting now | 4 | Use screen 5 with only the heading "Join a Steam friend" and the text "Accept your friend's Steam invite, or pick Join Game in Steam's friends list." Leave out "Friends hosting now" and "None of your friends are hosting." |
| Pick your character in the lobby, and see the opponent's pick | 6 to 9 | See "Character picking in part 1" |
| Undo Ready until the other player is ready | 9 | Status text is "Ready. Waiting for Mossling." and Back leaves the lobby, as Cancel does now |
| Rematch | 15 to 17 | One centered red Main menu button, as on screen 18, and no rematch text |
| Copy IP | 7 | Small; can go in part 1 or be left out |

### Character picking in part 1

Not drawn and not yet shown to Jacob; a suggestion so part 1 keeps a way to pick. Today the character is chosen before connecting. Put the lobby's row of five portraits (same size and place, `670,872`, 120 apart) on screens 3, 5 and 11, under the panel. On 3 and 5, shorten the stone panel to 1040 x 700 so it ends at y 840. Remember the last pick. In the lobby the row shows your pick, with the others locked. Leave the opponent's character line empty while the mod doesn't know it.

## Colors

| Use | Hex |
|---|---|
| Titles, selected menu line, your name, hover outline | `#EFC851` |
| Normal text | `#FFF6E2` |
| Quiet text | `#A9BBB8` |
| Opponent's name, border and pawn | `#F0705A` |
| Stone fill / light edge line / outline and dark boxes | `#2B4453` / `#41616F` / `#182833` |
| Red button fill / outline | `#A63A38` / `#6E2224` |
| Green button fill / outline | `#3E7F2B` / `#24511A` |
| Teal button fill / outline | `#2A7472` / `#174746` |
| Back ribbon fill / outline | `#94231F` / `#5A1212` |
| Confirm ribbon fill / outline | `#2C6480` / `#173C50` |
| Host banner fill / outline | `#7B6A57` / `#4F4337` |
| Join banner fill / outline | `#4F7341` / `#304A28` |
| Ready check | `#8CC265` |
| Text field fill | `#0C161D` |
| Dim over the menu, dark backings | `#0C161D` at 72%, `#05080B` at 50 to 55% |

Red marks the opponent. The Back ribbon and the red pop-up button are red too, because the game's own are.

## Text

Kreon throughout, which looks like the game's own menu font: use the game's font resource if it has one. Every label has a black shadow, 3 px down, 3 px soft, 85%.

| Style | Font | Size |
|---|---|---|
| Menu line | Kreon Regular | 38 |
| Panel and banner title | Kreon Bold | 36 |
| Button, row heading, name in a friend row | Kreon Bold | 30 |
| Banner description | Kreon Regular | 30 |
| Body | Kreon Regular | 26 |
| Small | Kreon Regular | 22 |
| Character name in the lobby | Spectral Bold (a guess at the game's font) | 84 |

## Parts

- **Menu line:** `460x48`, centered, 52 apart. Selected: gold, with a gold flourish (46 x 18) 16 px from each side of the word. The right flourish mirrors the left.
- **Banner:** `424x830`. Title at y 92. Picture `44,170 336x250` with a 5 px `#EDC79E` frame. Description at y 520, 324 wide. A thin inner line 18 px from the sides and 28 px from the top and bottom, 60%.
- **Stone panel:** three sizes, `680x560`, `820x620` and `1040x800`. 6 px dark outline, a 3 px light line 13 px inside it at 55%, title centered at y 42.
- **Red and green buttons:** torn, `270x84`, 4 px outline.
- **Teal buttons:** plain rounded rectangle (radius 8), 5 px outline inside. `240x60`, or `440x80` for the main one.
- **Ribbons:** `168x96`, flush with the screen edge. Back at `0,738`, Confirm at `1752,738`. White arrow at `36,18`, white check at `50,17`.
- **Text field:** `360x60`, radius 6, 3 px black outline, text 18 px in.
- **Portrait:** `100x148`, 3 px black border. Yours: 6 px gold border and glow. Opponent's: 6 px red border.
- **Pawn:** `24x30`, under the portrait at x + 38, y 1032. Gold for you, red for the opponent. If both pick the same character, show both pawns side by side and keep your gold border.
- **Player line:** `420x72`. 52 px round character icon, name at `70,2` (body), character at `70,36` (small). Ready puts a green check over the icon.
- **Friend row:** `860x88`. 56 px Steam picture at `20,16`, name at `96,8`, status at `96,46`, teal Join at `600,14`.

**States:** hover gives a gold outline and a soft gold glow (26 px, 70%). Disabled is 40% opacity, a disabled ribbon 35%, a locked portrait 40%.

**Behind a full screen or pop-up:** the main menu, blurred (14 px) and dimmed. Behind the invite pop-up: the same dim, no blur.

## Screens

Sample values: `Jacob` is this player, `Mossling` the opponent, `7KQ2M4XB` the seed, `192.168.1.24` an address, `0.4.0` the build. `/` marks a line break.

### 1 Main menu
![](pvp-menu-design/01-main-menu.png)

"PVP" sits directly under Multiplayer, in the game's own list and lettering, and behaves like the other lines. The boxed "PVP Match" button at the top right goes away. Keep whatever entries the game shows; the list in the picture is only an example.

### 2 PVP
![](pvp-menu-design/02-pvp.png)

- Body, centered at y 40: "You each climb your own run on the same seed and duel after every act boss."
- Host banner `512,110`: "Host", "Invite a friend to a match. / You pick the seed." Opens 3.
- Join banner `984,110`: "Join", "Join a PVP match hosted by a friend." Opens 5 (later 4).
- Small, centered at y 985: "The run is not saved, and leaving it forfeits the match."
- Small, bottom right `1580,1030`: "Build 0.4.0"
- Back returns to the main menu.

### 3 Host
![](pvp-menu-design/03-host.png)

Large panel at `440,140`, titled "Host a match". Top to bottom:

1. "Play with a Steam friend" (y 262), "Steam opens its invite window. You wait in the lobby." (y 308), large teal **Invite a Steam friend** at `740,375`. Opens 6 and Steam's invite window.
2. Divider y 515. "Host by IP" `540,556`, "For the same network, or two copies on one PC." `540,598`, teal **Host by IP** at `1140,564`. Opens 7.
3. Divider y 690. "Seed (optional)" `540,747`, field `1020,736` with placeholder "Random". Applies to both ways of hosting.

If Steam isn't available, leave out block 1 and its divider. Dividers are `880x3` at x 520.

### 4 Join, friends are hosting (later)
![](pvp-menu-design/04-join.png)

Large panel at `440,140`, titled "Join a match". "Friends hosting now" `530,252`. Friend rows at x 530, y 300, 402, 504, each with "Waiting for an opponent" and **Join**. Scroll when there are more than three. IP row as on screen 5.

### 5 Join, nobody is hosting
![](pvp-menu-design/05-join-empty.png)

- "None of your friends are hosting." (y 390) and "Ask a friend to host. They show up here, / or you can accept their Steam invite." (y 440). For part 1, use the text in the table above.
- Divider y 690. "Host's IP" `540,769`, field `740,758`, teal **Join by IP** `1140,758`. Opens 10. Keep the address the player typed last.

### 6 Lobby, waiting for a Steam friend
![](pvp-menu-design/06-lobby-steam.png)

Shared by 6 to 9:

- Your character's art fills the screen, as in the game's character select.
- Dark backing `20,24 440x186` (270 tall when there is a button), radius 10. You at `40,40`, opponent at `40,124`.
- Status text centered at `560,44 800`, on a dark backing `610,30 700x60`.
- Character box `218,332 680x380`, black at 50%, with the name `282,366`, HP and gold y 470, description y 518, starting relic y 600 and 634. All of this text comes from the game.
- Portraits from `670,872`, 120 apart, in the game's own order.
- Back left, Confirm right. Confirm is Ready, and is disabled until the match can be readied.
- Seed, small, bottom right `1580,1030`. Both players see it.

On this screen: the opponent line reads "Waiting for a friend" / "Invite sent", with a teal **Invite** at `40,214` that opens Steam's invite window again. Status: "Waiting for your friend to accept."

### 7 Lobby, waiting by IP
![](pvp-menu-design/07-lobby-ip.png)

Opponent line "Waiting for an opponent" / "Your IP: 192.168.1.24", teal **Copy IP** at `40,214`. Status: "Waiting for your opponent to join." The PC can have several addresses; today's code lists them all, so keep them all readable.

### 8 Lobby, both choosing
![](pvp-menu-design/08-lobby-both.png)

The button under the player list goes away. Status: "Mossling joined. Pick a character, then confirm." In part 1: "Mossling joined. Confirm when you're ready." Both players may pick the same character.

### 9 Lobby, you are ready
![](pvp-menu-design/09-lobby-ready.png)

Green check on you, other portraits locked, Confirm disabled. Status: "Waiting for Mossling. Go back to change your pick." Back undoes Ready here (later work); pressing it again leaves the lobby. Once both are ready, the run starts and Ready can't be undone.

### 10 to 14 Pop-ups

Pop-up `680x560` centered at `620,260`, body text from y 460. Two buttons: **red left** at `602,708`, **green right** at `1048,708`, sticking out 18 px past the panel. One button: centered, `825,708`.

| | Title | Text | Red | Green |
|---|---|---|---|---|
| [10](pvp-menu-design/10-joining.png) | Joining Mossling | Connecting, then checking that / both games match. | Cancel | |
| [11](pvp-menu-design/11-invite.png) | PVP invite | Mossling invited you to a PVP match. / / The run is not saved, and leaving it / forfeits the match. | Decline | Join |
| [12](pvp-menu-design/12-error-no-host.png) | Can't reach the host | No answer from 192.168.1.24. / Check the address, and that / the host is still waiting. | Back | Try again |
| [13](pvp-menu-design/13-error-builds.png) | Your mod builds don't match | You both need to install the same zip. | Back | |
| [14](pvp-menu-design/14-error-left.png) | Mossling left the lobby | The match did not start. / Host again to send a new invite. | Back | Host again |

- 10: by IP, the title is "Joining 192.168.1.24".
- 12 also covers "Could not host", with **Try again** and the error's own text.
- 13 uses the wide pop-up at `550,230`, text y 355, button `825,738`. Two dark boxes `330x190` at `620,450` and `970,450`: "You" in gold and the opponent's name in red, with each build below (36 bold). It also covers different game versions: "Your game versions don't match", "You both need the same version of Slay the Spire 2."
- 14: a guest gets only **Back**, and the text without the second line.
- Any other reason the match didn't start: the layout of 12, titled "The match did not start", with the reason as the text.

### 15 to 18 Match over

Same pop-up. Red **Main menu** left, green **Rematch** right (later work). Rematch takes both players back to the lobby.

| | Title | First line |
|---|---|---|
| [15](pvp-menu-design/15-over-win.png) | Victory! | You won the final duel. |
| [16](pvp-menu-design/16-over-loss.png) | Defeat | Your opponent won the final duel. |
| [17](pvp-menu-design/17-over-draw.png) | Draw | Even the tiebreaker was a tie. |
| [18](pvp-menu-design/18-over-no-result.png) | No result | The connection was lost, / so nobody wins. |

With Rematch, a second paragraph says "A rematch takes you both / back to the lobby." The first line keeps all the reasons in `MatchUi.ShowMatchResult`. No Rematch on No result, or when a player quit, because the other player may be gone.

## Not drawn

The waiting, "You died" and duel result pop-ups, and the notices at the top of the screen, come later in the same style and haven't been designed. If part 1 restyles them, use the `680x560` pop-up and keep their current text: Forfeit is the red button and still needs a second press, Continue is the green one. Notices can use the lobby's status backing.

## Stand-ins

These are simple drawings, not final art. Don't ship them.

| In the pictures | Use in the mod |
|---|---|
| Menu background and logo | The game's main menu, which is already behind the screens |
| Pictures on the Host and Join banners | The two from the game's own Multiplayer screen (Jacob's choice) |
| Lobby character art, portraits, character icons | The game's character select art |
| Heart and coin missing from the HP and gold line | The game's icons |
| Gray circles in friend rows | Steam profile pictures |

Load game art from the game at run time. Don't copy it into this repository.
