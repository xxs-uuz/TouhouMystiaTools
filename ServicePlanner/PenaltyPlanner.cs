using System;
using System.Linq;

namespace Mystia.Service;

internal static class PenaltyPlanner {
    internal static Answer Solve(MenuInput x){
        Answer best=null;int lowest=1;
        void Try(Item f,int variant,int? recipe,int[] extra){
            foreach(var d in x.Drinks){
                long price=(long)f.Price+d.Price;
                int score=RevenuePlanner.TastingRank(x,f.Tags.ToHashSet(),d.Tags).Item2;
                if(score>0||price>x.Balance||score>lowest||
                    best!=null&&score==lowest&&price>=best.quote||
                    x.Rejected.Contains(RevenuePlanner.Key(f.Id,d.Id,variant,recipe,extra)))continue;
                lowest=score;best=new(){food=f.Id,drink=d.Id,variant=variant,recipe=recipe,extras=extra,
                    mode=recipe.HasValue?"cook":"stock",quote=price};
            }
        }
        foreach(var (f,v) in x.Ready)Try(f,v,null,Array.Empty<int>());
        if(best!=null)return best;
        foreach(var (f,r,e) in x.DarkPreviews)Try(f,0,r,e);
        foreach(var r in x.Recipes){
            var need=r.Base.GroupBy(id=>id).ToDictionary(g=>g.Key,g=>g.Count());
            if(need.Any(k=>!x.Ingredients.Any(i=>i.Id==k.Key&&i.Count>=k.Value)))continue;
            Try(new(r.Food,r.Price,r.Tags),0,r.Id,Array.Empty<int>());
            if(r.Base.Length>=5)continue;
            foreach(var i in x.Ingredients.Where(i=>i.Count>(need.TryGetValue(i.Id,out var n)?n:0)&&
                i.Tags.Intersect(x.Hates).Any()&&!i.Tags.Intersect(r.Ban).Any()))
                Try(new(r.Food,r.Price,r.Tags.Union(i.Tags).ToArray()),0,r.Id,new[]{i.Id});
        }
        return best??new(){error="没有预算内预计黑评现货或可用厨具方案，稍后重查"};
    }
}
