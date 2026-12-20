"""Offline single-order planner. IDs for food, recipes and drinks are distinct."""
from dataclasses import dataclass

COVERS = ((-3,-2),(-1,28),(0,2),(6,7),(9,8),(22,21))


@dataclass(frozen=True)
class Order:
    guest: int
    food_tag: int
    drink_tag: int
    balance: int


@dataclass(frozen=True)
class Meal:
    mode: str
    food: int
    drink: int
    recipe: int | None
    extras: tuple
    price: int
    ordinary_score: int
    over_budget: bool
    variant: int = 0


class Planner:
    def __init__(self, catalog):
        for k in ("foods","drinks","ingredients","guests"):
            setattr(self,k,{r["id"]:r for r in catalog[k]})

    def plan(self, order, *, ready, drinks, unlocked, ingredients, trend=None):
        """ready: {food ID: iterable of final tag sets}; None means a base dish.
        trend: optional (food tag, negative trend). Inputs are fresh snapshots.
        """
        if type(order.balance) is not int or order.balance < 0:
            raise ValueError("需要这一轮开始时的实际余额")
        if order.guest not in self.guests:
            raise ValueError("没有这个稀客的资料，不猜测喜好")
        g = self.guests[order.guest]
        likes, hates, wine = map(set,(g["positiveTags"],g["negativeTags"],g["beverageTags"]))
        relevant = likes | hates | {order.food_tag}
        if trend:
            relevant.add(trend[0])
        relevant |= {a for a,b in COVERS if b in relevant}
        unlocked, ingredients, drinks = map(set,(unlocked,ingredients,drinks))
        def affordable(price):
            return 20*price <= 23*order.balance
        def tags(raw, count):
            t = set(raw)
            if count >= 5:
                t.add(-1)
            for a,b in COVERS:
                if a in t:
                    t.discard(b)
            if trend and trend[0] in t:
                t.add(-21 if trend[1] else -20)
            return t
        def base(f):
            t = set(f["positiveTags"])
            if f["price"] < 20:
                t.add(-2)
            if f["price"] > 60:
                t.add(-3)
            return t
        bev = []
        for i in drinks & self.drinks.keys():
            d = self.drinks[i]
            if order.drink_tag in d["tags"]:
                bev.append((d["price"], i, len(wine.intersection(d["tags"]))))
        bev.sort()
        def pink(mode,f,t,recipe=None,extras=()):
            if order.food_tag not in t:
                return None
            fs = len(likes & t)-len(hates & t)
            for price,i,ds in bev:
                total = f["price"]+price
                if not affordable(total):
                    break
                if fs+ds >= 4:
                    return Meal(mode,f["id"],i,recipe,extras,total,fs+ds,False)
            return None
        options = []
        for fid, variants in ready.items():
            if fid not in self.foods or fid < 0:
                continue
            f = self.foods[fid]
            for index,v in enumerate(variants):
                t = tags(base(f),len(f["recipes"][0]["ingredients"])) if v is None else tags(v,0)
                m = pink("stock",f,t)
                if m:
                    from dataclasses import replace
                    options.append(replace(m,variant=index))
        if options:
            return min(options,key=lambda m:(m.price,m.food,m.drink))

        def variants(f,r):
            # At equal depth, the same relevant tag union has identical futures.
            # Check forbidden tags BEFORE projection. Repeats can fill the fifth slot.
            unique = {}
            for i in sorted(ingredients & self.ingredients.keys()):
                t = set(self.ingredients[i]["tags"])
                if not t.intersection(f["negativeTags"]):
                    unique.setdefault(frozenset(t & relevant),i)
            depth0 = len(r["ingredients"])
            states = {frozenset(base(f) & relevant): ()}
            for depth in range(6-depth0):
                for t,extra in states.items():
                    yield tags(t,depth0+depth),extra
                if depth < 5-depth0:
                    new = {}
                    for t,extra in states.items():
                        for add,i in unique.items():
                            new.setdefault(t|add,extra+(i,))
                    states = new
        def possible(r):
            return r["id"] in unlocked and ingredients.issuperset(r["ingredients"])
        for f in sorted(self.foods.values(),key=lambda f:(f["price"],f["id"])):
            if f["id"] < 0 or not bev or not affordable(f["price"]+bev[0][0]):
                continue
            for r in f["recipes"]:
                if possible(r):
                    for t,extra in variants(f,r):
                        m = pink("cook",f,t,r["id"],extra)
                        if m:
                            return m
        # Sole budget exception: never use this branch to buy an expensive alternative.
        f,d = self.foods[7],self.drinks[0]
        if d["id"] not in drinks:
            raise ValueError("保底缺少绿茶")
        best = None
        for r in f["recipes"]:
            if possible(r):
                for t,extra in variants(f,r):
                    if not extra:
                        continue
                    score = len(t & likes)-len(t & hates)+len(wine.intersection(d["tags"]))
                    rank = (order.food_tag in t,score,-len(extra))
                    if best is None or rank > best[0]:
                        price = f["price"]+d["price"]
                        best = rank,Meal("fallback",7,0,r["id"],extra,price,score,not affordable(price))
        if best:
            return best[1]
        raise ValueError("无法制作加料饭团，请人工处理")
