using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
using BepInEx;
using MetaMystia;
using System.Linq;
using NightScene;
using NightScene.GuestManagementUtility;
using UnityEngine;
using OrderBase=NightScene.GuestManagementUtility.GuestsManager.OrderBase;

namespace Mystia.Service;

public sealed partial class LiveService {
    sealed class Visit {
        internal int id;
        internal Dictionary<IntPtr,int> rounds=new();
        internal Dictionary<int,(int? Food,int? Drink)> served=new();
    }
    static readonly Dictionary<IntPtr,Visit> visits=new();
    static int visitSerial;
    static StreamWriter writer;
    static bool ledgerDisabled=true;
    static string ledgerFile,lastError;
    static int orderCount;
    static float nextLedgerCheck;
    static string LedgerStatus()=>(ledgerDisabled?"记录已关闭":"记录中")+
        (ledgerFile==null?"":$"；最近一段：{Path.GetFileName(ledgerFile)}，已观察 {orderCount} 单")+
        (lastError==null?"":"；上次错误："+lastError);
    static void LedgerCommand(string value){
        try{
            if(value=="off"){if(writer!=null)EndLedger("manual");}
            else if(value=="on"&&ledgerDisabled){
                if(!Allowed(true)||GameFlow.InStory){Say("请在单机普通营业、试炼或比赛正式开始后开启记录。");return;}
                var dir=Path.Combine(Paths.GameRootPath,"ServicePlanner","经营记录");
                Directory.CreateDirectory(dir);
                var path=Path.Combine(dir,$"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.jsonl");
                writer=new StreamWriter(new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read));
                writer.AutoFlush=true;
                ledgerFile=path;lastError=null;orderCount=visitSerial=0;visits.Clear();
                Write("start",null,null,new{source="poll",challenge=NightSceneDirector.ChallengeMode.ToString(),budgetPercent=100});
                nextLedgerCheck=0;ledgerDisabled=false;
            }else if(value!="status"&&value!="on"){Say("用法：/mi-log on | off | status");return;}
        }catch(Exception e){DisableLedger(e);}
        Say(LedgerStatus());
    }
    static void Write(string type,int? visit,int? round,object data){
        writer.WriteLine(JsonSerializer.Serialize(new{v=1,utc=DateTime.UtcNow,gameTime=Time.time,type,visit,round,data}));
    }
    static void Observe(Action action){
        if(ledgerDisabled)return;
        try{
            action();
        }catch(Exception e){DisableLedger(e);}
    }
    static void DisableLedger(Exception e){
        ledgerDisabled=true;try{writer?.Dispose();}catch{}writer=null;visits.Clear();
        lastError=e.GetBaseException().Message;journal.LogWarning("营业记录停止；经营继续："+lastError);
    }
    static void EndLedger(string reason){
        ledgerDisabled=true;
        Write("end",null,null,new{reason,openVisits=visits.Count});
        writer.Dispose();writer=null;visits.Clear();
    }
    static void LedgerTick(){
        if(ledgerDisabled||Time.unscaledTime<nextLedgerCheck)return;
        nextLedgerCheck=Time.unscaledTime+0.5f;
        try{
            if(!Allowed(true)){EndLedger("left_active_phase");return;}
            var desks=GuestsManager.Instance?.occupiedDesks;
            if(desks==null)return;
            var present=new HashSet<IntPtr>();
            foreach(int desk in desks.ToArray()){
                var g=GuestsManager.Instance.GetInDeskGuest(desk);
                if(g==null)continue;
                present.Add(g.Pointer);
                if(g.AllOrdersCount==0)continue;
                var o=g.PeekOrders();
                if(o!=null&&!o.NotShowInUI&&!o.ManualOrder)Record(g,o,"snapshot",null);
            }
            foreach(var key in visits.Keys.Where(k=>!present.Contains(k)).ToArray())visits.Remove(key);
        }catch(Exception e){DisableLedger(e);}
    }
    static void Record(GuestGroupController g,OrderBase o,string type,object data){
        if(g==null||o==null)return;
        if(!visits.TryGetValue(g.Pointer,out var visit))visits[g.Pointer]=visit=new Visit{id=++visitSerial};
        if(!visit.rounds.TryGetValue(o.Pointer,out int round)){
            round=visit.rounds.Count+1;visit.rounds[o.Pointer]=round;
            var rare=o.TryCast<GuestsManager.SpecialOrder>();var normal=o.TryCast<GuestsManager.NormalOrder>();
            Write("order",visit.id,round,new{desk=o.DeskCode,guest=g.OrderingGuest?.Id,kind=rare!=null?"rare":"normal",
                observedAt=type,initial=g.MaxFundCarry,bonus=g.ExtraFundByBuff,balance=LiveSnapshot.Balance(g,o),
                fundField=g.GetFund,foodTag=rare?.RequestFoodTag,drinkTag=rare?.RequestBeverageTag,
                foodRequest=normal?.RequestFood?.Id,drinkRequest=normal?.RequestBeverage?.Id,free=o.FreeOrder});
            orderCount++;
        }
        if(type=="plan")Write(type,visit.id,round,data);
        else{
            var current=(Food:o.ServFood?.Id,Drink:o.ServBeverage?.Id);
            if((current.Food.HasValue||current.Drink.HasValue)&&
                (!visit.served.TryGetValue(round,out var old)||current!=old)){
                Write("served_snapshot",visit.id,round,new{food=current.Food,drink=current.Drink});
                visit.served[round]=current;
            }
        }
    }
}
