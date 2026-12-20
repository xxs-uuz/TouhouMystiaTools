using System;
using System.Collections.Generic;
using System.Linq;
using System.CommandLine;
using System.CommandLine.Invocation;
using MetaMystia;
using MetaMystia.UI;
using NightScene.GuestManagementUtility;
using UnityEngine;

namespace Mystia.Service;

public sealed partial class LiveService {
    static bool penaltyNight,repelNormals;
    static (IntPtr,int) specialShift;
    static float nextRepel;
    static int requests;
    static readonly HashSet<IntPtr> departing=new();
    static (IntPtr,int) ShiftId()=>(GuestsManager.Instance.Pointer,UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle);
    static void RegisterSpecial(RootCommand root){
        void Add(string name,bool penalty){
            if(root.Children.OfType<IdentifierSymbol>().Any(s=>s.Aliases.Contains(name)))return;
            var arg=new Argument<string>("模式","on | off | status"){Arity=ArgumentArity.ExactlyOne};
            var cmd=new Command(name,penalty?"稀客惩罚符卡专场":"自动送走可驱离的普客");cmd.AddArgument(arg);
            cmd.SetHandler((InvocationContext ctx)=>{
                var v=ctx.ParseResult.GetValueForArgument(arg);
                if(v=="on"){
                    if(!Allowed()||GameFlow.InStory||GuestsManager.Instance==null){Say("仅限单机普通正式营业。");return;}
                    if(penalty&&!penaltyNight&&mode!="off"){Say("请先关闭当前自动经营或饭团专场。");return;}
                    specialShift=ShiftId();
                    if(penalty){penaltyNight=true;mode="on";}
                    else if(!repelNormals){repelNormals=true;requests=0;departing.Clear();nextRepel=0;}
                }else if(v=="off"){
                    if(penalty){if(penaltyNight)Stop();}
                    else{repelNormals=false;departing.Clear();}
                }else if(v!="status"){Say($"用法：/{name} on | off | status");return;}
                Say(penalty?(penaltyNight?"惩罚符卡专场已开启。"+string.Join("；",line.Where(t=>!t.done&&t.reason!=null).Select(t=>$"{t.o.DeskCode}桌：{t.reason}")):"惩罚符卡专场已关闭。"):
                    $"普客送客{(repelNormals?"已开启":"已关闭")}，本次对已落座普客发起 {requests} 次送客（非游戏统计）。");
            });root.AddCommand(cmd);
        }
        Add("mi-penalty",true);Add("mi-repel-normal",false);
    }
    static bool SeatedTarget(GuestsManager manager,int desk,GuestGroupController g){
        if(g==null||g.ControllType!=GuestsManager.GuestType.Normal||g.DeskCode!=desk||
            g.haveLeft||g.IsQueued(out _)||g.AllOrdersCount==0)return false;
        var order=g.PeekOrders()?.TryCast<GuestsManager.NormalOrder>();
        if(order==null||order.DeskCode!=desk||order.NotShowInUI||order.ManualOrder||order.IsFullfilled)return false;
        var eligible=manager.CanPlayerRepellGuest;
        return manager.GetInDeskGuest(desk)?.Pointer==g.Pointer&&g.CanBeRepelled&&
            eligible!=null&&eligible.ContainsKey(desk)&&eligible[desk]?.Pointer==g.Pointer&&manager.CheckCanPlayerRepelGuest(desk);
    }
    static void TickSpecial(){
        if(!repelNormals&&!penaltyNight)return;
        if(!Allowed()||GuestsManager.Instance==null||specialShift!=ShiftId()){
            if(penaltyNight)Stop();
            repelNormals=false;departing.Clear();return;
        }
        if(!repelNormals||GameFlow.InStory||Time.timeScale<=0||InGameConsole.IsOpen||Time.unscaledTime<nextRepel)return;
        nextRepel=Time.unscaledTime+0.25f;
        var manager=GuestsManager.Instance;var tables=manager.AllGuestsControllersInDesk;
        if(tables==null)return;
        var seen=new HashSet<IntPtr>();int? target=null;GuestGroupController candidate=null;
        foreach(var kv in tables){
            var g=kv.Value;
            if(g==null||g.ControllType!=GuestsManager.GuestType.Normal)continue;
            seen.Add(g.Pointer);
            if(target.HasValue||departing.Contains(g.Pointer)||!SeatedTarget(manager,kv.Key,g))continue;
            target=kv.Key;candidate=g;
        }
        departing.IntersectWith(seen);
        if(target is int key&&SeatedTarget(manager,key,candidate)){
            departing.Add(candidate.Pointer);manager.PlayerRepell(key);requests++;
        }
    }
}
