using System;
using System.Linq;
using System.Collections.Generic;
using System.CommandLine;
using System.CommandLine.Invocation;
using GameData.Core.Collections;
using GameData.Core.Collections.DaySceneUtility.Collections;
using GameData.RunTime.Common;
using GameData.RunTime.NightSceneUtility;
using MetaMystia;
using MetaMystia.Multiplayer;

namespace Mystia.Service;

public sealed partial class LiveService {
    static bool riceNight;
    static IEnumerable<Answer> PreviewMeals(Ticket t){
        var x=t.input;
        if(t.o.ServFood!=null)yield break;
        foreach(bool sparrow in new[]{false,true}){
        var wines=x.Drinks.Where(w=>sparrow||w.Tags.Contains(x.DrinkTag)).OrderBy(w=>w.Price).ToArray();
        if(wines.Length==0)continue;
        foreach(var r in x.Recipes.Where(r=>r.Food==RevenuePlanner.RiceBall)){
            var recipe=DataBaseCore.RefRecipe(r.Id);
            NightScene.CookingUtility.CookController pan=null;
            foreach(var kv in NightScene.CookingUtility.CookSystemManager.Instance.AllCookers){
                var c=kv.Value;if(c?.Cooker==null||c.Cooker.Type!=recipe.CookerType)continue;
                if(sparrow&&(c.Cooker.Series!=Cooker.CookerSeries.Sparrow||t.failedSparrow.Contains(c.Pointer)))continue;
                if(pan==null)pan=c;
                if(c.Phase==NightScene.CookingUtility.CookController.CookPhase.Idle&&c.CouldCookerOpen){pan=c;break;}
            }
            if(pan==null)continue;
            if(sparrow)t.tryingSparrow=true;
            foreach(var extras in RicePreview.Options(x,r).Take(512)){
                var result=new NightScene.UI.CookingUtility.WorkSceneCookingSelectionPannel.MatchedCookCombo(recipe,extras).GetResult(pan.Cooker);
                if(result!=null&&result.Id==RevenuePlanner.RiceBall){
                    var tags=LiveSnapshot.Tags(result.Tags);
                    foreach(var w in wines){
                        if((long)result.TrueValue+w.Price>x.Balance||RicePreview.Score(tags,w.Tags,x,sparrow)<4||
                            t.rejected.Contains((sparrow?"sparrow:":"")+RevenuePlanner.Key(result.Id,w.Id,0,r.Id,extras)))continue;
                        t.previewCooker=pan.Pointer;
                        yield return new Answer{mode=sparrow?"sparrow":"cook",food=result.Id,drink=w.Id,recipe=r.Id,extras=extras};yield break;
                    }
                }
                yield return null;
            }
        }
        }
    }
    static void RegisterRice(RootCommand root){
        void Add(string name,string description,string argument,Action<string> run){
            if(root.Children.OfType<IdentifierSymbol>().Any(s=>s.Aliases.Contains(name)))return;
            var arg=new Argument<string>(argument){Arity=ArgumentArity.ExactlyOne};
            var cmd=new Command(name,description);cmd.AddArgument(arg);
            cmd.SetHandler((InvocationContext c)=>{
                try{run(c.ParseResult.GetValueForArgument(arg));}
                catch(Exception e){Say("饭团指令未完成："+e.GetBaseException().Message);}
            });root.AddCommand(cmd);
        }
        Add("mi-rice","饭团专场：on | off | status","模式",RiceCommand);
        Add("mi-rice-add","单机白天：仅增加指定数量的成品饭团","数量",AddRice);
    }
    static void RiceCommand(string value){
        if(value=="status"){Say(riceNight?"饭团专场已开启。"+string.Join("；",line.Where(t=>t.reason!=null&&!t.done).Select(t=>$"{t.o.DeskCode}桌：{t.reason}")):"饭团专场已关闭。");return;}
        if(value=="off"){if(riceNight)Stop();Say("饭团专场已关闭。");return;}
        if(value!="on"){Say("用法：/mi-rice on | off | status");return;}
        if(riceNight){Say("饭团专场已开启。");return;}
        if(mode!="off"){Say("请先 /mi-auto off，再开启饭团专场。");return;}
        if(!Allowed(true)||GameFlow.InStory){Say("请在离线正式营业开始后开启饭团专场。");return;}
        var recipes=IzakayaConfigure.Instance?.DailyRecipes?.ToArray();
        if(recipes==null||recipes.Length==0||recipes.Any(r=>r==null||r.FoodID!=RevenuePlanner.RiceBall)){
            Say("专场未开启：准备页的菜谱只能放饭团，酒水可以正常选。");return;
        }
        riceNight=true;mode="on";Say("饭团专场已开启。稀客只送预算内预计粉评搭配；没有合适搭配时暂缓该桌。");
    }
    static void AddRice(string value){
        if(!int.TryParse(value,out int count)||count<1||count>300){Say("用法：/mi-rice-add 数量（1～300 的整数）");return;}
        if(GameSession.IsConnectingOrOnline||GameSession.IsInRoom||GameSession.HasLocalServer||
            GameFlow.LocalScene!=Common.UI.Scene.DayScene||!GameFlow.CharactersReady||GameFlow.InStory||
            Common.UI.UniversalGameManager.IsSwitchScene||RunTimeScheduler.CurrentGamePhase!=RunTimeScheduler.GamePhase.Day||
            DayScene.UI.RogueLike.RogueLikeRunTimeData.IsInRogueLike){Say("仅限普通单机白天，请等地图加载完毕、剧情结束后再补饭团。");return;}
        const int id=RevenuePlanner.RiceBall;
        if(RunTimeStorage.Foods==null||DataBaseCore.RefFood(id)==null){Say("饭团或库存尚未就绪。");return;}
        int before=LiveSnapshot.Count(RunTimeStorage.Foods,id);
        if(before>int.MaxValue-count){Say("库存数量过大，未增加饭团。");return;}
        RunTimeStorage.SendToStorage(new Product(Product.ProductType.Food,id,count,null),true);
        int after=LiveSnapshot.Count(RunTimeStorage.Foods,id);
        Say($"成品饭团库存：{before} → {after}（实际增加 {after-before}）。");
    }
}
