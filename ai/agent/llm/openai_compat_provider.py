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

from .base import LLMCancelled, LLMError, LLMResponse, ToolCall, ToolSpec

OPENAI_URL = "https://api.openai.com/v1"
DEFAULT_OPENAI_MODEL = "gpt-4.1-mini"


class OpenAICompatProvider:
    name = "openai_compat"
    supports_streaming = True

    def __init__(self, model: str | None = None, base_url: str | None = None, api_key: str | None = None,
                 http_client: httpx.Client | None = None):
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
        # One client for the life of the provider: connections (and their TLS handshakes) are kept alive between model turns.
        self._http = http_client or httpx.Client(timeout=httpx.Timeout(60.0, connect=10.0))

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

    def generate(self, system: str, messages: list[dict], tools: list[ToolSpec], on_text=None, cancel=None,
                 on_tool_args=None) -> LLMResponse:
        body = {
            "model": self.model,
            "messages": self._to_api_messages(system, messages),
            "tools": [{"type": "function", "function": {"name": t.name, "description": t.description,
                                                        "parameters": t.input_schema}} for t in tools],
            "tool_choice": "auto",
        }
        temperature = os.environ.get("ZVEZDA_LLM_TEMPERATURE", "").strip()
        if temperature:                       # 0 makes the same state give the same answer; not sent by default (some models refuse the field)
            body["temperature"] = float(temperature)
        headers = {"Authorization": f"Bearer {self.api_key}"} if self.api_key else {}
        url = f"{self.base_url}/chat/completions"
        streaming = on_text is not None or cancel is not None or on_tool_args is not None
        try:
            if streaming:
                body["stream"] = True
                body["stream_options"] = {"include_usage": True}
                return self._read_stream(url, body, headers, on_text, cancel, on_tool_args)
            r = self._http.post(url, json=body, headers=headers)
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
            calls.append(self._call(c.get("id"), c["function"]["name"], c["function"].get("arguments"), len(calls)))
        usage = data.get("usage") or {}
        return LLMResponse(text=msg.get("content") or "", tool_calls=calls,
                           stop_reason=choice.get("finish_reason") or "",
                           input_tokens=usage.get("prompt_tokens", 0), output_tokens=usage.get("completion_tokens", 0))

    @staticmethod
    def _call(call_id: str | None, name: str, raw_arguments: str | None, position: int) -> ToolCall:
        try:
            args = json.loads(raw_arguments or "{}")
        except json.JSONDecodeError:
            args = {"__invalid_json__": (raw_arguments or "")[:200]}
        return ToolCall(id=call_id or f"call_{position}", name=name, arguments=args if isinstance(args, dict) else {})

    def _read_stream(self, url: str, body: dict, headers: dict, on_text, cancel, on_tool_args=None) -> LLMResponse:
        """Reads a server-sent-event stream of chat completion chunks: text fragments go to on_text as they arrive,
        tool calls (which arrive in pieces) are assembled, the last chunk carries the token usage."""
        text: list[str] = []
        pieces: dict[int, dict] = {}
        finish, usage = "", {}
        with self._http.stream("POST", url, json=body, headers=headers) as response:
            if response.status_code >= 400:
                response.read()
                response.raise_for_status()
            for line in response.iter_lines():
                if cancel is not None and cancel.is_set():
                    raise LLMCancelled("cancelled")
                if not line.startswith("data:"):
                    continue
                data = line[5:].strip()
                if data == "[DONE]":
                    break
                chunk = json.loads(data)
                if chunk.get("usage"):
                    usage = chunk["usage"]
                for choice in chunk.get("choices") or []:
                    delta = choice.get("delta") or {}
                    if delta.get("content"):
                        text.append(delta["content"])
                        if on_text is not None:
                            on_text(delta["content"])
                    for part in delta.get("tool_calls") or []:
                        slot = pieces.setdefault(part.get("index", 0), {"id": None, "name": "", "args": ""})
                        slot["id"] = part.get("id") or slot["id"]
                        fn = part.get("function") or {}
                        slot["name"] = fn.get("name") or slot["name"]
                        slot["args"] += fn.get("arguments") or ""
                        if on_tool_args is not None and fn.get("arguments"):
                            on_tool_args(slot["name"], slot["args"])
                    finish = choice.get("finish_reason") or finish
        calls = [self._call(p["id"], p["name"], p["args"], i) for i, p in sorted(pieces.items())]
        return LLMResponse(text="".join(text), tool_calls=calls, stop_reason=finish,
                           input_tokens=usage.get("prompt_tokens", 0), output_tokens=usage.get("completion_tokens", 0))
