using System;

namespace Mystia.Service;

internal static class ServiceTuning {
    internal enum DrinkSource { None, DefaultTea, Stock }
    internal static DrinkSource OrdinaryDrink(int id,int stock)=>id==0?DrinkSource.DefaultTea:
        id>0&&stock>0?DrinkSource.Stock:DrinkSource.None;
    internal static float CookSeconds(float seconds,bool enabled,int state)=>
        enabled&&state==0&&seconds>0&&float.IsFinite(seconds)?seconds*0.4f:seconds;

    internal static float CrossTrack(float cells){
        float error=Math.Abs(cells);
        return error<=0.12f?0f:Math.Sign(cells)*Math.Min(0.55f,(error-0.12f)*1.6f);
    }
}
