"""One snapshot in, one recommendation out. No game handles or writes."""
import json
import sys
from dataclasses import asdict
from cache import load
from planner import Order, Planner


def solve(x):
    catalog = load()
    # The cache provides offline reference data. Live definitions take precedence
    # for installed DLC, mod IDs, tag overrides and prices.
    for key in ("foods", "ingredients", "drinks", "guests"):
        merged = {r["id"]: r for r in catalog[key]}
        merged.update((r["id"], r) for r in x[key])
        catalog[key] = list(merged.values())
    p = Planner(catalog)
    meal = p.plan(Order(**x["order"]),
                  ready={int(k):v for k,v in x["ready"].items()},
                  drinks=[r["id"] for r in x["drinks"]],
                  unlocked=x["unlocked"], ingredients=[r["id"] for r in x["ingredients"]])
    return asdict(meal)


if __name__ == "__main__":
    try:
        answer = solve(json.load(sys.stdin))
    except (ValueError, KeyError) as exc:
        answer = {"error":str(exc)}
    print(json.dumps(answer,ensure_ascii=True))
