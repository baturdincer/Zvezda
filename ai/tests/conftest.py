import json
import os
import sys
from pathlib import Path

import pytest

AI_DIR = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(AI_DIR))
FIXTURES = AI_DIR.parent / "evaluation" / "fixtures"


def load_fixture(name: str) -> dict:
    return json.loads((FIXTURES / f"{name}.json").read_text())


@pytest.fixture()
def store(tmp_path, monkeypatch):
    monkeypatch.setenv("ZVEZDA_DB", str(tmp_path / "test.sqlite3"))
    from common.store import Store
    return Store()


@pytest.fixture()
def seeded(store):
    """A session with the 'under attack' fixture uploaded."""
    session = store.create_session("eval-match-01", 0, "tester")
    store.put_snapshot(session["session_id"], load_fixture("under_attack_north"))
    return session
