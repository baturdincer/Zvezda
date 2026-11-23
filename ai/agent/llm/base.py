"""Provider-neutral LLM interface used by the agent loop.

Conversation format (plain dicts so every provider can translate it):
    {"role": "user", "content": str}
    {"role": "assistant", "content": str, "tool_calls": [ToolCall...], "raw": provider-specific}
    {"role": "tool", "tool_call_id": str, "name": str, "content": str, "is_error": bool}
"""
from __future__ import annotations

from dataclasses import dataclass, field
from typing import Any, Protocol


@dataclass
class ToolSpec:
    name: str
    description: str
    input_schema: dict


@dataclass
class ToolCall:
    id: str
    name: str
    arguments: dict


@dataclass
class LLMResponse:
    text: str = ""
    tool_calls: list[ToolCall] = field(default_factory=list)
    raw: Any = None                 # provider-native assistant content, replayed verbatim next turn
    stop_reason: str = ""
    input_tokens: int = 0
    output_tokens: int = 0


class LLMError(RuntimeError):
    """Raised when the provider cannot produce a response (auth, network, refusal, ...)."""


class LLMCancelled(LLMError):
    """The question was cancelled while the model was answering."""


class LLMProvider(Protocol):
    """`generate` may be a plain call. A provider with supports_streaming = True also accepts on_text (called with
    each text fragment as it arrives, from the calling thread), on_tool_args (called with a tool call's name and its
    arguments written so far, after every fragment) and cancel (a threading.Event: when set, the provider stops
    reading and raises LLMCancelled)."""
    name: str
    model: str

    def generate(self, system: str, messages: list[dict], tools: list[ToolSpec]) -> LLMResponse: ...


def assistant_message(resp: LLMResponse) -> dict:
    return {"role": "assistant", "content": resp.text, "tool_calls": resp.tool_calls, "raw": resp.raw}
