import json
from pathlib import Path
import subprocess
import sys
import unittest
from cache import load
from live_worker import solve


def snapshot():
    c=load()
    return {**{k:c[k] for k in ("foods","guests","ingredients","drinks")},
            "ready":{str(f["id"]):[None] for f in c["foods"] if f["id"]>=0},
            "unlocked":[r["id"] for f in c["foods"] for r in f["recipes"]],
            "order":{"guest":0,"food_tag":0,"drink_tag":0,"balance":100}}


class LiveContract(unittest.TestCase):
    def test_mod_variant(self):
        x=snapshot()
        x["foods"].append(dict(id=90001,price=5,recipes=[],positiveTags=[],negativeTags=[]))
        x["ready"]={"90001":[[9],[0,17,18]]}
        x["guests"]=[dict(id=90004,positiveTags=[0,17,18],negativeTags=[],beverageTags=[0])]
        x["order"]["guest"]=90004
        a=solve(x)
        self.assertEqual((a["mode"],a["food"],a["variant"]),("stock",90001,1))

    def test_new_wallet_and_empty_wallet(self):
        x=snapshot()
        self.assertEqual(solve(x)["mode"],"stock")
        x["order"]["balance"]=0
        a=solve(x)
        self.assertEqual((a["mode"],a["price"],a["over_budget"]),("fallback",7,True))

    def test_real_process_protocol(self):
        x=snapshot();x["ready"]={}
        proc=subprocess.run([sys.executable,"-B",Path(__file__).with_name("live_worker.py")],
                            input=json.dumps(x),capture_output=True,text=True,timeout=15,check=True)
        self.assertEqual(json.loads(proc.stdout)["mode"],"cook")

    def test_missing_drinks(self):
        x=snapshot();x["drinks"]=[]
        with self.assertRaises(ValueError):solve(x)


if __name__=="__main__":
    unittest.main()
