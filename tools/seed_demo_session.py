"""Loads an evaluation fixture into the store under the fixed session id 'demo'.

Use it to try the MCP server in MCP Inspector without running Unity:

    cd ai
    python ../tools/seed_demo_session.py under_attack_north
    ZVEZDA_SESSION=demo npx @modelcontextprotocol/inspector python -m mcp_server.server
"""
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / "ai"))

from common.models import AiSafeSnapshot  # noqa: E402
from common.store import Store  # noqa: E402

name = sys.argv[1] if len(sys.argv) > 1 else "under_attack_north"
raw = json.loads((ROOT / "evaluation" / "fixtures" / f"{name}.json").read_text())
snapshot = AiSafeSnapshot.model_validate(raw).model_dump()
Store().put_snapshot("demo", snapshot)
print(f"seeded session 'demo' with fixture '{name}'")
