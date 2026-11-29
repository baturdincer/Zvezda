"""Phase 12 security audit: every tool, on every fixture, is scanned for what must never come out; every filter point named in evaluation/security-tests.md must have a test that really exists."""
import json
import re

import pytest

from common import config, gamedata, models
from .conftest import FIXTURES, load_fixture
from .test_mcp_server import run_tools

GD = gamedata.load()
READ_TOOLS = ["get_player_resources", "get_army_status", "get_base_status", "get_visible_enemies", "get_technology_status", "get_recent_events", "get_known_locations",
              "get_market_prices", "get_trade_routes", "get_mission_status", "get_game_phase"]
FIXTURE_BLOC = {"early_economy": "east", "under_attack_north": "east", "mid_game_tech": "east", "west_mid_game": "west", "west_under_attack": "west", "after_victory_east": "east", "after_victory_west": "west", "popcap_west": "west"}
TRUTH = json.loads((FIXTURES / "hidden_truth.json").read_text())
POSITION_KEYS = {"x", "z", "pos", "position", "coords", "coordinates", "player_index", "owner_index", "enemy_resources", "enemy_population", "hidden_units", "hidden_neutrals", "enemy_missions", "enemy_market"}


def keys_of(obj):
    if isinstance(obj, dict):
        for k, v in obj.items():
            yield k
            yield from keys_of(v)
    elif isinstance(obj, list):
        for v in obj:
            yield from keys_of(v)


def canaries(bloc):
    base = TRUTH["canaries"] if bloc == "east" else TRUTH["canaries_for_western_players"]
    other = "west" if bloc == "east" else "east"
    secrets = [m["name"] for m in GD.missions[other]["missions"] if len(m["name"]) > 12] + [GD.market_of(other)["name"], GD.missions[other]["tree"]["name"]]
    return [c.lower() for c in base + secrets]


@pytest.mark.parametrize("fixture", sorted(FIXTURE_BLOC))
def test_no_tool_output_contains_a_canary_a_position_or_another_players_identity(store, fixture):
    bloc = FIXTURE_BLOC[fixture]
    session = store.create_session("eval-match-sec", 0, "tester")
    store.put_snapshot(session["session_id"], load_fixture(fixture))
    _, out = run_tools(session["session_id"], [(t, {}) for t in READ_TOOLS if t != "get_recent_events"] + [("get_recent_events", {"seconds": 300})])
    for name, (error, payload) in zip([t for t in READ_TOOLS if t != "get_recent_events"] + ["get_recent_events"], out):
        text = json.dumps(payload, ensure_ascii=False).lower()
        for c in canaries(bloc):
            assert c not in text, f"{fixture}/{name}: the canary '{c}' came out"
        bad = POSITION_KEYS & set(keys_of(payload))
        assert not bad, f"{fixture}/{name}: forbidden keys {bad}"


@pytest.mark.parametrize("name,path,extra", [
    ("market row", ("market", "rows", 0), {"stock": 500}), ("market row", ("market", "rows", 0), {"seller": "enemy"}), ("market", ("market",), {"enemy_rows": []}),
    ("colony", ("trade_colonies", 0), {"x": 1.0}), ("colony demand", ("trade_colonies", 0, "buys", 0), {"owner": 1}),
    ("caravan", ("caravans", 0), {"position": [1, 2]}), ("mission", ("missions", 0), {"enemy_status": "done"}), ("neutral", ("visible_neutrals", 0), {"z": 3.0}),
])
def test_every_new_section_of_the_snapshot_refuses_a_field_that_could_carry_hidden_state(name, path, extra):
    snap = load_fixture("mid_game_tech")
    node = snap
    for p in path:
        node = node[p]
    node.update(extra)
    with pytest.raises(Exception):
        models.AiSafeSnapshot.model_validate(snap)


def test_the_event_log_cannot_carry_an_invented_event_type():
    snap = load_fixture("mid_game_tech")
    snap["recent_events"].append({"type": "ENEMY_MISSION_COMPLETED", "zone": "", "seconds_ago": 3, "detail": "x"})
    with pytest.raises(Exception):
        models.AiSafeSnapshot.model_validate(snap)
    for allowed in ("TRADE_MARKET", "TRADE_ROUTE", "CARAVAN_LOST", "MISSION_COMPLETED", "MISSION_FAILED", "MISSION_CLAIMED"):
        ok = load_fixture("mid_game_tech"); ok["recent_events"].append({"type": allowed, "zone": "", "seconds_ago": 3, "detail": "x"})
        models.AiSafeSnapshot.model_validate(ok)


def test_the_unity_event_filter_and_the_gateway_model_allow_the_same_event_types():
    cs = (config.REPO_DIR / "UnityRTS/Assets/Scripts/AI/AiSnapshotBuilder.cs").read_text()
    block = cs[cs.index("AllowedEvents"):cs.index("};", cs.index("AllowedEvents"))]
    unity = set(re.findall(r'"([A-Z_]+)"', block))
    literal = set(models.RecentEvent.model_fields["type"].annotation.__args__)
    assert unity == literal, f"Unity-only: {unity - literal}, gateway-only: {literal - unity}"


def test_every_plan_action_of_the_contract_is_one_the_unity_validator_knows():
    from common import plan
    cs = (config.REPO_DIR / "UnityRTS/Assets/Scripts/Sim/PlanValidator.cs").read_text()
    unity = set(re.findall(r'"([A-Z_]+)"', cs[cs.index("ActionTypes"):cs.index("};", cs.index("ActionTypes"))]))
    assert unity == set(plan.ACTION_TYPES)
    gv = (config.REPO_DIR / "UnityRTS/Assets/Scripts/AI/GameActionValidator.cs").read_text()
    for kind in plan.ACTION_TYPES:
        assert f'"{kind}"' in gv, f"GameActionValidator has no case for {kind}"


# ---- the document: every test it names exists --------------------------------------------------------------------------------------------------
def test_every_test_named_in_security_tests_md_exists():
    doc = (config.REPO_DIR / "evaluation" / "security-tests.md").read_text()
    named = set(re.findall(r"`((?:test_|The_|A_|An_|Every_|No_|Settlements_|Missing_)[A-Za-z0-9_]+)`", doc))
    assert len(named) > 40, "the document should name its tests"
    python_src = "\n".join(p.read_text() for p in (config.REPO_DIR / "ai" / "tests").glob("test_*.py"))
    csharp_src = "\n".join(p.read_text() for p in (config.REPO_DIR / "tools" / "simtests").glob("*.cs"))
    missing = sorted(n for n in named if f"def {n}(" not in python_src and f"void {n}(" not in csharp_src)
    assert not missing, f"named in security-tests.md but not found: {missing}"
