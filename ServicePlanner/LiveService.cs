using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.CommandLine;
using System.CommandLine.Invocation;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using MetaMystia;
using MetaMystia.UI;
using MetaMystia.ConsoleSystem;
using MetaMystia.Multiplayer;
using GameData.Core.Collections;
using GameData.RunTime.Common;
using GameData.RunTime.NightSceneUtility;
using NightScene;
using NightScene.CookingUtility;
using NightScene.GuestManagementUtility;
using NightScene.Tiles;
using UnityEngine;
using Order=NightScene.GuestManagementUtility.GuestsManager.SpecialOrder;
using Combo=NightScene.UI.CookingUtility.WorkSceneCookingSelectionPannel.MatchedCookCombo;
using Phase=NightScene.CookingUtility.CookController.CookPhase;

namespace Mystia.Service;

[BepInPlugin("local.mystia.rare.service","Rare Guest Service","1.11.1")]
[BepInDependency("MetaMystia","0.32.0")]
public sealed partial class LiveService:BasePlugin {
    sealed class Ticket {
        internal GuestGroupController g;
        internal Order o;
        internal LiveSnapshot snap;
        internal Task<Answer> work;
        internal MenuInput input;
        internal int? tasting,plannedTasting;
        internal int actor;
        internal int bond,round;
        internal float brokeSince=-1;
        internal string actorLabel;
        internal IEnumerator<Answer> preview;
        internal bool preferPreview;
        internal bool tryingSparrow;
        internal readonly HashSet<IntPtr> failedSparrow=new();
        internal int previewCount;
        internal IntPtr previewCooker;
        internal Answer meal;
        internal CookController pan;
        internal Sellable prepared,finished;
        internal Sellable stockItem,wineItem;
        internal IntPtr checkedPan;
        internal bool fastPlan;
        internal readonly Dictionary<IntPtr,float> unreachablePans=new();
        internal float since,busySince=-1;
        internal readonly Dictionary<int,Item> observedBase=new(),observedDrinks=new();
        internal readonly Dictionary<string,Item> observedCook=new();
        internal IntPtr foodAtPlan,drinkAtPlan;
        internal bool done;
        internal float retry;
        internal int attempts;
        internal string reason;
        internal readonly HashSet<string> rejected=new();
    }
    static readonly List<Ticket> line=new();
    static readonly QueuePolicy policy=new();
    static QueuePolicy.Slot moving;
    static float moveUntil;
    static void TrackMove(QueuePolicy.Slot slot){
        if(!Walk.Moving){moving=null;return;}
        if(moving!=slot){moving=slot;moveUntil=Time.unscaledTime+2;}
    }
    static (IntPtr manager,int scene) tastingShift;
    static readonly HashSet<(int actor,int food)> tasted=new();
    static int normalCount;
    static string mode="off";
    static bool quickCook;
    static BepInEx.Logging.ManualLogSource journal;
    static float next;
    static void Say(string text)=>InGameConsole.LogToConsole("[稀客助手] "+text);
    static bool Allowed(bool challenges=false)=>!GameSession.IsConnectingOrOnline&&!GameSession.HasLocalServer&&!GameSession.IsInRoom
        &&GameFlow.LocalScene==Common.UI.Scene.WorkScene&&!Common.UI.UniversalGameManager.IsSwitchScene
        &&(RunTimeScheduler.CurrentGamePhase==RunTimeScheduler.GamePhase.Work||
            challenges&&RunTimeScheduler.CurrentGamePhase==RunTimeScheduler.GamePhase.Challenge)
        &&(challenges?NightSceneDirector.ChallengeMode!=NightSceneDirector.ChallengeType.RogueLike:
            NightSceneDirector.ChallengeMode==NightSceneDirector.ChallengeType.NotChallenge)
        &&!DayScene.UI.RogueLike.RogueLikeRunTimeData.IsInRogueLike;
    public override void Load(){
        journal=Log;
        var h=new Harmony("local.mystia.rare.service");
        try{
            var cache=AccessTools.Field(typeof(CommandRegistry),"_language")??throw new MissingFieldException("_language");
            h.Patch(AccessTools.Method(typeof(CommandRegistry),"AddHelpHandlers"),
                prefix:new HarmonyMethod(typeof(LiveService),nameof(Register)));
            h.Patch(AccessTools.Method(typeof(InGameConsole),"Update"),
                postfix:new HarmonyMethod(typeof(LiveService),nameof(Tick)));
            h.Patch(AccessTools.Method(typeof(CookController._OnCooking_d__91),"MoveNext"),
                prefix:new HarmonyMethod(typeof(LiveService),nameof(BeginCooking)));
            InstallTray(h);
            ledgerDisabled=true;
            cache.SetValue(null,null);Log.LogInfo("Rare guest service ready (off): /mi-auto");
        }catch{h.UnpatchSelf();throw;}
    }
    static void BeginCooking(CookController._OnCooking_d__91 __instance){
        if(!quickCook||__instance.__1__state!=0)return;
        if(!Allowed()){quickCook=false;return;}
        __instance.cookingDuration=ServiceTuning.CookSeconds(__instance.cookingDuration,true,0);
    }
    static void Register(Command __0){
        if(__0 is not RootCommand root)return;
        RegisterRice(root);
        RegisterSpecial(root);
        RegisterTray(root);
        RegisterThrow(root);
        if(!root.Children.OfType<IdentifierSymbol>().Any(s=>s.Aliases.Contains("mi-log"))){
            var argLog=new Argument<string>("模式","on | off | status"){Arity=ArgumentArity.ExactlyOne};
            var cmdLog=new Command("mi-log","单机营业：开始、停止或查看经营记录");cmdLog.AddArgument(argLog);
            cmdLog.SetHandler((InvocationContext ctx)=>LedgerCommand(ctx.ParseResult.GetValueForArgument(argLog)));root.AddCommand(cmdLog);
        }
        if(!root.Children.OfType<IdentifierSymbol>().Any(s=>s.Aliases.Contains("mi-quickcook"))){
            var argCook=new Argument<string>("模式","on | off | status"){Arity=ArgumentArity.ExactlyOne};
            var cook=new Command("mi-quickcook","普通单机营业：新开锅耗时缩短 60%");cook.AddArgument(argCook);
            cook.SetHandler((InvocationContext ctx)=>{
                var value=ctx.ParseResult.GetValueForArgument(argCook);
                if(value=="off")quickCook=false;
                else if(value=="on"){
                    if(!Allowed()||GameFlow.InStory){Say("仅在普通单机正式营业后允许开启快速烹饪。");return;}
                    quickCook=true;
                }else if(value!="status"){Say("用法：/mi-quickcook on | off | status");return;}
                Say(quickCook?"快速烹饪已开启：新开锅用时 40%。":"快速烹饪已关闭。");
            });root.AddCommand(cook);
        }
        if(!root.Children.OfType<IdentifierSymbol>().Any(s=>s.Aliases.Contains("mi-menu"))){
            var menu=new Command("mi-menu","按所选营业地区的普客喜好填写菜谱和酒单");menu.SetHandler(()=>PrepMenu.Run(Say));root.AddCommand(menu);
        }
        if(root.Children.OfType<IdentifierSymbol>().Any(s=>s.Aliases.Contains("mi-auto")))return;
        var arg=new Argument<string>("模式","suggest | on | off | status"){Arity=ArgumentArity.ExactlyOne};
        var cmd=new Command("mi-auto","普通单机营业：稀客助手");cmd.AddArgument(arg);
        cmd.SetHandler((InvocationContext c)=>{
            try{
                string requested=c.ParseResult.GetValueForArgument(arg);
                if(penaltyNight){Say("惩罚专场运行中；请用 /mi-penalty status 或 /mi-penalty off。");return;}
                if(requested=="status"){Say($"模式={mode}，稀客单={line.Count}，普通单={normalCount}，排序={(policy.Fifo?"下单先后":"稀客优先")}。"+string.Join("；",line.Where(t=>t.reason!=null&&!t.done).Select(t=>$"{t.o.DeskCode}桌：{t.reason}，等待重新配餐")));return;}
                if(requested=="off"){Stop();Say("已停止；锅中料理仍可手动取出。");return;}
                if(requested!="on"&&requested!="suggest"){Say("可用模式：suggest / on / off / status");return;}
                if(riceNight){Say("饭团专场正在运行；先用 /mi-rice off 结束专场。");return;}
                if(!Allowed(true)||GameFlow.InStory){Say("请在离线普通营业或试炼、比赛正式开始后开启；剧情、转场和肉鸽不接管。");return;}
                if(mode==requested){Say("当前已是该模式。");return;}
                if(mode=="on" && line.Any(t=>t.pan!=null)){Say("锅中仍有任务；先 off 可交还玩家。");return;}
                Stop();mode=requested;Say(mode=="on"?"自动经营已开启，关闭控制台后开始行动。":"只读推荐已开启，不移动或扣库存。");
            }catch(Exception e){Stop();Say(e.GetBaseException().Message);}
        });root.AddCommand(cmd);
    }
    static void Stop(){mode="off";riceNight=false;penaltyNight=false;line.Clear();ordinary.Clear();policy.Clear();normalCount=0;moving=null;Walk.Reset();}
    static bool Current(Ticket t){
        var g=GuestsManager.Instance.GetInDeskGuest(t.o.DeskCode);
        return g!=null && g.Pointer==t.g.Pointer && g.AllOrdersCount>0 && g.PeekOrders()?.Pointer==t.o.Pointer
            && !t.o.ManualOrder&&!t.o.NotShowInUI&&!t.o.IsFullfilled;
    }
    static QueuePolicy.Slot[] Discover(){
        var shift=(GuestsManager.Instance.Pointer,UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle);
        if(tastingShift!=shift){tastingShift=shift;tasted.Clear();}
        line.RemoveAll(t=>!Current(t));
        var slots=new List<QueuePolicy.Slot>();normalCount=0;
        foreach(var kv in GuestsManager.Instance.AllGuestsControllersInDesk){
            var g=kv.Value;
            if(g==null)continue;
            var raw=g.AllOrdersCount>0?g.PeekOrders():null;
            bool visible=raw!=null&&!raw.ManualOrder&&!raw.NotShowInUI&&!raw.IsFullfilled;
            var o=visible?raw.TryCast<Order>():null;
            var n=visible&&o==null?raw.TryCast<GuestsManager.NormalOrder>():null;
            bool normal=n!=null&&(n.RequestFood!=null||n.RequestBeverage!=null);
            bool rare=o!=null&&g.OrderingGuest!=null;
            if(normal)normalCount++;
            slots.Add(new(kv.Key,g.Pointer,normal||rare?raw.Pointer:IntPtr.Zero,rare,
                g.ControllType==GuestsManager.GuestType.Special&&!rare));
            if(rare){
                var ticket=line.FirstOrDefault(t=>t.g.Pointer==g.Pointer&&t.o.Pointer==o.Pointer);
                if(ticket==null){
                    ticket=new Ticket{g=g,o=o,actor=g.OrderingGuest.Id,since=Time.time,
                        actorLabel=g.OrderingGuest.TryCast<GameData.Core.Collections.NightSceneUtility.SpecialGuest>()?.StringId};
                    line.Add(ticket);
                }
                ticket.tasting=!penaltyNight&&!riceNight&&ticket.actorLabel!=null&&RunTimeScheduler.ContainsSpecialNPCServeInWorkMission(ticket.actor,out int dish)
                    &&!tasted.Contains((ticket.actor,dish))&&(o.ServFood==null||o.ServFood.Id==dish)?dish:null;
            }
        }
        var priority=line.Where(t=>t.tasting.HasValue).Select(t=>t.o.Pointer).ToHashSet();
        return policy.Scan(slots,Time.time,priority,Time.unscaledTime<moveUntil?moving:null);
    }
    static void Tick(){
        try{TickSpecial();}catch(Exception e){repelNormals=false;departing.Clear();if(penaltyNight)Stop();Say("特殊开关已停止："+e.GetBaseException().Message);}
        UpdateThrow();
        if(!ledgerDisabled)LedgerTick();
        if(quickCook&&!Allowed())quickCook=false;
        if(mode=="off")return;
        try{
            if(!Allowed(true)){Stop();Say("营业已结束或场景已切换，自动停止。");return;}
            var player=NightScene.SceneManager.Instance.PlayerCharacter;
            if(player==null||GameFlow.InStory||Time.timeScale<=0||player.IsStuned||
                (mode=="on" && (InGameConsole.IsOpen||player.ProhibitMovement||!player.internalAvailability))){
                Walk.Stop();return;
            }
            if(Time.unscaledTime<next){Walk.Follow();return;}
            next=Time.unscaledTime+0.09f;
            foreach(var slot in Discover()){
                if(!slot.Rare){
                    if(!penaltyNight&&!repelNormals&&mode=="on"&&ServeOrdinary(slot)){TrackMove(slot);return;}
                    continue;
                }
                var t=line.First(t=>t.o.Pointer==slot.Order&&t.g.Pointer==slot.Guest);
                if(t.done||Time.unscaledTime<t.retry||t.o.ServedFoodInAir!=null||t.o.ServedBeverageInAir!=null||
                    MetaMystia.Patch.WorkSceneServePannelPatch.PanelDeskCode==t.o.DeskCode)continue;
                var fixedFood=t.o.ServFood?.Pointer??IntPtr.Zero;
                var fixedDrink=t.o.ServBeverage?.Pointer??IntPtr.Zero;
                if(penaltyNight&&!ReferenceEquals(t.pan,null)&&!InstalledPan(t.pan)){
                    t.pan=null;Defer(t,"原厨具已移除，重查现货和可用厨具");continue;}
                if(t.work!=null&&(t.foodAtPlan!=fixedFood||t.drinkAtPlan!=fixedDrink||t.plannedTasting!=t.tasting)){
                    if(!t.work.IsCompleted)continue;
                    if(t.pan!=null){
                        if(t.pan.Phase==Phase.Cooking)continue;
                        if(t.pan.Phase==Phase.Finished&&t.pan.Result?.Id==t.meal.food){
                            try{if(!Walk.Adjacent(t.pan.GridPosition))return;}catch(Walk.NoRoute){t.retry=Time.unscaledTime+1;continue;}
                            t.pan.Extract((Action<Sellable>)(v=>IzakayaConfigure.Instance.StoreFood(v,-1)));
                        }
                        t.pan=null;
                    }
                    t.rejected.Clear();t.finished=null;
                    t.preview=null;t.preferPreview=false;
                    t.work=null;t.meal=null;
                }
                if(t.work==null){
                    if(line.Any(a=>a.work!=null&&!a.work.IsCompleted))continue;
                    t.previewCooker=IntPtr.Zero;
                    t.tryingSparrow=false;
                    t.foodAtPlan=fixedFood;t.drinkAtPlan=fixedDrink;
                    t.plannedTasting=t.tasting;
                    bool urgent=!t.tasting.HasValue&&!riceNight&&(t.attempts>0||Time.time-t.since>=6f);
                    t.stockItem=null;t.wineItem=null;t.checkedPan=IntPtr.Zero;t.prepared=null;t.busySince=-1;
                    bool checkAll=urgent&&LiveSnapshot.Balance(t.g,t.o)<7;
                    t.snap=new();var input=t.snap.Capture(t.g,t.o,t.tasting,penaltyNight||urgent&&!checkAll,penaltyNight);input.Rejected=new(t.rejected);input.RiceOnly=riceNight;
                    input.PreferReady=t.fastPlan=urgent;
                    if(!t.tasting.HasValue&&!riceNight&&!penaltyNight){
                        if(t.actorLabel!=null)RunTimeAlbum.GetCharacterKizuna(t.actor,out _,out t.bond);
                        input.BondLevel=t.bond;input.Round=t.round=Math.Max(1,t.g.AllOrdersData.ToArray().Length);
                        input.ObservedCook=new(t.observedCook);
                        for(int i=0;i<input.Ready.Count;i++){var (f,v)=input.Ready[i];if(t.snap.variants[f.Id][v]==null&&t.observedBase.TryGetValue(f.Id,out var real))input.Ready[i]=(real,v);}
                        for(int i=0;i<input.Drinks.Count&&fixedDrink==IntPtr.Zero;i++)if(t.observedDrinks.TryGetValue(input.Drinks[i].Id,out var real))input.Drinks[i]=real;
                    }
                    if(t.tasting.HasValue)t.input=input;
                    if(riceNight){input.WineHates=LiveSnapshot.Tags(t.g.HateBevTags);t.input=input;}
                    bool penalty=penaltyNight;
                    t.work=Task.Run(()=>penalty?PenaltyPlanner.Solve(input):RevenuePlanner.Solve(input));continue;
                }
                if(!t.work.IsCompleted)continue;
                if(t.meal==null){
                    var a=t.work.GetAwaiter().GetResult();
                    if(riceNight&&(a.error!=null||t.preferPreview&&a.mode=="cook")){
                        if(t.preview==null){t.preview=PreviewMeals(t).GetEnumerator();t.previewCount=0;}
                        var clock=System.Diagnostics.Stopwatch.StartNew();
                        for(int n=0;n<6;n++){
                            if(!t.preview.MoveNext()){
                                Defer(t,$"已补查 {t.previewCount} 组；"+(t.failedSparrow.Count>0?"本单夜雀台未产出带标记的饭团":t.tryingSparrow?"夜雀台也未找到预算内预计4分搭配":"没有可尝试的夜雀料理台或配方"));break;
                            }
                            t.previewCount++;
                            if(t.preview.Current!=null){a=t.preview.Current;t.preview.Dispose();t.preview=null;t.reason=null;break;}
                            t.reason=$"{(t.tryingSparrow?"正在检查夜雀料理台":"正在按实际成菜补查")}：已试 {t.previewCount} 组";
                            if(clock.ElapsedMilliseconds>=2)break;
                        }
                        if(t.work==null||t.preview!=null)continue;
                    }
                    t.meal=a;
                    if(a.error!=null){if(!penaltyNight&&TrySendHome(t))return;Defer(t,a.error);continue;}
                    t.brokeSince=-1;
                    t.reason=null;
                    long balance=LiveSnapshot.Balance(t.g,t.o);
                    var priceFood=t.o.ServFood??(a.mode=="stock"?t.snap.variants[a.food][a.variant]:null)??DataBaseCore.RefFood(a.food);
                    long price=(long)priceFood.TrueValue+(t.o.ServBeverage??DataBaseCore.RefBeverage(a.drink)).TrueValue;
                    if(!riceNight&&!t.tasting.HasValue&&a.mode!="fallback")price=a.quote;
                    Observe(()=>Record(t.g,t.o,"plan",new{assistant=mode,choice=a.mode,a.food,a.drink,a.extras,price,balance}));
                    if(t.attempts==0||mode=="suggest")Say($"{t.o.DeskCode} 桌 {t.g.OnGetGuestName()}：初始 {t.g.MaxFundCarry}，余额 {balance}，{(penaltyNight?"惩罚专场·预计黑评":t.tasting.HasValue?(a.tastingRank.pink?"任务试吃·预计粉评":"任务试吃·优先指定菜"):riceNight?"饭团专场":a.mode=="fallback"?"保底套餐":t.bond>=5?"Lv5 原定价":$"未满好感·含本轮预计 {RevenuePlanner.ExpectedRemaining(t.round):F1} 单，目标 {(long)(balance/RevenuePlanner.ExpectedRemaining(t.round))} 円")}，合计 {price} 円，"+
                        $"{DataBaseCore.RefFood(a.food).Text.Name}＋{DataBaseCore.RefBeverage(a.drink).Text.Name}，"+
                        $"{a.mode}，加料：{string.Join("、",a.extras.Select(i=>DataBaseCore.RefIngredient(i).Text.Name))}");
                    if(mode=="suggest"){t.done=true;continue;}
                }
                if(!riceNight&&!t.tasting.HasValue&&!t.fastPlan&&t.meal.recipe.HasValue&&t.pan==null&&t.finished==null&&Time.time-t.since>=6f){
                    Defer(t,"已等待六秒且还未开锅，优先检查可直接送的现货");continue;
                }
                try{if(Advance(t)){TrackMove(slot);return;}}catch(Walk.NoRoute){t.reason="路线暂不可达，稍后绕行";t.retry=Time.unscaledTime+0.75f;}
            }
            if(!penaltyNight&&!repelNormals&&mode=="on"&&CollectOrdinary(null))return;
            Walk.Stop();
        }catch(Exception e){Stop();Say("已停止，不自动重试："+e.GetBaseException().Message);}
    }
    static bool TrySendHome(Ticket t){
        var g=t.g;var o=t.o;
        if(mode!="on"||riceNight||!Allowed()||t.tasting.HasValue||t.actorLabel==null||o.FreeOrder||
            !Current(t)||g.ControllType!=GuestsManager.GuestType.Special||g.OrderingGuest?.Id!=t.actor||
            t.pan!=null||t.finished!=null||o.ServFood!=null||o.ServBeverage!=null||o.ServedFoodInAir!=null||o.ServedBeverageInAir!=null||
            LiveSnapshot.Balance(g,o)>=7||RunTimeScheduler.ContainsSpecialNPCServeInWorkMission(t.actor,out _)||
            !g.CanBeRepelled||!GuestsManager.Instance.CheckCanPlayerRepelGuest(o.DeskCode)){t.brokeSince=-1;return false;}
        if(t.brokeSince<0){t.brokeSince=Time.time;return false;}
        if(Time.time-t.brokeSince<3)return false;
        int desk=o.DeskCode;
        GuestsManager.Instance.PlayerRepell(desk);t.done=true;
        Say($"{desk} 桌余额不足 7 円且重复配餐无解，已按游戏规则发起送客。");return true;
    }
    static bool Affordable(Ticket t,Sellable food,Sellable drink){
        return (t.meal.mode!="fallback"||food.Id==7&&drink.Id==0)
            &&(long)food.TrueValue+drink.TrueValue<=LiveSnapshot.Balance(t.g,t.o)-t.meal.reserve;
    }
    static bool Compatible(Ticket t,Sellable food,Sellable drink,bool planningOnSparrow=false){
        if(riceNight&&(food.Id!=RevenuePlanner.RiceBall||t.meal.mode=="fallback"))return false;
        if(!Affordable(t,food,drink))return false;
        if(penaltyNight){
            var tags=LiveSnapshot.Tags(food.Tags).ToHashSet();
            return !tags.Contains(GameData.Profile.SparrowSeries.SPARROW_SERIES_TAG_ID)&&
                RevenuePlanner.TastingRank(LiveSnapshot.Preferences(t.g,t.o),tags,LiveSnapshot.Tags(drink.Tags)).Item2<=0;
        }
        if(t.tasting.HasValue)return food.Id==t.tasting&&RevenuePlanner.TastingRank(t.input,
            LiveSnapshot.Tags(food.Tags).ToHashSet(),LiveSnapshot.Tags(drink.Tags)).CompareTo(t.meal.tastingRank)>=0;
        if(riceNight){
            var check=new MenuInput{FoodTag=t.o.RequestFoodTag,DrinkTag=t.o.RequestBeverageTag,
                Likes=LiveSnapshot.Tags(t.g.EvaluateLikeFoodTags),Hates=LiveSnapshot.Tags(t.g.EvaluateHateFoodTags),
                Wine=LiveSnapshot.Tags(t.g.LikeBevTags),WineHates=LiveSnapshot.Tags(t.g.HateBevTags)};
            var tags=LiveSnapshot.Tags(food.Tags);
            return RicePreview.Score(tags,LiveSnapshot.Tags(drink.Tags),check,
                t.meal.mode=="sparrow"&&(planningOnSparrow||tags.Contains(GameData.Profile.SparrowSeries.SPARROW_SERIES_TAG_ID)))>=4;
        }
        if(t.meal.mode=="fallback")return true;
        return RevenuePlanner.TastingRank(LiveSnapshot.Preferences(t.g,t.o),LiveSnapshot.Tags(food.Tags).ToHashSet(),LiveSnapshot.Tags(drink.Tags)).Item1;
    }
    static bool RejectActual(Ticket t,Sellable food,Sellable drink,string stage){
        var a=t.meal;
        if(!riceNight&&!t.tasting.HasValue){
            if(t.o.ServBeverage==null)t.observedDrinks[drink.Id]=new(drink.Id,drink.TrueValue,LiveSnapshot.Tags(drink.Tags));
            if(food!=null){
                var real=new Item(food.Id,food.TrueValue,LiveSnapshot.Tags(food.Tags));
                if(a.recipe.HasValue)t.observedCook[RevenuePlanner.CookKey(a.recipe.Value,a.extras)]=real;
                else if(t.o.ServFood==null&&t.snap.variants[a.food][a.variant]==null)t.observedBase[a.food]=real;
            }
        }
        string reason=food==null?"未得到成菜":food.Id!=a.food?$"成品 #{food.Id} 与方案不符":
            !Affordable(t,food,drink)?$"实际合价 {(long)food.TrueValue+drink.TrueValue} 超出可用预算":
            $"实际标签未达目标（菜命中={LiveSnapshot.Tags(food.Tags).Contains(t.o.RequestFoodTag)}，酒命中={LiveSnapshot.Tags(drink.Tags).Contains(t.o.RequestBeverageTag)}）";
        return Defer(t,stage+"："+reason,true);
    }
    static bool Defer(Ticket t,string why,bool reject=false){
        var a=t.meal;
        t.preview?.Dispose();t.preview=null;
        if(riceNight&&reject)t.preferPreview=true;
        if(reject&&a!=null)t.rejected.Add((a.mode=="sparrow"?"sparrow:":"")+RevenuePlanner.Key(a.food,a.drink,a.variant,a.recipe,a.extras));
        if(t.reason!=why){journal.LogInfo($"desk={t.o.DeskCode} replan: {why}; food={a?.food} drink={a?.drink}");
            if(t.attempts==0)Say($"{t.o.DeskCode} 桌：{why}。助手仍在运行，将自动重选；详情可用 status 查看。");}
        t.reason=why;t.attempts++;t.retry=Time.unscaledTime+(riceNight||t.tasting.HasValue?Math.Min(10f,t.attempts*0.5f):reject?0.1f:Math.Min(2f,t.attempts*0.4f));
        t.work=null;t.meal=null;t.finished=null;t.snap=null;return false;
    }
    static bool InstalledPan(CookController pan){
        if(pan==null||pan.Cooker==null)return false;
        foreach(var kv in CookSystemManager.Instance.AllCookers)
            if(kv.Value!=null&&kv.Value.Pointer==pan.Pointer)return true;
        return false;
    }
    static bool Advance(Ticket t){
        var a=t.meal;
        var existingFood=t.o.ServFood;var existingDrink=t.o.ServBeverage;
        if(t.pan==null&&existingDrink==null && LiveSnapshot.Count(RunTimeStorage.Beverages,a.drink)<=0)return Defer(t,"酒水已用完");
        var d=existingDrink??(t.wineItem??=DataBaseCore.AsNewBeverage(a.drink));
        Sellable f;
        if(existingFood!=null){
            if(a.mode!="stock"||a.food!=existingFood.Id)return Defer(t,"已上桌的料理无法匹配新方案");
            f=existingFood;
        }else if(a.mode=="stock"){
            var stored=t.snap.variants[a.food][a.variant];
            if(stored==null && LiveSnapshot.Count(RunTimeStorage.Foods,a.food)<=0 ||
                stored!=null&&!IzakayaConfigure.Instance.StoredFoods.Contains(stored))return Defer(t,"选中成品已被取走");
            f=stored??(t.stockItem??=DataBaseCore.AsNewFood(a.food));
        }else{
            if(t.pan==null && t.finished==null){
                var r=DataBaseCore.RefRecipe(a.recipe.Value);
                CookController pan=null;
                foreach(var kv in CookSystemManager.Instance.AllCookers){
                    var c=kv.Value;
                    if(c!=null&&(t.previewCooker==IntPtr.Zero||c.Pointer==t.previewCooker)&&c.Cooker!=null&&c.Cooker.Type==r.CookerType&&
                        (!t.unreachablePans.TryGetValue(c.Pointer,out float until)||until<=Time.unscaledTime)&&
                        (!penaltyNight||c.Cooker.Series!=Cooker.CookerSeries.Sparrow)&&(a.mode!="sparrow"||c.Cooker.Series==Cooker.CookerSeries.Sparrow)&&c.Phase==Phase.Idle&&c.CouldCookerOpen){
                        if(pan==null||c.Pointer==t.checkedPan)pan=c;
                        if(c.Pointer==t.checkedPan)break;
                    }
                }
                if(pan==null){
                    t.reason=a.mode=="sparrow"?"等夜雀料理台空闲":"等可用厨具";
                    if(t.busySince<0)t.busySince=Time.unscaledTime;
                    if(!riceNight&&!t.tasting.HasValue&&Time.unscaledTime-t.busySince>=1.5f)return Defer(t,"厨具持续占用，改查现货及空闲厨具");
                    return false;
                }
                t.busySince=-1;
                var needed=LiveSnapshot.Tags(r.Ingredients).Concat(a.extras).GroupBy(i=>i).ToArray();
                if(needed.Any(q=>LiveSnapshot.Count(RunTimeStorage.Ingredients,q.Key)<q.Count()))return Defer(t,"食材不足");
                bool newPan=t.checkedPan!=pan.Pointer||t.prepared==null;
                var prepared=newPan?new Combo(r,a.extras).GetResult(pan.Cooker):t.prepared;
                if(newPan){
                    if(prepared==null||prepared.Id!=a.food||!Compatible(t,prepared,d,a.mode=="sparrow"))return RejectActual(t,prepared,d,"开锅前复核");
                    t.checkedPan=pan.Pointer;t.prepared=prepared;
                }
                try{if(!Walk.Adjacent(pan.GridPosition))return true;}
                catch(Walk.NoRoute){t.unreachablePans[pan.Pointer]=Time.unscaledTime+3;throw;}
                if(!newPan){
                    prepared=new Combo(r,a.extras).GetResult(pan.Cooker);
                    if(prepared==null||prepared.Id!=a.food||!Compatible(t,prepared,d,a.mode=="sparrow"))return RejectActual(t,prepared,d,"开锅时复核");
                }
                foreach(var q in needed)foreach(var id in q)RunTimeStorage.IngredientOut(id,false);
                t.prepared=prepared;t.pan=pan;
                pan.SetCook(prepared,r,true);
                if(pan.Phase==Phase.Loaded)pan.StartCookCountDown(1f,true);
                if(penaltyNight&&pan.Phase!=Phase.Cooking&&pan.Phase!=Phase.Finished){
                    t.done=true;Say($"{t.o.DeskCode} 桌的厨具未确认开火，已暂停此单以免重复扣料；请手动查看锅，其他桌继续。");return false;}
                if(pan.Phase!=Phase.Cooking&&pan.Phase!=Phase.Finished)
                    throw new InvalidOperationException("厨具未确认开火，请手动检查该锅");
                return true;
            }
            if(t.finished==null){
                if(t.pan.Phase==Phase.Cooking){if(penaltyNight)t.reason="等待游戏完成烹饪（封锁或暂停时继续处理其他桌）";return false;}
                if(t.pan.Phase!=Phase.Finished||t.pan.ChosenRecipe?.Id!=a.recipe||t.pan.Result?.Id!=a.food){
                    t.pan=null;return Defer(t,"锅中料理已变化");}
                if(penaltyNight&&!t.pan.CouldCookerOpen){t.reason="成品暂被封锁，等待可取餐";return false;}
                if(!Walk.Adjacent(t.pan.GridPosition))return true;
                // Store the actual extracted item immediately; stopping never strands it in plugin memory.
                t.pan.Extract((Action<Sellable>)(v=>{IzakayaConfigure.Instance.StoreFood(v,-1);t.finished=v;}));
                if(t.finished==null)throw new InvalidOperationException("未收到出锅回执");
                if(a.mode=="sparrow"&&!LiveSnapshot.Tags(t.finished.Tags).Contains(GameData.Profile.SparrowSeries.SPARROW_SERIES_TAG_ID)){
                    t.failedSparrow.Add(t.pan.Pointer);t.pan=null;
                    return Defer(t,"出锅未带夜雀标记，饭团已入保温箱；本单不再用同一台试做",false);
                }
                t.pan=null;return true;
            }
            f=t.finished;
            if(!IzakayaConfigure.Instance.StoredFoods.Contains(f))return Defer(t,"刚出锅的料理已被取走");
        }
        if(!Compatible(t,f,d))return RejectActual(t,f,d,"送餐前复核");
        if(!Delivery.Ready(t.o.DeskCode))return true;
        if(!Current(t)||(t.o.ServFood?.Pointer??IntPtr.Zero)!=t.foodAtPlan||
            (t.o.ServBeverage?.Pointer??IntPtr.Zero)!=t.drinkAtPlan)return false;
        t.done=true;
        var special=t.finished!=null||(a.mode=="stock"&&t.snap.variants[a.food][a.variant]!=null);
        if(existingFood==null){
            if(special)IzakayaConfigure.Instance.RemoveStoredFood(f,-1);
            else RunTimeStorage.FoodOut(f.Id,false);
        }
        if(existingDrink==null)RunTimeStorage.BeverageOut(d.Id,false);
        var expected=t.plannedTasting;
        var shift=tastingShift;
        Delivery.Send(t.g,t.o,existingFood==null?f:null,existingDrink==null?d:null,expected.HasValue?actual=>{
            if(actual!=expected||tastingShift!=shift||!tasted.Add((t.actor,actual)))return;
            try{
                if(RunTimeScheduler.ContainsSpecialNPCServeInWorkMission(t.actor,out int pending)&&pending==actual&&
                    !RunTimeScheduler.TryTriggerServeMission(t.actorLabel,actual))
                    Say($"指定菜已送达；游戏未确认试吃任务，请检查任务栏。此晚不会重复投喂。");
            }catch(Exception e){journal.LogWarning("试吃已送达，任务状态未确认："+e.Message);}
        }:null);
        return true;
    }
}
