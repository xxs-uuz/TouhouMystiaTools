// 只在独立测试中替代游戏对象，不参与插件编译。
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Collections.Generic;
namespace BepInEx { static class Paths { internal static string GameRootPath; } }
namespace MetaMystia { static class GameFlow { internal static bool InStory=>false; } }
namespace UnityEngine { static class Time { internal static float unscaledTime; internal static float time=>unscaledTime; } }
namespace NightScene { static class NightSceneDirector { internal static int ChallengeMode=>0; } }
namespace NightScene.GuestManagementUtility {
    class Item { public int Id=>1; }
    class GuestGroupController {
        internal IntPtr Pointer=>(IntPtr)1;
        internal Item OrderingGuest=>new();
        internal int MaxFundCarry=>80;
        internal int ExtraFundByBuff=>0;
        internal int GetFund=>80;
        internal int AllOrdersCount=>1;
        internal GuestsManager.OrderBase PeekOrders()=>new GuestsManager.SpecialOrder();
    }
    class GuestsManager {
        internal static GuestsManager Instance=new();
        internal List<int> occupiedDesks=new(){1};
        internal GuestGroupController GetInDeskGuest(int id)=>new();
        internal class OrderBase {
            internal IntPtr Pointer=>(IntPtr)2;
            internal T TryCast<T>() where T:class=>this as T;
            internal int DeskCode=>1;
            internal bool NotShowInUI=>false;
            internal bool ManualOrder=>false;
            internal bool FreeOrder=>false;
            internal Item ServFood=>new();
            internal Item ServBeverage=>null;
        }
        internal class SpecialOrder:OrderBase { internal int RequestFoodTag=>1; internal int RequestBeverageTag=>2; }
        internal class NormalOrder:OrderBase { internal Item RequestFood=>null; internal Item RequestBeverage=>null; }
    }
}
namespace Mystia.Service {
    using NightScene.GuestManagementUtility;
    static class LiveSnapshot { internal static int Balance(GuestGroupController g,GuestsManager.OrderBase o)=>80; }
    public sealed partial class LiveService {
        static bool active;
        static bool Allowed(bool challenges)=>active;
        static void Say(string s){}
        sealed class Logger { internal void LogWarning(string s){} }
        static Logger journal=new();
        static void Check(bool ok){if(!ok)throw new Exception("记录开关检查失败");}
        static void Main(){
            var root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            BepInEx.Paths.GameRootPath=root;
            try{
                LedgerCommand("status");LedgerCommand("on");LedgerTick();
                Check(ledgerDisabled&&!Directory.Exists(root));
                active=true;LedgerCommand("on");string first=ledgerFile;
                LedgerCommand("on");Check(first==ledgerFile&&!ledgerDisabled);
                LedgerTick();UnityEngine.Time.unscaledTime=1;LedgerTick();
                LedgerCommand("off");LedgerTick();LedgerCommand("off");
                string[] Types(string path)=>File.ReadLines(path).Select(s=>JsonDocument.Parse(s).RootElement.GetProperty("type").GetString()).ToArray();
                Check(ledgerDisabled&&orderCount==1&&Types(first).SequenceEqual(new[]{"start","order","served_snapshot","end"}));
                LedgerCommand("on");Check(ledgerFile!=first&&orderCount==0);
                active=false;LedgerTick();Check(ledgerDisabled&&Types(ledgerFile).SequenceEqual(new[]{"start","end"}));
                Console.WriteLine("通过：默认关闭、非营业拒绝、重复开启、采样去重、手动关闭、重新分段与离场自动关闭。");
            }finally{if(Directory.Exists(root))Directory.Delete(root,true);}
        }
    }
}
