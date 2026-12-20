import argparse
from cache import load
from planner import Order, Planner
from scheduler import Service


def main():
    p=argparse.ArgumentParser(description="稀客调度器：只读网站快照，不连接游戏")
    p.add_argument("--guest",default="莉格露")
    p.add_argument("--food-tag",default="肉")
    p.add_argument("--drink-tag",default="低酒精")
    p.add_argument("--balance",type=int,default=100)
    p.add_argument("--no-stock",action="store_true",help="模拟没有现成料理，检验现做路线")
    args=p.parse_args()
    c=load()
    def lookup(items,value):
        try:
            return next(i for i,name in items if name==value)
        except StopIteration:
            p.error("未知名称："+value)
    a=Planner(c)
    guest=lookup(((i,r["name"]) for i,r in a.guests.items()),args.guest)
    ft=lookup(((int(i),v) for i,v in c["foodTags"].items()),args.food_tag)
    bt=lookup(((int(i),v) for i,v in c["drinkTags"].items()),args.drink_tag)
    meal=a.plan(Order(guest,ft,bt,args.balance),
                ready={} if args.no_stock else {i:[None] for i in a.foods},
                drinks=a.drinks,ingredients=a.ingredients,
                unlocked={r["id"] for f in a.foods.values() for r in f["recipes"]})
    print("离线模拟 |",args.guest,args.food_tag,args.drink_tag,"余额",args.balance)
    print({"stock":"现货预计粉评","cook":"现做预计粉评","fallback":"保底"}[meal.mode],
          a.foods[meal.food]["name"],"+",a.drinks[meal.drink]["name"],
          "加料：",",".join(a.ingredients[i]["name"] for i in meal.extras) or "无",
          "合计",meal.price,"円；预算豁免：",meal.over_budget)
    s=Service()
    context=dict(offline=True,normal_business=True)
    s.start(**context)
    s.order("模拟到店-1",1,meal)
    cooking=None
    while True:
        event=s.next(**context)
        if event is None:
            if cooking:
                s.cooked(cooking)
                cooking=None
                continue
            break
        print("模拟动作：",{"cook":"移动到厨具并开火","serve_food":"上菜","serve_drink":"上酒水"}[event.kind])
        s.ack(event,True)
        if event.kind=="cook":
            cooking=event


if __name__=="__main__":
    main()
