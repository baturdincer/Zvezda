# Playtest checklist: phase 3 (data-driven foundation)

**Nothing should look different.** The Unity side could only be type-checked here; please check in the editor.

First compile (expect problems here, send me the exact messages):

- [ ] Unity compiles. A new assembly `Zvezda.Sim` (`Assets/Scripts/Sim/Zvezda.Sim.asmdef`) is created. If the scripts outside it do not see its types, open the Assembly-CSharp references (Unity references auto-referenced asmdefs by default).
- [ ] **Fusion `NetworkArray`**: `Stocks`/`TechBits` in `PlayerAgent` and `Queue` in `BuildingEntity` use `[Networked, Capacity(n)] NetworkArray<int> X => default;` and `Get`/`Set`/`Length`. This syntax was **not verified against the SDK**. If the weaver or compiler complains, the three declarations and `Networking/NetSlots.cs` are the only places to change.
- [ ] No error about a missing `Zvezda > Setup Project` prefab; if the network prefabs were generated before this change, run **Zvezda > Setup Project** again (the networked state layout changed).

Same match as before:

- [ ] Host + join (or START ALONE). The top bar shows `STEEL 250`, `COAL 250`, `OIL 50` at the start (same values as before).
- [ ] Gather with Trudoviks: all three counters rise. Steel/coal/oil deposits look as before.
- [ ] Build a Heavy Foundry, a Kommunalka, a Design Bureau: costs deducted, buttons grey out when you cannot afford them.
- [ ] Train several units in a row: the queue shows up to 8 entries, the 9th is refused (`Production queue is full`).
- [ ] Research Five-Year Plan: T-34 and Katyusha unlock; research Sloped Armor afterwards; effects as before.
- [ ] Combat works; destroying a headquarters ends the match for its owner, the winner screen shows.
- [ ] A client leaves mid-match: the remaining player wins.
- [ ] AI panel (F1): ask a question, approve a directive (train, research, build, assign workers) and check it is carried out.
- [ ] Console: no new errors or warnings from `GameDatabase` (it fails loudly if a JSON file is malformed or a cost names an unknown resource).
