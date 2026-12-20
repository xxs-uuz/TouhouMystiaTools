using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace Mystia.Service;
internal static class RevenueChecks {
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
    static MenuInput Example(int balance){
        var x=new MenuInput{Balance=balance,InitialBudget=balance,FoodTag=1,DrinkTag=2,Likes=new[]{1,3,4},Hates=Array.Empty<int>(),Wine=new[]{2}};
        x.Ready.Add((new(10,60,x.Likes),0));x.Ready.Add((new(11,750,x.Likes),0));
        x.Drinks.Add(new(20,5,x.Wine));x.Drinks.Add(new(21,400,x.Wine));return x;
    }
    static int[] Ints(JsonElement e,string k)=>e.GetProperty(k).EnumerateArray().Select(t=>t.GetInt32()).ToArray();
    static void Main(string[] args){
        var punish=Example(100);punish.Hates=new[]{99};
        Check(PenaltyPlanner.Solve(punish).error!=null,"penalty never serves normal positive meal");
        punish.Ready.Add((new(31,6,new[]{99}),0));punish.Drinks.Add(new(30,1,Array.Empty<int>()));
        var bad=PenaltyPlanner.Solve(punish);
        Check(bad.food==31&&bad.drink==30&&bad.mode=="stock","penalty prefers negative stock without a cooker");
        punish.Balance=6;Check(PenaltyPlanner.Solve(punish).error!=null,"penalty observes full meal budget");
        punish.Balance=100;punish.Ready.Clear();punish.Recipes.Add(new(41,42,new[]{5},12,new[]{3},Array.Empty<int>()));
        punish.Ingredients.Add(new(5,0,new[]{99},2));
        bad=PenaltyPlanner.Solve(punish);
        Check(bad.mode=="cook"&&bad.extras.SequenceEqual(new[]{5}),"penalty can cook with disliked ingredient");
        punish.Recipes.Clear();Check(PenaltyPlanner.Solve(punish).error!=null,"no eligible cooker means wait, not a positive fallback");
        var lease=new ThrowLease();int starts=0,stops=0;Action ended=null;
        Action StartThrow(Action callback){starts++;ended=callback;return ()=>{stops++;callback();};}
        lease.Refresh(true,false,StartThrow);lease.Enable();lease.Refresh(true,true,StartThrow);lease.Stop();
        Check(starts==0&&stops==0,"disabled switch leaves natural throw buff untouched");
        lease.Enable();lease.Refresh(true,false,StartThrow);var stale=ended;
        lease.Enable();lease.Refresh(true,false,StartThrow);Check(starts==1,"no duplicate throw lease");
        ended();lease.Refresh(true,false,StartThrow);stale();lease.Refresh(true,false,StartThrow);
        Check(starts==2,"throw renews at expiry and ignores stale callbacks");
        lease.Refresh(false,false,StartThrow);lease.Stop();
        Check(!lease.Enabled&&stops==1,"end of shift releases only owned throw lease once");
        foreach(int stock in new[]{-1,0,30})
            Check(ServiceTuning.OrdinaryDrink(0,stock)==ServiceTuning.DrinkSource.DefaultTea,"ordinary default tea never needs a stock debit: "+stock);
        Check(ServiceTuning.OrdinaryDrink(20,1)==ServiceTuning.DrinkSource.Stock,"off-menu finite drink uses existing stock");
        Check(ServiceTuning.OrdinaryDrink(20,0)==ServiceTuning.DrinkSource.None,"do not substitute or create sold-out drinks");
        var wait=Example(1000);wait.Likes=new[]{3};wait.Wine=new[]{8};wait.Ready.Clear();wait.Drinks.Clear();
        wait.Ready.Add((new(60,20,new[]{1,3}),0));wait.Drinks.Add(new(42,5,new[]{2,8}));
        wait.Recipes.Add(new(61,99,Array.Empty<int>(),80,new[]{1,3},Array.Empty<int>()));
        Check(RevenuePlanner.Solve(wait).food==61,"unfinished bond selects higher pink price under per-round target");
        wait.PreferReady=true;Check(RevenuePlanner.Solve(wait).food==60,"waiting guest chooses affordable pink stock before more expensive cooking");
        wait.WineHates=new[]{8};Check(RevenuePlanner.Solve(wait).error!=null,"normal planning counts negative wine preference");
        wait.WineHates=Array.Empty<int>();wait.ObservedCook[RevenuePlanner.CookKey(99,Array.Empty<int>())]=new(61,80,new[]{3});
        wait.PreferReady=false;Check(RevenuePlanner.Solve(wait).food==60,"actual preview missing request eliminates optimistic recipe");
        wait.Balance=24;Check(RevenuePlanner.Solve(wait).error!=null,"urgent order cannot bypass budget");
        var task=Example(1000);task.TastingFood=-1;
        Check(RevenuePlanner.Solve(task).error!=null,"missing tasting dish never substituted by normal pink dish");
        task.Ready.Add((new(-1,1,new[]{99}),0));task.Drinks.Add(new(51,3,new[]{2,8}));task.Wine=new[]{2,8};
        var bestTask=RevenuePlanner.Solve(task);
        Check(bestTask.food==-1&&bestTask.drink==51&&!bestTask.tastingRank.pink,"dark matter served with highest matching wine even when pink impossible");
        task.Ready.Add((new(-1,1,new[]{1,3}),1));bestTask=RevenuePlanner.Solve(task);
        Check(bestTask.tastingRank.pink&&bestTask.variant==1,"pink tasting variant wins before price");
        task.Balance=1;Check(RevenuePlanner.Solve(task).error!=null,"tasting cannot exceed remaining budget");
        task.Balance=1000;task.Ready.Clear();task.DarkPreviews.Add((new(-1,1,new[]{99}),35,new[]{11}));
        Check(RevenuePlanner.Solve(task).recipe==35,"verified forbidden-ingredient cooking can supply dark matter");
        task.TastingFood=77;task.Recipes.Add(new(77,61,new[]{10},6,new[]{1},Array.Empty<int>()));
        task.Ingredients.Add(new(10,0,Array.Empty<int>()));task.Ingredients.Add(new(11,0,new[]{3}));
        bestTask=RevenuePlanner.Solve(task);Check(bestTask.recipe==61&&bestTask.tastingRank.pink&&bestTask.extras.Contains(11),"required recipe may gain pink through extra ingredients");
        var rice=Example(1000);rice.RiceOnly=true;
        rice.Ready.Add((new(7,6,new[]{1}),0));
        rice.Recipes.Add(new(7,35,new[]{10},6,new[]{1},Array.Empty<int>()));
        rice.Ingredients.Add(new(10,0,Array.Empty<int>(),1));rice.Ingredients.Add(new(11,0,new[]{3,4},1));
        var cooked=RevenuePlanner.Solve(rice);
        Check(cooked.food==7&&cooked.mode=="cook"&&cooked.extras.Contains(11),"rice night cooks qualifying rice instead of a better non-rice dish");
        rice.Ready.Add((new(7,6,new[]{1,3,4}),1));
        var stocked=RevenuePlanner.Solve(rice);Check(stocked.mode=="stock"&&stocked.variant==1&&stocked.drink==20,"rice night prefers qualifying stock and economical wine");
        rice.Balance=10;Check(RevenuePlanner.Solve(rice).error!=null,"rice night respects combined budget");
        rice.Balance=1000;rice.FoodTag=99;rice.Drinks.Add(new(0,1,new[]{2}));
        Check(RevenuePlanner.Solve(rice).error!=null,"rice night never substitutes low-rating fallback");
        var requested=Example(100);requested.RiceOnly=true;
        requested.FoodTag=90;requested.DrinkTag=91;requested.Likes=new[]{1};requested.Wine=new[]{2};
        requested.Ready.Clear();requested.Ready.Add((new(7,6,new[]{90,1}),0));
        requested.Drinks.Clear();requested.Drinks.Add(new(50,4,new[]{91,2}));
        Check(RevenuePlanner.Solve(requested).food==7&&RicePreview.Score(new[]{90,1},new[]{91,2},requested)==4,"both requests score even outside extra preferences");
        requested.WineHates=new[]{2};Check(RevenuePlanner.Solve(requested).error!=null&&RicePreview.Score(new[]{90,1},new[]{91,2},requested)==3,"drink dislike blocks false pink");
        var bird=Example(30);bird.Likes=new[]{3,4,5};bird.Wine=new[]{7};
        Check(RicePreview.Score(new[]{3,4,5},new[]{7},bird)<4&&RicePreview.Score(new[]{3,4,5},new[]{7},bird,true)==4,
            "only sparrow exception can qualify when both order tags miss");
        bird.Hates=new[]{5};Check(RicePreview.Score(new[]{3,4,5},new[]{7},bird,true)==3,"sparrow does not award free points or cancel dislikes");
        requested.Ingredients.AddRange(new[]{new Item(1,0,new[]{90},1),new Item(2,0,new[]{90},1),new Item(10,0,Array.Empty<int>(),1)});
        var alternatives=RicePreview.Options(requested,new(7,35,new[]{10},6,Array.Empty<int>(),Array.Empty<int>())).ToArray();
        Check(alternatives.Any(p=>p.SequenceEqual(new[]{2}))&&alternatives.Any(p=>p.SequenceEqual(new[]{1,2}))&&alternatives.All(p=>!p.Contains(10)&&p.Distinct().Count()==p.Length),"actual previews keep different ingredient IDs with identical theoretical tags and respect stock");
        var queue=new QueuePolicy();
        var idle=new QueuePolicy.Slot(1,(IntPtr)11,IntPtr.Zero,false,true);
        var normal=new QueuePolicy.Slot(2,(IntPtr)22,(IntPtr)101,false,false);
        var rare=new QueuePolicy.Slot(3,(IntPtr)33,(IntPtr)102,true,false);
        Check(queue.Scan(new(){idle,normal},0).SequenceEqual(new[]{normal}),"idle story guest never blocks sole normal order");
        Check(queue.Scan(new(){rare,idle,normal},9).SequenceEqual(new[]{rare,normal}),"rare priority before timeout");
        Check(queue.Scan(new(){rare,idle,normal},10).SequenceEqual(new[]{normal,rare}),"at ten seconds mixed queue uses first observation");
        Check(queue.Scan(new(){rare,idle,normal},10,new(){rare.Order}).First()==rare,"tasting takes precedence even in FIFO");
        Check(queue.Scan(new(){rare,idle,normal},10,null,rare).First()==rare,"finish current walk instead of switching tables on next scan");
        Check(queue.Scan(new(){rare,idle,normal},10,new(){rare.Order},normal).First()==rare,"tasting can preempt short walk commitment");
        var repeat=normal with {Order=(IntPtr)103};
        Check(queue.Scan(new(){repeat,rare,idle},11).SequenceEqual(new[]{rare,repeat}),"repeat order starts at back");
        Check(!queue.Scan(new(){idle with {Guest=(IntPtr)44},repeat,rare},12).Contains(idle)&&!queue.Fifo,"new visit resets idle timeout");
        queue.Clear();Check(!queue.Fifo&&queue.Scan(new(){idle},30).Length==0,"new shift ignores silent seat");
        Check(ServiceTuning.CookSeconds(10,true,0)==4,"quick cook: ten seconds to four");
        Check(ServiceTuning.CookSeconds(4,true,1)==4&&ServiceTuning.CookSeconds(10,false,0)==10,"no repeat scaling or change when disabled");
        Check(ServiceTuning.CrossTrack(-0.1f)==0&&ServiceTuning.CrossTrack(0.1f)==0,"no centering jitter within deadband");
        Check(ServiceTuning.CrossTrack(-0.45f)<0&&ServiceTuning.CrossTrack(0.9f)<=0.55f,"bounded transverse correction");
        var x=Example(199);x.Ready.Add((new(13,110,x.Likes),0));
        Check(RevenuePlanner.Solve(x).food==10,"initial 199 remains economical");
        x.InitialBudget=3000;x.Balance=100;
        Check(RevenuePlanner.Solve(x).food==10,"large wallet switches on a low balance repeat order");
        x.Balance=200;Check(RevenuePlanner.Solve(x).food==10,"exactly 200 is steady");
        x.Balance=201;Check(RevenuePlanner.Solve(x).food==10,"crossing 200 never triggers a first-round splurge");
        x.Balance=280;var upgrade=RevenuePlanner.Solve(x);
        Check(upgrade.food==13&&upgrade.quote==115&&upgrade.reserve==149,"select upper pink price within empirical round target");
        x.Rejected.Add(RevenuePlanner.Key(13,20,0,null,Array.Empty<int>()));
        Check(RevenuePlanner.Solve(x).food==10,"rejected combination selects alternative");
        x.Rejected.Clear();
        var low=Example(200);low.Ready.Clear();low.Ready.Add((new(16,215,low.Likes),0));
        Check(RevenuePlanner.Solve(low).error!=null,"reject pink above actual balance");
        low.Recipes.Add(new(17,55,Array.Empty<int>(),70,low.Likes,Array.Empty<int>()));
        Check(RevenuePlanner.Solve(low).food==17,"affordable cooked pink beats overpriced stock");
        x.Balance=1150;var a=RevenuePlanner.Solve(x);
        Check(a.food==13&&a.drink==21&&a.reserve==609,"budget divided by expected orders instead of minimum-price formula");
        x.BondLevel=5;Check(RevenuePlanner.Solve(x).quote==1150,"full bond returns to revenue-first high-budget policy");
        x.Balance=200;Check(RevenuePlanner.Solve(x).quote==65,"full bond low balance remains economical");
        x.InitialBudget=199;x.Balance=300;Check(RevenuePlanner.Solve(x).quote==65,"full bond low initial budget remains economical");
        x.BondLevel=4;x.InitialBudget=3000;
        x.Balance=115;Check(RevenuePlanner.Solve(x).quote==65,"single modeled round still leaves money for a cheaper future request");
        x.Recipes.Add(new(18,30,Array.Empty<int>(),15,x.Likes,Array.Empty<int>()));x.Balance=10000;
        x.PreferReady=true;
        Check(RevenuePlanner.Solve(x).food==11,"urgent guest can take affordable stock under new target");
        x.Ready.Add((new(18,15,x.Likes),1));Check(RevenuePlanner.Solve(x).mode=="stock","ready-first remains available");
        x.Balance=0;x.Ready.Add((new(90,0,x.Likes),0));x.Drinks.Add(new(91,0,x.Wine));
        Check(RevenuePlanner.Solve(x).quote==0&&RevenuePlanner.Solve(x).food==90,"free pink meal at zero balance");
        x.Ready.RemoveAll(p=>p.food.Id==90);x.Drinks.RemoveAll(p=>p.Id==91);
        x.Recipes.Add(new(7,35,new[]{1},6,new[]{2},Array.Empty<int>()));
        x.Ingredients.Add(new(1,0,new[]{1},10));x.Drinks.Add(new(0,1,new[]{6}));x.Balance=0;
        Check(RevenuePlanner.Solve(x).error!=null,"zero wallet blocks fallback");
        x.Balance=6;Check(RevenuePlanner.Solve(x).error!=null,"six yen blocks seven yen fallback");
        x.Balance=7;a=RevenuePlanner.Solve(x);Check(a.mode=="fallback"&&a.food==7&&a.drink==0&&a.extras.Length>0,"exact fallback price allowed");
        using var z=ZipFile.OpenRead(args[0]);using var s=z.GetEntry("catalog.json").Open();
        using var doc=JsonDocument.Parse(s);var c=doc.RootElement;var g=c.GetProperty("guests")[0];
        x=new MenuInput{Balance=10000,InitialBudget=10000,FoodTag=0,DrinkTag=0,Likes=Ints(g,"positiveTags"),Hates=Ints(g,"negativeTags"),Wine=Ints(g,"beverageTags")};
        var region=c.GetProperty("normal").EnumerateArray().Where(v=>v.TryGetProperty("maps",out var maps)&&maps.EnumerateArray().Any(m=>m.GetString()=="BeastForest")).ToArray();
        Check(region.Length>1&&region.Length<47,"regional cache filters guests");
        var choices=new[]{new Choice(35,7,6,new[]{1}),new Choice(71,7,5,new[]{1}),new Choice(72,9,10,new[]{3}),new Choice(73,10,11,new[]{1,2})};
        var picks=MenuCoverage.Pick(choices,new[]{new[]{1,2},new[]{3}},new[]{choices[0]},2);
        Check(picks.SequenceEqual(new[]{35,72}),"preserve locked recipe; cover unserved group; skip duplicate food");
        var level=MenuCoverage.Estimate(new[]{new MenuCoverage.Wallet(20,40,9),new MenuCoverage.Wallet(80,100,1)});
        Check(Math.Abs(level.Mean-36)<.001&&Math.Abs(level.Median-(20+10/.9))<.001,"weighted mean and mixture median");
        var dishes=c.GetProperty("foods").EnumerateArray().Where(v=>v.GetProperty("id").GetInt32()>=0)
            .Select(v=>new Choice(v.GetProperty("id").GetInt32(),v.GetProperty("id").GetInt32(),v.GetProperty("price").GetInt32(),Ints(v,"positiveTags"))).ToArray();
        var wines=c.GetProperty("drinks").EnumerateArray().Where(v=>v.GetProperty("id").GetInt32()>=0)
            .Select(v=>new Choice(v.GetProperty("id").GetInt32(),v.GetProperty("id").GetInt32(),v.GetProperty("price").GetInt32(),Ints(v,"tags"))).ToArray();
        var foodPrefs=region.Select(v=>Ints(v,"positiveTags")).ToArray();var winePrefs=region.Select(v=>Ints(v,"beverageTags")).ToArray();
        var (ff,dd)=MenuCoverage.Regional(dishes,wines,foodPrefs,winePrefs,Array.Empty<Choice>(),6,6,level);
        var prices=(from f in dishes where ff.Contains(f.Id) from d in wines where dd.Contains(d.Id) select f.Price+d.Price).ToArray();
        Check(ff.Length>1&&dd.Length>1&&prices.Min()<=20&&prices.Max()<=level.Target,"BeastForest tags, modeled low wallets: all combinations affordable at target and one at floor");
        Console.WriteLine($"BeastForest synthetic wallets: target={level.Target:F1}, combos={prices.Min()}..{prices.Max()}, mean={prices.Average():F1}");
        var rich=MenuCoverage.Regional(dishes,wines,foodPrefs,winePrefs,Array.Empty<Choice>(),6,6,new(240,240,80));
        Check(dishes.Where(v=>rich.Foods.Contains(v.Id)).Average(v=>v.Price)+wines.Where(v=>rich.Drinks.Contains(v.Id)).Average(v=>v.Price)>prices.Average()*2,"menu rises with local purchasing power");
        var forced=new Choice(9876,9876,999,new[]{1});
        var mix=MenuCoverage.Regional(dishes,wines,foodPrefs,winePrefs,new[]{forced},3,3,level);
        Check(mix.Foods.Contains(forced.Id)&&mix.Foods.Length>1,"locked expensive dish kept alongside affordable choices");
        Check(MenuCoverage.Regional(new[]{forced},wines,foodPrefs,winePrefs,Array.Empty<Choice>(),2,2,level).Foods.Length==0,"no affordable stock leaves menu untouched");
        foreach(var f in c.GetProperty("foods").EnumerateArray()){
            int id=f.GetProperty("id").GetInt32(),v=f.GetProperty("price").GetInt32();if(id<0)continue;
            var tags=Ints(f,"positiveTags");x.Ready.Add((new(id,v,tags),0));
            foreach(var r in f.GetProperty("recipes").EnumerateArray())x.Recipes.Add(new(id,r.GetProperty("id").GetInt32(),Ints(r,"ingredients"),v,tags,Ints(f,"negativeTags")));
        }
        foreach(var d in c.GetProperty("drinks").EnumerateArray())x.Drinks.Add(new(d.GetProperty("id").GetInt32(),d.GetProperty("price").GetInt32(),Ints(d,"tags")));
        foreach(var i in c.GetProperty("ingredients").EnumerateArray())x.Ingredients.Add(new(i.GetProperty("id").GetInt32(),0,Ints(i,"tags"),300));
        foreach(var b in new[]{100,10000}){
            x.Balance=b;RevenuePlanner.Solve(x);
            var timings=new double[7];long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<7;i++){var watch=Stopwatch.StartNew();a=RevenuePlanner.Solve(x);timings[i]=watch.Elapsed.TotalMilliseconds;}
            long bytes=(GC.GetAllocatedBytesForCurrentThread()-start)/7;
            Check(a.mode=="stock"||a.mode=="cook","catalog wallet="+b);
            Console.WriteLine($"solver-only median={timings.OrderBy(v=>v).ElementAt(3):F2}ms allocated={bytes} bytes/call");
        }
    }
}
