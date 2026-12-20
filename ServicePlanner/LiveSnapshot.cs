using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using GameData.Core.Collections;
using GameData.RunTime.Common;
using GameData.RunTime.NightSceneUtility;
using NightScene.GuestManagementUtility;
using Bags = Il2CppSystem.Collections.Generic.Dictionary<int,int>;

namespace Mystia.Service;

internal sealed class LiveSnapshot {
    internal readonly Dictionary<int,List<Sellable>> variants=new();
    internal static int Count(Bags bag,int id)=>bag.ContainsKey(id)?bag[id]:0;
    internal static int[] Tags(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int> a)=>
        a==null?Array.Empty<int>():a.ToArray();
    internal static int Balance(GuestGroupController g,GuestsManager.OrderBase now){
        long total=(long)g.MaxFundCarry+g.ExtraFundByBuff;
        var it=g.AllOrdersData.ToArray();
        foreach(var o in it) if(o.Pointer!=now.Pointer && !o.FreeOrder) total-=o.Price;
        return (int)Math.Clamp(total,0,int.MaxValue);
    }
    internal static MenuInput Preferences(GuestGroupController g,GuestsManager.SpecialOrder o)=>new(){
        FoodTag=o.RequestFoodTag,DrinkTag=o.RequestBeverageTag,Likes=Tags(g.EvaluateLikeFoodTags),
        Hates=Tags(g.EvaluateHateFoodTags),Wine=Tags(g.LikeBevTags),WineHates=Tags(g.HateBevTags)};
    internal MenuInput Capture(GuestGroupController g,GuestsManager.SpecialOrder o,int? tasting=null,bool availableOnly=false,bool penalty=false){
        var x=Preferences(g,o);x.Balance=Balance(g,o);x.InitialBudget=g.MaxFundCarry;
        void Stock(Sellable f,bool baseFood){
            if(f==null||(f.Id<0&&f.Id!=tasting&&!(penalty&&f.Id==-1))||tasting.HasValue&&f.Id!=tasting)return;
            if(penalty&&Tags(f.Tags).Contains(GameData.Profile.SparrowSeries.SPARROW_SERIES_TAG_ID))return;
            if(!variants.TryGetValue(f.Id,out var rows))variants.Add(f.Id,rows=new());
            x.Ready.Add((new Item(f.Id,f.TrueValue,Tags(f.Tags)),rows.Count));rows.Add(baseFood?null:f);
        }
        if(o.ServFood!=null)Stock(o.ServFood,false);
        else{
            foreach(var e in RunTimeStorage.Foods) if(e.Value>0&&(!tasting.HasValue||e.Key==tasting))Stock(DataBaseCore.RefFood(e.Key),true);
            foreach(var f in IzakayaConfigure.Instance.StoredFoods)Stock(f,false);
        }
        var cookers=new HashSet<Cooker.CookerType>();
        foreach(var pair in NightScene.CookingUtility.CookSystemManager.Instance.AllCookers)
            if(pair.Value?.Cooker!=null&&(!penalty||pair.Value.Cooker.Series!=Cooker.CookerSeries.Sparrow)&&(!availableOnly||pair.Value.Phase==NightScene.CookingUtility.CookController.CookPhase.Idle&&pair.Value.CouldCookerOpen))cookers.Add(pair.Value.Cooker.Type);
        foreach(int id in RunTimeStorage.Recipes){
            if(o.ServFood!=null)break;
            var r=DataBaseCore.RefRecipe(id); if(r==null||r.FoodID<0||!cookers.Contains(r.CookerType))continue;
            var f=DataBaseCore.RefFood(r.FoodID);
            x.Recipes.Add(new(r.FoodID,id,Tags(r.Ingredients),f.TrueValue,Tags(f.Tags),Tags(f.BanTags)));
        }
        if(o.ServBeverage!=null){
            var d=o.ServBeverage;x.Drinks.Add(new(d.Id,d.TrueValue,Tags(d.Tags)));
        }else foreach(var kv in RunTimeStorage.Beverages)if(kv.Value>0 && kv.Key>=0){
            var d=DataBaseCore.RefBeverage(kv.Key);
            x.Drinks.Add(new(d.Id,d.TrueValue,Tags(d.Tags)));
        }
        foreach(var kv in RunTimeStorage.Ingredients)if(kv.Value>0 && kv.Key>=0){
            var i=DataBaseCore.RefIngredient(kv.Key);
            x.Ingredients.Add(new(i.Id,0,Tags(i.Tags),kv.Value));
        }
        x.TastingFood=tasting;
        if(tasting.HasValue)x.WineHates=Tags(g.HateBevTags);
        if((tasting==-1&&!x.Ready.Any()||penalty)&&o.ServFood==null){
            foreach(var row in x.Recipes.Where(r=>r.Base.Length<5&&r.Ban.Length>0)){
                var need=row.Base.GroupBy(id=>id).ToDictionary(a=>a.Key,a=>a.Count());
                if(need.Any(p=>Count(RunTimeStorage.Ingredients,p.Key)<p.Value))continue;
                var bad=x.Ingredients.FirstOrDefault(i=>i.Count>need.GetValueOrDefault(i.Id)&&i.Tags.Intersect(row.Ban).Any());
                if(bad==null)continue;
                var recipe=DataBaseCore.RefRecipe(row.Id);
                foreach(var pair in NightScene.CookingUtility.CookSystemManager.Instance.AllCookers){
                    var cooker=pair.Value?.Cooker;if(cooker==null||cooker.Type!=recipe.CookerType||penalty&&
                        (cooker.Series==Cooker.CookerSeries.Sparrow||!pair.Value.CouldCookerOpen||pair.Value.Phase!=NightScene.CookingUtility.CookController.CookPhase.Idle))continue;
                    var extra=new[]{bad.Id};
                    var f=new NightScene.UI.CookingUtility.WorkSceneCookingSelectionPannel.MatchedCookCombo(recipe,extra).GetResult(cooker);
                    if(f?.Id==-1)x.DarkPreviews.Add((new(-1,f.TrueValue,Tags(f.Tags)),row.Id,extra));
                    break;
                }
                if(x.DarkPreviews.Count>0)break;
            }
        }
        return x;
    }
}
