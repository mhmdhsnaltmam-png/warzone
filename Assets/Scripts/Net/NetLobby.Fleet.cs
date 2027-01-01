using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace WarZone.Net
{
    public partial class NetLobby
    {
        const string FleetMessage="wz_fleet_1";
        const byte RequestShot=0, ShowShot=1, DownDrone=2, Stock=3, NoDrone=4, OwnShot=5, AirHit=6, AirMiss=7, SelectedShot=8;

        // Select by the centre of the operator's view, not by world distance.
        internal static bool ViewDrone(Camera camera,out ulong id,out Vector3 point)
        {
            id=default;
            point=default;
            if(!InRoom || !inst || !inst.nm || !camera) return false;
            var eye=camera.transform;
            float best=float.NegativeInfinity;
            foreach(var pair in inst.puppets)
            {
                if(pair.Key==inst.nm.LocalClientId || !DronePosition(pair.Key,out var pos)) continue;
                var delta=pos-eye.position;
                if(delta.sqrMagnitude<.001f) continue;
                float score=Vector3.Dot(eye.forward,delta.normalized);
                if(score<=best) continue;
                best=score;
                point=pos;
                id=pair.Key;
            }
            return !float.IsNegativeInfinity(best);
        }

        bool AtLauncher(ulong user,byte slot)
        {
            if(slot>0 && user==nm.LocalClientId)
                return GameUI.Instance && GameUI.Instance.AtDefence(slot);
            return CanBoardJet(user,Fleet.Points[slot]);
        }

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
            if(!inst.puppets.TryGetValue(id,out var p) || p.airMode!=2 || p.intercepted || !p.rp ||
                !p.rp.Alive || Time.unscaledTime-p.last>1f) return false;
            pos=p.remoteControl ? p.dronePos : p.pos;
            return true;
        }

        internal static void FireStation(byte slot,byte building,WeaponSystem local,ulong selected=0)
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
            if(inst.nm.IsServer) inst.AuthorizeShot(inst.nm.LocalClientId,slot,building,selected);
            else inst.SendFleet(NetworkManager.ServerClientId,slot==0?RequestShot:SelectedShot,slot,building,selected);
        }

        void AuthorizeShot(ulong user,byte slot,byte building,ulong selected)
        {
            var f=Fleet.Live;
            if(!f || !f.built[slot] || !AtLauncher(user,slot) ||
                f.rounds[slot]==0 || Time.time<f.ready[slot]) return;
            // Zero is a valid pilot ID (the host). Never substitute another drone.
            ulong pilot=slot==0 ? user : selected;
            if(slot!=0 && (pilot==user || !nm.ConnectedClients.ContainsKey(pilot) ||
                !DronePosition(pilot,out _)))
            {
                if(user==nm.LocalClientId) Toast("فُقد الهدف");
                else SendFleet(user,NoDrone,slot,0,0);
                return;
            }
            f.rounds[slot]--;
            f.ready[slot]=Time.time+(slot==0?2:4);
            foreach(ulong id in nm.ConnectedClientsIds)
                if(id!=nm.LocalClientId) SendFleet(id,slot!=0 && user==id ? OwnShot : ShowShot,slot,building,pilot);
            f.StartCoroutine(f.Fly(slot,building,pilot,roomWeapons,true,user==nm.LocalClientId));
        }

        void HideIntercepted(ulong pilot)
        {
            if(!puppets.TryGetValue(pilot,out var puppet) || puppet.airMode!=2) return;
            puppet.intercepted=true;
            if(puppet.air) puppet.air.SetActive(false);
        }

        internal static void ResolveIntercept(ulong id,byte slot,byte shot,bool reached)
        {
            if(!inst || !inst.nm || !inst.nm.IsServer || !InRoom || inst.roundEnding) return;
            Vector3 point=default;
            bool hit=reached && DronePosition(id,out point);
            foreach(ulong peer in inst.nm.ConnectedClientsIds)
                if(peer!=inst.nm.LocalClientId)
                    inst.SendFleet(peer,hit?AirHit:AirMiss,slot,shot,id,point);
            if(hit) inst.HideIntercepted(id);
            Fleet.Live.FinishIntercept(slot,shot,point,hit);
            if(!hit) return;
            if(id==inst.nm.LocalClientId) inst.uavRef.Intercept();
            else inst.SendFleet(id,DownDrone,0,0,id);
        }

        void SyncFleet(ulong id)
        {
            if(Fleet.Live)
                for(byte i=0;i<Fleet.Points.Length;i++) SendFleet(id,Stock,i,0,0);
        }

        void SendFleet(ulong to,byte action,byte slot,byte building,ulong pilot,Vector3 point=default)
        {
            using(var w=new FastBufferWriter(32,Allocator.Temp))
            {
                w.WriteValueSafe(roundId);
                w.WriteValueSafe(action);
                w.WriteValueSafe(slot);
                w.WriteValueSafe(building);
                w.WriteValueSafe(Fleet.Live.rounds[slot]);
                w.WriteValueSafe(pilot);
                if(action==AirHit) w.WriteValueSafe(point);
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
                if(!roundEnding && ((action==RequestShot && slot==0) || (action==SelectedShot && slot>0)))
                    AuthorizeShot(sender,slot,building,pilot);
                return;
            }
            if(sender!=NetworkManager.ServerClientId) return;
            if(action==Stock || action==ShowShot || action==OwnShot) Fleet.Live.rounds[slot]=remaining;
            if(roundEnding) return;
            if((action==AirHit || action==AirMiss) && slot>0 && building<10)
            {
                Vector3 point=default;
                if(action==AirHit)
                {
                    if(!r.TryBeginRead(12)) return;
                    r.ReadValueSafe(out point);
                    HideIntercepted(pilot);
                }
                Fleet.Live.FinishIntercept(slot,building,point,action==AirHit);
                return;
            }
            if(action==ShowShot || action==OwnShot)
            {
                Fleet.Live.ready[slot]=Time.time+(slot==0?2:4);
                Fleet.Live.StartCoroutine(Fleet.Live.Fly(slot,building,pilot,null,false,slot==0 ? pilot==nm.LocalClientId : action==OwnShot));
            }
            if(action==DownDrone && pilot==nm.LocalClientId && uavRef) uavRef.Intercept();
            if(action==NoDrone) Toast("لا توجد مسيّرة معادية في الجو");
        }
    }
}
