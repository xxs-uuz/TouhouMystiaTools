using System;

namespace Mystia.Service;

internal sealed class ThrowLease {
    internal bool Enabled { get; private set; }
    Action cancel;
    long generation;

    internal void Enable()=>Enabled=true;
    internal void Refresh(bool sameShift,bool nativeActive,Func<Action,Action> start){
        if(!Enabled)return;
        if(!sameShift){Stop();return;}
        if(nativeActive||cancel!=null)return;
        long token=++generation;
        var release=start(()=>{
            if(token!=generation)return;
            ++generation;cancel=null;
        });
        if(token==generation)cancel=release??throw new InvalidOperationException("游戏没有返回本次远投的取消回执");
    }
    internal void Stop(){
        Enabled=false;++generation;
        var release=cancel;cancel=null;
        release?.Invoke();
    }
}
