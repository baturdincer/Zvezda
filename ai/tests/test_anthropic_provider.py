"""Claude provider against canned API responses (no network, no key): request shape, streaming, refusals."""
import json

import anthropic
import httpx2 as httpx      # the Anthropic SDK 2.x talks through httpx2, not httpx
import pytest

from agent.llm import LLMCancelled, LLMError, ToolCall, ToolSpec
from agent.llm.anthropic_provider import FALLBACK_BETA, AnthropicProvider

TOOLS = [ToolSpec("get_army_status", "army", {"type": "object", "properties": {}, "additionalProperties": False})]
MESSAGE = {"id": "msg_1", "type": "message", "role": "assistant", "model": "claude-opus-5-5", "stop_sequence": None,
           "usage": {"input_tokens": 25, "output_tokens": 15}}


def sse(events) -> httpx.Response:
    body = "".join(f"event: {e['type']}\ndata: {json.dumps(e)}\n\n" for e in events)
    return httpx.Response(200, content=body.encode(), headers={"content-type": "text/event-stream"})


STREAM = [
    {"type": "message_start", "message": {**MESSAGE, "content": [], "stop_reason": None, "usage": {"input_tokens": 25, "output_tokens": 1}}},
    {"type": "content_block_start", "index": 0, "content_block": {"type": "text", "text": ""}},
    {"type": "content_block_delta", "index": 0, "delta": {"type": "text_delta", "text": "Hello "}},
    {"type": "content_block_delta", "index": 0, "delta": {"type": "text_delta", "text": "commander"}},
    {"type": "content_block_stop", "index": 0},
    {"type": "content_block_start", "index": 1, "content_block": {"type": "tool_use", "id": "toolu_1", "name": "get_army_status", "input": {}}},
    {"type": "content_block_delta", "index": 1, "delta": {"type": "input_json_delta", "partial_json": "{}"}},
    {"type": "content_block_stop", "index": 1},
    {"type": "message_delta", "delta": {"stop_reason": "tool_use", "stop_sequence": None}, "usage": {"output_tokens": 15}},
    {"type": "message_stop"},
]


def provider_with(handler, **kw):
    client = anthropic.Anthropic(api_key="sk-ant-test", base_url="http://anthropic.test", max_retries=0,
                                 http_client=httpx.Client(transport=httpx.MockTransport(handler)))
    p = AnthropicProvider(client=client)
    for k, v in kw.items():
        setattr(p, k, v)
    return p


def test_streaming_delivers_text_fragments_and_the_tool_call():
    seen = {}

    def handler(request):
        seen.update(path=request.url.path, headers=request.headers, body=json.loads(request.content))
        return sse(STREAM)
    fragments, tool_args = [], []
    out = provider_with(handler).generate("SYSTEM", [{"role": "user", "content": "q"}], TOOLS, on_text=fragments.append,
                                          on_tool_args=lambda name, args: tool_args.append((name, args)))
    assert fragments == ["Hello ", "commander"] and out.text == "Hello commander"
    assert tool_args == [("get_army_status", "{}")]
    assert out.tool_calls == [ToolCall("toolu_1", "get_army_status", {})]
    assert (out.input_tokens, out.output_tokens, out.stop_reason) == (25, 15, "tool_use")
    body = seen["body"]
    assert body["stream"] is True
    assert body["system"] == [{"type": "text", "text": "SYSTEM", "cache_control": {"type": "ephemeral"}}]
    assert body["fallbacks"] == "default" and FALLBACK_BETA in seen["headers"]["anthropic-beta"]


def test_without_fallbacks_the_plain_endpoint_is_used():
    seen = {}

    def handler(request):
        seen["body"] = json.loads(request.content)
        return sse(STREAM)
    provider_with(handler, use_fallbacks=False).generate("S", [{"role": "user", "content": "q"}], TOOLS, on_text=lambda t: None)
    assert "fallbacks" not in seen["body"] and seen["body"]["stream"] is True


def test_non_streaming_request_has_the_same_cached_system_block():
    seen = {}

    def handler(request):
        seen["body"] = json.loads(request.content)
        return httpx.Response(200, json={**MESSAGE, "content": [{"type": "text", "text": "Hi"}], "stop_reason": "end_turn"})
    out = provider_with(handler).generate("S", [{"role": "user", "content": "q"}], TOOLS)
    assert out.text == "Hi" and "stream" not in seen["body"] and seen["body"]["system"][0]["cache_control"]


def test_cancelling_stops_the_stream():
    import threading
    cancel = threading.Event()
    cancel.set()
    with pytest.raises(LLMCancelled):
        provider_with(lambda r: sse(STREAM)).generate("S", [{"role": "user", "content": "q"}], TOOLS,
                                                      on_text=lambda t: None, cancel=cancel)


def test_a_refusal_is_reported_as_an_error():
    def handler(request):
        return httpx.Response(200, json={**MESSAGE, "content": [], "stop_reason": "refusal"})
    with pytest.raises(LLMError, match="declined"):
        provider_with(handler, use_fallbacks=False).generate("S", [{"role": "user", "content": "q"}], TOOLS)
