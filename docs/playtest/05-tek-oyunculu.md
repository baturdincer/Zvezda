# Playtest checklist: phase 5 (single player and the computer opponent)

The Unity side could only be type-checked here. **After pulling, run Zvezda > Setup Project again** (a new networked field `IsBot`), with the game stopped.

Start-up (send me the exact console text if anything is red):

- [ ] No compile errors.
- [ ] **Main menu**: SINGLE PLAYER / MULTIPLAYER / QUIT. MULTIPLAYER still shows the old host/join screen (with BACK).
- [ ] **Single player screen**: your bloc, the opponent's bloc, difficulty (Easy/Normal/Hard) and a seed with a RANDOM button. START MATCH.
- [ ] The status line after START: either `Single player vs ...` or a message that Single mode failed and a local host session was tried. **Tell me which** (`GameMode.Single` is the unverified part). If it needed the host fallback it requires the internet, like multiplayer.
- [ ] You get a headquarters and 4 Trudoviks at once (no READY screen), the computer gets its own base on the other side.

The match:

- [ ] The computer assigns its workers, builds housing before it runs out of population, builds a production building, trains soldiers.
- [ ] Watch with Normal: roughly 12+ workers after 3 minutes; an attack wave with 15 or more units somewhere between minutes 6 and 9. Note the times if it feels off - the numbers are in `GameData/bots/*.json`.
- [ ] It defends when you raid its base, and it pulls back when its wave is being destroyed.
- [ ] Easy feels slower and more forgiving than Normal; Hard attacks earlier and answers your unit types.
- [ ] The computer does not seem to know where your units are before its own units or buildings see them (fog of war).
- [ ] Open the AI commander (F1) and ask a question: it works as in multiplayer and answers as your bloc's adviser.
- [ ] Console: warnings `Zvezda bot command rejected` should be rare. If they are frequent, copy the first lines.

Ending:

- [ ] **SURRENDER** (top bar): the first click asks for a second one within four seconds; the second ends the match with a defeat message that says you surrendered.
- [ ] Destroy the computer's headquarters: the VICTORY screen; **BACK TO MENU** returns to the main menu.
- [ ] Let the computer destroy yours: the DEFEAT screen.
- [ ] Start a second match straight afterwards: it works and starts from scratch.
