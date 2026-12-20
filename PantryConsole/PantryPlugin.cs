using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Diagnostics;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using DayScene.UI.RogueLike;
using GameData.Core.Collections;
using GameData.Core.Collections.DaySceneUtility.Collections;
using GameData.RunTime.Common;
using HarmonyLib;
using MetaMystia;
using MetaMystia.ConsoleSystem;
using MetaMystia.Multiplayer;
using MetaMystia.UI;

namespace Mystia.Pantry;

[BepInPlugin("local.mystia.pantry.console", "Pantry Console", "1.0.1")]
[BepInDependency("MetaMystia", "0.32.0")]
public sealed class PantryPlugin : BasePlugin
{
    private const string Owner = "local.mystia.pantry.console";
    public override void Load()
    {
        var harmony = new Harmony(Owner);
        try
        {
            var cache = AccessTools.Field(typeof(CommandRegistry), "_language")
                ?? throw new MissingFieldException("CommandRegistry._language");
            harmony.Patch(AccessTools.Method(typeof(InGameConsole), "Update"),
                postfix: new HarmonyMethod(typeof(PantryPlugin), nameof(Tick)));
            harmony.Patch(AccessTools.Method(typeof(CommandRegistry), "AddHelpHandlers"),
                prefix: new HarmonyMethod(typeof(PantryPlugin), nameof(Register)));
            // Ask Meta to rebuild even when it created a parser before this plugin loaded.
            cache.SetValue(null, null);
            Log.LogInfo("Pantry Console ready: /mi-ingredients /mi-drinks /mi-dishes");
        }
        catch
        {
            harmony.UnpatchSelf();
            throw;
        }
    }

    private static void Register(Command __0)
    {
        if (__0 is RootCommand root &&
            !PantryCommands.Register(root, Begin, InGameConsole.LogError))
            InGameConsole.LogError("Pantry Console：指令名已被占用，未注册批量指令。");
    }

