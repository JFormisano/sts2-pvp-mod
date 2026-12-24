# NetLink API (v1, protocol 8)

Project: `src/NetLink/NetLink.csproj` (net8.0, no game DLLs). Assembly `Sts2Pvp.NetLink`, namespace `Sts2Pvp.NetLink` (+ `.Transport`).
`NetSession` is one class in three files: `NetSession.cs` (the link and incoming messages), `NetSession.Lobby.cs` (lobby, rematch, run progress) and `NetSession.Duel.cs` (turns, timer, agreement checks).

NetLink is opaque to game content: plays are `PlayItem`s, state is a hash string. DuelCore/GameAdapter own both.

## Threading
Single-threaded facade. Call `session.Pump()` every frame on the game thread. IO threads only enqueue frames; all events fire inside `Pump()` or inside the local API call that caused them.

## Transport (`Sts2Pvp.NetLink.Transport`)
- `ITransport`: `IsConnected`, `Send(byte[])`, `TryReceive(out byte[])`, `Close()`.
- `TcpTransport.AcceptAsync(port, ct)` (host, `DefaultPort` 33772) / `TcpTransport.ConnectAsync(host, port, ct)` (client). 4-byte length-prefixed frames, 1 MiB max.
- `LoopbackTransport.CreatePair()` in-memory pair; `DropOutgoing` simulates a stalled link.
- `SteamTransport.AcceptAsync(steam)` / `SteamTransport.ConnectAsync(steam, hostSteamId)`: Steam peer to peer on virtual port 7, friends only, one message per frame, 512 KiB max. `ISteamSockets` is the game-free seam (`src/Game/Match/SteamSockets.cs` implements it). See `docs/steam-invites.md`.

## Session
```csharp
var s = new NetSession(transport, isHost, new SessionOptions {
    PlayerName, GameVersion, ModVersion, Seed /*host only*/,
    TurnTime = 120s, TurnGrace = 15s, PingInterval = 3s, LinkTimeout = 20s, Clock = new SystemClock() });
```
`ManualClock` (with `Advance`) can be passed as `Clock` to test timers without sleeping. Advance it in small steps and `Pump()` both sessions each step: a single jump larger than `LinkTimeout` (20 s) without pings counts as a dead link.

Members: `IsHost, Phase, Seed, MatchId, OpponentName, HandshakeComplete, CurrentAct, CurrentTurn, Opponent (OpponentProgress), PendingPlays, TurnTimeRemaining, DisconnectReason`.

Methods: `Start()`, `SetCharacter(id)`, `SetReady(ready = true)`, `ReportProgress(act, floor)`, `FinishAct(act, floor, loadout?)`, `ReportDeath(act, floor)`, `BeginDuel(act, initialStateHash)`, `StartTurn(turn)`, `SetPlays(plays)`, `EndTurn(plays?)`, `ReportTurnHash(hash)`, `ReportDuelResult(result)`, `EndDuel()`, `Pump()`, `Dispose()`.
Calling a method in the wrong phase throws `InvalidOperationException`.

Events: `PhaseChanged, HandshakeCompleted, Rejected(reason), MatchStarted, OpponentProgressChanged, DuelReady(act), DuelBegan(act), TurnRevealed(TurnReveal), TurnHashAgreed(turn), DesyncDetected(DesyncInfo), TurnTimerExpired(turn), OpponentUnresponsive(turn), DuelResultAgreed(act, result), Disconnected(reason)`.

