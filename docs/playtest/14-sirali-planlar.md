# Playtest checklist: phase 14 (two-step plans and explicit orders)

No new prefab, nothing to set up: pull and let Unity recompile (one new script, `AI/AiDeferredActions.cs`). Start the gateway with your real provider (`ai/.env`).

What changed for the player: a plan may now be read in order. *"Build a Kolkhoz, then put the idle workers on grain"* is one directive: the second step waits until the Kolkhoz is finished and then runs. And when you explicitly ask for something (*"Train 3 Red Guards"*) the commander proposes it even in the early game.

- [ ] **Two steps.** Have idle Trudoviks and no Kolkhoz (East) / Farm (West). Ask *"Set up grain production for my idle workers."* The plan shows `[1] Build Kolkhoz` and `[2] Assign N Trudovik(s) to grain`. Before you press APPROVE the second line says *"second step: runs when the Kolkhoz is finished"* (gold), not "would be rejected now".
- [ ] Press **APPROVE PLAN**. Line 1: `SENT TO HOST`. Line 2: `WAITING - runs when the Kolkhoz is finished`. The summary line says *"APPROVED - 1 sent through the normal command path, 1 waiting for a building."*
- [ ] **Wait until the Kolkhoz is finished** (the builder walks over, the bar fills). Line 2 turns to `SENT TO HOST (the Kolkhoz is finished)` and the workers walk to the Kolkhoz and start producing grain (the grain income in the top bar rises). **This is the part that was not run in the Editor: please look at it closely.**
- [ ] **Not built.** Approve the same plan, then immediately cancel the construction (or let the builder die / take the site): after about 20 s line 2 says `NOT SENT: the Kolkhoz was not finished (destroyed or never built)` and a `COMMAND_REJECTED` event appears; the workers are not moved.
- [ ] **Stale second step.** Approve it, then spend the grain/steel by hand before the Kolkhoz is finished: when it finishes, the second step is checked again against the state *now* and may be refused with the real reason (`REJECTED BY VALIDATOR (after the Kolkhoz): ...`).
- [ ] **Reverse order is still refused.** VALIDATION DEMO is not needed: ask *"Assign workers to grain"* with no Kolkhoz. The commander puts the BUILD first; if it ever proposes the assignment first, the panel shows `REJECTED BY VALIDATOR: No finished ... produces grain`.
- [ ] **Train after a new production building.** Without an Enlistment Office ask *"Build an Enlistment Office and train 2 Red Guards"*: the train line waits, then the Red Guards are queued when the office is finished.
- [ ] **A plan from an earlier question does not run later:** approve a two-step plan, ask something else and approve a *new* plan before the building is finished: the old waiting step is dropped (a new approval clears the queue).
- [ ] **Honest summary line.** VALIDATION DEMO → *Gameplay test: ... 20 Katyushas* → APPROVE: the line now says *"APPROVED, but no action passed the validator - nothing was sent."* in red (it used to say APPROVED in green).
- [ ] **Explicit order.** In the first minutes ask *"Train 3 Red Guards now."* (with an Enlistment Office): the plan trains 3 Red Guards, the message may add a concern in one sentence. It is not refused with "you are in the early economy".
- [ ] The soft mask still works for open questions: right after a won fight *"What should I do now?"* does not train soldiers.
- [ ] The MCP Inspector: `submit_action_plan` with a two-step plan returns `legal_now[1].waits_for = "kolkhoz"`.
