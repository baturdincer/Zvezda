# Zvezda — Design Brief (Milestone M1)

## Concept

A two-player real-time strategy game in an alternate early Cold War. Each player runs a planned
industrial collective: raw materials go in, an army comes out. Central planning is not only the
setting but also a mechanic: the AI adviser is *Gosplan*, the state planning committee, and its
proposals are "directives" the player signs or refuses.

Visual direction: brutalism. Concrete-grey blocks, dark steel, soot, one accent colour per team,
red header bands and stencil-style text in the interface. All art is built from primitives.

## Resources

| Resource | Role | Source |
|---|---|---|
| Steel | Construction and armour. Every building, most units. | Mines near each base and at the west/east mines |
| Coal | Feeds the workforce: Trudoviks and infantry. | Pits near each base |
| Oil | Vehicles and advanced research. | One small field near each base; large fields in two corners and the centre |

Trudoviks carry 10 units per trip to the Comrades' Assembly (the only drop-off). Deposits are finite.
Start: 250 steel, 250 coal, 50 oil, 4 Trudoviks, one Assembly.

## Units

| Unit | Cost | HP | Damage | Range | Speed | Pop | Role and counters |
|---|---|---|---|---|---|---|---|
| Trudovik | 50 coal | 40 | 3 | 1.5 | 3.5 | 1 | Worker: gathers, builds |
| Red Guard | 20 steel, 60 coal | 70 | 8 | 5 | 3.2 | 1 | Line infantry. ×2 vs anti-tank infantry, ×0.4 vs vehicles |
| Bronebóyshchik | 50 steel, 40 coal | 55 | 7 | 6 | 3.0 | 1 | Anti-tank rifle. ×3 vs vehicles, ×0.6 vs infantry |
| T-34 Diesel Tank | 120 steel, 80 oil | 220 | 16 | 6.5 | 5.0 | 2 | Fast armour. ×1.5 vs infantry. Needs Five-Year Plan |
| Scout Motorcycle | 40 steel, 30 oil | 45 | 4 | 4 | 7.0 | 1 | Sight 14, loses every fight |
| Katyusha | 100 steel, 120 oil | 80 | 30 | 11 | 2.6 | 2 | Siege. ×3 vs buildings. Needs Five-Year Plan |

Counter triangle: **Bronebóyshchik beats T-34, T-34 beats Red Guard, Red Guard beats Bronebóyshchik.**

## Buildings

| Building | Cost | HP | Function | Requires |
|---|---|---|---|---|
| Comrades' Assembly | — (starting building) | 1500 | Trains Trudoviks, drop-off, +10 population. Losing it loses the match. | — |
| Heavy Foundry | 150 steel, 50 coal | 800 | Trains all military units | Assembly |
| Design Bureau | 120 steel, 80 coal | 600 | All research | Heavy Foundry |
| Kommunalka | 60 steel | 400 | +8 population (cap 60) | — |

## Technologies

| Technology | Cost | Time | Effect | Requires |
|---|---|---|---|---|
| Five-Year Plan | 200 steel, 150 coal, 100 oil | 40 s | Unlocks T-34 and Katyusha (age advance) | — |
| Stakhanovite Movement | 150 coal | 25 s | Trudoviks gather 25% faster | — |
| Sloped Armor | 150 steel, 100 oil | 30 s | Vehicles +20% health | Five-Year Plan |
| Armor-Piercing Rounds | 100 steel, 100 coal | 25 s | Bronebóyshchik +25% damage | — |

## Map

96 × 96 units, divided into nine named zones (3 × 3). Bases sit in the south-west and north-east
corners; the layout is point-symmetric so both players have identical distances to every deposit.
The AI refers to locations by zone id (`west_mine`, `central_junction`, …), never by coordinates.

## Match rules

- Fog of war: a player sees only what is inside the sight radius of their own units and buildings.
- Win condition: destroy the opponent's Comrades' Assembly.
- A player who disconnects forfeits a running match.

## Network choice

**Photon Fusion 2, Host Mode.** The host instance has state authority over every networked object
and runs the entire simulation. Each client has input authority only over its own `PlayerAgent`
and can change the game only by sending a command RPC, which the host validates. Rationale and
trade-offs: `docs/architecture.md`.

## AI architecture in one paragraph

Unity builds a snapshot of what the local player can see and sends it with the question to a local
Python gateway. An LLM agent decides which MCP tools to call (live state, cost estimation, RAG),
then submits a structured ActionPlan. Unity shows it; nothing happens unless the player approves.
After approval the plan is validated against the live state and sent to the host as ordinary
commands, where it is validated again.
