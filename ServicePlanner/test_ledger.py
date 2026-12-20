import json
import tempfile
import unittest
from pathlib import Path

from analyze_ledger import summarize


class LedgerTests(unittest.TestCase):
    def test_repeat_departure_and_censored_round(self):
        def row(event, visit, num, **data):
            return json.dumps(dict(type=event, visit=visit, round=num, data=data))
        order = dict(kind="rare", observedAt="placed", balance=20)
        lines = [row("order", 1, 1, **order), row("rating", 1, 1, rating="Good", free=False, menuPrice=20),
                 row("order", 1, 2, **order), row("leave", 1, None),
                 row("order", 2, 1, **order), row("lack_money", 2, 1), row("lack_money", 2, 1),
                 row("rating", 2, 1, rating="Bad", free=True, menuPrice=25), '{"truncated":']
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "sample.jsonl"
            path.write_text("\n".join(lines), encoding="utf-8")
            stats, _ = summarize([path])
        for field in ("continued", "left", "unknown", "compared", "game_shortage_orders", "invalid_lines"):
            self.assertEqual(stats[field], 1, field)
        self.assertEqual(stats["over_estimate"], 0)
