# Playtest checklist: phase 6 (rooms and simultaneous matches)

**The Fusion/Photon part of this phase could not be checked against the SDK.** Expect to send me compile errors or signatures. After pulling, run
**Zvezda > Setup Project** (game stopped) and make sure your Photon App Id is set (the multiplayer part needs the internet).

First compile - please do this before anything else:

- [ ] Unity compiles. If the Console shows errors in `RunnerCallbacks.cs`, `FusionLobbyAdapter.cs`, `LobbyService.cs` or `ZvezdaNetwork.cs`, copy them here.
- [ ] Run the menu **Zvezda > Report Fusion API**. It writes `FusionApi.txt` next to the Assets folder (it also works when the game scripts do not compile). **Send me that file** whatever happens: the signatures of the lobby types in it are what I could not verify.

Rooms (two windows: Editor + built player):

- [ ] MULTIPLAYER shows `Connecting to the lobby...` and then `Connected` and the room list (empty at first). Single player still works from the main menu.
- [ ] CREATE ROOM: a name is suggested; map size and seed are placeholders; a password is optional. After CREATE you are in the room (host), the status shows the room name.
- [ ] In the other window the room appears within a few seconds: name, region, `1/2`, `waiting`, a `[locked]` tag if it has a password. Select it, enter the password (wrong one first: refused), JOIN.
- [ ] In the room both players are listed with their bloc; changing the bloc updates both; READY. **START MATCH** is grey until both are ready, then the host presses it and the match starts.
- [ ] With the match running the room shows as **in game** in a third window's list (or after the guest leaves and re-opens MULTIPLAYER) and cannot be joined.
- [ ] Guest presses LEAVE in the room (before the match): the host sees the slot free again; the guest can re-join.
- [ ] Host presses LEAVE: the guest returns to the menu with a notice that the room is closed.
- [ ] Leaving during a match: the other player gets VICTORY.

Two matches at once (4 windows):

- [ ] Windows A+B in room 1, C+D in room 2, both matches running together. Each pair sees only its own room's units. Room lists show both rooms with the right status.
- [ ] Ask the AI commander in all four windows: each answer talks about that player's own resources/units only (never the other room's).
- [ ] Only the rooms of this game appear in the list (no strangers' rooms).
