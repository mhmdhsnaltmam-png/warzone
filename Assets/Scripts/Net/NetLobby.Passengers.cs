using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace WarZone.Net
{
    // Co-passenger presentation and camera viewing for the fictional game.
    public partial class NetLobby
    {
        const string PassengerRequest = "wz_passenger_request_v1";
        const string PassengerRoster = "wz_passenger_roster_v1";
        const string PassengerExit = "wz_passenger_exit_v1";
        const byte PlaneSeat = 7;
        readonly Dictionary<ulong, RideLink> rideLinks = new Dictionary<ulong, RideLink>();
        readonly Dictionary<ulong, RideAvatar> rideAvatars = new Dictionary<ulong, RideAvatar>();
        readonly List<ulong> rideRemoved = new List<ulong>();
        readonly HashSet<ulong> rideSeen = new HashSet<ulong>();
        float nextRideRoster, nextRideUi, nextRideRequest;
        RideLink localRide;
        ulong watching = ulong.MaxValue;
        ulong offeredDriver = ulong.MaxValue;
        byte offeredKind;
        ulong offeredView = ulong.MaxValue;
        bool localRideActive, localWatching;
        Vector3 rideEntry;
        CameraRig rideRig;
        float rideFov;
        Button rideButton, viewButton;
        Text rideButtonText, viewButtonText;

        class RideLink
        {
            public ulong passenger, driver;
            public byte kind;
            public Vector3 entry;
        }

        class RideAvatar
        {
            public Transform frame, visual;
            public Animator animator;
            public int outfit;
        }

        internal static bool IsRidePassenger(ulong id) => inst && inst.rideLinks.ContainsKey(id);
        internal static void StopPassengerView()
        {
            if (inst) inst.EndLocalRide(false, default);
        }

        void RegisterPassengers()
        {
            if (nm.IsServer) nm.CustomMessagingManager.RegisterNamedMessageHandler(PassengerRequest, ReceivePassengerRequest);
            else
            {
                nm.CustomMessagingManager.RegisterNamedMessageHandler(PassengerRoster, ReceivePassengerRoster);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(PassengerExit, ReceivePassengerExit);
            }
        }

        bool RideDriverValid(ulong id, byte kind)
        {
            if (!nm || (nm.IsServer && !nm.ConnectedClients.ContainsKey(id))) return false;
            if (kind < TrainingCar.VehicleCount)
                return !TrainingCar.IsBoatSlot(kind) && drivers[kind] == id;
            if (kind != PlaneSeat) return false;
            if (id == nm.LocalClientId) return JetFlight.Instance && JetFlight.Instance.Piloted;
            if (nm.IsServer && !NetWorldSync.HasSeat(id)) return false;
            return puppets.TryGetValue(id, out var peer) && peer.rp && peer.rp.Alive &&
                peer.airMode == 3 && Time.unscaledTime - peer.last <= StaleStateSeconds;
        }

        bool GetRideFrame(ulong driver, byte kind, bool passenger, out Vector3 position, out Quaternion rotation, out Transform vehicle)
        {
            position = default; rotation = Quaternion.identity; vehicle = null;
            if (kind < TrainingCar.VehicleCount)
            {
                TrainingCar car = TrainingCar.At(kind);
                if (!car) return false;
                vehicle = car.transform; position = car.SeatAnchor(passenger); rotation = car.PassengerHeading;
                return true;
            }
            if (kind != PlaneSeat) return false;
            if (driver == nm.LocalClientId)
                vehicle = JetFlight.Instance && JetFlight.Instance.Piloted ? JetFlight.Instance.transform : null;
            else if (puppets.TryGetValue(driver, out var peer) && peer.airMode == 3 && peer.air)
                vehicle = peer.air.transform;
            if (!vehicle) return false;
            rotation = vehicle.rotation;
            // Provisional visual seats; verify cockpit geometry in Unity.
            position = vehicle.position + vehicle.up * .65f + vehicle.forward * 1.65f +
                vehicle.right * (passenger ? .42f : -.42f);
            return true;
        }

        bool DriverStopped(ulong driver, byte kind, Transform vehicle)
        {
            if (!vehicle) return false;
            if (kind < TrainingCar.VehicleCount)
            {
                if (driver == nm.LocalClientId) return TrainingCar.At(kind).PassengerStopped;
                return puppets.TryGetValue(driver, out var peer) && peer.spd < 1.5f;
            }
            if (driver == nm.LocalClientId) return JetFlight.Instance && JetFlight.Instance.PassengerStopped;
            return puppets.TryGetValue(driver, out var pilot) && pilot.spd < 5f &&
                vehicle.position.y <= IslandTerrainStreamer.SampleHeight(vehicle.position.x, vehicle.position.z) + 3f;
        }

        bool DriverAvailable(ulong id, byte kind)
        {
            if (!RideDriverValid(id, kind)) return false;
            foreach (var pair in rideLinks) if (pair.Value.driver == id) return false;
            return true;
        }

        bool IsFreeLocalPlayer => pc && pc.isActiveAndEnabled && pc.GroundedNow && !pc.Dropping &&
            playerHp && !playerHp.IsDead && !playerHp.IsDowned && roomWeapons && roomWeapons.isActiveAndEnabled &&
            !localRideActive && !localWatching;

        bool PlayerCanBoard(ulong id, out Vector3 point)
        {
            point = default;
            if (IsRescueDowned(id) || rideLinks.ContainsKey(id) || System.Array.IndexOf(drivers,id) >= 0 || NetWorldSync.HasSeat(id)) return false;
            if (id == nm.LocalClientId)
            {
                if (!IsFreeLocalPlayer) return false;
                point = pc.transform.position; return true;
            }
            if (!puppets.TryGetValue(id,out var peer) || !peer.rp || !peer.rp.Alive ||
                peer.rp.Dropping || peer.airMode != 0 || Time.unscaledTime-peer.last > .65f) return false;
            point = peer.pos; return true;
        }

        void HostBoardPassenger(ulong passenger, ulong driver, byte kind)
        {
            if (!nm || !nm.IsServer || roundEnding || !teamMode || !teamsReady ||
                !SameTeam(passenger,driver) || !DriverAvailable(driver,kind) ||
                !PlayerCanBoard(passenger,out Vector3 entry) ||
                !GetRideFrame(driver,kind,true,out Vector3 seat,out _,out Transform vehicle) ||
                !DriverStopped(driver,kind,vehicle) || (entry-seat).sqrMagnitude > (kind==PlaneSeat ? 196f : 64f)) return;
            var link = new RideLink { passenger=passenger,driver=driver,kind=kind,entry=entry };
            rideLinks[passenger]=link;
            if (passenger == nm.LocalClientId) StartLocalRide(link);
            PublishPassengerRoster();
        }

        void PublishPassengerRoster()
        {
            if (!nm || !nm.IsServer || !handlersRegistered || !InRoom) return;
            foreach (ulong id in nm.ConnectedClientsIds)
            {
                if (id == nm.LocalClientId) continue;
                using(var w = new FastBufferWriter(128,Allocator.Temp))
                {
                    w.WriteValueSafe(roundId); w.WriteValueSafe((byte)rideLinks.Count);
                    foreach(var pair in rideLinks)
                    {
                        RideLink l = pair.Value;
                        w.WriteValueSafe(l.passenger); w.WriteValueSafe(l.driver); w.WriteValueSafe(l.kind); w.WriteValueSafe(l.entry);
                    }
                    nm.CustomMessagingManager.SendNamedMessage(PassengerRoster,id,w,NetworkDelivery.ReliableSequenced);
                }
            }
        }

        void ReceivePassengerRoster(ulong sender,FastBufferReader reader)
        {
            if (!nm || nm.IsServer || !InRoom || sender != NetworkManager.ServerClientId || !reader.TryBeginRead(5)) return;
            reader.ReadValueSafe(out uint epoch); reader.ReadValueSafe(out byte count);
            if (epoch != roundId || count > 2 || !reader.TryBeginRead(count*29)) return;
            var next = new Dictionary<ulong,RideLink>();
            var occupied = new HashSet<ulong>();
            for(int i=0;i<count;i++)
            {
                reader.ReadValueSafe(out ulong passenger); reader.ReadValueSafe(out ulong driver);
                reader.ReadValueSafe(out byte kind); reader.ReadValueSafe(out Vector3 entry);
                if (passenger==driver || !occupied.Add(passenger) || !occupied.Add(driver) || kind>PlaneSeat ||
                    (kind<TrainingCar.VehicleCount && TrainingCar.IsBoatSlot(kind)) || !(entry.sqrMagnitude<16000000f)) return;
                next[passenger]=new RideLink {passenger=passenger,driver=driver,kind=kind,entry=entry};
            }
            rideLinks.Clear();
            foreach (var pair in next) rideLinks[pair.Key]=pair.Value;
            if (rideLinks.TryGetValue(nm.LocalClientId, out RideLink newRide))
            {
                if (!localRideActive) StartLocalRide(newRide);
                else localRide=newRide;
            }
            else if (localRideActive) EndLocalRide(true, rideEntry);
        }

        void SendPassengerRequest(bool leave, ulong driver, byte kind)
        {
            if (!nm || !InRoom || !handlersRegistered || Time.unscaledTime<nextRideRequest) return;
            nextRideRequest=Time.unscaledTime+.5f;
            if (nm.IsServer)
            {
                if (leave) HostExitPassenger(nm.LocalClientId,false);
                else HostBoardPassenger(nm.LocalClientId,driver,kind);
                return;
            }
            using(var w=new FastBufferWriter(16,Allocator.Temp))
            {
                w.WriteValueSafe(roundId); w.WriteValueSafe(leave); w.WriteValueSafe(driver); w.WriteValueSafe(kind);
                nm.CustomMessagingManager.SendNamedMessage(PassengerRequest,NetworkManager.ServerClientId,w,NetworkDelivery.ReliableSequenced);
            }
        }

        void ReceivePassengerRequest(ulong sender,FastBufferReader reader)
        {
            if(!nm || !nm.IsServer || !InRoom || !nm.ConnectedClients.ContainsKey(sender) || !reader.TryBeginRead(14)) return;
            reader.ReadValueSafe(out uint epoch); reader.ReadValueSafe(out bool leave);
            reader.ReadValueSafe(out ulong driver); reader.ReadValueSafe(out byte kind);
            if(epoch!=roundId) return;
            if(leave) HostExitPassenger(sender,false);
            else HostBoardPassenger(sender,driver,kind);
        }

        void HostExitPassenger(ulong passenger,bool forced)
        {
            if(!rideLinks.TryGetValue(passenger,out RideLink link)) return;
            Vector3 exit=link.entry;
            if(GetRideFrame(link.driver,link.kind,true,out _,out Quaternion rot,out Transform vehicle))
            {
                if(!forced && !DriverStopped(link.driver,link.kind,vehicle)) { if(passenger==nm.LocalClientId) Toast("توقف أو اهبط قبل النزول"); return; }
                if(DriverStopped(link.driver,link.kind,vehicle))
                {
                    Vector3 candidate=vehicle.position+rot*Vector3.right*(link.kind==PlaneSeat?9f:2.8f);
                    if(Physics.Raycast(candidate+Vector3.up*5f,Vector3.down,out var ground,12f,~(1<<2),QueryTriggerInteraction.Ignore) &&
                        !Physics.CheckCapsule(ground.point+Vector3.up*.4f,ground.point+Vector3.up*1.5f,.3f,~(1<<2),QueryTriggerInteraction.Ignore))
                        exit=ground.point+Vector3.up*.05f;
                    else if(!forced) return;
                }
            }
            rideLinks.Remove(passenger);
            if(passenger==nm.LocalClientId) EndLocalRide(true,exit);
            else if(nm.ConnectedClients.ContainsKey(passenger))
            {
                using(var w=new FastBufferWriter(20,Allocator.Temp))
                {
                    w.WriteValueSafe(roundId); w.WriteValueSafe(exit);
                    nm.CustomMessagingManager.SendNamedMessage(PassengerExit,passenger,w,NetworkDelivery.ReliableSequenced);
                }
            }
            PublishPassengerRoster();
        }

        void ReceivePassengerExit(ulong sender,FastBufferReader r)
        {
            if(!nm || nm.IsServer || sender!=NetworkManager.ServerClientId || !r.TryBeginRead(16)) return;
            r.ReadValueSafe(out uint epoch); r.ReadValueSafe(out Vector3 exit);
            if(epoch!=roundId || !(exit.sqrMagnitude<16000000f)) return;
            rideLinks.Remove(nm.LocalClientId);
            if(localRideActive) EndLocalRide(true,exit);
        }

        void StartLocalRide(RideLink link)
        {
            if(!IsFreeLocalPlayer)
            {
                if(nm && !nm.IsServer) SendPassengerRequest(true,link.driver,link.kind);
                return;
            }
            localRide=link; localRideActive=true; rideEntry=link.entry;
            BeginPassengerCamera(false,null);
        }

        void BeginPassengerCamera(bool spectator,Transform cameraTarget)
        {
            rideRig=FindFirstObjectByType<CameraRig>();
            if(!rideRig || !rideRig.cam) { localRideActive=localWatching=false; return; }
            rideFov=rideRig.cam.fieldOfView;
            roomWeapons.PressFire(false); roomWeapons.SetAim(false);
            roomWeapons.enabled=false; roomWeapons.ShowHolder(false);
            if(spectator) pc.BeginRemote(cameraTarget);
            else
            {
                pc.enabled=false;
                var cc=pc.GetComponent<CharacterController>(); if(cc) cc.enabled=false;
                if(rideRig.body) rideRig.body.gameObject.SetActive(false);
            }
            rideRig.enabled=false;
            if(GameUI.Instance) GameUI.Instance.SetFlight(true);
        }

        void EndLocalRide(bool relocate,Vector3 exit)
        {
            if(!localRideActive && !localWatching) return;
            bool passenger=localRideActive; localRideActive=localWatching=false; localRide=null; watching=ulong.MaxValue;
            bool alive=playerHp && !playerHp.IsDead;
            if(pc)
            {
                pc.EndRemote(alive);
                if(passenger)
                {
                    var cc=pc.GetComponent<CharacterController>(); if(cc)cc.enabled=true;
                    if(relocate) pc.Teleport(exit);
                    else pc.Teleport(rideEntry);
                }
            }
            if(roomWeapons){roomWeapons.enabled=alive;roomWeapons.ShowHolder(alive);}
            if(rideRig)
            {
                if(rideRig.body)rideRig.body.gameObject.SetActive(true);
                if(rideRig.cam)rideRig.cam.fieldOfView=rideFov;
                rideRig.enabled=true;rideRig.ResetFraming();
            }
            if(GameUI.Instance)GameUI.Instance.SetFlight(false);
            rideRig=null;
        }

        void TickPassengers()
        {
            if(!nm || !nm.IsListening || !InRoom || !handlersRegistered)
            {
                EndLocalRide(false,default);
                if(rideButton)rideButton.gameObject.SetActive(false);
                if(viewButton)viewButton.gameObject.SetActive(false);
                return;
            }
            if(nm.IsServer)
            {
                rideRemoved.Clear();
                foreach(var pair in rideLinks)
                {
                    RideLink l=pair.Value;
                    bool passengerAlive=l.passenger==nm.LocalClientId?playerHp && !playerHp.IsDead:
                        puppets.TryGetValue(l.passenger,out var p) && p.rp && p.rp.Alive;
                    if(!nm.ConnectedClients.ContainsKey(l.passenger) || !passengerAlive || !SameTeam(l.passenger,l.driver) ||
                        !RideDriverValid(l.driver,l.kind)) rideRemoved.Add(l.passenger);
                }
                foreach(ulong id in rideRemoved) HostExitPassenger(id,true);
                if(Time.unscaledTime>=nextRideRoster){nextRideRoster=Time.unscaledTime+2f;PublishPassengerRoster();}
            }
            if(localRideActive && localRide!=null)
            {
                if(GetRideFrame(localRide.driver,localRide.kind,true,out Vector3 seat,out Quaternion rot,out Transform vehicle))
                {
                    pc.transform.SetPositionAndRotation(seat,rot);
                    UpdatePassengerCamera(vehicle,rot,localRide.kind==PlaneSeat?16f:5f,false);
                }
                else if(nm.IsServer) HostExitPassenger(nm.LocalClientId,true);
            }
            if(localWatching)
            {
                if(!puppets.TryGetValue(watching,out var drone) || drone.airMode!=2 || !drone.air || !drone.rp.Alive ||
                    !SameTeam(nm.LocalClientId,watching)) EndLocalRide(false,default);
                else UpdatePassengerCamera(drone.air.transform,drone.air.transform.rotation,3f,true);
            }
            if(Time.unscaledTime>=nextRideUi){nextRideUi=Time.unscaledTime+.25f;RefreshPassengerUi();}
        }

        void UpdatePassengerCamera(Transform vehicle,Quaternion rotation,float distance,bool preview)
        {
            if(!rideRig || !rideRig.cam || !vehicle) return;
            Vector3 anchor=vehicle.position+Vector3.up*(preview?.35f:1.5f);
            Vector3 desired=anchor-rotation*Vector3.forward*distance+Vector3.up*(preview?.3f:2f);
            float k=1f-Mathf.Exp(-12f*Time.unscaledDeltaTime);
            Transform cam=rideRig.cam.transform;
            cam.position=Vector3.Lerp(cam.position,desired,k);
            Vector3 look=preview?rotation*Vector3.forward:anchor-cam.position;
            if(look.sqrMagnitude>.0001f)cam.rotation=Quaternion.Slerp(cam.rotation,Quaternion.LookRotation(look),k);
        }

        void RefreshPassengerUi()
        {
            if(!rideButton || !viewButton)return;
            offeredDriver=offeredView=ulong.MaxValue;
            if(IsFreeLocalPlayer && InRoom && teamsReady && teamMode && nm && (!panel || !panel.activeSelf))
            {
                foreach(var pair in teams)
                {
                    ulong driver=pair.Key;
                    if(!SameTeam(nm.LocalClientId,driver))continue;
                    for(byte kind=0;kind<=PlaneSeat;kind++)
                        if(DriverAvailable(driver,kind) && GetRideFrame(driver,kind,true,out var seat,out _,out var vehicle) &&
                            DriverStopped(driver,kind,vehicle) && (pc.transform.position-seat).sqrMagnitude <= (kind==PlaneSeat?196f:64f))
                        {offeredDriver=driver;offeredKind=kind;break;}
                    if(puppets.TryGetValue(driver,out var peer) && peer.airMode==2 && peer.air && peer.rp.Alive)
                        offeredView=driver;
                }
            }
            rideButton.gameObject.SetActive(localRideActive || offeredDriver!=ulong.MaxValue);
            rideButtonText.text=ArabicText.Fix(localRideActive?"نزول الراكب":"اركب مع زميلك");
            viewButton.gameObject.SetActive(localWatching || offeredView!=ulong.MaxValue);
            viewButtonText.text=ArabicText.Fix(localWatching?"خروج من المشاهدة":"مشاهدة مسيرة الزميل");
        }

        void BuildPassengerUi(Transform canvas)
        {
            var anchor=new Vector2(.5f,1f);
            rideButton=MakeButton(canvas,"اركب مع زميلك",anchor,anchor,new Vector2(-157,-240),new Vector2(300,55),new Color(.12f,.44f,.28f),26);
            rideButtonText=rideButton.GetComponentInChildren<Text>();
            rideButton.onClick.AddListener(()=>{
                if(localRideActive && localRide!=null)
                {
                    if(GetRideFrame(localRide.driver,localRide.kind,true,out _,out _,out var vehicle) && !DriverStopped(localRide.driver,localRide.kind,vehicle))
                    {Toast("توقف أو اهبط قبل النزول");return;}
                    SendPassengerRequest(true,localRide.driver,localRide.kind);
                }
                else if(offeredDriver!=ulong.MaxValue) SendPassengerRequest(false,offeredDriver,offeredKind);
            });
            viewButton=MakeButton(canvas,"مشاهدة مسيرة الزميل",anchor,anchor,new Vector2(157,-240),new Vector2(300,55),new Color(.12f,.42f,.52f),24);
            viewButtonText=viewButton.GetComponentInChildren<Text>();
            viewButton.onClick.AddListener(()=>{
                if(localWatching){EndLocalRide(false,default);return;}
                if(IsFreeLocalPlayer && offeredView!=ulong.MaxValue && puppets.TryGetValue(offeredView,out var peer) && peer.air && peer.airMode==2)
                {watching=offeredView;localWatching=true;BeginPassengerCamera(true,peer.air.transform);}
            });
            rideButton.gameObject.SetActive(false);viewButton.gameObject.SetActive(false);
        }

        void ResetPassengers()
        {
            EndLocalRide(false,default);
            rideLinks.Clear();
            foreach(var pair in rideAvatars)if(pair.Value.frame)Destroy(pair.Value.frame.gameObject);
            rideAvatars.Clear();nextRideRoster=nextRideUi=nextRideRequest=0f;
            if(rideButton)rideButton.gameObject.SetActive(false);
            if(viewButton)viewButton.gameObject.SetActive(false);
        }

        void RenderPassengerSeats()
        {
            if(!InRoom || !nm)return;
            rideSeen.Clear();
            foreach(var pair in rideLinks)
            {
                RideLink l=pair.Value;
                RenderSeat(l.driver,l.kind,false,l.driver);
                RenderSeat(l.driver,l.kind,true,l.passenger);
                if(puppets.TryGetValue(l.passenger,out var p) && p.vis)p.vis.SetActive(false);
            }
            rideRemoved.Clear();
            foreach(var pair in rideAvatars)if(!rideSeen.Contains(pair.Key))rideRemoved.Add(pair.Key);
            foreach(ulong id in rideRemoved){if(rideAvatars[id].frame)Destroy(rideAvatars[id].frame.gameObject);rideAvatars.Remove(id);}
        }

        void RenderSeat(ulong driver,byte kind,bool passenger,ulong occupant)
        {
            if(!GetRideFrame(driver,kind,passenger,out var seat,out var rotation,out _))return;
            int outfit=occupant==nm.LocalClientId? (rideRig && rideRig.body?rideRig.body.CurrentOutfit:PlayerPrefs.GetInt("soldier_outfit",0)):
                puppets.TryGetValue(occupant,out var peer) && peer.rp ?peer.rp.Outfit:0;
            rideSeen.Add(occupant);
            if(!rideAvatars.TryGetValue(occupant,out var avatar) || !avatar.frame || avatar.outfit!=outfit)
            {
                if(avatar!=null && avatar.frame)Destroy(avatar.frame.gameObject);
                Transform frame=new GameObject("VehicleSeatVisual").transform;
                Transform visual=new GameObject("SeatedAvatar").transform;visual.SetParent(frame,false);
                GameObject model=Phase1CharacterFactory.Attach(SoldierModel.OutfitName(outfit),visual,Phase1CharacterFactory.StandingHeight*.83f,out Animator animator);
                if(!model){Destroy(frame.gameObject);return;}
                PrepareRemote(model);
                avatar=new RideAvatar{frame=frame,visual=visual,animator=animator,outfit=outfit};
                rideAvatars[occupant]=avatar;
            }
            avatar.frame.SetPositionAndRotation(seat,rotation);
            CabinPresentation.PoseSeated(avatar.animator,avatar.visual,avatar.frame);
        }
    }
}
