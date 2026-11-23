"""Claude provider (official `anthropic` SDK, Messages API with client-side tools).

Environment:
    ANTHROPIC_API_KEY            required (never commit it; see ai/.env.example)
    ZVEZDA_LLM_MODEL             default claude-opus-5-5
    ZVEZDA_LLM_EFFORT            low | medium | high | xhigh | max   (default low: an RTS adviser must be quick)
    ZVEZDA_ANTHROPIC_FALLBACKS   "1" (default) enables server-side refusal fallback, "0" disables it
"""
from __future__ import annotations

import os

import anthropic

from .base import LLMCancelled, LLMError, LLMResponse, ToolCall, ToolSpec

DEFAULT_MODEL = "claude-opus-5-5"
FALLBACK_BETA = "server-side-fallback-2026-07-01"


class AnthropicProvider:
    name = "anthropic"
    supports_streaming = True

    def __init__(self, model: str | None = None, effort: str | None = None, client: anthropic.Anthropic | None = None):
        self.model = model or os.environ.get("ZVEZDA_LLM_MODEL", DEFAULT_MODEL)
        self.effort = effort or os.environ.get("ZVEZDA_LLM_EFFORT", "low")
        self.use_fallbacks = os.environ.get("ZVEZDA_ANTHROPIC_FALLBACKS", "1") == "1"
        self.client = client or anthropic.Anthropic(timeout=60.0, max_retries=2)

    @staticmethod
    def _to_api_messages(messages: list[dict]) -> list[dict]:
        out: list[dict] = []
        pending_results: list[dict] = []

        def flush() -> None:
            if pending_results:
                # All tool results of one assistant turn must go back in a single user message.
                out.append({"role": "user", "content": list(pending_results)})
                pending_results.clear()

        for m in messages:
            if m["role"] == "tool":
                block = {"type": "tool_result", "tool_use_id": m["tool_call_id"], "content": m["content"]}
                if m.get("is_error"):
                    block["is_error"] = True
                pending_results.append(block)
                continue
            flush()
            if m["role"] == "assistant":
                # Replay the provider-native content (thinking + tool_use blocks) unchanged.
                out.append({"role": "assistant", "content": m.get("raw") or m["content"]})
            else:
                out.append({"role": "user", "content": m["content"]})
        flush()
        return out

    def generate(self, system: str, messages: list[dict], tools: list[ToolSpec], on_text=None, cancel=None,
                 on_tool_args=None) -> LLMResponse:
        kwargs = dict(
            model=self.model,
            max_tokens=16000,
            # A cache breakpoint after the system prompt covers tools + system (the stable prefix of every turn).
            # Below the model's minimum cacheable length it simply has no effect.
            system=[{"type": "text", "text": system, "cache_control": {"type": "ephemeral"}}],
            messages=self._to_api_messages(messages),
            tools=[{"name": t.name, "description": t.description, "input_schema": t.input_schema} for t in tools],
            output_config={"effort": self.effort},
        )
        streaming = on_text is not None or cancel is not None or on_tool_args is not None
        try:
            if streaming:
                manager = (self.client.beta.messages.stream(betas=[FALLBACK_BETA], fallbacks="default", **kwargs)
                           if self.use_fallbacks else self.client.messages.stream(**kwargs))
                with manager as stream:
                    tool_name, tool_args = "", ""
                    for event in stream:
                        if cancel is not None and cancel.is_set():
                            raise LLMCancelled("cancelled")
                        kind = getattr(event, "type", None)
                        if kind == "text" and on_text is not None:
                            on_text(event.text)
                        elif kind == "content_block_start" and getattr(event.content_block, "type", "") == "tool_use":
                            tool_name, tool_args = event.content_block.name, ""
                        elif kind == "input_json" and on_tool_args is not None:
                            tool_args += event.partial_json or ""
                            on_tool_args(tool_name, tool_args)
                    response = stream.get_final_message()
            elif self.use_fallbacks:
                response = self.client.beta.messages.create(betas=[FALLBACK_BETA], fallbacks="default", **kwargs)
            else:
                response = self.client.messages.create(**kwargs)
        except anthropic.AuthenticationError as exc:
            raise LLMError("Anthropic authentication failed - check ANTHROPIC_API_KEY") from exc
        except anthropic.RateLimitError as exc:
            raise LLMError("Anthropic rate limit reached - try again shortly") from exc
        except anthropic.APIStatusError as exc:
            raise LLMError(f"Anthropic API error {exc.status_code}: {exc.message}") from exc
        except anthropic.APIConnectionError as exc:
            raise LLMError("Could not reach the Anthropic API") from exc

        if response.stop_reason == "refusal":
            raise LLMError("The model declined this request")
        if response.stop_reason == "max_tokens":
            raise LLMError("The model response was cut off (max_tokens)")
        text = "".join(b.text for b in response.content if b.type == "text")
        calls = [ToolCall(id=b.id, name=b.name, arguments=dict(b.input))
                 for b in response.content if b.type == "tool_use"]
        return LLMResponse(text=text, tool_calls=calls, raw=response.content, stop_reason=response.stop_reason or "",
                           input_tokens=response.usage.input_tokens, output_tokens=response.usage.output_tokens)
