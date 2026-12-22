# Steam invites

Two Steam friends can play a PVP match without an IP address or a VPN. Joining by IP still works.

## How it works

- Host: **PVP**, **Host**, then **Invite a Steam friend**. The mod listens for a Steam peer-to-peer connection (virtual port 7; the game's co-op uses 0), sets the `connect` rich presence to `+sts2pvp <host id>`, and opens Steam's invite window.
- Guest: accepting the invite, or **Join Game** in the friends list, shows a screen to pick a character and press **Join**. Nothing connects before that.
- A running game gets the invite through `GameRichPresenceJoinRequested_t`. A closed game is started by Steam with the invite on its command line.
- No Steam lobby is used, so the game's own co-op invite handler (`SteamJoinCallbackHandler`) never sees these.
- The host accepts one connection, only from a Steam friend.
- An invite that arrives during a run waits until the player is back at the main menu. The mod never quits a run for it.

## Friends hosting now

The Join screen lists Steam friends who are hosting for a Steam friend and waiting, each with a **Join** button.

- While its slot is open, a host also sets the `sts2pvp` rich presence to `<game version>|<mod version>`.
- The list is friends in this game whose marker equals ours and whose `connect` value names themselves. A friend on another build is not listed. A host by IP is not listed.
- Visibility: the host already set `connect`; the marker adds only the two versions. Steam shows rich presence to friends, and can also give it to people who share a lobby, server or chat with the host if their client asks for it. Only friends can connect.
- One account: launch with `STS2PVP_FAKE_HOSTS=4` to see made-up rows.

## One-account checks

- `dotnet test tests/NetLink.Tests` covers the transport against a fake Steam: friend check, single guest, failure, cancel, goodbye, invite text.
- Launch with `STS2PVP_STEAM_SELFTEST=1`. At the main menu the mod runs a handshake over a local Steam socket pair and logs `steam self-test PASSED` or `FAILED` with a `[match]` prefix. This covers the real send and receive calls.

## Two-account test

Both players need the same game version and the same mod build installed, and be Steam friends.

1. Host presses **Invite a Steam friend**: the Steam overlay opens with the friend list.
2. Guest has the game open at the main menu and accepts: the invite screen names the host; pick a character, press **Join**.
3. Both see **Connected**, press **Ready**, and the run starts on the same seed with each player's own character.
4. Play through one duel: turns reveal on both sides with no desync.
5. Guest has the game closed and accepts: the game starts and shows the invite screen at the main menu.
6. Guest uses **Join Game** from the Steam friends list instead of an invite.
7. Guest accepts while in a single-player run: a notice appears, the run is untouched, and the invite screen shows at the main menu.
8. One player quits mid-match: the other wins by forfeit. One player's network drops: both get "connection lost" within about 20 s.
9. Host presses **Cancel**, then the guest accepts the old invite: the guest gets an error, not a hang.
10. Play on two different home networks, so the connection goes through Steam's relay.
11. Guest presses **Decline**, or joins and presses **Cancel**, then accepts a new invite and gets in.
12. Guest accepts from the character select screen, and from the game's co-op lobby: the invite screen shows and **Join** starts the PVP lobby.
13. One player quits by closing the game window: the other wins by forfeit.
14. After a finished match, invite again without restarting either game.
15. Guest runs a different game or mod version: the match does not start and the reason is shown.
16. Both see the other's Steam name in the lobby before pressing **Ready**.
17. Host presses **Invite a Steam friend**: within a few seconds the guest's Join screen lists them with their picture, without any invite being sent. **Join** connects. The row goes away once someone joins or the host backs out.
