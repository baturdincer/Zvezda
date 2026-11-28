"""Hybrid lexical retriever: BM25 over word tokens + cosine similarity over character trigrams.

Why not a neural embedding model?  The knowledge base is ~25 short records. A deterministic,
dependency-free index is fully reproducible (same input -> byte-identical index), needs no model
download in the lab, and adds ~1 ms latency. The character-trigram channel gives the fuzzy matching
an embedding would normally provide (typos, "Bronebóyshchik" vs "broneboyshchik", plurals).
The pipeline is still the classic one: knowledge files -> chunks -> index -> top-k search.
"""
from __future__ import annotations

import json
import math
import re
import unicodedata
from collections import Counter
from dataclasses import dataclass
from pathlib import Path

from common import config

_WORD = re.compile(r"[a-z0-9]+(?:-[a-z0-9]+)*")
STOPWORDS = frozenset(
    "a an the of to in on at is are was be it its and or for with by from as that this what which how do does "
    "can i my me we you your should would could will not no if than then there their they them have has".split())
BM25_K1, BM25_B = 1.4, 0.7
W_BM25, W_TRIGRAM = 0.65, 0.35
TITLE_BOOST = 0.35        # added when the query contains a record's whole name


def normalize(text: str) -> str:
    text = unicodedata.normalize("NFKD", text.lower())
    return "".join(ch for ch in text if not unicodedata.combining(ch))


def _stem(tok: str) -> str:
    for suf in ("ing", "es", "s"):
        if len(tok) > len(suf) + 3 and tok.endswith(suf):
            return tok[: -len(suf)]
    return tok


def tokenize(text: str) -> list[str]:
    out = []
    for tok in _WORD.findall(normalize(text)):
        parts = [tok] + (tok.split("-") if "-" in tok else [])
        out.extend(_stem(p) for p in parts if p not in STOPWORDS and len(p) > 1)
    return out


def trigrams(text: str) -> Counter:
    s = " " + re.sub(r"[^a-z0-9]+", " ", normalize(text)).strip() + " "
    return Counter(s[i:i + 3] for i in range(len(s) - 2))


def _cosine(a: Counter, b: Counter) -> float:
    if not a or not b:
        return 0.0
    dot = sum(v * b.get(k, 0) for k, v in a.items())
    return dot / (math.sqrt(sum(v * v for v in a.values())) * math.sqrt(sum(v * v for v in b.values())))


@dataclass
class SearchResult:
    source_id: str
    type: str
    title: str
    score: float
    text: str


class KnowledgeIndex:
    def __init__(self, data: dict):
        self.chunks: list[dict] = data["chunks"]
        self.idf: dict[str, float] = data["idf"]
        self.avgdl: float = data["avgdl"]
        self.aliases: dict[str, list[str]] = data.get("aliases", {})
        self.content_hash: str = data.get("content_hash", "")
        self._tf = [Counter(c["tokens"]) for c in self.chunks]
        self._tri = [trigrams(c["title"] + " " + c["text"]) for c in self.chunks]

    @classmethod
    def load(cls, path: str | Path | None = None) -> "KnowledgeIndex":
        path = Path(path) if path else config.INDEX_PATH
        if not path.exists():
            from rag.build_index import build_index
            build_index(out_path=path)
        with open(path, encoding="utf-8") as fh:
            return cls(json.load(fh))

    @staticmethod
    def _names(title: str, query: str) -> bool:
        """True when the query contains the record's whole name (compared on letters and digits only)."""
        t = " " + " ".join(re.findall(r"[a-z0-9]+", normalize(title))) + " "
        q = " " + " ".join(re.findall(r"[a-z0-9]+", normalize(query))) + " "
        return len(t) > 5 and t in q

    def expand(self, query: str) -> str:
        extra = []
        for word in re.findall(r"[a-z0-9]+", normalize(query)):
            extra.extend(self.aliases.get(word, []))
        return query + " " + " ".join(extra) if extra else query

    def search(self, query: str, top_k: int = 3, faction: str | None = None) -> list[SearchResult]:
        """Top records for a query. A record carries the bloc it belongs to ("any" = shared): the search only sees
        shared records and those of `faction`, so one bloc's player never retrieves the other bloc's specifics."""
        top_k = max(1, min(int(top_k), 5))
        expanded = self.expand(query)
        q_tokens = tokenize(expanded)
        q_tri = trigrams(expanded)
        visible = [c.get("faction", "any") in ("any", faction) for c in self.chunks]
        bm25 = []
        for chunk, tf in zip(self.chunks, self._tf):
            dl = len(chunk["tokens"])
            s = 0.0
            for t in set(q_tokens):
                f = tf.get(t, 0)
                if f:
                    s += self.idf.get(t, 0.0) * f * (BM25_K1 + 1) / (f + BM25_K1 * (1 - BM25_B + BM25_B * dl / self.avgdl))
            bm25.append(s)
        top = max((b for b, v in zip(bm25, visible) if v), default=0.0) or 1.0
        scored = []
        for i, chunk in enumerate(self.chunks):
            if not visible[i]:
                continue
            score = W_BM25 * (bm25[i] / top) + W_TRIGRAM * _cosine(q_tri, self._tri[i])
            if chunk.get("type") != "rule" and chunk.get("type") != "strategy" and self._names(chunk["title"], query):
                score += TITLE_BOOST          # a question that names the record ("Trudovik") finds that record before the texts that merely mention it
            scored.append((score, chunk["id"], i))
        scored.sort(key=lambda x: (-x[0], x[1]))   # deterministic tie-break on id
        return [SearchResult(self.chunks[i]["id"], self.chunks[i]["type"], self.chunks[i]["title"],
                             round(score, 4), self.chunks[i]["text"])
                for score, _, i in scored[:top_k] if score > 0.05]
