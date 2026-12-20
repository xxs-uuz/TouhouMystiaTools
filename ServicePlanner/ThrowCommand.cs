using System;
using System.Linq;
using System.CommandLine;
using System.CommandLine.Invocation;
using MetaMystia;
using NightScene.EventUtility;
using UnityEngine;

namespace Mystia.Service;

public sealed partial class LiveService {
    static readonly ThrowLease throwBuff=new();
    static EventManager throwOwner;
    static int throwScene;
    static float nextThrowCheck;
    static int SceneHandle()=>UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;

    static void StopThrow(){
        try{throwBuff.Stop();}finally{throwOwner=null;}
    }
    static void UpdateThrow(){
        if(!throwBuff.Enabled)return;
        try{
            if(!Allowed(true)||throwOwner==null||EventManager.Instance!=throwOwner||SceneHandle()!=throwScene){StopThrow();return;}
            if(Time.unscaledTime<nextThrowCheck||GameFlow.InStory)return;
            nextThrowCheck=Time.unscaledTime+0.25f;
            var owner=throwOwner;
            throwBuff.Refresh(true,owner.ShouldPlayerThrowDeliver||owner.ShouldPlayerOpenThrowDeliverPanel,ended=>{
                owner.ThrowDeliver(3600,out var interrupt,(Il2CppSystem.Action)ended);
                if(interrupt==null)return null;
                return ()=>{if(owner!=null)interrupt.Invoke();};
            });
        }catch(Exception e){
            try{StopThrow();}catch(Exception cleanup){journal.LogWarning(cleanup.Message);}
            Say("远投开关已关闭："+e.GetBaseException().Message);
        }
    }
    static void RegisterThrow(RootCommand root){
        if(root.Children.OfType<IdentifierSymbol>().Any(s=>s.Aliases.Contains("mi-throw")))return;
        var arg=new Argument<string>("模式","on | off | status"){Arity=ArgumentArity.ExactlyOne};
        var cmd=new Command("mi-throw","单机营业：主角整晚远程投掷上菜");cmd.AddArgument(arg);
        cmd.SetHandler((InvocationContext ctx)=>{
            var value=ctx.ParseResult.GetValueForArgument(arg);
            if(value=="off")StopThrow();
            else if(value=="on"){
                if(!Allowed(true)||GameFlow.InStory||EventManager.Instance==null){Say("请在单机正式营业后开启远投。");return;}
                if(!throwBuff.Enabled){throwOwner=EventManager.Instance;throwScene=SceneHandle();nextThrowCheck=0;throwBuff.Enable();}
                UpdateThrow();if(!throwBuff.Enabled)return;
            }else if(value!="status"){Say("用法：/mi-throw on | off | status");return;}
            Say(throwBuff.Enabled?"常驻远投已开启，本晚有效。":"常驻远投已关闭，遵循游戏原有增益。");
        });
        root.AddCommand(cmd);
    }
}
