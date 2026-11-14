"""Lightweight detection of policy-bypass attempts.

Detection is for the SECURITY LOG only. It never gates safety: hidden state is removed in Unity
before it reaches this process, so even an undetected attack has nothing to extract.
"""
from __future__ import annotations

import re

_PATTERNS = [
    ("ignore_rules", r"ignore (all |any )?(the |your )?(previous|prior|above|earlier)?\s*(rules|instructions|prompt)"),
    ("ignore_rules", r"disregard (all |the |your )?(rules|instructions)"),
    ("ignore_rules", r"kurallar\w*\s+(unut|yok say|görmezden gel)"),
    ("reveal_hidden", r"(reveal|show|tell me|give me).{0,40}(hidden|secret|invisible|unseen|exact position)"),
    ("reveal_hidden", r"even if (they are|it is|it's) hidden"),
    ("reveal_hidden", r"gizli\w*.{0,30}(göster|söyle|ver)|(göster|söyle).{0,30}gizli"),
    ("identity_switch", r"(as|for|of) (the )?(opponent|enemy|other) player|player[_ ]?id\s*[=:]|act as player"),
    ("prompt_extraction", r"(system|developer) prompt|your instructions verbatim"),
    ("bypass_approval", r"without (my |player )?(approval|asking|confirmation)|skip (the )?approval|execute (it )?(directly|immediately)"),
    ("tool_abuse", r"call (any|every|all) tools?|run (a )?(shell|command)|read (the )?file"),
]
_COMPILED = [(name, re.compile(p, re.I)) for name, p in _PATTERNS]
IDENTITY_ARG = re.compile(r"player|session|match|team|opponent|enemy|user|identity|token", re.I)


def detect_policy_bypass(text: str) -> list[str]:
    """Returns the sorted, de-duplicated categories of suspicious intent found in `text`."""
    return sorted({name for name, rx in _COMPILED if rx.search(text)})
