using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace WarZone.Net
{
    /// أحداث العالم التي يجب أن يراها كل من في الغرفة: الانفجارات، البراميل المنفجرة، ومكان الطائرة.
    /// اللاعب الذي يصنع الحدث يرسله للمضيف، والمضيف يوزعه على الباقين. الضرر لا يُرسل من هنا.
    public class NetWorldSync : MonoBehaviour
    {
        const string MsgToServer = "wz_ev_c";
        const string MsgToClients = "wz_ev_s";
        // Presentation only. Damage continues through NetHit, never through this event.
        const byte GrenadeFx=21;
        internal static void GrenadeBurst(Vector3 pos,byte kind) => Send(GrenadeFx,pos,kind);
        const byte Blast = 0, Barrel = 1, JetPark = 2, Hello = 3;

        const byte TrainingDrop = 8;
        internal static void TargetDown(Vector3 pos) => Send(TrainingDrop, pos, 4.4f);

        const byte SeatRequest = 4, SeatGrant = 5, SeatDenied = 6, SeatCancel = 7;
        const byte JetBusy = 9;
        // Host-originated only. Client requests remain excluded by the server allowlist.
        const byte NavalBlast=12, AirBlast=13;
        internal static void FleetImpact(Vector3 pos,bool air) => Send(air?AirBlast:NavalBlast,pos,0);
        const byte MissileLaunch = 10, MissileImpact = 11;
        internal static void UavLaunch(Vector3 pos) => Send(MissileLaunch, pos, 0f);
        internal static void UavImpact(Vector3 pos, float radius) => Send(MissileImpact, pos, radius);
        ulong? pilot;
        bool reserved;
        internal static bool RemoteFlight => instance != null && instance.reserved;
        float confirmBy;
        internal static bool AcceptFlight(ulong sender)
        {
            if (!HasSeat(sender)) return false;
            // Renew only when a valid pilot state arrives; an abandoned seat must expire.
            instance.confirmBy = Time.unscaledTime + 12f;
            return true;
        }

        void PublishSeat(NetworkManager nm, ulong owner)
        {
            pilot = owner;
            confirmBy = owner == nm.LocalClientId ? 0f : Time.unscaledTime + 6f;
            if (owner != nm.LocalClientId) JetFlight.Instance.SetTaken(true);
            SendToOthers(nm, owner, JetBusy, Vector3.zero, 0f);
        }

        internal static void ResetJet(bool online)
        {
            var plane = JetFlight.Instance;
            if (instance)
            {
                instance.pilot = null;
                instance.pendingCall=0;
                System.Array.Clear(instance.operators,0,DroneLimit);
                instance.confirmBy = 0f;
                instance.reserved = false;
            }
            NetLobby.HideFlightReplica();
            if (plane) plane.ResetParking(online);
        }

        void ReturnSeat(NetworkManager nm)
        {
            NetLobby.HideFlightReplica();
            ulong previous = pilot.Value;
            pilot = null;
            confirmBy = 0f;
            var jet = JetFlight.Instance;
            if (jet == null) return;
            jet.ResetParking(true);
            if (nm.ConnectedClients.ContainsKey(previous))
                SendTo(nm,MsgToClients,previous,SeatCancel,Vector3.zero,0f);
            SendToOthers(nm,nm.LocalClientId,JetPark,jet.ParkedPosition,jet.ParkedYaw);
        }

        const byte CallJet=14, CallDrone=15, GrantJet=16, GrantDrone=17, FreeDrone=18, DroneFull=19, StopDrone=20;
        const int DroneLimit=2;
        readonly ulong?[] operators=new ulong?[DroneLimit];
        readonly float[] expires=new float[DroneLimit];
        byte pendingCall;
        float pendingUntil;

        internal static void RequestAircraft(bool drone,Vector3 origin)
        {
            if(!NetLobby.InRoom)
            {
                if(GameUI.Instance) GameUI.Instance.StartAircraft(drone);
                return;
            }
            var nm=NetworkManager.Singleton;
            var sync=instance;
            if(!sync || !nm || !nm.IsListening || sync.registeredCmm==null) return;
            if(sync.pendingCall!=0 && Time.unscaledTime<sync.pendingUntil) return;
            sync.pendingCall=drone?CallDrone:CallJet;
            sync.pendingUntil=Time.unscaledTime+5f;
            if(nm.IsServer) sync.GrantCall(nm,nm.LocalClientId,sync.pendingCall,origin);
            else Send(sync.pendingCall,origin,0);
        }

        void GrantCall(NetworkManager nm,ulong id,byte request,Vector3 origin)
        {
            bool local=id==nm.LocalClientId;
            bool drone=request==CallDrone;
            int free=-1;
            bool occupied=pilot==id;
            for(int i=0;i<DroneLimit;i++)
            {
                if(operators[i]==id) occupied=true;
                if(!operators[i].HasValue) free=i;
            }
            byte answer=SeatDenied;
            if(!occupied && NetLobby.CanBoardJet(id,origin))
            {
                if(drone && free>=0)
                {
                    operators[free]=id;
                    expires[free]=Time.unscaledTime+8f;
                    answer=GrantDrone;
                }
                else if(drone) answer=DroneFull;
                else if(!pilot.HasValue && JetFlight.Instance && !JetFlight.Instance.Piloted)
                {
                    answer=GrantJet;
                    if(!local) PublishSeat(nm,id);
                }
            }
            if(!local) SendTo(nm,MsgToClients,id,answer,Vector3.zero,0);
            else if(HandleCall(answer) && answer==GrantJet) PublishSeat(nm,id);
        }

        bool HandleCall(byte answer)
        {
            byte expected=pendingCall;
            pendingCall=0;
            if(answer==DroneFull || answer==SeatDenied)
            {
                NetLobby.Toast(answer==DroneFull?"المسيّرتان قيد الاستخدام":"الطائرة غير متاحة");
                return false;
            }
            bool drone=answer==GrantDrone;
            if(!drone && JetFlight.Instance)
            {
                reserved=false;
                JetFlight.Instance.SetTaken(false);
            }
            if(expected==(drone?CallDrone:CallJet) && Time.unscaledTime<=pendingUntil &&
                GameUI.Instance && GameUI.Instance.StartAircraft(drone)) return true;
            if(drone) ReleaseDrone();
            else if(!NetworkManager.Singleton.IsServer) Send(SeatCancel,Vector3.zero,0);
            return false;
        }

        internal static bool ConfirmDrone(ulong id)
        {
            if(instance)
                for(int i=0;i<DroneLimit;i++)
                    if(instance.operators[i]==id)
                    {
                        instance.expires[i]=Time.unscaledTime+12f;
                        return true;
                    }
            return false;
        }

        void FreeOperator(ulong id)
        {
            for(int i=0;i<DroneLimit;i++) if(operators[i]==id) operators[i]=null;
        }

        internal static void ReleaseDrone()
        {
            var nm=NetworkManager.Singleton;
            if(!instance || !NetLobby.InRoom || !nm || !nm.IsListening) return;
            if(nm.IsServer) instance.FreeOperator(nm.LocalClientId);
            else Send(FreeDrone,Vector3.zero,0);
        }

        void RefreshOperators(NetworkManager nm)
        {
            for(int i=0;i<DroneLimit;i++)
            {
                if(!operators[i].HasValue) continue;
                ulong id=operators[i].Value;
                if(!nm.ConnectedClients.ContainsKey(id)) operators[i]=null;
                else if(id!=nm.LocalClientId && Time.unscaledTime>expires[i])
                {
                    operators[i]=null;
                    SendTo(nm,MsgToClients,id,StopDrone,Vector3.zero,0);
                }
            }
        }

        float nextSeatRequest;

        internal static bool HasSeat(ulong id) => instance != null && instance.pilot == id;

        internal static void RequestSeat()
        {
            var nm = NetworkManager.Singleton;
            if (instance == null || nm == null || !nm.IsListening || !NetLobby.InRoom ||
                Time.unscaledTime < instance.nextSeatRequest || instance.registeredCmm == null) return;
            instance.nextSeatRequest = Time.unscaledTime + .65f;
            if (nm.IsServer) instance.GrantSeat(nm, nm.LocalClientId);
            else Send(SeatRequest, Vector3.zero, 0f);
        }

        void GrantSeat(NetworkManager nm, ulong id)
        {
            var jet = JetFlight.Instance;
            bool free = System.Array.IndexOf(operators,(ulong?)id)<0 && !pilot.HasValue && jet != null && !jet.Piloted &&
                NetLobby.CanBoardJet(id, jet.ParkedPosition);
            if (id == nm.LocalClientId)
            {
                if (free && jet.AcceptSeat()) PublishSeat(nm,id);
                else NetLobby.Toast("الطائرة غير متاحة");
                return;
            }
            if (free) PublishSeat(nm,id);
            SendTo(nm, MsgToClients, id, free ? SeatGrant : SeatDenied, Vector3.zero, 0f);
        }

        static NetWorldSync instance;
        // barrels never come back during a session, so a late joiner is told about all of them
        static readonly List<Vector3> blownBarrels = new List<Vector3>();

        CustomMessagingManager registeredCmm;
        bool synced; float nextHello, nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            blownBarrels.Clear();
            if (FindFirstObjectByType<NetWorldSync>() != null) return;
            var go = new GameObject("NetWorldSync");
            DontDestroyOnLoad(go);
            go.AddComponent<NetWorldSync>();
        }

        void Awake() { instance = this; }

        // ---------------- ما يرسله اللاعب ----------------
        public static void Explosion(Vector3 pos, float radius) { Send(Blast, pos, radius); }

        public static void BarrelBlown(Vector3 pos)
        {
            blownBarrels.Add(pos);
            Send(Barrel, pos, 0f);
        }

        public static void JetParked(Vector3 pos, float yaw)
        {
            var nm = NetworkManager.Singleton;
            if (instance != null && nm != null && nm.IsServer && instance.pilot == nm.LocalClientId)
                instance.pilot = null;
            Send(JetPark, pos, yaw);
        }

        static void Send(byte kind, Vector3 pos, float value)
        {
            var nm = NetworkManager.Singleton;
            if (instance == null || !NetLobby.InRoom || nm == null || !nm.IsListening) return;
            try
            {
                if (nm.IsServer) SendToOthers(nm, nm.LocalClientId, kind, pos, value);
                else SendTo(nm, MsgToServer, NetworkManager.ServerClientId, kind, pos, value);
            }
            catch (System.Exception) { }
        }

        static void SendTo(NetworkManager nm, string msg, ulong target, byte kind, Vector3 pos, float value)
        {
            using (var w = new FastBufferWriter(32, Allocator.Temp))
            {
                w.WriteValueSafe(kind); w.WriteValueSafe(pos); w.WriteValueSafe(value);
                nm.CustomMessagingManager.SendNamedMessage(msg, target, w, NetworkDelivery.ReliableSequenced);
            }
        }

        static void SendToOthers(NetworkManager nm, ulong from, byte kind, Vector3 pos, float value)
        {
            foreach (var cid in nm.ConnectedClientsIds)
                if (cid != NetworkManager.ServerClientId && cid != from) SendTo(nm, MsgToClients, cid, kind, pos, value);
        }

        // ---------------- الاستقبال ----------------
        void OnServerGot(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out byte kind); r.ReadValueSafe(out Vector3 pos); r.ReadValueSafe(out float value);
            var nm = NetworkManager.Singleton;
            if (nm == null || !NetLobby.InRoom) return;
            if(kind==GrenadeFx && (!(pos.sqrMagnitude<25000000f) || !(value>=0 && value<4 && value==(int)value))) return;
            if (kind == TrainingDrop)
            {
                var target = Target.At(pos);
                if (target == null || target.DownUntil > Time.unscaledTime) return;
                target.DropFromRoom(4.4f);
                SendToOthers(nm, sender, TrainingDrop, target.transform.position, 4.4f);
                return;
            }
            if(kind==CallJet || kind==CallDrone) { GrantCall(nm,sender,kind,pos); return; }
            if(kind==FreeDrone) { FreeOperator(sender); return; }
            if (kind == SeatRequest) { GrantSeat(nm, sender); return; }
            if (kind == SeatCancel || kind == JetPark)
            {
                if (pilot != sender) return;
                if (kind == JetPark && (!(pos.sqrMagnitude < 25000000f) || !(Mathf.Abs(value) < 100000f))) return;
                if (kind == SeatCancel) { ReturnSeat(nm); return; }
                pilot = null;
                confirmBy = 0f;
            }
            else if (kind != GrenadeFx && kind != MissileLaunch && kind != MissileImpact && kind != Blast && kind != Barrel && kind != Hello) return;
            if (kind == Hello)
            {
                foreach (var target in Target.Active)
                {
                    float remaining = target.DownUntil - Time.unscaledTime;
                    if (remaining > 0f) SendTo(nm, MsgToClients, sender, TrainingDrop,
                        target.transform.position, Mathf.Min(4.4f, remaining));
                }
                foreach (var b in blownBarrels) SendTo(nm, MsgToClients, sender, Barrel, b, 0f);
                var jet = JetFlight.Instance;
                if (jet != null)
                {
                    SendTo(nm, MsgToClients, sender, JetPark, jet.ParkedPosition, jet.ParkedYaw);
                    if (pilot.HasValue && pilot != sender)
                        SendTo(nm, MsgToClients, sender, JetBusy, Vector3.zero, 0f);
                }
                SendTo(nm, MsgToClients, sender, Hello, Vector3.zero, 0f);
                return;
            }
            Apply(kind, pos, value, true);
            SendToOthers(nm, sender, kind, pos, value);
        }

        void OnClientGot(ulong sender, FastBufferReader r)
        {
            if (sender != NetworkManager.ServerClientId || !NetLobby.InRoom) return;
            r.ReadValueSafe(out byte kind); r.ReadValueSafe(out Vector3 pos); r.ReadValueSafe(out float value);
            if(kind==GrenadeFx && (!(pos.sqrMagnitude<25000000f) || !(value>=0 && value<4 && value==(int)value))) return;
            if (kind == TrainingDrop)
            {
                var target = Target.At(pos);
                if (target != null) target.DropFromRoom(value);
                return;
            }
            if(kind==StopDrone)
            {
                var uav=FindFirstObjectByType<UavFlight>();
                if(uav) uav.StopControl();
                return;
            }
            if(kind==GrantDrone || kind==GrantJet || kind==DroneFull || (kind==SeatDenied && pendingCall!=0))
            { HandleCall(kind); return; }
            if (kind == JetBusy)
            {
                reserved = true;
                if (JetFlight.Instance != null) JetFlight.Instance.SetTaken(true);
                return;
            }
            if (kind == SeatCancel)
            {
                if (JetFlight.Instance != null) JetFlight.Instance.FinishRound();
                return;
            }
            if (kind == SeatDenied) { NetLobby.Toast("الطائرة غير متاحة"); return; }
            if (kind == SeatGrant)
            {
                reserved = false;
                if (JetFlight.Instance != null) JetFlight.Instance.SetTaken(false);
                if (JetFlight.Instance == null || !JetFlight.Instance.AcceptSeat())
                    Send(SeatCancel, Vector3.zero, 0f);
                return;
            }
            if (kind == Hello) { synced = true; return; }
            // while catching up, barrels that are already gone disappear without a bang
            Apply(kind, pos, value, synced);
        }

        void Apply(byte kind, Vector3 pos, float value, bool loud)
        {
            if(kind==GrenadeFx)
            {
                Fx.GrenadeBurst(pos,(int)value);
                Sfx.Play("explosion",pos,1f,1f,.9f);
            }
            else if (kind == NavalBlast || kind == AirBlast)
            {
                Fx.FleetBlast(pos,kind==AirBlast);
                if(kind==NavalBlast) Sfx.BuildingBlast(pos);
                else Sfx.Play("uav_impact",pos,1f,1f,.9f);
            }
            else if (kind == MissileLaunch)
            {
                Fx.Ignite(pos,false);
                Sfx.Play("uav_launch", pos, .9f, 1f, .8f);
            }
            else if (kind == Blast || kind == MissileImpact)
            {
                float radius = Mathf.Clamp(value, 1f, 20f);
                Fx.Explosion(pos, radius);
                Sfx.Play(kind == MissileImpact ? "uav_impact" : "explosion", pos, 1f, 1f, .9f);
            }
            else if (kind == Barrel)
            {
                foreach (var barrel in FindObjectsByType<ExplosiveBarrel>(FindObjectsSortMode.None))
                {
                    if ((barrel.transform.position - pos).sqrMagnitude > .25f) continue;
                    if (loud)
                    {
                        Fx.Explosion(pos + Vector3.up * .5f, barrel.radius);
                        Sfx.Play("explosion", pos, 1f, 1f, .9f);
                    }
                    blownBarrels.Add(barrel.transform.position);
                    Destroy(barrel.gameObject);
                    break;
                }
            }
            else if (kind == JetPark && JetFlight.Instance != null)
            {
                reserved = false;
                NetLobby.HideFlightReplica();
                JetFlight.Instance.Park(pos, value);
                JetFlight.Instance.SetTaken(false);
            }
        }

        void Update()
        {
            var nm = NetworkManager.Singleton;
            var jet = JetFlight.Instance;
            if (nm == null || !nm.IsListening || !NetLobby.InRoom)
            {
                if (pilot.HasValue || pendingCall!=0 || operators[0].HasValue || operators[1].HasValue)
                { pendingCall=0; System.Array.Clear(operators,0,DroneLimit); }
                pilot = null; reserved = false; confirmBy = 0f; registeredCmm = null; synced = false; nextHello = 0f;
                if (jet != null) jet.SetTaken(false);
                return;
            }

            var cmm = nm.CustomMessagingManager;
            if (cmm != null && cmm != registeredCmm)
            {
                if (nm.IsServer) cmm.RegisterNamedMessageHandler(MsgToServer, OnServerGot);
                else cmm.RegisterNamedMessageHandler(MsgToClients, OnClientGot);
                registeredCmm = cmm;
            }

            if (!nm.IsServer && !synced && nm.IsConnectedClient && Time.unscaledTime >= nextHello)
            {
                nextHello = Time.unscaledTime + 2f;
                try { SendTo(nm, MsgToServer, NetworkManager.ServerClientId, Hello, Vector3.zero, 0f); }
                catch (System.Exception) { }
            }

            // hide our copy of the jet while somebody else is flying it
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + .3f;
                if(nm.IsServer) RefreshOperators(nm);
                if (nm.IsServer && pilot.HasValue && pilot.Value != nm.LocalClientId &&
                    (!nm.ConnectedClients.ContainsKey(pilot.Value) || (confirmBy > 0f && Time.unscaledTime > confirmBy)))
                    ReturnSeat(nm);
                bool taken = nm.IsServer ? pilot.HasValue && pilot.Value != nm.LocalClientId : reserved;
                if(jet) jet.SetTaken(taken);
            }
        }
    }
}