## Flow
1. **Lobby/handshake.** Host listens, client connects, both build a `NetSession`, client calls `Start()` (sends `Hello` with protocol, game version, mod version, name). Host verifies all three versions equal; on success replies `Welcome(seed, matchId, mode)` (the host's `SessionOptions.Mode`; it also carries `Rules`) and both raise `HandshakeCompleted` (client's `Seed`/`MatchId` now set). On mismatch host sends `Reject` and both disconnect (client raises `Rejected`). Until it is ready, each side may change character with `SetCharacter` (message `pick`); `OpponentCharacter` follows the other side's. Each side calls `SetReady()`, and `SetReady(false)` takes it back (message `ready`). Only the host starts the match, once it knows both are ready: it sends `start` with both characters, and each side then goes to `Running` and raises `MatchStarted`. So a guest's taking Ready back, or a pick made after it, can cross the start and be ignored; `LocalCharacter` and `OpponentCharacter` always end up the same pair on both sides. The host may change the match's settings in the lobby with `SetRules` (opaque text, message `rules`, first value `SessionOptions.Rules`). That takes the guest's Ready back: each change has a revision, `ready` says which one the sender had seen, and the host ignores a Ready for an older one. The guest's `ReadyWithdrawn` is true until it readies again.
2. **Run.** Call `ReportProgress` per floor, `ReportDeath` on death. `Opponent` and `OpponentProgressChanged` show the other player (needed for the death-floor rule).
3. **Waiting state.** Local boss beaten: `FinishAct(act, floor)`. If the opponent hasn't finished that act: phase `WaitingForOpponentAct`. When both finished the same act: phase `DuelStarting`, `DuelReady(act)`.
4. **Duel start.** Adapter calls `BeginDuel(act, initialHash)`. Hashes are exchanged; equal -> `DuelBegan`; unequal -> `DesyncDetected`. Wait for `DuelBegan`, then `StartTurn(1)` (phase `DuelPlanning`, 120 s timer starts).
5. **Turn exchange (hidden until both end).** `EndTurn(plays)` sends only a SHA-256 commitment (`act|turn|nonce|playsJson`); phase `DuelWaitingForOpponent`. Only once both commitments are in does each side send its plays + nonce (reveal), so nobody can see plays early or change them. Each side verifies the other's reveal against its commitment; the first commitment received for a turn is the one that counts. Then `TurnRevealed(TurnReveal{Act, Turn, LocalPlays, OpponentPlays})`, phase `DuelResolving`. Play order within each list is preserved.
6. **Desync check.** After resolving, adapter calls `ReportTurnHash(hash)`. Equal -> `TurnHashAgreed`; unequal -> `DesyncDetected` and phase `Desynced` (further messages ignored). Then `StartTurn(turn + 1)`, or at duel end `ReportDuelResult("win:A"/"draw"/...)`; results are compared too (`DuelResultAgreed` -> phase `DuelOver`) and `EndDuel()` returns to `Running`.
7. **Timer.** If `TurnTime` passes in `DuelPlanning`: `TurnTimerExpired(turn)` fires, then NetLink auto-ends the turn with `PendingPlays` (keep them current via `SetPlays`). If we ended and by `TurnTime + TurnGrace` the opponent has not committed, or has not revealed (and had `TurnGrace` since our reveal to do it): `OpponentUnresponsive(turn)` (adapter decides, e.g. forfeit).
8. **Disconnect.** Closed socket, `Bye`, malformed frame or `LinkTimeout` of silence -> `Disconnected(reason)`, phase `Disconnected`. No auto-reconnect in v1. A link that closed before the session was made is reported by the first `Pump()`.

**Watched.** After a turn resolves, each side sends `watched` once it has seen (or skipped) the turn play out (`SendWatched`, `OpponentWatched`). The adapter starts the next turn and its timer only once both have.

**Rematch.** Once a match is over, `ReleaseForRematch()` hands the open link to a new `NetSession` (`SessionOptions.Rematch` set from the result), and the old session stops reading, writing and closing it. The new session's `Start()` sends `rematch`. The side that asked first drops everything except `rematch`, `bye` and pings until the other asks too, then the handshake above runs again. The link is ordered, so nothing left over from the last match arrives after `rematch`.

## Messages
JSON, discriminator `t`: hello, welcome, reject, pick, rules, ready, start, progress, actDone, died, duelStart, commit, reveal, hash, result, ping, bye, decided, orbs, watched, rematch. See `Messages.cs`.

## Not included (later)
UDP LAN discovery (use direct IP for now), reconnect/resume, encryption.
