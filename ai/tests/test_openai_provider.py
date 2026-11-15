"""OpenAI-protocol provider, tested against canned HTTP responses (no network, no key)."""
import json

import httpx
import pytest

from agent.llm import LLMError, ToolCall, ToolSpec, make_provider
from agent.llm.openai_compat_provider import DEFAULT_OPENAI_MODEL, OPENAI_URL, OpenAICompatProvider

TOOLS = [ToolSpec("get_army_status", "army", {"type": "object", "properties": {}, "additionalProperties": False})]


def reply(payload, status=200):
    return httpx.Response(status, json=payload, request=httpx.Request("POST", OPENAI_URL + "/chat/completions"))


@pytest.fixture()
def provider(monkeypatch):
    for var in ("ZVEZDA_OPENAI_BASE_URL", "ZVEZDA_OPENAI_MODEL", "ZVEZDA_LLM_MODEL", "ZVEZDA_OPENAI_API_KEY"):
        monkeypatch.delenv(var, raising=False)
    monkeypatch.setenv("OPENAI_API_KEY", "sk-test-SECRET")
    return OpenAICompatProvider()


def test_defaults_target_openai_with_a_small_model(provider):
    assert provider.base_url == OPENAI_URL and provider.model == DEFAULT_OPENAI_MODEL


def test_claude_model_name_is_never_sent_to_openai(monkeypatch):
    monkeypatch.setenv("OPENAI_API_KEY", "sk-test"); monkeypatch.delenv("ZVEZDA_OPENAI_MODEL", raising=False)
    monkeypatch.setenv("ZVEZDA_LLM_MODEL", "claude-opus-5-5")
    assert OpenAICompatProvider().model == DEFAULT_OPENAI_MODEL


def test_missing_key_is_a_clear_error(monkeypatch):
    for var in ("OPENAI_API_KEY", "ZVEZDA_OPENAI_API_KEY", "ZVEZDA_OPENAI_BASE_URL"):
        monkeypatch.delenv(var, raising=False)
    with pytest.raises(LLMError, match="OPENAI_API_KEY"):
        OpenAICompatProvider()


def test_provider_is_picked_from_the_available_key(monkeypatch):
    for var in ("ZVEZDA_LLM_PROVIDER", "ANTHROPIC_API_KEY", "ZVEZDA_OPENAI_BASE_URL", "ZVEZDA_OPENAI_MODEL"):
        monkeypatch.delenv(var, raising=False)
    monkeypatch.setenv("OPENAI_API_KEY", "sk-test")
    assert make_provider().name == "openai_compat"


def test_request_translation_and_tool_call_parsing(provider, monkeypatch):
    seen = {}

    def fake_post(url, json=None, headers=None, timeout=None):
        seen.update(url=url, body=json, headers=headers)
        return reply({"choices": [{"finish_reason": "tool_calls", "message": {"content": None, "tool_calls": [
            {"id": "call_1", "type": "function", "function": {"name": "get_army_status", "arguments": "{}"}}]}}],
            "usage": {"prompt_tokens": 120, "completion_tokens": 15}})
    monkeypatch.setattr(httpx, "post", fake_post)
    history = [{"role": "user", "content": "how is my army?"},
               {"role": "assistant", "content": "", "tool_calls": [ToolCall("c0", "get_army_status", {})], "raw": None},
               {"role": "tool", "tool_call_id": "c0", "name": "get_army_status", "content": "{\"x\": 1}"}]
    out = provider.generate("SYSTEM", history, TOOLS)

    assert seen["url"] == OPENAI_URL + "/chat/completions"
    assert seen["headers"]["Authorization"] == "Bearer sk-test-SECRET"
    roles = [m["role"] for m in seen["body"]["messages"]]
    assert roles == ["system", "user", "assistant", "tool"]
    assert seen["body"]["messages"][2]["tool_calls"][0]["function"]["name"] == "get_army_status"
    assert seen["body"]["messages"][3]["tool_call_id"] == "c0"
    assert seen["body"]["tools"][0]["function"]["name"] == "get_army_status"
    assert "temperature" not in seen["body"]            # reasoning models reject non-default sampling
    assert out.tool_calls == [ToolCall("call_1", "get_army_status", {})]
    assert (out.input_tokens, out.output_tokens) == (120, 15)


def test_invalid_tool_arguments_do_not_crash(provider, monkeypatch):
    monkeypatch.setattr(httpx, "post", lambda *a, **k: reply({"choices": [{"finish_reason": "tool_calls", "message": {
        "tool_calls": [{"id": "c", "type": "function", "function": {"name": "get_army_status", "arguments": "{oops"}}]}}]}))
    call = provider.generate("s", [{"role": "user", "content": "q"}], TOOLS).tool_calls[0]
    assert "__invalid_json__" in call.arguments        # the agent's argument validator will reject it


@pytest.mark.parametrize("status,body,expected", [
    (401, {"error": {"message": "bad key"}}, "authentication failed"),
    (429, {"error": {"code": "insufficient_quota", "message": "x"}}, "credit is exhausted"),
    (429, {"error": {"code": "rate_limit_exceeded"}}, "rate limit"),
    (404, {"error": {"code": "model_not_found"}}, "not available for this key"),
])
def test_http_errors_become_actionable_messages(provider, monkeypatch, status, body, expected):
    def fake_post(*a, **k):
        r = reply(body, status)
        r.raise_for_status = lambda: (_ for _ in ()).throw(httpx.HTTPStatusError("e", request=r.request, response=r))
        return r
    monkeypatch.setattr(httpx, "post", fake_post)
    with pytest.raises(LLMError, match=expected) as info:
        provider.generate("s", [{"role": "user", "content": "q"}], TOOLS)
    assert "SECRET" not in str(info.value)
