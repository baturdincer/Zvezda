"""Provider for any endpoint that speaks the OpenAI-style /chat/completions tool-calling protocol
(for example a local Ollama server, Groq, or another hosted model the course allows).

This keeps the project provider-neutral as the assignment requires; it is not used for Claude.

Environment:
    ZVEZDA_OPENAI_BASE_URL   e.g. http://localhost:11434/v1
    ZVEZDA_OPENAI_API_KEY    bearer key (may be empty for local servers)
    ZVEZDA_LLM_MODEL         model name understood by that endpoint
"""
from __future__ import annotations

import json
import os

import httpx

from .base import LLMError, LLMResponse, ToolCall, ToolSpec


class OpenAICompatProvider:
    name = "openai_compat"

    def __init__(self, model: str | None = None, base_url: str | None = None, api_key: str | None = None):
        self.model = model or os.environ.get("ZVEZDA_LLM_MODEL", "")
        self.base_url = (base_url or os.environ.get("ZVEZDA_OPENAI_BASE_URL", "")).rstrip("/")
        self.api_key = api_key if api_key is not None else os.environ.get("ZVEZDA_OPENAI_API_KEY", "")
        if not self.model or not self.base_url:
            raise LLMError("openai_compat provider needs ZVEZDA_LLM_MODEL and ZVEZDA_OPENAI_BASE_URL")

    @staticmethod
    def _to_api_messages(system: str, messages: list[dict]) -> list[dict]:
        out = [{"role": "system", "content": system}]
        for m in messages:
            if m["role"] == "tool":
                out.append({"role": "tool", "tool_call_id": m["tool_call_id"], "content": m["content"]})
            elif m["role"] == "assistant":
                msg: dict = {"role": "assistant", "content": m["content"] or None}
                if m.get("tool_calls"):
                    msg["tool_calls"] = [{"id": c.id, "type": "function",
                                          "function": {"name": c.name, "arguments": json.dumps(c.arguments)}}
                                         for c in m["tool_calls"]]
                out.append(msg)
            else:
                out.append({"role": "user", "content": m["content"]})
        return out

    def generate(self, system: str, messages: list[dict], tools: list[ToolSpec]) -> LLMResponse:
        body = {
            "model": self.model,
            "messages": self._to_api_messages(system, messages),
            "tools": [{"type": "function", "function": {"name": t.name, "description": t.description,
                                                        "parameters": t.input_schema}} for t in tools],
            "tool_choice": "auto",
        }
        headers = {"Authorization": f"Bearer {self.api_key}"} if self.api_key else {}
        try:
            r = httpx.post(f"{self.base_url}/chat/completions", json=body, headers=headers, timeout=60.0)
            r.raise_for_status()
            data = r.json()
            choice = data["choices"][0]
        except httpx.HTTPStatusError as exc:
            raise LLMError(f"LLM endpoint returned HTTP {exc.response.status_code}") from exc
        except (httpx.HTTPError, KeyError, IndexError, ValueError) as exc:
            raise LLMError(f"LLM endpoint error: {type(exc).__name__}") from exc
        msg = choice["message"]
        calls = []
        for c in msg.get("tool_calls") or []:
            try:
                args = json.loads(c["function"].get("arguments") or "{}")
            except json.JSONDecodeError:
                args = {"__invalid_json__": c["function"].get("arguments", "")[:200]}
            calls.append(ToolCall(id=c.get("id") or f"call_{len(calls)}", name=c["function"]["name"],
                                  arguments=args if isinstance(args, dict) else {}))
        usage = data.get("usage") or {}
        return LLMResponse(text=msg.get("content") or "", tool_calls=calls,
                           stop_reason=choice.get("finish_reason") or "",
                           input_tokens=usage.get("prompt_tokens", 0), output_tokens=usage.get("completion_tokens", 0))
