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
        bool localRideActive, localWatching, pendingSeatDeath;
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
            public Renderer[] meshes;
        }

        internal static bool IsRidePassenger(ulong id) => inst && inst.rideLinks.ContainsKey(id);
        internal static void StopPassengerView()
        {
            if (!inst) return;
            bool diedInSeat=inst.localRideActive && inst.playerHp && inst.playerHp.IsDead &&
                InRoom && inst.handlersRegistered && inst.nm && inst.nm.IsListening;
            inst.EndLocalRide(false, default);
            if(!diedInSeat) return;
            // Death and respawn can both happen between two movement ticks.
            if(inst.nm.IsServer) inst.HostExitPassenger(inst.nm.LocalClientId,true);
            else
            {
                inst.pendingSeatDeath=true;
                try { inst.SendMyState(); }
                catch(System.Exception error) { Debug.LogWarning("[Avatar] Seat death send failed "+error); }
            }
        }

        void RegisterPassengers()
        {
            RegisterObserverViews();
            if (nm.IsServer) nm.CustomMessagingManager.RegisterNamedMessageHandler(PassengerRequest, ReceivePassengerRequest);
            else
            {
                nm.CustomMessagingManager.RegisterNamedMessageHandler(PassengerRoster, ReceivePassengerRoster);
                nm.CustomMessagingManager.RegisterNamedMessageHandler(PassengerExit, ReceivePassengerExit);
            }
        }

        bool RideDriverValid(ulong id, byte kind, bool requireFresh = true)
        {
            if (!nm || (nm.IsServer && !nm.ConnectedClients.ContainsKey(id))) return false;
            if (kind < TrainingCar.VehicleCount)
                return !TrainingCar.IsBoatSlot(kind) && drivers[kind] == id;
            if (kind != PlaneSeat) return false;
            if (id == nm.LocalClientId) return JetFlight.Instance && JetFlight.Instance.Piloted;
            if (nm.IsServer && !NetWorldSync.HasSeat(id)) return false;
            return puppets.TryGetValue(id, out var peer) && peer.rp && peer.rp.Alive &&
                peer.airMode == 3 && (!requireFresh || Time.unscaledTime - peer.last <= StaleStateSeconds);
        }

        bool GetRideFrame(ulong driver, byte kind, bool passenger, out Vector3 position, out Quaternion rotation, out Transform vehicle)
        {
            position = default; rotation = Quaternion.identity; vehicle = null;
            if (kind < TrainingCar.VehicleCount)
            {
                TrainingCar car = TrainingCar.At(kind);
                if (!car || drivers[kind] != driver) return false;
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
            uint order=NextVisualOrder();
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
                    w.WriteValueSafe(order);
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
            if (!AcceptRoster(reader,ref rideOrder)) return;
            rideLinks.Clear();
            foreach (var pair in next) rideLinks[pair.Key]=pair.Value;
            if (rideLinks.TryGetValue(nm.LocalClientId, out RideLink newRide))
            {
                if(pendingSeatDeath) return;
                if (!localRideActive) StartLocalRide(newRide);
                else localRide=newRide;
            }
            else
            {
                pendingSeatDeath=false;
                if (localRideActive) EndLocalRide(true, rideEntry);
            }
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
            if(puppets.TryGetValue(passenger,out var former) && former.t && former.airMode==0)
            {
                former.pos=former.lastGround=exit;
                former.t.position=exit;
                former.segmentSeconds=0f;
                former.passengerBit=false;
                // Publish the dismount without waiting for the passenger's next 10 Hz update.
                if(former.rp && former.rp.Alive && former.epoch==roundId && nm.ConnectedClients.ContainsKey(passenger))
                    Broadcast(passenger,exit,former.yaw,true,0,null,0,false,0,0,null);
            }
            if(passenger==nm.LocalClientId) EndLocalRide(true,exit);
            else if(nm.ConnectedClients.ContainsKey(passenger))
            {
                using(var w=new FastBufferWriter(20,Allocator.Temp))
                {
                    w.WriteValueSafe(roundId); w.WriteValueSafe(exit); w.WriteValueSafe(NextVisualOrder());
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
            if(!AcceptRoster(r,ref rideOrder)) return;
            pendingSeatDeath=false;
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

        Transform chaseVehicle;
        Vector3 chaseVelocity;
        float chaseYawSpeed, chaseHeight;
        const float RideSmoothTime=.17f;
        // Camera-only state for a local passenger or observer of a fictional vehicle.
        // Never feed this state into replicated poses or the vehicle controller.
        Transform flightViewTarget;
        bool flightViewIsPreview;
        float flightViewYaw, flightViewHeight;
        const float FlightViewYawRate=14f;
        const float FlightViewHeightRate=18f;

        // Only the local passenger filters the displayed car. Keep the received
        // position, driving physics and server validation untouched.
        bool FollowPassengerCar(ulong driver, Puppet peer)
        {
            return localRideActive && localRide!=null && localRide.driver==driver &&
                localRide.kind!=PlaneSeat && peer.airMode==4+localRide.kind &&
                peer.rp && peer.rp.Alive && peer.epoch==roundId;
        }

        void ResetPassengerChase()
        {
            ResetObserverPresentation();
            chaseVehicle=null;
            chaseVelocity=Vector3.zero;
            chaseYawSpeed=0f;
            flightViewTarget=null;
            flightViewIsPreview=false;
            flightViewYaw=flightViewHeight=0f;
        }

        void BeginPassengerCamera(bool spectator,Transform cameraTarget)
        {
            ResetPassengerChase();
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
            ResetPassengerChase();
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
                    if(!nm.ConnectedClients.ContainsKey(l.passenger) || IsRescueDowned(l.passenger) || !passengerAlive || !SameTeam(l.passenger,l.driver) ||
                        !RideDriverValid(l.driver,l.kind,false)) rideRemoved.Add(l.passenger);
                }
                foreach(ulong id in rideRemoved) HostExitPassenger(id,true);
                if(Time.unscaledTime>=nextRideRoster){nextRideRoster=Time.unscaledTime+2f;PublishPassengerRoster();}
            }
            // Body presentation is sampled after every vehicle Update, not only
            // when the network tick arrives. A missing visual is not a dismount.
            FollowLocalPassengerSeat();
            if(localWatching)
            {
                if(!puppets.TryGetValue(watching,out var drone) || drone.airMode!=2 || !drone.air || !drone.rp.Alive ||
                    !SameTeam(nm.LocalClientId,watching)) EndLocalRide(false,default);
            }
            if(Time.unscaledTime>=nextRideUi){nextRideUi=Time.unscaledTime+.25f;RefreshPassengerUi();}
        }

        bool FollowLocalPassengerSeat()
        {
            if (!localRideActive || localRide == null || !pc ||
                !GetRideFrame(localRide.driver,localRide.kind,true,out var seat,out var rotation,out _)) return false;
            pc.transform.SetPositionAndRotation(seat,rotation);
            return true;
        }

        // Sample the same final pose as the seat. A second world-space chase
        // would change the gap with each packet and pitch the lens on acceleration.
        void LatePassengerCarCamera()
        {
            if(!localRideActive || localRide==null || localRide.kind==PlaneSeat ||
                !rideRig || !rideRig.cam || !GetRideFrame(localRide.driver,localRide.kind,true,
                    out _,out var heading,out var vehicle) || !vehicle) return;
            if(PresentObserverView(localRide.driver,vehicle,(byte)(4+localRide.kind))) return;
            ObserverViewFallback();
            Vector3 forward=Vector3.ProjectOnPlane(heading*Vector3.forward,Vector3.up);
            if(forward.sqrMagnitude<.0001f) return;
            forward.Normalize();
            Vector3 centre=vehicle.position;
            if(chaseVehicle!=vehicle)
            {
                chaseVehicle=vehicle;
                chaseHeight=centre.y;
            }
            float blend=1f-Mathf.Exp(-18f*Time.unscaledDeltaTime);
            chaseHeight=centre.y+Mathf.Clamp((chaseHeight-centre.y)*(1f-blend),-.20f,.20f);
            centre.y=chaseHeight;
            Vector3 offset=Vector3.up*2f-forward*5f;
            rideRig.cam.transform.SetPositionAndRotation(centre+Vector3.up*1.5f+offset,
                Quaternion.LookRotation(-offset,Vector3.up));
        }

        // Sample the displayed vehicle once, after all network presentation updates.
        // Retain a stable horizon and bounded camera offset instead of chasing a
        // pitched/rolled transform in world space a second time.
        void LatePassengerFlightView()
        {
            if(!rideRig || !rideRig.cam || !InRoom || !nm) return;
            if(localRideActive && localRide!=null && localRide.kind==PlaneSeat)
            {
                if(GetRideFrame(localRide.driver,localRide.kind,true,out _,out var rotation,out var vehicle) && vehicle)
                {
                    if(!PresentObserverView(localRide.driver,vehicle,3))
                    {
                        ObserverViewFallback();
                        PlaceFlightView(vehicle,rotation,false);
                    }
                }
                return;
            }
            if(localWatching && puppets.TryGetValue(watching,out var peer) && peer.rp &&
                peer.rp.Alive && peer.epoch==roundId && peer.airMode==2 && peer.air &&
                SameTeam(nm.LocalClientId,watching))
            {
                if(!PresentObserverView(watching,peer.air.transform,2))
                {
                    ObserverViewFallback();
                    PlaceFlightView(peer.air.transform,peer.air.transform.rotation,true);
                }
            }
        }

        void PlaceFlightView(Transform vehicle,Quaternion rotation,bool preview)
        {
            if(!vehicle || !rideRig || !rideRig.cam) return;
            Vector3 centre=vehicle.position;
            Vector3 planeForward=Vector3.ProjectOnPlane(rotation*Vector3.forward,Vector3.up);
            bool usableHeading=planeForward.sqrMagnitude>.0001f;
            bool reset=flightViewTarget!=vehicle || flightViewIsPreview!=preview;
            float desiredYaw=usableHeading?Mathf.Atan2(planeForward.x,planeForward.z)*Mathf.Rad2Deg:flightViewYaw;
            if(reset)
            {
                flightViewTarget=vehicle;
                flightViewIsPreview=preview;
                flightViewYaw=usableHeading?desiredYaw:rideRig.cam.transform.eulerAngles.y;
                flightViewHeight=centre.y;
            }
            else
            {
                float dt=Mathf.Min(Time.unscaledDeltaTime,.10f);
                if(usableHeading)
                    flightViewYaw=Mathf.LerpAngle(flightViewYaw,desiredYaw,1f-Mathf.Exp(-FlightViewYawRate*dt));
                float heightBound=preview?.10f:.45f;
                flightViewHeight=centre.y+Mathf.Clamp((flightViewHeight-centre.y)*
                    Mathf.Exp(-FlightViewHeightRate*dt),-heightBound,heightBound);
            }
            centre.y=flightViewHeight;
            Vector3 forward=Quaternion.Euler(0f,flightViewYaw,0f)*Vector3.forward;
            Vector3 anchor=centre+Vector3.up*(preview?.35f:1.5f);
            Vector3 offset=-forward*(preview?3f:16f)+Vector3.up*(preview?.3f:2f);
            // Observer-only view; no controller, input, or targeting changes.
            Vector3 look=preview?forward:-offset;
            rideRig.cam.transform.SetPositionAndRotation(anchor+offset,Quaternion.LookRotation(look,Vector3.up));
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
            ResetObserverViews();
            pendingSeatDeath=false;
            EndLocalRide(false,default);
            rideLinks.Clear();
            foreach(var pair in rideAvatars) RetireSeat(pair.Value);
            seatRetry.Clear();
            rideAvatars.Clear();nextRideRoster=nextRideUi=nextRideRequest=0f;
            if(rideButton)rideButton.gameObject.SetActive(false);
            if(viewButton)viewButton.gameObject.SetActive(false);
        }

        readonly Dictionary<ulong,float> seatRetry = new Dictionary<ulong,float>();

        static bool AcceptRoster(FastBufferReader r,ref uint last)
        {
            if(r.Position==r.Length) return last==0;
            if(r.Length-r.Position!=4 || !r.TryBeginRead(4)) return false;
            r.ReadValueSafe(out uint order);
            if(order==0 || (last!=0 && !RemotePresentation.Newer(order,last))) return false;
            last=order;
            return true;
        }

        static void RetireSeat(RideAvatar seat)
        {
            if(seat==null || !seat.frame) return;
            seat.frame.gameObject.SetActive(false);
            Destroy(seat.frame.gameObject);
        }

        bool DriverPresent(ulong driver,byte kind)
        {
            if(!RideDriverValid(driver,kind,false)) return false;
            if(driver==nm.LocalClientId)
                return playerHp && !playerHp.IsDead && (kind==PlaneSeat ||
                    (TrainingCar.Instance && TrainingCar.Instance.Index==kind));
            return puppets.TryGetValue(driver,out var d) && d.epoch==roundId && d.rp &&
                d.rp.Alive && !d.rp.Boarded && !d.rp.Dropping &&
                d.airMode==(kind==PlaneSeat?3:4+kind);
        }

        bool PassengerPresent(ulong id)
        {
            if(id==nm.LocalClientId) return localRideActive && playerHp && !playerHp.IsDead;
            if(!puppets.TryGetValue(id,out var p) || !p.rp || p.epoch!=roundId) return false;
            bool eligible=p.rp.Alive && !p.rp.Dropping && !p.rp.Boarded &&
                !IsRescueDowned(id) && p.airMode==0;
            // Host membership is authoritative. Guest motion can supersede a delayed roster.
            return RemotePresentation.Passenger(rideLinks.ContainsKey(id),eligible,
                nm.IsServer || p.passengerBit,p.motion,rideOrder);
        }

        void RenderPassengerSeats()
        {
            if(!InRoom || !nm)return;
            rideSeen.Clear();
            foreach(var pair in rideLinks)
            {
                RideLink l=pair.Value;
                if(!DriverPresent(l.driver,l.kind) || !PassengerPresent(l.passenger)) continue;
                // Even if the seated model cannot load this frame, keep the
                // ordinary remote avatar at the same visual seat, not at its old position.
                if(l.passenger!=nm.LocalClientId && puppets.TryGetValue(l.passenger,out var passenger) &&
                    passenger.t && GetRideFrame(l.driver,l.kind,true,out var anchor,out var heading,out _))
                    passenger.t.SetPositionAndRotation(anchor + Vector3.up * passenger.yOff,heading);
                if(l.driver==nm.LocalClientId) RenderSeat(l.driver,l.kind,false,l.driver);
                RenderSeat(l.driver,l.kind,true,l.passenger);
            }
            foreach(var pair in puppets)
            {
                var p=pair.Value;
                if(!p.rp || !p.t) continue;
                int mode=p.airMode;
                if(mode==3 || (mode>=4 && mode<4+drivers.Length && !TrainingCar.IsBoatSlot(mode-4)))
                {
                    byte kind=mode==3?PlaneSeat:(byte)(mode-4);
                    if(DriverPresent(pair.Key,kind)) RenderSeat(pair.Key,kind,false,pair.Key);
                }
                CommitHuman(pair.Key,p,rideSeen.Contains(pair.Key));
            }
            rideRemoved.Clear();
            foreach(var pair in rideAvatars) if(!rideSeen.Contains(pair.Key)) rideRemoved.Add(pair.Key);
            foreach(ulong id in rideRemoved)
            {
                RetireSeat(rideAvatars[id]);
                rideAvatars.Remove(id);
            }
        }

        void RenderSeat(ulong driver,byte kind,bool passenger,ulong occupant)
        {
            if(!GetRideFrame(driver,kind,passenger,out var seat,out var rotation,out var vehicle) ||
               !vehicle || !vehicle.gameObject.activeInHierarchy) return;
            if(seatRetry.TryGetValue(occupant,out float retry) && Time.unscaledTime<retry) return;
            int outfit=occupant==nm.LocalClientId ? (rideRig && rideRig.body ? rideRig.body.CurrentOutfit :
                PlayerPrefs.GetInt("soldier_outfit",0)) : puppets[occupant].rp.SeatOutfit;
            rideAvatars.TryGetValue(occupant,out var avatar);
            Transform pending=null;
            try
            {
                if(avatar==null || avatar.outfit!=outfit || !avatar.frame || !avatar.visual ||
                    !avatar.animator || !avatar.animator.isActiveAndEnabled || !Renderable(avatar.meshes))
                {
                    pending=new GameObject("VehicleSeatVisual").transform;
                    pending.SetPositionAndRotation(seat,rotation);
                    var visual=new GameObject("SeatedAvatar").transform;
                    visual.SetParent(pending,false);
                    var model=Phase1CharacterFactory.Attach(SoldierModel.OutfitName(outfit),visual,
                        Phase1CharacterFactory.StandingHeight*.83f,out Animator animator);
                    if(!model || !animator || !animator.isActiveAndEnabled || !animator.isHuman ||
                        !animator.GetBoneTransform(HumanBodyBones.Hips)) return;
                    var meshes=PrepareRemote(model);
                    if(!Renderable(meshes)) return;
                    RetireSeat(avatar);
                    avatar=new RideAvatar{frame=pending,visual=visual,animator=animator,outfit=outfit,meshes=meshes};
                    rideAvatars[occupant]=avatar;
                    pending=null;
                }
                avatar.frame.SetPositionAndRotation(seat,rotation);
                CabinPresentation.PoseSeated(avatar.animator,avatar.visual,avatar.frame);
                rideSeen.Add(occupant);
                seatRetry.Remove(occupant);
            }
            catch(System.Exception e)
            {
                Debug.LogWarning("[Avatar] Seat unavailable: "+e.Message);
            }
            finally
            {
                if(pending) { pending.gameObject.SetActive(false); Destroy(pending.gameObject); }
                if(!rideSeen.Contains(occupant))
                {
                    seatRetry[occupant]=Time.unscaledTime+1f;
                    TraceAvatar(occupant,"seat fallback",0);
                }
            }
        }
    }
}
