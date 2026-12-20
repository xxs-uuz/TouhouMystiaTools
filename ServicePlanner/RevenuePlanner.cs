using System;
using System.Collections.Generic;
using System.Linq;

namespace Mystia.Service;

internal sealed class Answer {
    public string mode,error;
    public int food,drink,variant;
    public long quote,reserve;
    public (bool pink,int score,int requests) tastingRank;
    public int? recipe;
    public int[] extras=Array.Empty<int>();
}
internal sealed record Item(int Id,int Price,int[] Tags,int Count=1);
internal sealed record RecipeRow(int Food,int Id,int[] Base,int Price,int[] Tags,int[] Ban);
internal sealed class MenuInput {
    internal bool RiceOnly;
    internal bool PreferReady;
    internal Dictionary<string,Item> ObservedCook=new();
    internal int? TastingFood;
    internal List<(Item food,int recipe,int[] extras)> DarkPreviews=new();
    internal int Balance,InitialBudget,FoodTag,DrinkTag;
    internal int BondLevel,Round=1;
    internal HashSet<string> Rejected=new();
    internal int[] Likes,Hates,Wine;
    internal int[] WineHates=Array.Empty<int>();
    internal List<(Item food,int variant)> Ready=new();
    internal List<Item> Drinks=new(),Ingredients=new();
    internal List<RecipeRow> Recipes=new();
}
internal static class RevenuePlanner {
    internal const int RiceBall=7;
    // 本机采样：同一到店中，最多观察到 1..7 轮的次数；尾部样本少，向两轮平滑。
    static readonly int[] visits={45,19,15,3,5,4,1};
    internal static double ExpectedRemaining(int round){
        int count=4,orders=8;
        for(int n=Math.Max(1,round);n<=visits.Length;n++){count+=visits[n-1];orders+=(n-round+1)*visits[n-1];}
        return (double)orders/count;
    }
    internal static string Key(int food,int drink,int variant,int? recipe,int[] extras)=>
        $"{food}:{drink}:{variant}:{recipe}:{string.Join(",",extras)}";
    internal static string CookKey(int recipe,int[] extras)=>$"{recipe}:{string.Join(",",extras)}";
    static readonly (int,int)[] covers={(-3,-2),(-1,28),(0,2),(6,7),(9,8),(22,21)};
    static (bool,int,int) RankParts(int requests,int extra){
        int score=requests+extra;
        return (requests==2&&score>=4,score,requests);
    }
    static int WineExtra(MenuInput x,int[] dt)=>dt.Where(i=>i!=x.DrinkTag).Intersect(x.Wine).Count()-dt.Where(i=>i!=x.DrinkTag).Intersect(x.WineHates).Count();
    static int FoodExtra(MenuInput x,HashSet<int> ft)=>x.Likes.Count(i=>i!=x.FoodTag&&ft.Contains(i))-x.Hates.Count(i=>i!=x.FoodTag&&ft.Contains(i));
    internal static (bool,int,int) TastingRank(MenuInput x,HashSet<int> ft,int[] dt)=>RankParts(
        (ft.Contains(x.FoodTag)?1:0)+(dt.Contains(x.DrinkTag)?1:0),FoodExtra(x,ft)+WineExtra(x,dt));
    internal static Answer Solve(MenuInput x){
        if(x.RiceOnly||x.TastingFood.HasValue)return Search(x,x.Balance,false,x.RiceOnly);
        if(x.BondLevel>=5)return Search(x,x.Balance,x.InitialBudget>=200&&x.Balance>200,x.PreferReady);
        long limit=(long)(x.Balance/ExpectedRemaining(x.Round));
        var chosen=Search(x,limit,true,x.PreferReady);
        if(chosen.mode!="stock"&&chosen.mode!="cook")return Search(x,x.Balance,false,false);
        chosen.reserve=x.Balance-limit;
        return chosen;
    }
    static Answer Search(MenuInput x,long limit,bool rich,bool preferReady){
        bool task=x.TastingFood.HasValue;
        var taskWines=task?x.Drinks.Select(w=>(w,request:w.Tags.Contains(x.DrinkTag)?1:0,extra:WineExtra(x,w.Tags))).ToArray():null;
        var wines=x.Drinks.Where(d=>task||d.Tags.Contains(x.DrinkTag))
            .Select(d=>(d,score:1+WineExtra(x,d.Tags)))
            .OrderBy(w=>rich?-((long)w.d.Price):w.d.Price).ThenBy(w=>w.d.Id).ToArray();
        long best=-1;
        Answer ans=null;
        void Try(int id,int price,HashSet<int> tags,int variant,int? recipe,int[] extras){
            if(!task&&!x.RiceOnly&&recipe.HasValue&&x.ObservedCook.Count!=0&&
                x.ObservedCook.TryGetValue(CookKey(recipe.Value,extras),out var actual)){
                if(actual.Id!=id)return;
                tags=new(actual.Tags);price=actual.Price;
            }
            if(task){
                if(id!=x.TastingFood)return;
                int foodRequest=tags.Contains(x.FoodTag)?1:0,foodExtra=FoodExtra(x,tags);
                foreach(var (w,request,extra) in taskWines){
                    long total=(long)price+w.Price;
                    if(total>limit||x.Rejected.Count>0&&x.Rejected.Contains(Key(id,w.Id,variant,recipe,extras)))continue;
                    var rank=RankParts(foodRequest+request,foodExtra+extra);
                    if(ans!=null&&(rank.CompareTo(ans.tastingRank)<0||rank==ans.tastingRank&&total>=best))continue;
                    ans=new Answer{food=id,drink=w.Id,variant=variant,recipe=recipe,extras=extras,
                        mode=recipe.HasValue?"cook":"stock",tastingRank=rank};best=total;
                }
                return;
            }
            if(!tags.Contains(x.FoodTag))return;
            int score=1+FoodExtra(x,tags);
            foreach(var (w,ws) in wines){
                long total=(long)price+w.Price;
                if(total>limit||score+ws<4)continue;
                if(x.Rejected.Count>0&&x.Rejected.Contains(Key(id,w.Id,variant,recipe,extras)))continue;
                if(ans==null||(rich?total>best:total<best)){
                    best=total;ans=new Answer{food=id,drink=w.Id,variant=variant,recipe=recipe,quote=total,
                        mode=recipe.HasValue?"cook":"stock",extras=extras};
                }
                break;
            }
        }
        foreach(var (f,i) in x.Ready)if(!x.RiceOnly||f.Id==RiceBall)Try(f.Id,f.Price,new(f.Tags),i,null,Array.Empty<int>());
        if(task)foreach(var (f,r,e) in x.DarkPreviews)Try(f.Id,f.Price,new(f.Tags),0,r,e);
        if(preferReady&&!task&&ans!=null)return ans;
        var relevant=x.Likes.Concat(x.Hates).Append(x.FoodTag).ToHashSet();
        foreach(var (a,b) in covers)if(relevant.Contains(b))relevant.Add(a);
        var available=x.Ingredients.ToDictionary(i=>i.Id);
        Answer fallback=null;
        (bool,int,int) fallbackRank=(false,int.MinValue,int.MinValue);
        var green=x.Drinks.FirstOrDefault(w=>w.Id==0);
        foreach(var r in x.Recipes.OrderBy(r=>rich?-((long)r.Price):r.Price).ThenBy(r=>r.Id)){
            if(x.RiceOnly&&r.Food!=RiceBall)continue;
            if(task&&r.Food!=x.TastingFood)continue;
            bool safety=!task&&!x.RiceOnly&&ans==null&&r.Food==7&&green!=null&&(long)r.Price+green.Price<=limit;
            long ceiling=-1,floor=long.MaxValue;
            foreach(var w in wines){
                long total=(long)r.Price+w.d.Price;
                if(total<=limit){ceiling=Math.Max(ceiling,total);floor=Math.Min(floor,total);}
            }
            bool corrected=x.ObservedCook.Count!=0&&x.ObservedCook.Keys.Any(k=>k.StartsWith(r.Id+":",StringComparison.Ordinal));
            if(!corrected&&!safety&&(ceiling<0||(!task&&ans!=null&&(rich?ceiling<=best:floor>=best))))continue;
            var used=r.Base.GroupBy(i=>i).ToDictionary(g=>g.Key,g=>g.Count());
            if(used.Any(k=>!available.TryGetValue(k.Key,out var i)||i.Count<k.Value))continue;
            var choices=x.Ingredients.Where(i=>!i.Tags.Intersect(r.Ban).Any()&&
                i.Count>used.GetValueOrDefault(i.Id)).OrderByDescending(i=>(long)i.Count-used.GetValueOrDefault(i.Id))
                .GroupBy(i=>string.Join(",",i.Tags.Where(relevant.Contains).OrderBy(t=>t)))
                .Select(g=>g.Take(5).ToArray()).ToArray();
            var start=r.Tags.Where(relevant.Contains).ToHashSet();
            if(r.Price<20)start.Add(-2);if(r.Price>60)start.Add(-3);
            var layer=new List<(HashSet<int> tags,int[] extra)>{(start,Array.Empty<int>())};
            for(int depth=r.Base.Length;depth<=5;depth++){
                var next=new List<(HashSet<int>,int[])>();var seen=new HashSet<string>();
                foreach(var (raw,extra) in layer){
                    var t=new HashSet<int>(raw);if(depth==5)t.Add(-1);
                    foreach(var (a,b) in covers)if(t.Contains(a))t.Remove(b);
                    Try(r.Food,r.Price,t,0,r.Id,extra);
                    if(safety&&extra.Length>0){
                        var rank=(t.Contains(x.FoodTag),x.Likes.Count(t.Contains)-x.Hates.Count(t.Contains),-extra.Length);
                        if(rank.CompareTo(fallbackRank)>0&&!x.Rejected.Contains(Key(7,0,0,r.Id,extra))){fallbackRank=rank;
                            fallback=new Answer{mode="fallback",food=7,drink=0,recipe=r.Id,extras=extra};}
                    }
                    if(depth==5||(!corrected&&!task&&ans!=null&&(rich?best>=ceiling:best<=floor)))continue;
                    foreach(var group in choices){
                        var i=Array.Find(group,v=>v.Count-used.GetValueOrDefault(v.Id)>extra.Count(e=>e==v.Id));
                        if(i==null)continue;
                        var nt=new HashSet<int>(raw);nt.UnionWith(i.Tags.Where(relevant.Contains));
                        if(seen.Add(string.Join(",",nt.OrderBy(n=>n))))next.Add((nt,extra.Append(i.Id).ToArray()));
                    }
                }
                layer=next;if(layer.Count==0)break;
            }
        }
        return ans??fallback??new Answer{error=task?$"试吃任务指定料理 #{x.TastingFood}：暂无预算内可供的菜酒，稍后重试":x.RiceOnly?"没有预算内可达预计粉评的饭团和酒水，等待重试":"本轮余额内没有可交付的粉评或保底套餐"};
    }
}
