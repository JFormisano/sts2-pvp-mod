# STS2 PVP

A Slay the Spire 2 mod for one-on-one matches against a friend. You each play your own run on the same seed, and after every act boss the two of you duel.

This is a fan-made mod. It is not affiliated with or endorsed by the makers of Slay the Spire 2.

## Status

Early and still being tested.

- Works with Slay the Spire 2 **v0.111.1** (the normal Steam version, not a beta) on Windows.
- Two players have connected over Steam and played by hand. A full three-act match played by hand has not been confirmed yet.
- Both players need the exact same build. The game refuses to connect if they differ.

## Install and play

Follow [docs/install.md](docs/install.md). It covers installing, checking that your builds match, inviting a Steam friend and uninstalling.

You can also join by the host's IP address. The host must allow TCP port 33772, and over the internet that needs port forwarding or a VPN. This route has not been tried between two PCs.

With mods on, the game uses a separate save profile. Your normal progress comes back when you remove the mod.

## How a match works

**The run**

- One against one, same seed, at ascension 0, with all content unlocked for both players.
- Each of you plays an act as usual, up to and including its boss. Whoever gets there first waits.
- The run is not saved. Quitting it, including by closing the game, forfeits the match.
- A lost connection with nobody quitting is no result for either player.
- If you die during a run, the other player keeps playing and wins by getting further than you did. If you both die on the same floor, the match is a draw.

**Duels**

- Each duel starts at full max HP.
- Winning the Act 1 or Act 2 duel earns an elite reward: gold, a relic and a card choice. The Act 3 duel decides the match.
- A drawn Act 3 duel goes to a one-turn tiebreaker: your whole deck in hand, and the player left with more HP wins.

**Turns**

- Both players plan at the same time, with a 120-second timer. Your plays stay hidden until you have both ended the turn.
- While you plan, the opponent's health bar stays still. You see the damage your plays send, the block you will have and the powers your plays add.
- Changes to your own hand, deck or energy happen right away. Anything that touches the board happens when the turn resolves.
- Block and powers on yourself resolve first, then both players' attacks side by side, then deaths, then end-of-turn effects such as Doom. A duel can be a draw.
- The resolved turn then plays out: block, powers, and the attacks one card at a time, with your opponent's cards shown. You can skip it, and the next turn starts once both of you are done.
- From turn 15, sudden death doubles card damage and adds a growing unblockable HP loss every third turn.

Cards, relics and potions follow the base game wherever simultaneous turns allow. [docs/card-coverage.md](docs/card-coverage.md) describes what each one does in a duel. Much of that is covered by tests but has not yet been seen in the real game.

## Planned

Not built yet, in this order:

1. A list of the cards your opponent played last turn.

## Building from source

The mod is compiled against the game's own files, so building it needs Windows, a copy of the game and the .NET 9 SDK.

1. Copy `Directory.Build.props.example` to `Directory.Build.props` and set `Sts2Path` to your game folder.
2. Run `dotnet build Sts2Pvp.csproj -c Release`. This also copies the mod into the game's `mods` folder.
3. To make a zip for your friend, run `powershell -File tools\package\package-mod.ps1`. It builds the mod itself and writes the zip and `INSTALL.txt` to `dist\`.

## Tests

The tests don't need the game. They need the .NET 8 SDK and run one project at a time:

```sh
dotnet test tests/DuelCore.Tests
```

The projects are `CardCoverage.Tests`, `DuelCore.Tests`, `GameAdapter.Core.Tests`, `GameAdapter.Tests`, `MatchFlow.Tests`, `NetLink.Specs`, `NetLink.Tests` and `Verify.Tests`. A test run may reformat some `*.feature.cs` files; don't commit those changes.

New features are tested in the real game with a CLI that clicks and looks as a player does: [how to use it](.claude/skills/verify/SKILL.md), and the [feature map](docs/features.md) it goes by. The older scripted duels are described in [docs/autoplay.md](docs/autoplay.md).

## Layout

| Path | What is there |
|---|---|
| `src/DuelCore` | Duel rules and turn resolution, in plain C# |
| `src/NetLink` | Networking between the two players, over Steam or TCP |
| `src/GameAdapter.Core` | Translates game actions into duel commands, and runs the match flow |
| `src/Game` | Patches and screens inside the game |
| `tests` | Tests and autoplay scripts |
| `tools` | Packaging and the card coverage table generator |
| `docs` | API notes, design notes and verification checklists |

## Developer docs

- [Duel rules API](docs/duelcore-api.md)
- [Network API](docs/netlink-api.md)
- [Game adapter API](docs/gameadapter-api.md)
- [Match flow API](docs/match-flow-api.md)
- [Steam invites](docs/steam-invites.md)
