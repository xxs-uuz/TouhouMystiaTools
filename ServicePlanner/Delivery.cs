using System;
using System.Collections;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using GameData.Core.Collections;
using NightScene.GuestManagementUtility;
using NightScene.Tiles;
using NightScene.EventUtility;

namespace Mystia.Service;

internal static class Delivery {
    internal static bool Remote(int desk){
        var e=EventManager.Instance;
        return e!=null&&(e.ShouldPlayerThrowDeliver||e.ShouldPlayerOpenThrowDeliverPanel)&&
            !TileManager.Instance.ThrowDeliverExclusion.Contains(desk);
    }
    internal static bool Ready(int desk){
        if(Remote(desk)){Walk.Stop();return true;}
        return Walk.Adjacent(TileManager.Instance.GuestTables[desk].tablePosition);
    }
    // Debit once at dispatch. Already-launched items finish their flight even after /off.
    internal static void Send(GuestGroupController g,GuestsManager.OrderBase o,Sellable f,Sellable d,Action<int> served=null){
        bool remote=Remote(o.DeskCode);
        if(!remote){Land(g,o,f,d,served);return;}
        if(f!=null)o.ServedFoodInAir=f;if(d!=null)o.ServedBeverageInAir=d;
        var p=NightScene.SceneManager.Instance.PlayerCharacter;
        var target=TileManager.Instance.GuestTables[o.DeskCode].tableDisplayer.transform.position;
        IEnumerator Flight(){
            yield return p.ExecuteThrowDeliver((f??d).Text.Visual,target);
            var current=GuestsManager.Instance?.GetInDeskGuest(o.DeskCode);
            if(current?.Pointer!=g.Pointer||g.AllOrdersCount==0||g.PeekOrders()?.Pointer!=o.Pointer)yield break;
            if(f!=null&&o.ServedFoodInAir?.Pointer==f.Pointer)o.ServedFoodInAir=null;else f=null;
            if(d!=null&&o.ServedBeverageInAir?.Pointer==d.Pointer)o.ServedBeverageInAir=null;else d=null;
            if(f!=null||d!=null)Land(g,o,f,d,served);
        }
        p.StartCoroutine(Flight().WrapToIl2Cpp());
    }
    static void Land(GuestGroupController g,GuestsManager.OrderBase o,Sellable f,Sellable d,Action<int> served){
        var table=TileManager.Instance.GuestTables[o.DeskCode].tableDisplayer;
        if(f!=null&&o.ServFood==null){o.ServFood=f;table.SetFoodVisual(f.Text.Visual);}
        if(d!=null&&o.ServBeverage==null){o.ServBeverage=d;table.SetBeverageVisual(d.Text.Visual);}
        if(o.IsFullfilled){
            var food=o.ServFood?.Id;
            GuestsManager.Instance.EvaluateOrder(g,false,null);
            if(food.HasValue)served?.Invoke(food.Value);
        }
    }
}
