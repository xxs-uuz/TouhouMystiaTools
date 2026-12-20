using System;
using System.Linq;
using System.CommandLine;
using GameData.Core.Collections;
using GameData.RunTime.NightSceneUtility;
using HarmonyLib;
using MetaMystia;
using NightScene.UI;

namespace Mystia.Service;

public sealed partial class LiveService {
    static DEYU.Utils.FixedList<Sellable> expandedTray;
    static void InstallTray(Harmony parent){
        var h=new Harmony(parent.Id+".tray");
        try{
            h.Patch(AccessTools.PropertyGetter(typeof(IzakayaTray),"TrayMaxNum"),postfix:new HarmonyMethod(typeof(LiveService),nameof(TrayLimit)));
            h.Patch(AccessTools.Method(typeof(WorkSceneTrayPannel),"InitializeTray"),prefix:new HarmonyMethod(typeof(LiveService),nameof(BeforeTrayLayout)));
        }catch(Exception e){h.UnpatchSelf();journal.LogWarning("托盘扩容不可用："+e.Message);trayAvailable=false;}
    }
    static bool trayAvailable=true;
    static void TrayLimit(IzakayaTray __instance,ref int __result){
        if(expandedTray!=null&&__instance.Tray?.Pointer==expandedTray.Pointer)__result=Math.Max(__result,13);
    }
    static bool ExpandTray(){
        if(!trayAvailable||!Allowed(true)||GameFlow.InStory)return false;
        var owner=IzakayaTray.Instance;var old=owner?.Tray;
        if(old==null)return false;
        var src=old.Elements;
        if(src==null||src.Length<=0)return false;
        if(src.Length>=13)return true;
        var larger=new DEYU.Utils.FixedList<Sellable>(13);
        var dst=larger.Elements;
        if(dst==null||dst.Length!=13)return false;
        for(int i=0;i<src.Length;i++)dst[i]=src[i];
        owner.Tray=larger;expandedTray=larger;
        return true;
    }
    static void BeforeTrayLayout(){
        try{ExpandTray();}catch(Exception e){journal.LogWarning("托盘扩容跳过："+e.Message);}
    }
    static void RegisterTray(RootCommand root){
        if(root.Children.OfType<IdentifierSymbol>().Any(c=>c.Aliases.Contains("mi-tray")))return;
        var cmd=new Command("mi-tray","单机营业：扩充或检查主角的 13 格托盘");
        cmd.SetHandler(()=>{
            try{
                if(!ExpandTray()){Say("本场未扩容，请在单机正式营业后使用。");return;}
                IzakayaTray.Instance.UpdateTray();
                Say($"当前实际托盘 {IzakayaTray.Instance.Tray.Elements.Length} 格；重新打开托盘可刷新布局。");
            }catch(Exception e){Say("托盘未能刷新："+e.GetBaseException().Message);}
        });root.AddCommand(cmd);
    }
}
