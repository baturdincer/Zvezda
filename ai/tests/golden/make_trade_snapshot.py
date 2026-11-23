"""Records market quotes and caravan revenues computed by the PYTHON mirror (common/trade.py) from the current trade.json into trade_snapshot.json.

    cd ai && python tests/golden/make_trade_snapshot.py

tools/simtests (MarketTests.The_c_sharp_market_equals_the_python_mirror) reads the same file and asserts that the pure C# MarketSim gives the same
numbers, and tests/test_trade.py fails when the file is stale, so a change of the trade data is always deliberate."""
import json
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent.parent))
from common import gamedata, trade  # noqa: E402


def build() -> dict:
    gd = gamedata.load()
    t = gd.trade
    lot = t["lotSize"]
    quotes, routes = [], []
    for m in t["markets"]:
        for res in t["resources"]:
            for mul in (res["minMul"], 0.8, 1.0, 1.3, res["maxMul"]):
                for buy in (True, False):
                    for lots in (1, 3, 20):
                        quotes.append({"faction": m["faction"], "resource": res["id"], "mul": mul, "buy": buy, "lots": lots,
                                       "total": trade.quote(m, res, mul, buy, lots, lot)})
    for k in t["colonyKinds"]:
        for d in k["demand"]:
            res = next(r for r in t["resources"] if r["id"] == d["resource"])
            for room in (0.0, k["stockCap"] * 0.25, k["stockCap"]):
                for distance in (30.0, 90.0, 150.0):
                    for units in (20, 80):
                        routes.append({"kind": k["id"], "resource": d["resource"], "units": units, "room": room, "distance": distance,
                                       "revenue": trade.route_revenue(k, res, d["mul"], units, room, distance, t["route"])})
    return {"quotes": quotes, "routes": routes}


if __name__ == "__main__":
    out = HERE / "trade_snapshot.json"
    data = build()
    out.write_text(json.dumps(data, indent=1) + "\n", encoding="utf-8")
    print(f"{len(data['quotes'])} quotes, {len(data['routes'])} routes -> {out.name}")
