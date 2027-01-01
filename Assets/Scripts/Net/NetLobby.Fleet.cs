using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace WarZone.Net
{
    public partial class NetLobby
    {
        const string FleetMessage="wz_fleet_1";
        const byte RequestShot=0, ShowShot=1, DownDrone=2, Stock=3, NoDrone=4;

        internal static bool DronePosition(ulong id,out Vector3 pos)
        {
            pos=default;
            if(!InRoom || !inst || inst.roundEnding || !inst.nm) return false;
            if(id==inst.nm.LocalClientId)
            {
                if(!inst.uavRef || !inst.uavRef.Flying) return false;
                pos=inst.uavRef.transform.position;
                return true;
            }
            if(!inst.puppets.TryGetValue(id,out var p) || p.airMode!=2 || !p.rp ||
                !p.rp.Alive || Time.unscaledTime-p.last>1f) return false;
            pos=p.remoteControl ? p.dronePos : p.pos;
            return true;
        }

        internal static void FireStation(byte slot,byte building,WeaponSystem local)
        {
            if(!Fleet.Live || slot>=Fleet.Points.Length || building>=GameBootstrap.Layout.Length) return;
            if(!InRoom)
            {
                if(slot!=0) { Toast("لا توجد مسيّرة معادية في الجو"); return; }
                if(!Fleet.Live.built[0] || Fleet.Live.rounds[0]==0 || Time.time<Fleet.Live.ready[0]) return;
                Fleet.Live.rounds[0]--;
                Fleet.Live.ready[0]=Time.time+2;
                Fleet.Live.StartCoroutine(Fleet.Live.Fly(0,building,0,local,true,true));
                return;
            }
            if(!inst || !inst.nm || !inst.nm.IsListening || inst.roundEnding) return;
            if(inst.nm.IsServer) inst.AuthorizeShot(inst.nm.LocalClientId,slot,building);
            else inst.SendFleet(NetworkManager.ServerClientId,RequestShot,slot,building,0);
        }

        void AuthorizeShot(ulong user,byte slot,byte building)
        {
            var f=Fleet.Live;
            if(!f || !f.built[slot] || !CanBoardJet(user,Fleet.Points[slot]) ||
                f.rounds[slot]==0 || Time.time<f.ready[slot]) return;
            // The existing ID field carries the firing player for carrier shots only.
            ulong pilot=slot==0 ? user : 0UL;
            if(slot!=0)
            {
                float best=float.PositiveInfinity;
                foreach(ulong id in nm.ConnectedClientsIds)
                {
                    if(id==user || !DronePosition(id,out var p)) continue;
                    float d=(p-Fleet.Points[slot]).sqrMagnitude;
                    if(d<best) { best=d; pilot=id; }
                }
                if(float.IsPositiveInfinity(best))
                {
                    if(user==nm.LocalClientId) Toast("لا توجد مسيّرة معادية في الجو");
                    else SendFleet(user,NoDrone,slot,0,0);
                    return;
                }
            }
            f.rounds[slot]--;
            f.ready[slot]=Time.time+2;
            foreach(ulong id in nm.ConnectedClientsIds)
                if(id!=nm.LocalClientId) SendFleet(id,ShowShot,slot,building,pilot);
            f.StartCoroutine(f.Fly(slot,building,pilot,roomWeapons,true,slot==0 && user==nm.LocalClientId));
        }

        internal static void ConfirmIntercept(ulong id)
        {
            if(!DronePosition(id,out var p) || !inst.nm.IsServer) return;
            Fx.FleetBlast(p,true);
            Sfx.Play("uav_impact",p,1f,1f,.9f);
            NetWorldSync.FleetImpact(p,true);
            if(id==inst.nm.LocalClientId) inst.uavRef.Intercept();
            else inst.SendFleet(id,DownDrone,0,0,id);
        }

        void SyncFleet(ulong id)
        {
            if(Fleet.Live)
                for(byte i=0;i<Fleet.Points.Length;i++) SendFleet(id,Stock,i,0,0);
        }

        void SendFleet(ulong to,byte action,byte slot,byte building,ulong pilot)
        {
            using(var w=new FastBufferWriter(16,Allocator.Temp))
            {
                w.WriteValueSafe(roundId);
                w.WriteValueSafe(action);
                w.WriteValueSafe(slot);
                w.WriteValueSafe(building);
                w.WriteValueSafe(Fleet.Live.rounds[slot]);
                w.WriteValueSafe(pilot);
                nm.CustomMessagingManager.SendNamedMessage(FleetMessage,to,w,NetworkDelivery.ReliableSequenced);
            }
        }

        void ReceiveFleet(ulong sender,FastBufferReader r)
        {
            if(!InRoom || !Fleet.Live || !r.TryBeginRead(16)) return;
            r.ReadValueSafe(out uint epoch);
            r.ReadValueSafe(out byte action);
            r.ReadValueSafe(out byte slot);
            r.ReadValueSafe(out byte building);
            r.ReadValueSafe(out byte remaining);
            r.ReadValueSafe(out ulong pilot);
            if(epoch!=roundId || slot>=Fleet.Points.Length || building>=GameBootstrap.Layout.Length) return;
            if(nm.IsServer)
            {
                if(action==RequestShot && !roundEnding) AuthorizeShot(sender,slot,building);
                return;
            }
            if(sender!=NetworkManager.ServerClientId) return;
            if(action==Stock || action==ShowShot) Fleet.Live.rounds[slot]=remaining;
            if(roundEnding) return;
            if(action==ShowShot)
            {
                Fleet.Live.ready[slot]=Time.time+2;
                Fleet.Live.StartCoroutine(Fleet.Live.Fly(slot,building,pilot,null,false,slot==0 && pilot==nm.LocalClientId));
            }
            if(action==DownDrone && pilot==nm.LocalClientId && uavRef) uavRef.Intercept();
            if(action==NoDrone) Toast("لا توجد مسيّرة معادية في الجو");
        }
    }
}
