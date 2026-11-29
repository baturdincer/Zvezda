"""OpenAI-protocol provider, tested against canned HTTP responses (no network, no key)."""
import json
import threading

import httpx
import pytest

from agent.llm import LLMCancelled, LLMError, ToolCall, ToolSpec, make_provider
from agent.llm.openai_compat_provider import DEFAULT_OPENAI_MODEL, OPENAI_URL, OpenAICompatProvider

TOOLS = [ToolSpec("get_army_status", "army", {"type": "object", "properties": {}, "additionalProperties": False})]


def reply(payload, status=200):
    return httpx.Response(status, json=payload)


def sse(*chunks) -> httpx.Response:
    lines = "".join("data: " + (c if isinstance(c, str) else json.dumps(c)) + "\n\n" for c in chunks)
    return httpx.Response(200, content=lines.encode(), headers={"content-type": "text/event-stream"})


def provider_with(handler):
    """A provider whose HTTP client answers from `handler` instead of the network."""
    return OpenAICompatProvider(http_client=httpx.Client(transport=httpx.MockTransport(handler)))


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


def test_request_translation_and_tool_call_parsing(provider):
    seen = {}

    def handler(request):
        seen.update(url=str(request.url), body=json.loads(request.content), headers=request.headers)
        return reply({"choices": [{"finish_reason": "tool_calls", "message": {"content": None, "tool_calls": [
            {"id": "call_1", "type": "function", "function": {"name": "get_army_status", "arguments": "{}"}}]}}],
            "usage": {"prompt_tokens": 120, "completion_tokens": 15}})
    provider = provider_with(handler)
    history = [{"role": "user", "content": "how is my army?"},
               {"role": "assistant", "content": "", "tool_calls": [ToolCall("c0", "get_army_status", {})], "raw": None},
               {"role": "tool", "tool_call_id": "c0", "name": "get_army_status", "content": "{\"x\": 1}"}]
    out = provider.generate("SYSTEM", history, TOOLS)

    assert seen["url"] == OPENAI_URL + "/chat/completions"
    assert seen["headers"]["authorization"] == "Bearer sk-test-SECRET"
    roles = [m["role"] for m in seen["body"]["messages"]]
    assert roles == ["system", "user", "assistant", "tool"]
    assert seen["body"]["messages"][2]["tool_calls"][0]["function"]["name"] == "get_army_status"
    assert seen["body"]["messages"][3]["tool_call_id"] == "c0"
    assert seen["body"]["tools"][0]["function"]["name"] == "get_army_status"
    assert "temperature" not in seen["body"] and "stream" not in seen["body"]
    assert out.tool_calls == [ToolCall("call_1", "get_army_status", {})]
    assert (out.input_tokens, out.output_tokens) == (120, 15)


def test_invalid_tool_arguments_do_not_crash(provider):
    provider = provider_with(lambda r: reply({"choices": [{"finish_reason": "tool_calls", "message": {
        "tool_calls": [{"id": "c", "type": "function", "function": {"name": "get_army_status", "arguments": "{oops"}}]}}]}))
    call = provider.generate("s", [{"role": "user", "content": "q"}], TOOLS).tool_calls[0]
    assert "__invalid_json__" in call.arguments        # the agent's argument validator will reject it


@pytest.mark.parametrize("status,body,expected", [
    (401, {"error": {"message": "bad key"}}, "authentication failed"),
    (429, {"error": {"code": "insufficient_quota", "message": "x"}}, "credit is exhausted"),
    (429, {"error": {"code": "rate_limit_exceeded"}}, "rate limit"),
    (404, {"error": {"code": "model_not_found"}}, "not available for this key"),
])
@pytest.mark.parametrize("streaming", [False, True])
def test_http_errors_become_actionable_messages(provider, status, body, expected, streaming):
    provider = provider_with(lambda r: reply(body, status))
    kwargs = {"on_text": lambda t: None} if streaming else {}
    with pytest.raises(LLMError, match=expected) as info:
        provider.generate("s", [{"role": "user", "content": "q"}], TOOLS, **kwargs)
    assert "SECRET" not in str(info.value)


