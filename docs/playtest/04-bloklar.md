# Playtest checklist: phase 4 (Eastern and Western Bloc)

The Unity side could only be type-checked here. Please check in the editor. **After pulling, run Zvezda > Setup Project again**
(`PlayerAgent` gained networked fields and RPCs) while the game is NOT playing.

Compile / network (send me the exact console text if anything is red):

- [ ] No compile errors. The new `RPC_ChooseFaction(int)` / `RPC_SetReady(int)` are the same kind of RPC as `RPC_Command` (not verified against the SDK).

Menu:

- [ ] The menu has **CHOOSE YOUR BLOC** with two buttons (Eastern Bloc, Western Bloc), each with a small emblem; the chosen one has a coloured frame, its tagline appears below.
- [ ] Choosing Western turns the title band **blue**, Eastern turns it **red**. No team is named after a colour anywhere (the old collective names are gone).

Two windows (Editor + built player), different blocs:

- [ ] After HOST / JOIN a **MATCH SETUP** panel lists both players with their bloc and `choosing...`; each side sees the other's pick.
- [ ] Change the bloc in the panel: the other window updates, `READY` resets. Press READY in both: the match starts, **not before**.
- [ ] At the start each player has the headquarters and 4 Trudoviks. Units and buildings of each side show their own bloc colour (red vs blue); the Western models look paler/greyer (placeholder re-colouring).
- [ ] Top bar: the emblem, the bloc name in the bloc colour, then the resources. The header bands in the panels use the bloc colour.
- [ ] Selecting an enemy unit shows its bloc name. The minimap uses the bloc colours.
- [ ] AI panel (F1): the title reads GOSPLAN for the Eastern Bloc and STAFF for the Western Bloc; ask "How is my economy?" - the answer talks about your bloc by name.
- [ ] End the match: the result text names your bloc and the other one.

Same bloc in both windows:

- [ ] Both choose Eastern: the second player is **amber/orange**, the first red; both are easy to tell apart on the map.

Alone:

- [ ] HOST, then **START ALONE (TEST)** in the setup panel starts immediately with your bloc.