    private sealed class Batch
    {
        public Stock Kind;
        public int Count, Done;
        public int[] Ids;
        public IntPtr Inventory;
    }
    private static Batch active;
    #region debug-point A:pantry-phases
    private static void Probe(string id,string loc,int value){
        try{
            var dir=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"Mystia-pantry-command-crash");
            var env=System.IO.File.ReadAllLines(System.IO.Path.Combine(dir,"pantry-command-crash.env"));
            var u=Array.Find(env,x=>x.StartsWith("DEBUG_SERVER_URL=")).Substring(17);
            var data=System.Text.Json.JsonSerializer.Serialize(new{sessionId="pantry-command-crash",runId="post-fix",hypothesisId=id,location=loc,msg="[DEBUG] pantry stage",data=new{value}});
            _=Report(u,data);
        }catch{}
    }
    private static async System.Threading.Tasks.Task Report(string u,string data){
        try{using var h=new System.Net.Http.HttpClient{Timeout=TimeSpan.FromSeconds(1)};
            using var b=new System.Net.Http.StringContent(data,System.Text.Encoding.UTF8,"application/json");
            using var r=await h.PostAsync(u,b).ConfigureAwait(false);}catch{}
    }
    #endregion

    private static bool Allowed() => !GameSession.IsConnectingOrOnline &&
        !GameSession.IsInRoom && !GameSession.HasLocalServer &&
        GameFlow.LocalScene == Common.UI.Scene.DayScene && GameFlow.CharactersReady &&
        !GameFlow.InStory && !Common.UI.UniversalGameManager.IsSwitchScene &&
        RunTimeScheduler.CurrentGamePhase == RunTimeScheduler.GamePhase.Day &&
        !RogueLikeRunTimeData.IsInRogueLike;

    private static IntPtr Inventory(Stock k) => k switch {
        Stock.Ingredient => RunTimeStorage.Ingredients?.Pointer ?? IntPtr.Zero,
        Stock.Drink => RunTimeStorage.Beverages?.Pointer ?? IntPtr.Zero,
        Stock.Dish => RunTimeStorage.Foods?.Pointer ?? IntPtr.Zero,
        _ => IntPtr.Zero
    };

    // Keep iteration inside IL2CPP; crossing IEnumerator interfaces on a boxed
    // native value-type enumerator can crash before the first item is returned.
    private static int[] Keys<T>(Il2CppSystem.Collections.Generic.Dictionary<int,T> db)
    {
        if(db==null||db.Count==0)return Array.Empty<int>();
        var buf=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<int>(db.Count);
        db.Keys.CopyTo(buf,0);
        int[] result=buf;
        Array.Sort(result);
        return result;
    }
    private static int[] ReadIds(Stock kind)=>kind switch {
        Stock.Ingredient => Keys(DataBaseCore.Ingredients),
        Stock.Drink => Keys(DataBaseCore.Beverages),
        _ => Keys(DataBaseCore.Foods)
    };

    private static void Begin(Stock kind, int count)
    {
        try
        {
            if (active != null) { InGameConsole.LogError("上一批还在发放，请稍后再试。"); return; }
            if (!Allowed()) { InGameConsole.LogError("仅限离线普通存档：请在白天地图加载完毕、剧情结束后使用。"); return; }
            var ptr = Inventory(kind);
            if (ptr == IntPtr.Zero) { InGameConsole.LogError("库存尚未就绪。"); return; }
            #region debug-point A:before-read
            Probe("A","before keys",count);
            #endregion
            var list = ReadIds(kind);
            if (list.Length == 0) { InGameConsole.LogError("游戏数据库没有返回物品，未发放。"); return; }
            #region debug-point A:after-read
            Probe("A","after keys",list.Length);
            #endregion
            active = new Batch { Kind = kind, Count = count, Ids = list, Inventory = ptr };
            InGameConsole.LogToConsole($"开始发放{PantryCommands.Labels[(int)kind]}：共 {list.Length} 种，每种 +{count}。");
        }
        catch (Exception ex) { active = null; InGameConsole.LogError("无法开始发放：" + ex.Message); }
    }

    private static void Tick()
    {
        #region debug-point A:title-read-only
        if(!titleChecked && Common.UI.Scene.MainScene==GameFlow.LocalScene && DataBaseCore.Ingredients?.Count>0 && DataBaseCore.Beverages?.Count>0 && DataBaseCore.Foods?.Count>0){
            titleChecked=true;
            foreach(Stock k in Enum.GetValues(typeof(Stock)))Probe("A","main menu keys "+k,ReadIds(k).Length);
        }
        #endregion
        var b = active;
        if (b == null) return;
        try
        {
            if (!Allowed() || Inventory(b.Kind) != b.Inventory)
                throw new InvalidOperationException("离开单机白天场景或库存已切换");
            var type = b.Kind switch {
                Stock.Ingredient => Product.ProductType.Ingredient,
                Stock.Drink => Product.ProductType.Beverage,
                _ => Product.ProductType.Food
            };
            var timer = Stopwatch.StartNew();
            for (int i = 0; i < 3 && b.Done < b.Ids.Length; i++)
            {
                var p = new Product(type, b.Ids[b.Done], b.Count, null);
                RunTimeStorage.SendToStorage(p, true);
                b.Done++;
                #region debug-point B:write-return
                if(b.Done==1||b.Done==b.Ids.Length)Probe("B","write returned",b.Done);
                #endregion
                if (timer.ElapsedMilliseconds >= 2) break;
            }
            if (b.Done == b.Ids.Length)
            {
                active = null;
                InGameConsole.LogSuccess($"已发放{PantryCommands.Labels[(int)b.Kind]} {b.Done} 种，每种 +{b.Count}。");
            }
        }
        catch (Exception ex)
        {
            active = null;
            InGameConsole.LogError($"发放已停止。已处理 {b.Done}/{b.Ids.Length} 种，不会自动重试：{ex.Message}");
        }
    }
    #region debug-point A:title-guard
    private static bool titleChecked;
    #endregion
}
