---
name: verify
description: Tests the STS2 PVP mod in the real game with the verification CLI (tools/Verify) and brings back proof. Use when a feature or fix has to be seen working in the game, when a new feature needs its game test, or instead of writing a new script in tests/autoplay.
---

# Verify a feature in the real game

One CLI drives the game as a player does: it looks at the screen, clicks, drags, types and records. Don't write a script or test code in the mod for a feature. If the CLI can't do something, add it to the CLI.

## Before you start

- It runs on Jacob's PC only (the game is there). One session at a time uses the game. **Ask before a run** unless Jacob has said the PC is free.
- Find the feature in [docs/features.md](../../../docs/features.md): how a player reaches it, and which route gets you there.
- List what you will check before you look, from the feature's agreed design.

## A run

In the repository, on the commit you are testing. `verify` stands for `dotnet run --project tools/Verify --`.

```
verify build --to $HOME\SLS2\verify\<name>-build
verify start --out $HOME\SLS2\verify\<name> --mod $HOME\SLS2\verify\<name>-build --copies 2
verify go duel
verify look
verify drag "Strike#1" opponent
verify check state duel.plays=1
verify shot after-strike
verify stop
```

`verify help` lists every command and condition. `verify status` says whether the copies still answer: run it first when something looks off.

**Always end with `verify stop`**, also after a failure. It closes only the copies it started, puts the player's mod back, compares the saves and writes `report.md`. If a session died, `verify stop` from a new one still cleans up.

## Rules for a proof

1. **Test the feature with a player's actions**: `click`, `drag`, `hover`, `key`, `pad`. `skip`, `give` and the `STS2PVP_*` switches (`--env`) are only for reaching it. The report lists the shortcuts.
2. **Check the action and what came of it**, on both copies where both should show it.
3. **`check` what matters.** Only `check`, `wait` and steps in a file decide the verdict. A run without checks proves nothing.
4. **Look at every picture yourself.** `check text` also finds text behind an open screen, and no check sees that something is ugly, cut off or in the wrong place.
5. **Film what moves** (`film NAME`, then `cut`): animations, drags, screens that change.
6. A failed check stays in the report. After a fix, build again and start a new run.
7. Reach the feature in every way the map lists, not just the easiest one.

## Give Jacob

The pass/fail report, the pictures, a short video if something moves, the logs and the commit. All of it is in the `--out` folder. The pictures show the game's art, so they never go in the repository. Without ffmpeg on the PC a film stays a folder of pictures; the step says how to turn it into a video elsewhere.

## Keep it true

- **A new or changed feature updates `docs/features.md` before its PR merges.** Keep each entry to a few lines.
- Worth repeating? Put the steps in `tools/Verify/checks/<name>.steps`. A way to a screen goes in `tools/Verify/routes`.
- The scripts in `tests/autoplay` stay until the CLI has replaced them. How that is decided: [docs/autoplay.md](../../../docs/autoplay.md#moving-to-the-verification-cli).
- After a change to `src/Game/Verify` or `tools/Verify`: `dotnet test tests/Verify.Tests`, and `tools/Verify/standin/run.sh`, which tries every command on a small app without the game.

## Good to know

- Names: `"End Turn"` is a text, `.NEndTurnButton` a class, `/BackButton` a node, `@960,400` a place on a 1920 x 1080 screen. `#2` takes the second match.
- `opponent` and `me` are the two fighters. Portraits go by id: `SILENT`. Ribbons have no text: `.NConfirmButton`, `.NBackButton`.
- A click fails if something is in front of the button or it is switched off. That is a finding, not a nuisance.
- `key` and `pad` bring the copy's window to the front, because the game ignores both otherwise. `pad` presses what Steam would report; a real controller is still a check by hand.
- Turns have a 120 second timer, and it runs while you think. Put a long turn in a steps file.
- A copy under the CLI can only play the other copy of the same run, never a real player.
