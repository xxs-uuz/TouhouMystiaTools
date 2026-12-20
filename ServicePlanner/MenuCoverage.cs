using System;
using System.Collections.Generic;
using System.Linq;

namespace Mystia.Service;

internal sealed record Choice(int Id,int Product,int Price,int[] Tags);
internal static class MenuCoverage {
    internal sealed record Wallet(double Low,double High,double Weight);
    internal sealed record Level(double Mean,double Median,double Low){
        internal double Target=>(Mean+Median)/2;
    }
    internal static Level Estimate(Wallet[] wallets){
        var w=wallets.Where(v=>double.IsFinite(v.High)&&v.High>=v.Low&&v.Low>=0&&v.Weight>0).ToArray();
        if(w.Length==0)return null;
        var weight=w.Sum(v=>v.Weight);
        double Quantile(double q){
            double lo=w.Min(v=>v.Low),hi=w.Max(v=>v.High);
            for(int i=0;i<48;i++){
                double mid=(lo+hi)/2;
                double below=w.Sum(v=>v.Weight*(v.High==v.Low?(mid>=v.Low?1:0):Math.Clamp((mid-v.Low)/(v.High-v.Low),0,1)));
                if(below>=q*weight)hi=mid;else lo=mid;
            }
            return hi;
        }
        return new(w.Sum(v=>v.Weight*(v.Low+v.High)/2)/weight,Quantile(.5),w.Min(v=>v.Low));
    }
    internal static (int[] Foods,int[] Drinks) Regional(Choice[] food,Choice[] drink,int[][] ft,int[][] dt,Choice[] keep,int fc,int dc,Level level){
        var fs=(keep.Length>=fc?keep:food.Where(v=>!keep.Any(k=>k.Product==v.Product)).Concat(keep)).Where(v=>v.Price>=0).ToArray();
        var ds=drink.Where(v=>v.Price>=0).ToArray();
        if(fc<=0||dc<=0||fs.Length==0||ds.Length==0)return (Array.Empty<int>(),Array.Empty<int>());
        // 寻找库存实际能组成的套餐，再分配菜、酒的额度，避免固定比例排除唯一可买的搭配。
        var pairs=from f in fs.Select(v=>v.Price).Distinct() from d in ds.Select(v=>v.Price).Distinct()
                  let sum=(long)f+d where sum<=level.Target+1e-7 select (f,d,sum);
        var main=pairs.OrderByDescending(p=>p.sum).ThenBy(p=>Math.Abs(p.f-.65*p.sum)).FirstOrDefault();
        if(!pairs.Any())return (Array.Empty<int>(),Array.Empty<int>());
        var cheap=pairs.Where(p=>p.f<=main.f&&p.d<=main.d)
            .OrderBy(p=>Math.Max(0,p.sum-level.Low)).ThenBy(p=>Math.Abs(p.sum-level.Low))
            .ThenBy(p=>Math.Abs(p.f-.65*p.sum)).First();
        int[] Side(Choice[] all,int[][] prefs,Choice[] fixedItems,int cap,int max,int low){
            var eligible=all.Where(v=>v.Price<=max).ToArray();
            var initial=fixedItems;
            if(cap>1&&initial.Length<cap&&!initial.Any(v=>v.Price<=low)){
                var pick=Pick(eligible.Where(v=>v.Price<=low).ToArray(),prefs,initial,initial.Length+1,low);
                if(pick.Length>initial.Length)initial=initial.Append(eligible.First(v=>v.Id==pick.Last())).ToArray();
            }
            return Pick(eligible,prefs,initial,cap,max);
        }
        return (Side(fs,ft,keep,fc,main.f,cheap.f),Side(ds,dt,Array.Empty<Choice>(),dc,main.d,cheap.d));
    }
    // A guest/tag pair counts once, even when several dishes provide that tag.
    internal static int[] Pick(Choice[] candidates,int[][] preferences,Choice[] fixedItems,int capacity,int? target=null){
        var chosen=fixedItems.ToList();
        var seen=preferences.Select(p=>new HashSet<int>()).ToArray();
        void Mark(Choice v){for(int i=0;i<seen.Length;i++)seen[i].UnionWith(preferences[i].Intersect(v.Tags));}
        foreach(var v in chosen)Mark(v);
        while(chosen.Count<capacity){
            Choice best=null;var bestRank=(int.MinValue,0,0,0,0L,0L);
            foreach(var v in candidates){
                if(chosen.Any(c=>c.Product==v.Product))continue;
                int fresh=0,gains=0,total=0;
                for(int i=0;i<seen.Length;i++){
                    var hit=preferences[i].Intersect(v.Tags).ToArray();
                    if(hit.Length>0&&seen[i].Count==0)fresh++;
                    gains+=hit.Count(t=>!seen[i].Contains(t));total+=hit.Length;
                }
                int band=target.HasValue&&v.Price>=.8*target.Value?1:0;
                var rank=(band,fresh,gains,total,target.HasValue?(long)v.Price:-(long)v.Price,-(long)v.Id);
                if(rank.CompareTo(bestRank)>0){bestRank=rank;best=v;}
            }
            if(best==null)break;
            chosen.Add(best);Mark(best);
        }
        return chosen.Select(v=>v.Id).ToArray();
    }
}
