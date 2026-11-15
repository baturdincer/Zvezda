"""Provider for OpenAI and for any endpoint that speaks the OpenAI-style /chat/completions
tool-calling protocol (a local Ollama server, Groq, another hosted model the course allows).

Environment (put these in ai/.env, never in the repository):
    OPENAI_API_KEY (or ZVEZDA_OPENAI_API_KEY)   your key
    ZVEZDA_OPENAI_MODEL                         default gpt-4.1-mini
    ZVEZDA_OPENAI_BASE_URL                      default https://api.openai.com/v1 when a key is set;
                                                set it (e.g. http://localhost:11434/v1) for other servers

The model is read from ZVEZDA_OPENAI_MODEL so that a leftover Claude model name in ZVEZDA_LLM_MODEL
can never be sent to the wrong provider.
"""
from __future__ import annotations

import json
import os

import httpx

from .base import LLMError, LLMResponse, ToolCall, ToolSpec

OPENAI_URL = "https://api.openai.com/v1"
DEFAULT_OPENAI_MODEL = "gpt-4.1-mini"


class OpenAICompatProvider:
    name = "openai_compat"

    def __init__(self, model: str | None = None, base_url: str | None = None, api_key: str | None = None):
        self.api_key = api_key if api_key is not None else (
            os.environ.get("ZVEZDA_OPENAI_API_KEY") or os.environ.get("OPENAI_API_KEY") or "")
        self.base_url = (base_url or os.environ.get("ZVEZDA_OPENAI_BASE_URL") or (OPENAI_URL if self.api_key else "")).rstrip("/")
        generic = os.environ.get("ZVEZDA_LLM_MODEL", "")
        if generic.lower().startswith("claude"):
            generic = ""                       # a Claude name must never reach another provider
        default = DEFAULT_OPENAI_MODEL if self.base_url == OPENAI_URL else ""
        self.model = model or os.environ.get("ZVEZDA_OPENAI_MODEL") or generic or default
        if not self.base_url:
            raise LLMError("openai provider: set OPENAI_API_KEY (or ZVEZDA_OPENAI_BASE_URL for a local server)")
        if not self.model:
            raise LLMError("openai provider: set ZVEZDA_OPENAI_MODEL")
        if self.base_url == OPENAI_URL and not self.api_key:
            raise LLMError("openai provider: OPENAI_API_KEY is not set")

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

    def _explain(self, response: httpx.Response) -> str:
        """Turns an HTTP error into a message the player can act on (the body never contains the key)."""
        status = response.status_code
        try:
            err = response.json().get("error", {})
            code, detail = str(err.get("code") or ""), str(err.get("message") or "")[:200]
        except (ValueError, AttributeError):
            code, detail = "", ""
        if status == 401:
            return "OpenAI authentication failed - check OPENAI_API_KEY"
        if status == 429 and code == "insufficient_quota":
            return "OpenAI credit is exhausted - add credit or use another key"
        if status == 429:
            return "OpenAI rate limit reached - try again shortly"
        if status == 404 or code == "model_not_found":
            return f"Model '{self.model}' is not available for this key - set ZVEZDA_OPENAI_MODEL"
        return f"LLM endpoint returned HTTP {status}" + (f": {detail}" if detail else "")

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
            raise LLMError(self._explain(exc.response)) from exc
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
