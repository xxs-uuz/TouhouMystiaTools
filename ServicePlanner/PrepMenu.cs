using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using GameData.Core.Collections;
using GameData.Core.Collections.CharacterUtility;
using GameData.RunTime.Common;
using GameData.RunTime.NightSceneUtility;
using MetaMystia;
using MetaMystia.Multiplayer;
using PrepNightScene.UI;
using UnityEngine;

namespace Mystia.Service;

internal static class PrepMenu {
    sealed record Guest(int Id,string[] Maps,int[] Food,int[] Drink);
    static Guest[] cached;
    static Guest[] Load(){
        if(cached!=null)return cached;
        using var z=ZipFile.OpenRead(Path.Combine(BepInEx.Paths.GameRootPath,"ServicePlanner","izakaya-data.zip"));
        using var s=z.GetEntry("catalog.json").Open();using var doc=JsonDocument.Parse(s);
        int[] Tags(JsonElement e,string key)=>e.GetProperty(key).EnumerateArray().Select(t=>t.GetInt32()).ToArray();
        return cached=doc.RootElement.GetProperty("normal").EnumerateArray().Select(e=>new Guest(e.GetProperty("id").GetInt32(),
            e.TryGetProperty("maps",out var maps)?maps.EnumerateArray().Select(m=>m.GetString()).ToArray():Array.Empty<string>(),
            Tags(e,"positiveTags"),Tags(e,"beverageTags"))).ToArray();
    }
    static Choice Dish(Recipe r){
        var f=DataBaseCore.RefFood(r.FoodID);
        return new(r.Id,f.Id,f.TrueValue,LiveSnapshot.Tags(f.Tags));
    }
    static Choice Drink(Sellable d)=>new(d.Id,d.Id,d.TrueValue,LiveSnapshot.Tags(d.Tags));
    internal static void Run(Action<string> say){
        try{
            if(GameSession.IsConnectingOrOnline||GameSession.IsInRoom||GameSession.HasLocalServer||
                Common.UI.UniversalGameManager.IsSwitchScene||GameFlow.LocalScene!=Common.UI.Scene.IzakayaPrepScene||
                DayScene.UI.RogueLike.RogueLikeRunTimeData.IsInRogueLike){say("请先在单机普通模式选好地点，进入营业准备的菜谱页。");return;}
            var p=UnityEngine.Object.FindObjectOfType<IzakayaConfigPannel>();
            if(p==null||!p.isActiveAndEnabled||p.m_CurrentConfigType!=IzakayaConfigPannel.CurrentConfigType.Recipe||
                p.m_RecipeGroup==null||p.m_BeverageGroup==null){say("请回到营业准备的菜谱页再输入 /mi-menu。");return;}
            var c=p.m_IzakayaConfigure;var site=c.IzakayaData;
            var weights=new Dictionary<int,double>();
            foreach(var group in site.NormalGuestPool){
                if(group==null||group.Weight<=0)continue;
                var members=LiveSnapshot.Tags(group.Data);
                foreach(int id in members)weights[id]=weights.GetValueOrDefault(id)+(double)group.Weight/members.Length;
            }
            var guests=Load().Where(g=>weights.ContainsKey(g.Id)).ToArray();
            if(guests.Length==0)guests=Load().Where(g=>g.Maps.Contains(site.DaySceneMapLabel)).ToArray();
            if(guests.Length==0){say("本店没有可识别的普客资料，未改变菜单。");return;}
            var range=site.BaseFundRange;
            var wallets=new List<MenuCoverage.Wallet>();
            foreach(var kv in weights){
                var guest=DataBaseCharacter.RefNGuest(kv.Key);
                if(guest==null||!float.IsFinite(guest.FundMultiplier)||guest.FundMultiplier<=0)continue;
                double k=guest.FundMultiplier;
                wallets.Add(new(range.x*k,range.y*k,kv.Value));
            }
            bool baseOnly=wallets.Count==0;
            if(baseOnly)wallets.Add(new(range.x,range.y,1));
            var level=MenuCoverage.Estimate(wallets.ToArray());
            if(level==null||level.Target<=0){say("本店缺少有效的钱包范围，原菜单未改变。");return;}
            int[] FoodIds()=>c.DailyRecipes.ToArray().Select(r=>r.Id).ToArray();
            int[] DrinkIds()=>c.DailyBeverages.ToArray().Select(d=>d.Id).ToArray();
            var oldF=FoodIds();var oldD=DrinkIds();
            var fCap=oldF.Length+c.EmptyRecipeSlotCount;var dCap=oldD.Length+c.EmptyBeverageSlotCount;
            var locked=RunTimePlayerData.GetLockedRecipesList();
            var keep=oldF.Where(id=>locked!=null&&locked.Contains(id)).Select(id=>Dish(DataBaseCore.RefRecipe(id))).ToArray();
            var food=new List<Choice>();var drinks=new List<Choice>();
            foreach(int id in RunTimeStorage.Recipes){
                var r=DataBaseCore.RefRecipe(id);if(r==null||r.FoodID<0)continue;
                if(LiveSnapshot.Count(RunTimeStorage.Foods,r.FoodID)>0||LiveSnapshot.Tags(r.Ingredients)
                    .GroupBy(i=>i).All(q=>LiveSnapshot.Count(RunTimeStorage.Ingredients,q.Key)>=q.Count()))food.Add(Dish(r));
            }
            foreach(var kv in RunTimeStorage.Beverages)if(kv.Key>=0&&kv.Value>0)drinks.Add(Drink(DataBaseCore.RefBeverage(kv.Key)));
            var (foods,beverages)=MenuCoverage.Regional(food.ToArray(),drinks.ToArray(),guests.Select(g=>g.Food).ToArray(),
                guests.Select(g=>g.Drink).ToArray(),keep,fCap,dCap,level);
            if(foods.Length==0||beverages.Length==0){say($"库存、锁定项或槽位无法组成目标 {level.Target:F0} 円以内的一菜一酒，原菜单未改变。");return;}
            void Apply(int[] f,int[] d){
                foreach(int id in FoodIds().Except(f))c.LogoffFromDailyRecipes(id);
                foreach(int id in DrinkIds().Except(d))c.LogoffFromDailyBeverages(id);
                foreach(int id in f.Except(FoodIds()))c.RegisterToDailyRecipes(id,true);
                foreach(int id in d.Except(DrinkIds()))c.RegisterToDailyBeverages(id,true);
                p.m_RecipeGroup.UpdateGroup();p.m_BeverageGroup.UpdateGroup();p.SolveDailyCompletion();
                if(!FoodIds().ToHashSet().SetEquals(f)||!DrinkIds().ToHashSet().SetEquals(d))
                    throw new InvalidOperationException("游戏没有接受全部菜单项");
            }
            try{Apply(foods,beverages);}catch(Exception e){
                try{Apply(oldF,oldD);}catch{throw new InvalidOperationException("游戏未接受菜单回滚，请在准备页核对菜和酒；未开始营业");}
                say("已还原原菜单："+e.GetBaseException().Message);return;
            }
            var totals=(from f in keep.Concat(food).Where(v=>foods.Contains(v.Id)).GroupBy(v=>v.Id).Select(g=>g.First())
                        from d in drinks.Where(v=>beverages.Contains(v.Id)) select (long)f.Price+d.Price).ToArray();
            say($"{site.DaySceneMapName}：{(baseOnly?"按店铺基础范围":"按普客池")}估算钱包中位 {level.Median:F0}、平均 {level.Mean:F0} 円；菜单一菜一酒 {totals.Min()}～{totals.Max()} 円，均价 {totals.Average():F0} 円。"
                +(totals.Max()>level.Target+1e-7?"任务锁定菜可能使部分搭配超出目标。":"")+"请自选厨具后营业。");
        }catch(Exception e){say("备菜未完成："+e.GetBaseException().Message);}
    }
}
