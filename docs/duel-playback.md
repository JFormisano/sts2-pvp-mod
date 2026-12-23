# Watching a turn play out

After both players end their turn, `PlaybackView` replays it before the board jumps to the result: block, then self powers, then attacks one card at a time, yours first and then alternating. The duel itself still resolves both sides at once.

- `DuelPlayback.For` (game-free) splits `TurnResult` into phases and beats. `Engine` marks each event with the step and the play behind it.
- Only the drawn numbers move (`HeldDisplay`). No hook runs and no state or hash changes.
- The opponent's cards and potions are shown. Skip jumps to the result for that player.
- The next turn starts once both sides are done (45 s at most).
- `STS2PVP_PLAYBACK` = `full`, `fast` or `off`. Autoplay and match automation use `fast` unless it is set.
