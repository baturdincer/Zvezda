import copy

import pytest
from fastapi.testclient import TestClient

from agent.agent_runner import AgentRunner
from agent.llm.mock_provider import MockProvider
from gateway import app as gw

from .conftest import load_fixture


@pytest.fixture()
def client(store):
    gw.reset_for_tests(store, AgentRunner(provider=MockProvider(), store=store))
    yield TestClient(gw.app)
    gw.reset_for_tests()


def start(client, player=0, match="eval-match-01"):
    r = client.post("/session/start", json={"match_id": match, "player_index": player, "player_name": "p"})
    assert r.status_code == 200
    return {"Authorization": f"Bearer {r.json()['token']}"}


def snap(name="under_attack_north", **over):
    s = load_fixture(name)
    s.update(over)
    return s


def test_requires_bearer_token(client):
    r = client.post("/commander/ask", json={"question": "hi", "snapshot": snap()})
    assert r.status_code == 401
    r = client.post("/commander/ask", json={"question": "hi", "snapshot": snap()},
                    headers={"Authorization": "Bearer forged"})
    assert r.status_code == 401


def test_full_ask_flow_returns_unity_friendly_payload(client):
    h = start(client)
    r = client.post("/commander/ask", headers=h, json={
        "question": "Enemy tanks are attacking from the west. What should I do to defend?", "snapshot": snap()})
    assert r.status_code == 200
    body = r.json()
    assert body["has_plan"] and body["plan"]["actions"][0]["action_type"] == "TRAIN_UNIT"
    assert len({t["tool"] for t in body["tool_log"]}) >= 3
    assert all(isinstance(t["arguments_json"], str) for t in body["tool_log"])
    assert body["latency_ms"] > 0 and body["error"] == ""
    log = client.get(f"/commander/log/{body['request_id']}", headers=h).json()
    assert len(log["tool_log"]) == len(body["tool_log"])


def test_snapshot_with_hidden_state_field_is_rejected(client, store):
    """Even a tampered client cannot push hidden enemy data into the AI store."""
    h = start(client)
    for extra in ({"hidden_enemies": [{"type": "t34", "x": 30, "z": 30}]}, {"enemy_resources": {"steel": 900}}):
        r = client.post("/commander/ask", headers=h, json={"question": "hi", "snapshot": snap(**extra)})
        assert r.status_code == 422
    bad = snap(); bad["visible_enemies"][0]["x"] = 12.5          # exact coordinates are not part of the model
    assert client.post("/commander/ask", headers=h, json={"question": "hi", "snapshot": bad}).status_code == 422
    bad = snap(); bad["own_units"][0]["type"] = "death_star"
    assert client.post("/commander/ask", headers=h, json={"question": "hi", "snapshot": bad}).status_code == 422
    assert any(e["event"] == "snapshot_rejected" for e in store.security_log())


def test_snapshot_must_match_token_identity(client, store):
    h = start(client, player=0)
    r = client.post("/commander/ask", headers=h, json={"question": "hi", "snapshot": snap(player_index=1)})
    assert r.status_code == 403
    r = client.post("/commander/ask", headers=h, json={"question": "hi", "snapshot": snap(match_id="other")})
    assert r.status_code == 403
    assert any(e["event"] == "snapshot_identity_mismatch" for e in store.security_log())


def test_two_players_get_only_their_own_state(client):
    h0, h1 = start(client, 0), start(client, 1)
    q = "How are my resources and economy?"
    a0 = client.post("/commander/ask", headers=h0, json={"question": q, "snapshot": snap()}).json()
    a1 = client.post("/commander/ask", headers=h1, json={
        "question": q, "snapshot": snap("early_economy", player_index=1)}).json()
    assert "320 steel" in a0["answer"] and "180 steel" in a1["answer"]
    assert "320 steel" not in a1["answer"]
    # player 1 cannot read player 0's request log
    other = client.get(f"/commander/log/{a0['request_id']}", headers=h1).json()
    assert other["tool_log"] == [] and other["security_log"] == []


def test_question_limits(client):
    h = start(client)
    assert client.post("/commander/ask", headers=h, json={"question": "", "snapshot": snap()}).status_code == 422
    assert client.post("/commander/ask", headers=h, json={"question": "x" * 5000, "snapshot": snap()}).status_code == 422
    assert client.post("/commander/ask", headers=h, json={"question": "hi", "snapshot": snap(), "player_index": 1}
                       ).status_code == 422


def test_decision_is_logged(client, store):
    h = start(client)
    body = client.post("/commander/ask", headers=h, json={
        "question": "Tanks attack, what should I do?", "snapshot": snap()}).json()
    r = client.post("/commander/decision", headers=h, json={
        "request_id": body["request_id"], "decision": "REJECTED", "results": []})
    assert r.json() == {"logged": True}
    log = client.get(f"/commander/log/{body['request_id']}", headers=h).json()
    assert log["decisions"][0]["decision"] == "REJECTED"
    assert client.post("/commander/decision", headers=h, json={
        "request_id": "x", "decision": "EXECUTE_ANYWAY"}).status_code == 422


def test_debug_validate_plan(client):
    ok = {"summary": "s", "confidence": 0.5, "actions": [
        {"action_type": "BUILD", "building_type": "kommunalka", "reason": "r"}]}
    assert client.post("/debug/validate_plan", json={"plan": ok}).json() == {"valid": True, "errors": []}
    bad = copy.deepcopy(ok); bad["actions"][0]["action_type"] = "SELF_DESTRUCT"
    assert client.post("/debug/validate_plan", json={"plan": bad}).json()["valid"] is False
    bad = copy.deepcopy(ok); bad["actions"][0]["building_type"] = "assembly"     # not buildable
    assert client.post("/debug/validate_plan", json={"plan": bad}).json()["valid"] is False


def test_gateway_key(client, monkeypatch):
    monkeypatch.setenv("ZVEZDA_GATEWAY_KEY", "s3cret")
    body = {"match_id": "m", "player_index": 0}
    assert client.post("/session/start", json=body).status_code == 401
    assert client.post("/session/start", json=body, headers={"X-Zvezda-Key": "s3cret"}).status_code == 200
