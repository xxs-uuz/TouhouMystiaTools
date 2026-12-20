using System;
using System.Collections.Generic;
using System.Linq;
using GameData.Core.Collections;
using GameData.RunTime.Common;
using GameData.RunTime.NightSceneUtility;
using NightScene.CookingUtility;
using NightScene.GuestManagementUtility;
using NightScene.PartnerUtility;
using UnityEngine;
using Role=GameData.Profile.PartnerBase.PartnerType;
using Phase=NightScene.CookingUtility.CookController.CookPhase;
using Combo=NightScene.UI.CookingUtility.WorkSceneCookingSelectionPannel.MatchedCookCombo;

namespace Mystia.Service;

public sealed partial class LiveService {
    sealed class Ordinary {
        internal GuestsManager.NormalOrder order;
        internal CookController pan;
        internal Sellable planned;
        internal float retry;
    }
    static readonly Dictionary<int,Ordinary> ordinary=new();
    static bool Busy(GuestsManager.NormalOrder o,Role role){
        var p=PartnerManager.Instance;
        return p!=null&&p.HaveInitialized&&p.partners!=null&&p.partners.ContainsKey(role)
            &&p.partners[role]?.Count>0&&p.HasOccupied(role,o);
    }
    static bool CollectOrdinary(int? desk){
        // Collect even if the table changed during cooking; never assign old food to a new order.
        foreach(var entry in ordinary){
            if(desk.HasValue&&entry.Key!=desk.Value)continue;
            var job=entry.Value;
            if(job.pan==null||Time.unscaledTime<job.retry)continue;
            if(job.pan.Phase==Phase.Cooking)continue;
            if(job.pan.Phase==Phase.Finished&&job.pan.Result?.Pointer==job.planned?.Pointer){
                try{if(!Walk.Adjacent(job.pan.GridPosition))return true;}
                catch(Walk.NoRoute){job.retry=Time.unscaledTime+1.5f;continue;}
                job.pan.Extract((Action<Sellable>)(v=>IzakayaConfigure.Instance.StoreFood(v,-1)));
            }
            job.pan=null;job.planned=null;
        }
        return false;
    }
    static bool ServeOrdinary(QueuePolicy.Slot slot){
            if(CollectOrdinary(slot.Desk))return true;
            var g=GuestsManager.Instance.GetInDeskGuest(slot.Desk);
            if(g?.Pointer!=slot.Guest||g.AllOrdersCount<1)return false;
            var o=g.PeekOrders()?.TryCast<GuestsManager.NormalOrder>();
            if(o?.Pointer!=slot.Order||o.ManualOrder||o.NotShowInUI||o.IsFullfilled||
                MetaMystia.Patch.WorkSceneServePannelPatch.PanelDeskCode==o.DeskCode)return false;
            if(riceNight&&o.RequestFood!=null&&o.RequestFood.Id!=RevenuePlanner.RiceBall)return false;
            if(!ordinary.TryGetValue(o.DeskCode,out var job))ordinary[o.DeskCode]=job=new();
            if(job.order?.Pointer!=o.Pointer){job.order=o;job.retry=0;}
            if(Time.unscaledTime<job.retry)return false;
            try{
                bool needF=o.RequestFood!=null&&o.ServFood==null&&o.ServedFoodInAir==null&&!Busy(o,Role.Waitress);
                bool needD=o.RequestBeverage!=null&&o.ServBeverage==null&&o.ServedBeverageInAir==null&&!Busy(o,Role.Barmaid);
                Sellable f=null,d=null;bool stored=false;
                if(needF){
                    int id=o.RequestFood.Id;
                    if(LiveSnapshot.Count(RunTimeStorage.Foods,id)>0)f=DataBaseCore.AsNewFood(id);
                    else foreach(var v in IzakayaConfigure.Instance.StoredFoods)if(v.Id==id){f=v;stored=true;break;}
                }
                var source=ServiceTuning.DrinkSource.None;
                if(needD){
                    int id=o.RequestBeverage.Id;
                    source=ServiceTuning.OrdinaryDrink(id,id==0?0:LiveSnapshot.Count(RunTimeStorage.Beverages,id));
                    if(source!=ServiceTuning.DrinkSource.None)d=DataBaseCore.AsNewBeverage(id);
                }
                if(f!=null||d!=null){
                    if(!Delivery.Ready(o.DeskCode))return true;
                    if(f!=null){if(stored)IzakayaConfigure.Instance.RemoveStoredFood(f,-1);else RunTimeStorage.FoodOut(f.Id,false);}
                    if(d!=null&&source==ServiceTuning.DrinkSource.Stock)RunTimeStorage.BeverageOut(d.Id,false);
                    Delivery.Send(g,o,f,d);return true;
                }
                // A waitress can reserve delivery while still waiting for someone to cook.
                if(o.RequestFood!=null&&o.ServFood==null&&o.ServedFoodInAir==null&&job.pan==null&&!Busy(o,Role.Cook)){
                    int id=o.RequestFood.Id;
                    bool stocked=LiveSnapshot.Count(RunTimeStorage.Foods,id)>0;
                    if(!stocked)foreach(var v in IzakayaConfigure.Instance.StoredFoods)if(v.Id==id){stocked=true;break;}
                    if(!stocked&&CookOrdinary(id,job))return true;
                }
            }catch(Walk.NoRoute){job.retry=Time.unscaledTime+1.5f;}
        return false;
    }
    static bool CookOrdinary(int food,Ordinary job){
        foreach(int id in RunTimeStorage.Recipes){
            var r=DataBaseCore.RefRecipe(id);if(r==null||r.FoodID!=food)continue;
            var ingredients=LiveSnapshot.Tags(r.Ingredients);
            if(ingredients.GroupBy(i=>i).Any(q=>LiveSnapshot.Count(RunTimeStorage.Ingredients,q.Key)<q.Count()))continue;
            foreach(var kv in CookSystemManager.Instance.AllCookers){
                var c=kv.Value;
                if(c?.Cooker==null||c.Cooker.Type!=r.CookerType||c.Phase!=Phase.Idle||!c.CouldCookerOpen)continue;
                if(!Walk.Adjacent(c.GridPosition))return true;
                var result=new Combo(r,Array.Empty<int>()).GetResult(c.Cooker);
                if(result==null||result.Id!=food)continue;
                foreach(int i in ingredients)RunTimeStorage.IngredientOut(i,false);
                job.pan=c;job.planned=result;c.SetCook(result,r,true);
                if(c.Phase==Phase.Loaded)c.StartCookCountDown(1f,true);
                return true;
            }
        }
        job.retry=Time.unscaledTime+1;return false;
    }
}
