using System;
using System.Collections.Generic;
using System.Linq;

namespace Mystia.Service;

internal static class RicePreview {
    internal static int Score(int[] ft,int[] dt,MenuInput x,bool sparrow=false){
        bool food=ft.Contains(x.FoodTag),drink=dt.Contains(x.DrinkTag);
        if(!sparrow&&(!food||!drink))return int.MinValue;
        return (food?1:0)+(drink?1:0)+ft.Where(i=>i!=x.FoodTag).Intersect(x.Likes).Count()
            -ft.Where(i=>i!=x.FoodTag).Intersect(x.Hates).Count()
            +dt.Where(i=>i!=x.DrinkTag).Intersect(x.Wine).Count()
            -dt.Where(i=>i!=x.DrinkTag).Intersect(x.WineHates).Count();
    }
    internal static IEnumerable<int[]> Options(MenuInput x,RecipeRow r){
        var baseUse=r.Base.GroupBy(i=>i).ToDictionary(g=>g.Key,g=>g.Count());
        if(baseUse.Any(p=>!x.Ingredients.Any(i=>i.Id==p.Key&&i.Count>=p.Value)))yield break;
        var items=x.Ingredients.Where(i=>i.Count>baseUse.GetValueOrDefault(i.Id)&&!i.Tags.Intersect(r.Ban).Any())
            .OrderByDescending(i=>i.Tags.Contains(x.FoodTag)).ThenByDescending(i=>i.Tags.Intersect(x.Likes.Except(r.Tags)).Count()-i.Tags.Intersect(x.Hates).Count())
            .ThenBy(i=>i.Id).ToArray();
        yield return Array.Empty<int>();
        if(r.Base.Length>=5)yield break;
        foreach(var i in items)yield return new[]{i.Id};
        var seen=new HashSet<string>();
        IEnumerable<int[]> Build(int start,int slots,int width,int[] path){
            if(slots==0){if(seen.Add(string.Join(",",path)))yield return path;yield break;}
            for(int j=start;j<width;j++){
                var i=items[j];
                if(path.Count(v=>v==i.Id)+baseUse.GetValueOrDefault(i.Id)>=i.Count)continue;
                foreach(var next in Build(j,slots-1,width,path.Append(i.Id).ToArray()))yield return next;
            }
        }
        foreach(var width in new[]{4,8,items.Length}.Distinct())
            for(int n=2;n<=5-r.Base.Length;n++)
                foreach(var a in Build(0,n,Math.Min(width,items.Length),Array.Empty<int>()))yield return a;
    }
}