def test_one_http_client_serves_every_turn(provider):
    calls = []
    client = httpx.Client(transport=httpx.MockTransport(lambda r: calls.append(r) or reply({"choices": [{"finish_reason": "stop", "message": {"content": "ok"}}]})))
    p = OpenAICompatProvider(http_client=client)
    for _ in range(3):
        p.generate("s", [{"role": "user", "content": "q"}], TOOLS)
    assert p._http is client and len(calls) == 3
    assert isinstance(OpenAICompatProvider()._http, httpx.Client)      # by default too: one client per provider, not one per call


# ---- streaming ---------------------------------------------------------------------------------------------
def delta(**fields):
    return {"choices": [{"delta": fields}]}


def test_streamed_text_arrives_in_fragments_and_tool_calls_are_assembled(provider):
    seen = {}

    def handler(request):
        seen["body"] = json.loads(request.content)
        return sse(delta(content="Hel"), delta(content="lo"),
                   delta(tool_calls=[{"index": 0, "id": "call_1", "type": "function", "function": {"name": "get_army_status", "arguments": ""}}]),
                   delta(tool_calls=[{"index": 0, "function": {"arguments": "{\"zo"}}]),
                   delta(tool_calls=[{"index": 0, "function": {"arguments": "ne\": \"west_mine\"}"}}]),
                   delta(tool_calls=[{"index": 1, "id": "call_2", "type": "function", "function": {"name": "get_recent_events", "arguments": "{}"}}]),
                   {"choices": [{"delta": {}, "finish_reason": "tool_calls"}]},
                   {"choices": [], "usage": {"prompt_tokens": 120, "completion_tokens": 15}}, "[DONE]")
    provider = provider_with(handler)
    fragments = []
    out = provider.generate("s", [{"role": "user", "content": "q"}], TOOLS, on_text=fragments.append)
    assert fragments == ["Hel", "lo"] and out.text == "Hello"
    assert out.tool_calls == [ToolCall("call_1", "get_army_status", {"zone": "west_mine"}),
                              ToolCall("call_2", "get_recent_events", {})]
    assert (out.input_tokens, out.output_tokens, out.stop_reason) == (120, 15, "tool_calls")
    assert seen["body"]["stream"] is True and seen["body"]["stream_options"] == {"include_usage": True}


def test_the_arguments_of_a_streaming_tool_call_are_reported_as_they_grow(provider):
    provider = provider_with(lambda r: sse(
        delta(tool_calls=[{"index": 0, "id": "c1", "type": "function", "function": {"name": "submit_action_plan", "arguments": "{\"message\": \"Tr"}}]),
        delta(tool_calls=[{"index": 0, "function": {"arguments": "ain now\", \"plan\": {}}"}}]),
        {"choices": [{"delta": {}, "finish_reason": "tool_calls"}]}, "[DONE]"))
    seen = []
    out = provider.generate("s", [{"role": "user", "content": "q"}], TOOLS, on_tool_args=lambda name, args: seen.append((name, args)))
    assert seen == [("submit_action_plan", '{"message": "Tr'), ("submit_action_plan", '{"message": "Train now", "plan": {}}')]
    assert out.tool_calls == [ToolCall("c1", "submit_action_plan", {"message": "Train now", "plan": {}})]


def test_cancelling_stops_reading_the_stream(provider):
    cancel = threading.Event()
    provider = provider_with(lambda r: sse(*[delta(content=f"word{i} ") for i in range(50)], "[DONE]"))
    seen = []

    def on_text(fragment):
        seen.append(fragment)
        if len(seen) == 3:
            cancel.set()
    with pytest.raises(LLMCancelled):
        provider.generate("s", [{"role": "user", "content": "q"}], TOOLS, on_text=on_text, cancel=cancel)
    assert len(seen) == 3                              # nothing was read after the cancel


def test_the_temperature_is_sent_only_when_it_is_set(provider, monkeypatch):
    seen = []

    def handler(request):
        seen.append(json.loads(request.content))
        return reply({"choices": [{"message": {"role": "assistant", "content": "ok"}, "finish_reason": "stop"}], "usage": {"prompt_tokens": 1, "completion_tokens": 1}})

    p = provider_with(handler)
    monkeypatch.delenv("ZVEZDA_LLM_TEMPERATURE", raising=False)
    p.generate("sys", [{"role": "user", "content": "hi"}], TOOLS)
    monkeypatch.setenv("ZVEZDA_LLM_TEMPERATURE", "0")
    p.generate("sys", [{"role": "user", "content": "hi"}], TOOLS)
    assert "temperature" not in seen[0] and seen[1]["temperature"] == 0.0
