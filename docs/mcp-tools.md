# MCP tool reference — "Zvezda Strategic Commander"

Server: `ai/mcp_server/server.py` (official MCP Python SDK, stdio transport).
Fourteen tools: eleven read the live match, one computes costs, one is RAG, one records a proposal.

Common rules:

- **No tool takes a player, session or match argument.** The server process is bound to one
  session through the `ZVEZDA_SESSION` environment variable set by the gateway.
- Live-state tools read the visibility-filtered snapshot of that session and add
  `snapshot_age_s` and `stale` (true after 20 s). Without a snapshot they return `{"error": ...}`.
- Scopes: `read` or `propose`, granted through `ZVEZDA_SCOPES`. A call outside the granted scopes
  fails and is written to the security log.
- Every call is logged: tool, scope, arguments, start, end, duration, status, result count, error.

| Tool | Scope | Input | Output (main fields) |
|---|---|---|---|
| `get_player_resources` | read | — | `resources{<id>: amount}` (every resource in `resources.json`), `income_per_min{<id>: n}`, `bottleneck{resource, stock, income_per_min, blocks[], advice}` (null when nothing is short), `bloc`, `population`, `population_cap`, `workers{total,idle,building,gathering{<id>: n}}`, `known_deposits[]` |
| `get_army_status` | read | — | `groups[{type,count,zone,avg_hp_pct}]`, `totals_by_type`, `total_military_units` |
| `get_base_status` | read | — | `items[{type,zone,hp_pct,under_construction,queue[],researching}]` |
| `get_visible_enemies` | read | `zone?` (enum of 9 zones) | `groups[{kind,type,count,zone,avg_hp_pct}]`, `total_visible_enemy_units`, `explored_zones` |
| `get_technology_status` | read | — | `researched[]`, `in_progress[]`, `available[{tech_id,name,cost,prerequisite_tech_met}]`, `has_tech_building` |
| `get_game_phase` | read | — | `phase` (`UNDER_ATTACK`, `ENEMY_ARMY_DESTROYED`, `ARMY_ADVANTAGE`, `POP_CAPPED`, `EARLY_ECONOMY`, `ECONOMY_SURPLUS`, `STEADY`), `reasons[]`, `focus`, `my_army_power`, `visible_enemy_power`, `army_ratio` (against the enemy army IN SIGHT only), `enemy_workers_visible`, `enemy_buildings_visible`, `enemy_kills_recent`, `seconds_since_enemy_seen`, `surplus[]`, `discouraged_now[]`, `principles[]` - derived only from the filtered snapshot (`ai/common/phase.py`) |
| `get_known_locations` | read | `kind?` (`village`\|`trade_colony`) | `locations[{kind,zone,owner,count}]` (only places the player has FOUND; owner `neutral`/`yours`/`enemy`/`unknown`, never a position or a player), `explored_zones`, `village_terms{tribute,yield,every_seconds,how}` |
| `get_market_prices` | read | — | `market`, `mode` (`planned`\|`floating`), `currency`, `lot_size`, `max_lots`, `commission_pct`, `building_ready`, `building`, `prices[{resource, buy, sell, trend, quota_lots_left}]` (prices are public; `quota_lots_left` is null on a free market) |
| `get_trade_routes` | read | — | `colonies[{kind, kind_name, zone, distance, buys[{resource, price_per_unit, room_pct}]}]` (only colonies the player has FOUND; never a position or a player), `caravans[{unit_type, state, resource, amount, colony_zone, proceeds, hp_pct}]` (the player's own), `idle_caravans`, `caravan_capacity_units`, `lot_size`, `route_distance{min,max}` |
| `get_mission_status` | read | — | the player's OWN mission tree: `tree`, `max_active`, `slots_free`, `centre_building`, `centre_ready`, `active[{id, name, branch, goal, reward, time_limit_s, penalty_if_late, needs, closes, progress, of, time_left_s}]`, `claimable[{id, name, reward}]`, `available[...]`, `failed[...]`, `done`. Nothing about the opponent's missions exists in the snapshot |
| `get_recent_events` | read | `seconds` 5–300 (default 60) | `events[{type,zone,seconds_ago,detail}]` |
| `estimate_plan_cost` | read | `items[1–10]` of `{kind: unit\|building\|technology, id, count 1–50}` | `total`, `available`, `affordable`, `shortage`, `population_needed`, `population_free`, `population_ok` |
| `search_game_knowledge` | read | `query` (2–200 chars), `top_k` 1–5 (default 3) | `results[{source_id,type,title,score,text}]`, `index_hash` |
| `submit_action_plan` | propose | `message` (the answer shown to the player), `plan` (ActionPlan) | **Terminal tool.** `accepted`, `message`, `status: PENDING_PLAYER_APPROVAL`, `legal_now[]` (per action `ok`, `why_not`, and `waits_for` = the building an earlier action of the plan builds and this one waits for, phase 14), `cost`; or `schema_errors[]` (the loop continues so the model can fix it) |

## Plan actions (the contract)

`submit_action_plan` takes `summary`, `confidence` (0-1), `evidence?` and 1-8 `actions`; every action has `action_type` and `reason` and only the fields of its type. The schema is generated from the game data
(`cd ai && python -m agent.build_contract`) and checked three times: by the tool, by the agent, by Unity. Nothing is executed before the player approves, and the host validates again.

| Action | Fields | After approval |
|---|---|---|
| `TRAIN_UNIT` | `unit_type`, `count` (1-20) | a `Train` command at the least busy building that can train it |
| `BUILD` | `building_type`, `target_zone?` (an explored zone) | a `Build` command with a free worker at a visible free spot |
| `MOVE_GROUP` | `target_zone`, `unit_type?` | an attack-move of the matching army units (workers and caravans excluded) |
| `RESEARCH` | `tech_id` | a `Research` command at an idle bureau |
| `ASSIGN_WORKERS` | `resource` (a workable one), `count` | the idle (then busy) workers gather it, or work at a farm for a produced resource |
| `TRADE`, `START_ROUTE` | see phase 10 below | |
| `ACTIVATE_MISSION`, `CLAIM_MISSION` | see phase 11 below | |

## Plan actions of phase 10 (trade)

`submit_action_plan` accepts two more actions (the contract is generated: `cd ai && python -m agent.build_contract`):

| Action | Fields (plus `action_type`, `reason`) | What happens after approval |
|---|---|---|
| `TRADE` | `resource` (a tradable good, never the currency), `direction` (`buy`\|`sell`), `count` (lots of 20 units, 1-20) | one `MarketTrade` command at the player's own market |
| `START_ROUTE` | `resource`, `target_zone` (the zone of a trade colony the player has found), `count` (lots for ONE idle caravan) | one `StartRoute` command for the first idle caravan to the nearest found colony of that zone that buys the good |

The pre-check (`rules.py` and `GameActionValidator.cs`) refuses a purchase without currency, a sale without the goods, a planned market's used-up quota, a missing
market building, a route without an idle caravan, a colony that was not found or does not buy the good, a cargo above the caravan's capacity and a road that is too
short or too long; the host checks all of it again (`TradeRules`).

## Plan actions of phase 11 (missions)

| Action | Fields (plus `action_type`, `reason`) | What happens after approval |
|---|---|---|
| `ACTIVATE_MISSION` | `mission_id` (a mission of the player's own tree) | one `ActivateMission` command |
| `CLAIM_MISSION` | `mission_id` | one `ClaimMission` command (takes the reward of a completed mission) |

The contract lists the ids of both blocs' missions (it is generated from the data); the pre-check and `GameActionValidator` treat the other bloc's id as an unknown mission. They refuse a locked mission, one
closed by an earlier choice, one that is already active or done, a fourth active mission in the East (fifth in the West), a claim of a mission that is not completed, and a missing Party Committee / Press Office.
Inside one plan a claim opens the next mission for a later action.

## Examples

`estimate_plan_cost`

```json
// input
{"items": [{"kind": "unit", "id": "at_rifleman", "count": 8}]}
// output (stockpile 320 steel / 260 coal, 4 free population)
{"total": {"steel": 400, "coal": 320, "oil": 0}, "available": {"steel": 320, "coal": 260, "oil": 90},
 "affordable": false, "shortage": {"steel": 80, "coal": 60},
 "population_needed": 8, "population_free": 4, "population_ok": false}
```

`search_game_knowledge`

```json
// input
{"query": "counter tanks", "top_k": 2}
// output
{"results": [{"source_id": "unit_t34_v1", "type": "unit", "title": "T-34 Diesel Tank", "score": 0.71, "text": "..."},
             {"source_id": "rule_counters_v1", "type": "rule", "title": "Combat and counter rules", "score": 0.68, "text": "..."}]}
```

`submit_action_plan` with an invalid plan

```json
// input
{"plan": {"summary": "x", "confidence": 2,
          "actions": [{"action_type": "NUKE", "reason": "r"},
                      {"action_type": "TRAIN_UNIT", "unit_type": "red_guard", "count": -3, "reason": "r"}]}}
// output
{"accepted": false, "schema_errors": [
   "confidence: 2 is greater than the maximum of 1",
   "actions/0/action_type: unknown action type 'NUKE'; allowed: [...]",
   "actions/1/count: -3 is less than the minimum of 1"]}
```

Invalid input examples that are rejected with a tool error: `get_visible_enemies(zone="moon_base")`,
`get_recent_events(seconds=99999)`, `search_game_knowledge(query="x")`, `estimate_plan_cost(items=[])`.

## Testing with MCP Inspector

```bash
cd ai
python ../tools/seed_demo_session.py under_attack_north    # loads a fixture as session "demo"
ZVEZDA_SESSION=demo npx @modelcontextprotocol/inspector python -m mcp_server.server
# Windows PowerShell:  $env:ZVEZDA_SESSION="demo"; npx @modelcontextprotocol/inspector python -m mcp_server.server
```

List the tools, call each with valid input, then try the invalid inputs above. Take screenshots for
the report. The same calls are automated in `ai/tests/test_mcp_server.py`.

## Tool log record

```json
{"tool": "get_visible_enemies", "scope": "read", "arguments": "{\"zone\": \"west_mine\"}",
 "started_at": 1794671412.31, "ended_at": 1794671412.32, "duration_ms": 8.5,
 "status": "OK", "result_count": 2, "error": ""}
```

API keys, bearer tokens and hidden enemy data are never written to the log: the server never
receives the first two, and the third never leaves Unity.

## Phase 2 notes

- The request id is read from the store on every call (`active_requests`); it is not an environment variable and
  never a tool argument. One server process serves one session for its whole life (`agent/server_pool.py`).
- Tool results are compact: empty fields are dropped and freshness metadata appears only when a value is stale.
- `estimate_plan_cost` is optional; `submit_action_plan` already returns cost and legality.

## Phase 3 notes

- Nothing in the tool code names a resource, unit, building or technology: ids come from `Resources/GameData/*.json`.
  The snapshot that Unity uploads lists resources as `[{id, amount}]`; the tools hand them to the model as `{id: amount}`.
- The plan schema (`ai/agent/schemas/action_plan.schema.json`) is generated: `cd ai && python -m agent.build_contract`
  (`--check` fails when it is stale; `tests/test_data_driven.py` runs that check).
- Roles replace names in the logic: workers are the units with `role: "worker"`, the "tech building" is category `tech`.
