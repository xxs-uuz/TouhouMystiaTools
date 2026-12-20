using System;
using System.Collections.Generic;
using System.Linq;

namespace Mystia.Service;

internal sealed class QueuePolicy {
    internal record Slot(int Desk,IntPtr Guest,IntPtr Order,bool Rare,bool WaitingRare);
    readonly Dictionary<(int,IntPtr,IntPtr),long> sequence=new();
    readonly Dictionary<(int,IntPtr),float> waiting=new();
    long serial;
    internal bool Fifo{get;private set;}
    internal void Clear(){sequence.Clear();waiting.Clear();Fifo=false;serial=0;}
    internal Slot[] Scan(List<Slot> slots,float now,HashSet<IntPtr> tasting=null,Slot moving=null){
        var present=new HashSet<(int,IntPtr,IntPtr)>();
        var pending=new HashSet<(int,IntPtr)>();
        foreach(var s in slots){
            var seat=(s.Desk,s.Guest);
            if(s.WaitingRare){pending.Add(seat);waiting.TryAdd(seat,now);}
            if(s.Order==IntPtr.Zero)continue;
            var key=(s.Desk,s.Guest,s.Order);present.Add(key);
            if(!sequence.ContainsKey(key))sequence.Add(key,++serial);
        }
        foreach(var key in waiting.Keys.Where(k=>!pending.Contains(k)).ToArray())waiting.Remove(key);
        foreach(var key in sequence.Keys.Where(k=>!present.Contains(k)).ToArray())sequence.Remove(key);
        Fifo=waiting.Values.Any(start=>now-start>=10f);
        return slots.Where(s=>s.Order!=IntPtr.Zero).OrderByDescending(s=>tasting?.Contains(s.Order)==true)
            .ThenByDescending(s=>s==moving).ThenBy(s=>!Fifo&&!s.Rare)
            .ThenBy(s=>sequence[(s.Desk,s.Guest,s.Order)]).ToArray();
    }
}
