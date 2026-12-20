"""Read-only summary of actual sessions. No dependency outside Python's standard library."""
import json
from collections import Counter, defaultdict
from pathlib import Path


def summarize(paths):
    totals = Counter()
    ratings = Counter()
    for path in paths:
        orders, results, departures, shortage = {}, {}, set(), set()
        totals["sessions"] += 1
        with path.open(encoding="utf-8-sig") as src:
            for line in src:
                try:
                    row = json.loads(line)
                    event, data = row["type"], row["data"]
                    key = row["visit"], row["round"]
                except (ValueError, KeyError, TypeError):
                    totals["invalid_lines"] += 1
                    continue
                if event == "start" and data.get("source") == "poll":
                    totals["poll_segments"] += 1
                elif event == "order":
                    orders[key] = data
                elif event == "rating":
                    results[key] = data
                elif event == "leave":
                    departures.add(key[0])
                elif event == "lack_money":
                    shortage.add(key)
        totals["orders"] += len(orders)
        totals["game_shortage_orders"] += len(shortage)
        for (visit, num), order in orders.items():
            result = results.get((visit, num))
            if result:
                ratings[result["rating"]] += 1
            if order["kind"] != "rare":
                continue
            totals["rare"] += 1
            if result and not result["free"] and order["observedAt"] == "placed":
                totals["compared"] += 1
                totals["over_estimate"] += int(result["menuPrice"] > order["balance"])
            if (visit, num + 1) in orders:
                totals["continued"] += 1
            elif visit in departures:
                totals["left"] += 1
            else:
                totals["unknown"] += 1
    return totals, ratings


if __name__ == "__main__":
    folder = Path(__file__).resolve().parent / "经营记录"
    t, r = summarize(sorted(folder.glob("*.jsonl")))
    print(f"记录 {t['sessions']} 段，观察到订单 {t['orders']} 笔，其中稀客 {t['rare']} 笔。")
    if t["poll_segments"]:
        print(f"其中 {t['poll_segments']} 段为手动采样：不采集评价、资金不足、结账和离桌事件；未观察到不等于未发生。")
    print("已观察评价（含普客）：", dict(r))
    print(f"稀客收费单：标价超出下单时估算余额 {t['over_estimate']}/{t['compared']}；"
          f"全部订单触发游戏资金不足事件 {t['game_shortage_orders']} 笔。")
    print(f"稀客订单后续：已续单 {t['continued']}，已离桌且未再点单 {t['left']}，"
          f"后续未完整观察 {t['unknown']}；跳过损坏记录 {t['invalid_lines']} 行。")
