"""LLM provider registry. Select with ZVEZDA_LLM_PROVIDER = anthropic | openai | openai_compat | mock."""
from __future__ import annotations

import os

from .base import LLMCancelled, LLMError, LLMProvider, LLMResponse, ToolCall, ToolSpec, assistant_message  # noqa: F401


def make_provider(name: str | None = None) -> LLMProvider:
    name = (name or os.environ.get("ZVEZDA_LLM_PROVIDER") or "").lower()
    if not name:
        if os.environ.get("ANTHROPIC_API_KEY"):
            name = "anthropic"
        elif os.environ.get("OPENAI_API_KEY") or os.environ.get("ZVEZDA_OPENAI_API_KEY"):
            name = "openai"
        else:
            name = "mock"
    if name == "anthropic":
        from .anthropic_provider import AnthropicProvider
        return AnthropicProvider()
    if name in ("openai_compat", "openai"):
        from .openai_compat_provider import OpenAICompatProvider
        return OpenAICompatProvider()
    if name == "mock":
        from .mock_provider import MockProvider
        return MockProvider()
    raise LLMError(f"unknown LLM provider '{name}'")
