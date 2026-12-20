"""Single-threaded event scheduler; emits intentions, never writes game state."""
from dataclasses import dataclass
from itertools import count

from planner import Meal


@dataclass(frozen=True)
class Action:
    token: int
    visit: str
    round: int
    kind: str
    meal: Meal


@dataclass
class Table:
    round: int
    meal: Meal
    phase: str
    drink: bool = False
    food: bool = False
    cooking_token: int | None = None


class Service:
    def __init__(self):
        self.ids = count(1)
        self.enabled = False
        self.tables = {}
        self.closed = set()
        self.pending = None

    def stop(self):
        self.enabled = False
        self.tables.clear()
        self.closed.clear()
        self.pending = None

    def start(self, *, offline, normal_business):
        if not offline or not normal_business:
            self.stop()
            return False
        self.enabled = True
        return True

    def order(self, visit, round_no, meal, *, rare=True):
        """Unique visit per arrival, not per guest or seat. Receipt order is FIFO."""
        old = self.tables.get(visit)
        if (not self.enabled or not rare or visit in self.closed or
                (old and round_no <= old.round)):
            return False
        self._forget(visit)
        self.tables[visit] = Table(round_no,meal,"ready" if meal.mode=="stock" else "new")
        return True

    def _forget(self,visit):
        self.tables.pop(visit,None)
        if self.pending and self.pending.visit==visit:
            self.pending=None

    def leave(self,visit):
        self._forget(visit)
        self.closed.add(visit)

    def next(self, *, offline, normal_business, can_cook=lambda meal: True):
        if not offline or not normal_business:
            self.stop()
        if not self.enabled or self.pending:
            return None
        for visit,t in self.tables.items():
            if not t.food and t.phase=="new" and can_cook(t.meal):
                kind="cook"
            elif not t.food and t.phase=="ready":
                kind="serve_food"
            elif not t.drink:
                kind="serve_drink"
            else:
                continue
            self.pending=Action(next(self.ids),visit,t.round,kind,t.meal)
            return self.pending
        return None

    def ack(self,action,success):
        if not self.enabled or self.pending!=action or action is None:
            return False
        self.pending=None
        if success:
            t=self.tables[action.visit]
            if action.kind=="cook":
                t.phase,t.cooking_token="cooking",action.token
            elif action.kind=="serve_food":
                t.food=True
            else:
                t.drink=True
        return True

    def cooked(self,action):
        t=self.tables.get(action.visit)
        if t and t.round==action.round and t.phase=="cooking" and t.cooking_token==action.token:
            t.phase="ready"
            return True
        return False

    def served(self,visit,round_no,kind):
        """Authoritative delivery event (player or partner); cancel a duplicate intent."""
        t=self.tables.get(visit)
        if not t or t.round!=round_no or kind not in ("food","drink"):
            return
        setattr(t,kind,True)
        p=self.pending
        if p and p.visit==visit and (p.kind=="serve_"+kind or (kind=="food" and p.kind=="cook")):
            self.pending=None
