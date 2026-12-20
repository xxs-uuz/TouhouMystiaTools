using System;
using System.Collections.Generic;
using NightScene.Tiles;
using UnityEngine;

namespace Mystia.Service;

internal static class Walk {
    static readonly Vector2Int[] directions={Vector2Int.right,Vector2Int.left,Vector2Int.up,Vector2Int.down};
    static NightScene.Input.WorkScenePlayerInputGenerator owner;
    static Vector2Int last,target,step;
    static readonly Queue<Vector2Int> route=new();
    internal static bool Moving=>owner!=null&&route.Count!=0;
    static float bestProgress;
    static readonly Dictionary<(Vector2Int,Vector2Int),float> blocked=new();
    internal static void Reset(){Stop();blocked.Clear();}
    static float changed;
    internal static void Stop(){
        if(owner!=null)owner.UpdateInputDirection(Vector2.zero);
        owner=null;route.Clear();
    }
    internal sealed class NoRoute:Exception {}
    static void Steer(NightScene.Input.WorkScenePlayerInputGenerator p,Vector2Int cell,Vector2Int dir){
        var grid=p.referenceGrid;
        var input=new Vector2(dir.x,dir.y);
        if(grid!=null){
            var world=p.transform.position;
            var actual=grid.WorldToCell(world);
            if(actual.x==cell.x&&actual.y==cell.y){
                var delta=grid.GetCellCenterWorld(actual)-world;
                var size=grid.cellSize;
                if(dir.x!=0&&size.y>0)input.y=ServiceTuning.CrossTrack(delta.y/size.y);
                if(dir.y!=0&&size.x>0)input.x=ServiceTuning.CrossTrack(delta.x/size.x);
            }
        }
        p.UpdateInputDirection(input.normalized);
    }
    internal static void Follow(){
        if(owner==null||route.Count==0)return;
        var current=owner.GridPosition;var cell=new Vector2Int(current.x,current.y);
        var next=route.Peek();
        if(next==cell){route.Dequeue();if(route.Count==0){Stop();return;}next=route.Peek();}
        var dir=next-cell;
        if(Math.Abs(dir.x)+Math.Abs(dir.y)!=1){Stop();return;}
        var now=Time.unscaledTime;
        var pos=owner.transform.position;
        float along=pos.x*dir.x+pos.y*dir.y;
        if(last!=cell||step!=dir||along>bestProgress+0.025f){
            last=cell;step=dir;changed=now;bestProgress=along;
        }else if(now-changed>0.7f){
            blocked[(cell,next)]=now+5f;Stop();return;
        }
        Steer(owner,cell,dir);
    }
    internal static bool Adjacent(Vector3Int destination){
        var p=NightScene.SceneManager.Instance.PlayerCharacter;
        var pos=p.GridPosition;
        var start=new Vector2Int(pos.x,pos.y);var goal=new Vector2Int(destination.x,destination.y);
        int Dist(Vector2Int a)=>Math.Abs(a.x-goal.x)+Math.Abs(a.y-goal.y);
        if(Dist(start)==1){Stop();return true;}
        var map=TileManager.Instance;
        float now=Time.unscaledTime;
        if(owner!=null&&target==goal&&route.Count!=0){Follow();return false;}
        route.Clear();
        var q=new Queue<Vector2Int>();
        var parent=new Dictionary<Vector2Int,Vector2Int>{{start,start}};q.Enqueue(start);
        while(q.Count>0 && parent.Count<=4096){
            var cell=q.Dequeue();
            if(Dist(cell)==1){
                var steps=new Stack<Vector2Int>();
                for(var n=cell;n!=start;n=parent[n])steps.Push(n);
                foreach(var n in steps)route.Enqueue(n);
                owner=p;target=goal;step=Vector2Int.zero;Follow();return false;
            }
            foreach(var dir in directions){
                var n=cell+dir;
                if(n==goal||blocked.TryGetValue((cell,n),out var until)&&until>now||
                    !map.AllAvailableAreas.Contains(n)||map.allColliders.Contains(n)||!parent.TryAdd(n,cell))continue;
                q.Enqueue(n);
            }
        }
        Stop();throw new NoRoute();
    }
}
