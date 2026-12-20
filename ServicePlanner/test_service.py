import unittest
from cache import load
from planner import Meal, Order, Planner
from scheduler import Service


class Planning(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.p=Planner(load())
        cls.stock={i:[None] for i in cls.p.foods}
        cls.recipes={r["id"] for f in cls.p.foods.values() for r in f["recipes"]}

    def run_order(self,b,ready=None,**kw):
        env=dict(ready=self.stock if ready is None else ready,drinks=self.p.drinks,
                 unlocked=self.recipes,ingredients=self.p.ingredients)
        return self.p.plan(Order(0,0,0,b),**(env|kw))

    def test_stock_before_cheaper_cooking(self):
        stock,cook=self.run_order(100),self.run_order(100,{})
        self.assertEqual((stock.mode,cook.mode),("stock","cook"))
        self.assertGreater(stock.price,cook.price)

    def test_budget_exception_only_fallback(self):
        for b in (0,1,6,7):
            m=self.run_order(b)
            self.assertEqual((m.food,m.drink,m.price,m.mode),(7,0,7,"fallback"))
            self.assertTrue(m.extras)
            self.assertEqual(m.over_budget,b<7)

    def test_exact_115_percent(self):
        # Fixed constructed item prices, real matching guest/tag definitions.
        p=Planner(load())
        p.foods[7]=dict(p.foods[7],price=103)
        env=dict(ready={7:[{0,17,18}]},drinks=[0,1],ingredients=p.ingredients,unlocked=[35])
        self.assertEqual(p.plan(Order(0,0,0,100),**env).price,115)
        p.foods[7]["price"]=104
        self.assertEqual(p.plan(Order(0,0,0,100),**env).mode,"fallback")

    def test_missing_inputs_not_zero(self):
        with self.assertRaises(ValueError):
            self.run_order(None)
        with self.assertRaises(ValueError):
            self.run_order(0,drinks=[])


class Dispatch(unittest.TestCase):
    ctx=dict(offline=True,normal_business=True)
    cook=Meal("cook",7,0,35,(1,),7,4,False)
    stock=Meal("stock",8,1,None,(),26,4,False)

    def setUp(self):
        self.s=Service()
        self.s.start(**self.ctx)

    def take(self,visit,kind):
        a=self.s.next(**self.ctx)
        self.assertEqual((a.visit,a.kind),(visit,kind))
        self.assertIsNone(self.s.next(**self.ctx))
        self.assertTrue(self.s.ack(a,True))
        return a

    def test_cook_other_table_then_resume(self):
        s=self.s
        self.assertFalse(s.order("普客",1,self.stock,rare=False))
        s.order("A",1,self.cook)
        s.order("B",1,self.stock)
        pan=self.take("A","cook")
        self.take("A","serve_drink")
        self.take("B","serve_food")
        s.cooked(pan)
        self.take("A","serve_food")
        self.take("B","serve_drink")
        self.assertIsNone(s.next(**self.ctx))

    def test_reorder_leave_and_partner(self):
        s=self.s
        s.order("A",1,self.cook)
        pan=self.take("A","cook")
        s.order("A",2,self.stock)
        self.assertFalse(s.cooked(pan))
        self.assertFalse(s.order("A",1,self.cook))
        old=s.next(**self.ctx)
        s.served("A",2,"food")
        self.assertFalse(s.ack(old,True))
        self.take("A","serve_drink")
        s.leave("A")
        self.assertFalse(s.order("A",3,self.stock))
        self.assertTrue(s.order("new visit",1,self.stock))

    def test_context_and_failed_actions(self):
        s=self.s
        s.order("A",1,self.stock)
        a=s.next(**self.ctx)
        s.ack(a,False)
        b=s.next(**self.ctx)
        self.assertNotEqual(a.token,b.token)
        self.assertIsNone(s.next(offline=False,normal_business=True))
        self.assertFalse(s.ack(b,True))
        self.assertFalse(s.start(offline=True,normal_business=False))


if __name__=="__main__":
    unittest.main()
