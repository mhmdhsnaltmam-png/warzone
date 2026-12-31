using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    // Pure layout and slot assignment, independently replayable without Unity rendering.
    internal static class CabinLayout
    {
        internal const int Capacity=4;
        internal static Vector3 Seat(int index)
        {
            int slot=Mathf.Clamp(index,0,Capacity-1);
            return new Vector3((slot&1)==0 ? -1.23f : 1.23f,0f,slot<2 ? 1.05f : -1.05f);
        }
        internal static float Yaw(int index)=>(index&1)==0 ? 90f : -90f;
        internal static void Assign(Dictionary<ulong,byte> seats,IReadOnlyList<ulong> connected,List<ulong> departed)
        {
            departed.Clear();
            foreach(var pair in seats)
            {
                bool present=false;
                for(int j=0;j<connected.Count;j++) if(connected[j]==pair.Key) { present=true; break; }
                if(!present) departed.Add(pair.Key);
            }
            foreach(var id in departed) seats.Remove(id);
            int used=0;
            foreach(var pair in seats) used|=1<<pair.Value;
            for(int j=0;j<connected.Count;j++)
            {
                ulong id=connected[j];
                if(seats.ContainsKey(id)) continue;
                for(byte seat=0;seat<Capacity;seat++)
                    if((used&(1<<seat))==0) { seats.Add(id,seat); used|=1<<seat; break; }
            }
        }
    }
}
