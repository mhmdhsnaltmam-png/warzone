using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WarZone.Net
{
    public class RemotePlayer : MonoBehaviour
    {
        internal static readonly List<RemotePlayer> Active = new List<RemotePlayer>(4);
        public ulong ClientId;
        public bool Alive = true;
        public int AirMode;
        internal float ReloadBlend;
        internal bool Crouched, Prone, Reverse, SupportsReverse, Dropping, Boarded, Riding, Downed;
        internal float LegAngle;
        internal int Outfit, SeatOutfit;
        internal float NextOutfit;
        internal ParachuteView Canopy;
        internal Transform CabinVisual;
        void OnEnable() => Active.Add(this);
        void OnDisable() => Active.Remove(this);
    }

    /// أونلاين المرحلة 1: غرفة برمز عبر Unity Relay، ويرى اللاعبون بعضهم وهم يتحركون.
    /// لا توجد NetworkObjects: الحالة تُرسل برسائل مسماة خفيفة (10 مرات بالثانية).
    public partial class NetLobby : MonoBehaviour
    {
        const string MsgToServer = "wz_pos";
        const string MsgToClients = "wz_state";
        const string MsgFire = "wz_fire";
        const string MsgFx = "wz_fx";
        const string MsgHit = "wz_hit";
        const string MsgRound = "wz_round_v2";
        const string MsgCrateUse = "wz_crate_use_v2";
        const string MsgCrate = "wz_crate_v2";
        uint roundId;
        Coroutine roundTask;
        const byte CrateSync = 255;
        const float SendInterval = .1f;
        const float StaleStateSeconds = 1.5f;
        float nextStateWarning;

        class Puppet { public GroundContactFx contacts; public AirWake wake; public Transform t, shell; public byte shellKind; public Vector3 shellPos; public Vector3 pos, lastGround, dronePos; public float droneYaw; public bool remoteControl; public float yaw; public float last; public Animator anim; public float yOff = .9f; public float spd, strideSpeed; public GameObject vis; public RemotePlayer rp; public CapsuleCollider cap; public GameObject air; public EnemyAI enemy; public Health hp; public int airMode; public bool intercepted; public List<Transform> props = new List<Transform>();
                             public uint epoch, motion;
                             public bool passengerBit;
                             public float retryBody;
                             public Renderer[] bodyMeshes;
                             public Vector3 segmentStart;
                             public float startYaw, segmentSeconds;
                             public DropAircraft cabin; public byte aircraft;
                             public ushort flightPose; public Renderer[] gDown, gUp; public bool gearIsDown = true; public JetEngineLoop jsound; }


        readonly Dictionary<ulong, Puppet> puppets = new Dictionary<ulong, Puppet>();
        NetworkManager nm;
        ISession session;
        PlayerController pc;
        ThrowableGrenade grenadeSource;
        WeaponSystem roomWeapons;
        readonly List<ulong> expired = new List<ulong>(4);
        Health playerHp;
        RpgProjectiles remoteRockets;

        public static bool InRoom;
        public static bool AllowRespawn = true;
        public static bool BlockRespawn { get { return InRoom && !AllowRespawn; } }
        static NetLobby inst;
        internal static void ToggleRooms()
        {
            if(inst && inst.panel) inst.panel.SetActive(!inst.panel.activeSelf);
        }
        public static void Toast(string s, float t = 3f) { if (inst != null) inst.ShowBanner(s, t); }
        Text bannerText; float bannerUntil, bannerStart;
        CanvasGroup banner;
        bool roundEnding; float graceUntil, nextCheck;
        bool handlersRegistered, busy, cratesSynced; float nextCrateAsk;
        float sendTimer;
        string status = "";
        string code = "";

        Font font;
        GameObject panel;
        Text statusText, codeText;
        InputField input;

        void Start()
        {
            pc = FindFirstObjectByType<PlayerController>();
            roomWeapons = pc != null ? pc.GetComponent<WeaponSystem>() : null;
            playerHp = pc != null ? pc.GetComponent<Health>() : null;
            inst = this;
            powers=gameObject.AddComponent<PowerField>();
            if (playerHp != null) { playerHp.Died += OnLocalDeath; playerHp.BeforeLethal = TryLocalKnock; }
            WeaponSystem.NetShot = OnLocalShot;
            WeaponSystem.NetHit = OnLocalHit;
            BuildUi();
            if (pc != null && pc.OnTransport) Toast("اختر موقعك على الخريطة ثم اضغط النزول بالمظلة", 4f);
        }

        void OnLocalDeath(Health health, GameObject source)
        {
            if (InRoom) Toast("متّ! انتظر حتى تنتهي الجولة", 6f);
        }

        void OnDestroy()
        {
            remoteRockets?.Release();
            ClearBotReplicas();
            UnhookPowers();
            if (playerHp != null) { playerHp.Died -= OnLocalDeath; playerHp.BeforeLethal = null; }
            if (inst != this) return;
            WeaponSystem.NetShot -= OnLocalShot;
            WeaponSystem.NetHit -= OnLocalHit;
            inst = null;
            InRoom = false;
            AllowRespawn = true;
        }

        // ---------------- الشبكة ----------------
        static async System.Threading.Tasks.Task WithTimeout(System.Threading.Tasks.Task t, int ms)
        {
            var done = await System.Threading.Tasks.Task.WhenAny(t, System.Threading.Tasks.Task.Delay(ms));
            if (done != t) throw new TimeoutException("timeout");
            await t;
        }

        async System.Threading.Tasks.Task EnsureServices()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
                await WithTimeout(UnityServices.InitializeAsync(), 20000);
            if (!AuthenticationService.Instance.IsSignedIn)
            {
                try { await WithTimeout(AuthenticationService.Instance.SignInAnonymouslyAsync(), 20000); }
                catch (Exception)
                {
                    AuthenticationService.Instance.ClearSessionToken();
                    await WithTimeout(AuthenticationService.Instance.SignInAnonymouslyAsync(), 20000);
                }
            }
            if (nm == null)
            {
                var go = new GameObject("NetworkManager");
                go.SetActive(false);
                DontDestroyOnLoad(go);
                var utp = go.AddComponent<UnityTransport>();
                nm = go.AddComponent<NetworkManager>();
                nm.NetworkConfig = new NetworkConfig();
                // Old peers would resolve the same crate IDs at different locations.
                nm.NetworkConfig.ProtocolVersion = 408; // Inventory peers must understand resume and receipts.
                nm.NetworkConfig.NetworkTransport = utp;
                nm.NetworkConfig.EnableSceneManagement = false;
                go.SetActive(true);
            }
        }

        async void CreateRoom()
        {
            if (busy) return; busy = true;
            SetStatus("جاري إنشاء الغرفة...");
            try
            {
                await EnsureServices();
                var opts = new SessionOptions { MaxPlayers = NetConfig.MaxPlayers }.WithRelayNetwork();
                session = await MultiplayerService.Instance.CreateSessionAsync(opts);
                code = session.Code;
                codeText.text = code;
                SetAi(false);
                SetStatus("الغرفة جاهزة. أعطِ الرمز لإخوتك");
                panel.SetActive(false);
                Toast("رمز الغرفة  " + code, 8f);
            }
            catch (Exception e) { Fail(e); }
            busy = false;
        }

        async void JoinRoom()
        {
            if (busy) return;
            string c = input != null ? input.text.Trim().ToUpperInvariant() : "";
            if (c.Length < 4) { SetStatus("اكتب رمز الغرفة"); return; }
            busy = true;
            SetStatus("جاري الدخول...");
            try
            {
                await EnsureServices();
                for (int attempt = 0; ; attempt++)
                {
                    try { session = await MultiplayerService.Instance.JoinSessionByCodeAsync(c); break; }
                    catch (Exception) { if (attempt >= 1) throw; await System.Threading.Tasks.Task.Delay(2000); }
                }
                code = c;
                codeText.text = c;
                SetAi(false);
                SetStatus("تم الدخول. جاري مزامنة نمط الغرفة");
                panel.SetActive(false);
            }
            catch (Exception e) { Fail(e); }
            busy = false;
        }

        void UnhookPowers()
        {
            if (handlersRegistered && nm!=null && nm.CustomMessagingManager!=null)
            {
                nm.CustomMessagingManager.UnregisterNamedMessageHandler(PowerMessage);
                nm.CustomMessagingManager.UnregisterNamedMessageHandler(FleetMessage);
                nm.CustomMessagingManager.UnregisterNamedMessageHandler(nm.IsServer ? TeamChoiceMessage : TeamSnapshotMessage);
                nm.CustomMessagingManager.UnregisterNamedMessageHandler(nm.IsServer ? BotDamageMessage : BotStateMessage);
                nm.CustomMessagingManager.UnregisterNamedMessageHandler(BagMessage);
                UnregisterObserverViews();
                UnregisterTeamLocation();
                if(nm.IsServer)nm.CustomMessagingManager.UnregisterNamedMessageHandler(PassengerRequest);
                else{nm.CustomMessagingManager.UnregisterNamedMessageHandler(PassengerRoster);nm.CustomMessagingManager.UnregisterNamedMessageHandler(PassengerExit);}
                if(nm.IsServer)nm.CustomMessagingManager.UnregisterNamedMessageHandler(RescueCommand);
                else{nm.CustomMessagingManager.UnregisterNamedMessageHandler(RescueRoster);nm.CustomMessagingManager.UnregisterNamedMessageHandler(RescueResult);}
            }
        }

        async void LeaveRoom()
        {
            CheckpointBag();
            UnhookPowers();
            if (roundTask != null) { StopCoroutine(roundTask); roundTask = null; }
            roundEnding = true;
            try { if (session != null) await session.LeaveAsync(); } catch (Exception) { }
            session = null; code = ""; codeText.text = "";
            ClearPuppets();
            handlersRegistered = false;
            SetAi(true);
            SetStatus("غادرت الغرفة");
        }

        void Fail(Exception e)
        {
            Debug.LogError("[Net] " + e);
            string m = e is TimeoutException ? "تعذّر الوصول لخوادم Unity، تحقق من الشبكة" : e.Message;
            if (m.Length > 90) m = m.Substring(0, 90);
            SetStatus("فشل: " + m);
        }

        // ---------------- الرسائل ----------------
        void SetAi(bool on)
        {
            if (GameUI.Instance) GameUI.Instance.StopRemoteControl();
            if (!on && remoteRockets == null) remoteRockets = new RpgProjectiles(NetConfig.MaxPlayers - 1, null);
            ProximityProp.ResetSceneryDamage();
            SheetFx.ClearSceneryHorizon();
            if (Fleet.Live) Fleet.Live.ResetAmmo();
            remoteRockets?.Clear();
            NetWorldSync.ResetJet(!on);
            if (roomWeapons != null) roomWeapons.SetLootMode(false);
            if (pc != null) grenadeSource = pc.GetComponent<ThrowableGrenade>();
            if (grenadeSource != null) grenadeSource.ResetRound();
            ResetCars();
            entryPending = false;
            InRoom = !on; AllowRespawn = on;
            ResetBagSession();
            ResetTeams(on);
            ResetCoopBots(on);
            ResetPassengers();
            ResetRescue();
            graceUntil = Time.unscaledTime + 4f; roundEnding = false;
            zoneLive = wasOutside = false;
            roundId = 0;
            visualClock=rideOrder=cabinOrder=0;
            ResetCabinClock(true);
            ResetPowers();
            nextCrateAsk = 0;
            WeaponCrates.ResetAll(); cratesSynced = false;
            var d = FindFirstObjectByType<EnemyDirector>();
            if (d != null) d.enabled = on;
            if (!on)
            {
                foreach (var e in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None)) if (e.GetComponent<RemotePlayer>() == null) Destroy(e.gameObject);
                EnemyAI.All.Clear();
                entryPending = true;
            }
        }

        void RegisterHandlers()
        {
            var cmm = nm.CustomMessagingManager;
            if (nm.IsServer)
            {
                cmm.RegisterNamedMessageHandler(MsgToServer, OnServerGotPos);
                cmm.RegisterNamedMessageHandler(MsgFire, OnServerGotFire);
                cmm.RegisterNamedMessageHandler(MsgCrateUse, OnServerGotCrate);
            }
            else
            {
                cmm.RegisterNamedMessageHandler(MsgToClients, OnClientGotState);
                cmm.RegisterNamedMessageHandler(MsgFx, OnClientGotFx);
                cmm.RegisterNamedMessageHandler(MsgRound, OnRoundMessage);
                cmm.RegisterNamedMessageHandler(ZoneMessage, ReceiveZone);
                cmm.RegisterNamedMessageHandler(CabinMessage, ReceiveCabin);
                cmm.RegisterNamedMessageHandler(MsgCrate, OnClientGotCrate);
            }
            if (nm.IsServer && challenge==0) ResetPowers();
            cmm.RegisterNamedMessageHandler(PowerMessage, ReceivePower);
            cmm.RegisterNamedMessageHandler(FleetMessage, ReceiveFleet);
            cmm.RegisterNamedMessageHandler(CarMessage, ReceiveCar);
            cmm.RegisterNamedMessageHandler(MsgHit, OnHitMessage);
            cmm.RegisterNamedMessageHandler(BagMessage, ReceiveBag);
            RegisterTeams();
            RegisterCoopBots();
            RegisterPassengers();
            RegisterRescue();
            handlersRegistered = true;
        }

        internal static bool CanBoardJet(ulong sender, Vector3 parked)
        {
            if (inst == null || inst.roundEnding || !InRoom || IsRidePassenger(sender) || IsRescueDowned(sender) || Array.IndexOf(inst.drivers, sender) >= 0) return false;
            if (sender == NetworkManager.ServerClientId)
                return inst.pc != null && inst.pc.isActiveAndEnabled && !inst.pc.Dropping && inst.pc.GroundedNow &&
                    (inst.playerHp == null || !inst.playerHp.IsDead) &&
                    (inst.pc.transform.position - parked).sqrMagnitude <= 121f;
            return inst.puppets.TryGetValue(sender, out var p) && p.rp != null && p.rp.Alive &&
                p.airMode == 0 && !p.rp.Dropping && Time.unscaledTime - p.last <= .6f &&
                (p.pos - parked).sqrMagnitude <= 144f;
        }

        // The high bit indicates an optional Vector3 followed by a variant byte on newer clients. The optional motion trailer follows those fields.
        static Vector3? ReadShell(FastBufferReader reader, ref byte mode, out byte kind)
        {
            kind=0;
            if ((mode & 128) == 0) return null;
            mode &= 127;
            if (!reader.TryBeginRead(12)) return null;
            reader.ReadValueSafe(out Vector3 position);
            if (!(position.sqrMagnitude < 16000000f)) return null;
            if (reader.Position < reader.Length && reader.TryBeginRead(1))
            {
                reader.ReadValueSafe(out byte variant);
                if (variant<4) kind=variant;
            }
            return position;
        }

        // Existing air pose stays first for older clients. Only drone packets
        // append the stationary operator, including on late joins.
        static Vector4? ReadOperator(FastBufferReader reader, byte mode)
        {
            if ((mode!=1 && mode!=2) || !reader.TryBeginRead(16)) return null;
            reader.ReadValueSafe(out Vector4 v);
            return v.sqrMagnitude < 17000000f ? v : (Vector4?)null;
        }

        // Append to the legacy layout. New receivers never downgrade a stamped peer
        // to unversioned motion. The host writes its own order for all observers.
        uint visualClock, rideOrder, cabinOrder;
        uint NextVisualOrder()
        {
            visualClock=unchecked(visualClock+1u);
            if(visualClock==0) visualClock=1;
            return visualClock;
        }

        bool ReadMotion(FastBufferReader r, ulong id, out uint order, out bool passenger)
        {
            order=0; passenger=false;
            puppets.TryGetValue(id,out var prior);
            if (r.Position==r.Length) return prior==null || prior.motion==0;
            if (r.Length-r.Position!=9 || !r.TryBeginRead(9)) return false;
            r.ReadValueSafe(out uint epoch);
            r.ReadValueSafe(out order);
            r.ReadValueSafe(out passenger);
            uint previous=prior!=null && prior.epoch==roundId ? prior.motion : 0;
            bool accept=RemotePresentation.AcceptState(roundId,epoch,order,previous);
            if(!accept) TraceAvatar(id,"stale motion",order);
            return accept;
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR"),System.Diagnostics.Conditional("DEVELOPMENT_BUILD"),
         System.Diagnostics.Conditional("WZ_REVIEW")]
        void TraceAvatar(ulong id,string reason,uint order)
        {
            string state=puppets.TryGetValue(id,out var p) && p.rp ?
                $" alive={p.rp.Alive} mode={p.airMode} ride={rideLinks.ContainsKey(id)} body={p.vis && p.vis.activeInHierarchy}" : "";
            Debug.Log($"[Avatar] round={roundId} peer={id} order={order} roster={rideOrder}{state} {reason}");
        }

        // Both stamps here were issued by the host, never compare different peers' clocks.
        bool PreserveNewerMotion(ulong id) =>
            cabinOrder!=0 && puppets.TryGetValue(id,out var peer) && peer.epoch==roundId &&
            peer.motion!=0 && RemotePresentation.Newer(peer.motion,cabinOrder);

        void OnServerGotPos(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out Vector3 p); r.ReadValueSafe(out float yaw); r.ReadValueSafe(out bool alive); r.ReadValueSafe(out byte mode);
            bool dropping = (mode & 64) != 0;
            // During a drop the base mode is always zero. Bits 4-5 carry
            // the independent training plane (1..3), leaving the shell flag intact.
            byte aircraft = dropping ? (byte)((mode >> 4) & 3) : (byte)0;
            mode &= dropping ? (byte)143 : (byte)191;
            ushort pose = 0;
            if ((mode & 127) == 3)
            {
                if (!r.TryBeginRead(2)) return;
                r.ReadValueSafe(out pose);
            }
            var shell = ReadShell(r, ref mode, out byte shellKind);
            var operatorPose=ReadOperator(r,mode);
            dropping &= mode == 0;
            if (mode >= 4 + drivers.Length || !(p.sqrMagnitude < 16000000f) || !(Mathf.Abs(yaw) < 1000000f)) return;
            if (!dropping || !alive || mode!=0 || !PlayerController.AtCabin(p)) aircraft = 0;
            if(!InRoom || !nm.ConnectedClients.ContainsKey(sender) ||
                !ReadMotion(r,sender,out uint order,out bool passenger)) return;
            // A passenger packet sent before reliable exit must not teleport a pedestrian back.
            if(order!=0 && passenger && alive && !rideLinks.ContainsKey(sender)) return;
            if (mode == 3 && !NetWorldSync.AcceptFlight(sender)) return;
            if (mode == 2 && !NetWorldSync.ConfirmDrone(sender)) return;
            if (alive && rideLinks.TryGetValue(sender,out var ride))
            {
                if(mode!=0 || !GetRideFrame(ride.driver,ride.kind,true,out p,out Quaternion seatRot,out _)) return;
                yaw=seatRot.eulerAngles.y; dropping=false; aircraft=0; shell=null; operatorPose=null;
            }
            if (!AcceptDrive(mode, sender, p, yaw)) return;
            if (mode >= 4 && !alive) { Release((byte)(mode - 4)); mode=0; }
            if (mode == 0 && shell.HasValue && (shell.Value - p).sqrMagnitude > 10000f) shell = null;
            ApplyState(sender, p, yaw, alive, mode, shell, pose, dropping, aircraft, shellKind, operatorPose,order,rideLinks.ContainsKey(sender));
            // Revoke the seat before another packet can report a respawn in this same frame.
            if(!alive && rideLinks.ContainsKey(sender)) HostExitPassenger(sender,true);
            Broadcast(sender, p, yaw, alive, mode, shell, pose, dropping, aircraft, shellKind, operatorPose);
        }

        void OnClientGotState(ulong sender, FastBufferReader r)
        {
            if (sender != NetworkManager.ServerClientId) return;
            r.ReadValueSafe(out ulong id); r.ReadValueSafe(out Vector3 p); r.ReadValueSafe(out float yaw); r.ReadValueSafe(out bool alive); r.ReadValueSafe(out byte mode);
            bool dropping = (mode & 64) != 0;
            // During a drop the base mode is always zero. Bits 4-5 carry
            // the independent training plane (1..3), leaving the shell flag intact.
            byte aircraft = dropping ? (byte)((mode >> 4) & 3) : (byte)0;
            mode &= dropping ? (byte)143 : (byte)191;
            ushort pose = 0;
            if ((mode & 127) == 3)
            {
                if (!r.TryBeginRead(2)) return;
                r.ReadValueSafe(out pose);
            }
            var shell = ReadShell(r, ref mode, out byte shellKind);
            var operatorPose=ReadOperator(r,mode);
            dropping &= mode == 0;
            if (mode == 3 && !NetWorldSync.RemoteFlight) return;
            if (id == nm.LocalClientId || mode >= 4 + drivers.Length || (mode >= 4 && drivers[mode - 4] != id)) return;
            if(!InRoom || !ReadMotion(r,id,out uint order,out bool passenger)) return;
            if(alive && passenger && !rideLinks.ContainsKey(id) && RemotePresentation.Newer(rideOrder,order)) return;
            // A fresh server relay can overtake the reliable joining roster.
            if(confirmedDepartures.Contains(id))
            {
                if(order==0 || cabinOrder==0 || !RemotePresentation.Newer(order,cabinOrder)) return;
                confirmedDepartures.Remove(id);
                TraceAvatar(id,"newer than departure roster",order);
            }
            ApplyState(id, p, yaw, alive, mode, shell, pose, dropping, aircraft, shellKind, operatorPose,order,passenger);
        }

        void Broadcast(ulong id, Vector3 p, float yaw, bool alive, byte mode, Vector3? shell, ushort pose, bool dropping, byte aircraft, byte shellKind, Vector4? operatorPose)
        {
            uint order=NextVisualOrder();
            if (dropping) mode |= (byte)(64 | (aircraft << 4));
            if (shell.HasValue) mode |= 128;
            foreach (var cid in nm.ConnectedClientsIds)
            {
                if (cid == NetworkManager.ServerClientId || cid == id) continue;
                using (var w = new FastBufferWriter(64, Allocator.Temp))
                {
                    w.WriteValueSafe(id); w.WriteValueSafe(p); w.WriteValueSafe(yaw); w.WriteValueSafe(alive); w.WriteValueSafe(mode);
                    if ((mode & 127) == 3) w.WriteValueSafe(pose);
                    if (shell.HasValue) { w.WriteValueSafe(shell.Value); w.WriteValueSafe(shellKind); }
                    if (operatorPose.HasValue) w.WriteValueSafe(operatorPose.Value);
                    w.WriteValueSafe(roundId); w.WriteValueSafe(order); w.WriteValueSafe(alive && rideLinks.ContainsKey(id));
                    nm.CustomMessagingManager.SendNamedMessage(MsgToClients, cid, w, NetworkDelivery.UnreliableSequenced);
                }
            }
        }

        UavFlight uavRef; MiniDroneProjectile miniRef; JetFlight jetRef; Transform trackedDrone; float nextReveal;
        void GetAirState(out byte mode, out Vector3 pos, out float yaw)
        {
            mode = 0; pos = pc.transform.position; yaw = pc.transform.eulerAngles.y;
            if (localRideActive && localRide != null)
            {
                // Report the current passenger seat, never the last walking pose.
                if (FollowLocalPassengerSeat())
                {
                    pos = pc.transform.position;
                    yaw = pc.transform.eulerAngles.y;
                }
                return;
            }
            var car = TrainingCar.Instance;
            if (car != null)
            {
                mode = (byte)(4 + car.Index);
                pos = car.transform.position;
                yaw = car.transform.eulerAngles.y;
                return;
            }
            var aircraftView=PlayerController.RemoteView;
            if (trackedDrone!=aircraftView)
            {
                trackedDrone=aircraftView;
                uavRef=aircraftView ? aircraftView.GetComponent<UavFlight>() : null;
                miniRef=aircraftView ? aircraftView.GetComponent<MiniDroneProjectile>() : null;
            }
            jetRef = JetFlight.Instance;
            if (jetRef != null && jetRef.Piloted) { mode = 3; pos = jetRef.transform.position; yaw = jetRef.Yaw; return; }
            if (uavRef != null && uavRef.Flying) { mode = 2; pos = uavRef.transform.position; yaw = uavRef.transform.eulerAngles.y; return; }
            if (miniRef != null && PlayerController.RemoteView==miniRef.transform) { mode = 1; pos = miniRef.transform.position; yaw = miniRef.transform.eulerAngles.y; }
        }

        void SendMyState()
        {
            if (pc == null) return;
            byte mode; Vector3 p; float yaw;
            GetAirState(out mode, out p, out yaw);
            Vector4? operatorPose=null;
            if (mode==1 || mode==2)
            {
                Vector3 body=pc.transform.position;
                operatorPose=new Vector4(body.x,body.y,body.z,pc.transform.eulerAngles.y);
            }
            bool alive = playerHp == null || !playerHp.IsDead;
            bool dropping = mode == 0 && pc.Dropping;
            byte aircraft = dropping && pc.OnTransport ? (byte)(pc.AircraftIndex + 1) : (byte)0;
            ushort pose = mode == 3 && jetRef != null ? jetRef.FlightPose : (ushort)0;
            byte shellKind = grenadeSource ? grenadeSource.InFlightKind : (byte)0;
            var shell = grenadeSource != null ? grenadeSource.InFlight : null;
            if (nm.IsServer) { Broadcast(nm.LocalClientId, p, yaw, alive, mode, shell, pose, dropping, aircraft, shellKind, operatorPose); return; }
            uint order=NextVisualOrder();
            if (dropping) mode |= (byte)(64 | (aircraft << 4));
            if (shell.HasValue) mode |= 128;
            using (var w = new FastBufferWriter(64, Allocator.Temp))
            {
                w.WriteValueSafe(p); w.WriteValueSafe(yaw); w.WriteValueSafe(alive); w.WriteValueSafe(mode);
                if ((mode & 127) == 3) w.WriteValueSafe(pose);
                if (shell.HasValue) { w.WriteValueSafe(shell.Value); w.WriteValueSafe(shellKind); }
                if (operatorPose.HasValue) w.WriteValueSafe(operatorPose.Value);
                w.WriteValueSafe(roundId); w.WriteValueSafe(order); w.WriteValueSafe(localRideActive);
                nm.CustomMessagingManager.SendNamedMessage(MsgToServer, NetworkManager.ServerClientId, w,
                    pendingSeatDeath ? NetworkDelivery.ReliableSequenced : NetworkDelivery.UnreliableSequenced);
            }
        }

        // ---- الإطلاق ----
        void OnLocalShot(Vector3 a, Vector3 b, string snd, byte contact)
        {
            if (nm == null || !nm.IsListening || session == null) return;
            try
            {
                if (nm.IsServer) { BroadcastFx(nm.LocalClientId, a, b, snd, contact); return; }
                using (var w = new FastBufferWriter(160, Allocator.Temp))
                {
                    w.WriteValueSafe(a); w.WriteValueSafe(b); w.WriteValueSafe(snd ?? "");
                    if (contact != 0) w.WriteValueSafe(contact);
                    nm.CustomMessagingManager.SendNamedMessage(MsgFire, NetworkManager.ServerClientId, w, NetworkDelivery.Unreliable);
                }
            }
            catch (Exception) { }
        }

        static byte ReadContact(FastBufferReader reader)
        {
            if (reader.Length - reader.Position != 1) return 0;
            reader.ReadValueSafe(out byte value);
            return ImpactCue.Valid(value) ? value : (byte)0;
        }

        void OnServerGotFire(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out Vector3 a); r.ReadValueSafe(out Vector3 b); r.ReadValueSafe(out string snd);
            byte contact = ReadContact(r);
            PlayFx(sender, a, b, snd, contact);
            BroadcastFx(sender, a, b, snd, contact);
        }

        void BroadcastFx(ulong id, Vector3 a, Vector3 b, string snd, byte contact)
        {
            foreach (var cid in nm.ConnectedClientsIds)
            {
                if (cid == NetworkManager.ServerClientId || cid == id) continue;
                using (var w = new FastBufferWriter(192, Allocator.Temp))
                {
                    w.WriteValueSafe(id); w.WriteValueSafe(a); w.WriteValueSafe(b); w.WriteValueSafe(snd ?? "");
                    if (contact != 0) w.WriteValueSafe(contact);
                    nm.CustomMessagingManager.SendNamedMessage(MsgFx, cid, w, NetworkDelivery.Unreliable);
                }
            }
        }

        void OnClientGotFx(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out ulong id); r.ReadValueSafe(out Vector3 a); r.ReadValueSafe(out Vector3 b); r.ReadValueSafe(out string snd);
            if (id == nm.LocalClientId) return;
            PlayFx(id, a, b, snd, ReadContact(r));
        }

        void PlayFx(ulong id, Vector3 a, Vector3 b, string snd, byte contact)
        {
            if (puppets.TryGetValue(id, out var shooter) && shooter.airMode == 0 &&
                shooter.rp != null && shooter.rp.Alive) NetWeaponSync.Flash(id);
            // Reuse the existing shot event. NetWorldSync replays the actual blast.
            if (snd == Arsenal.RpgSound) remoteRockets?.TryLaunch(a, b);
            else
            {
                Fx.Tracer(a, b);
                ImpactCue.Replay(b,contact);
                if (snd != null && snd.StartsWith("shot_", System.StringComparison.Ordinal) && snd != "shot_shotgun" && snd != "shot_w07")
                    Fx.BulletPass(a, b);
            }
            if (!string.IsNullOrEmpty(snd)) Sfx.PlayWeapon(snd, a, UnityEngine.Random.Range(.96f, 1.04f));
        }

        // ---- الإصابة ----
        void OnLocalHit(ulong victim, float dmg)
        {
            if (nm == null || !nm.IsListening || session == null) return;
            if (nm.IsServer) ReconcileTeams();
            if (playerHp && playerHp.IsDowned) return;
            if (victim == nm.LocalClientId || !teamsReady || SameTeam(nm.LocalClientId, victim)) return;
            SendHit(victim, dmg);
        }

        void SendHit(ulong victim, float dmg)
        {
            try
            {
                using (var w = new FastBufferWriter(32, Allocator.Temp))
                {
                    w.WriteValueSafe(victim); w.WriteValueSafe(dmg);
                    ulong to = nm.IsServer ? victim : NetworkManager.ServerClientId;
                    nm.CustomMessagingManager.SendNamedMessage(MsgHit, to, w, NetworkDelivery.ReliableSequenced);
                }
            }
            catch (Exception) { }
        }

        void OnHitMessage(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out ulong victim); r.ReadValueSafe(out float dmg);
            if (roundEnding || !InRoom || !(dmg > 0f && dmg <= 200f)) return;
            if (!nm.IsServer && sender != NetworkManager.ServerClientId) return;
            if (nm.IsServer && (sender == victim || IsRescueDowned(sender) || !puppets.TryGetValue(sender, out var attacker) ||
                attacker.rp == null || !attacker.rp.Alive || !nm.ConnectedClients.ContainsKey(victim))) return;
            if (nm.IsServer)
            {
                ReconcileTeams();
                if (SameTeam(sender, victim)) return;
            }
            if (victim == nm.LocalClientId)
            {
                if (playerHp != null && !playerHp.IsDead) playerHp.Damage(dmg, null);
                return;
            }
            if (nm.IsServer) SendHit(victim, dmg);
        }

        // ---------------- اللاعبون الآخرون ----------------
        static Renderer[] PrepareRemote(GameObject model)
        {
            foreach (var col in model.GetComponentsInChildren<Collider>(true)) Destroy(col);
            var meshes=model.GetComponentsInChildren<Renderer>(true);
            foreach (var renderer in meshes)
            {
                if (renderer.name.StartsWith("FirstPersonArmsMesh_", StringComparison.Ordinal))
                { renderer.enabled=false; continue; }
                renderer.forceRenderingOff=false;
                if(renderer is SkinnedMeshRenderer skin)
                {
                    var bounds=skin.localBounds;
                    bounds.Expand(bounds.size*.10f);
                    skin.localBounds=bounds;
                    skin.updateWhenOffscreen=false; // Preserve mobile skinning budget.
                }
            }
            foreach(var group in model.GetComponentsInChildren<LODGroup>(true))
            {
                var lods=group.GetLODs();
                if(lods.Length==0) continue;
                int last=lods.Length-1;
                lods[last].screenRelativeTransitionHeight=Mathf.Min(lods[last].screenRelativeTransitionHeight,.001f);
                group.SetLODs(lods);
            }
            return meshes;
        }

        static bool Renderable(Renderer[] meshes)
        {
            if(meshes==null) return false;
            foreach(var renderer in meshes)
            {
                if(!renderer || !renderer.enabled || renderer.forceRenderingOff ||
                    !renderer.gameObject.activeInHierarchy || !renderer.sharedMaterial) continue;
                if(renderer is SkinnedMeshRenderer skin && skin.sharedMesh && skin.rootBone) return true;
                if(renderer is MeshRenderer && renderer.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh) return true;
            }
            return false;
        }

        void CommitHuman(ulong id,Puppet p,bool seated)
        {
            var rp=p.rp;
            bool current=p.epoch==roundId;
            bool ground=p.airMode==0 || p.remoteControl;
            bool vehicle=p.airMode==3 || (p.airMode>=4 && !TrainingCar.IsBoatSlot(p.airMode-4));
            bool show=RemotePresentation.ShowHuman(current,rp.Alive,rp.Boarded,ground,vehicle,seated);
            bool passenger=seated && ground;
            if(rp.Riding!=passenger || (p.vis && p.vis.activeSelf!=show))
                TraceAvatar(id,show?"normal body":seated?"seat":"dead/cabin/vehicle",p.motion);
            rp.Riding=passenger;
            rp.Downed=current && rp.Alive && IsRescueDowned(id);
            bool linked=rideLinks.ContainsKey(id) && PassengerPresent(id);
            bool hittable=show && ground && !linked && Time.unscaledTime-p.last<=StaleStateSeconds;
            if(p.cap && p.cap.enabled!=hittable) p.cap.enabled=hittable;
            if(!current)
            {
                if(p.air && p.air.activeSelf) p.air.SetActive(false);
                if(p.shell && p.shell.gameObject.activeSelf) p.shell.gameObject.SetActive(false);
            }
            if(show && !p.t.gameObject.activeSelf) p.t.gameObject.SetActive(true);
            if(p.vis && p.vis.activeSelf!=show) p.vis.SetActive(show);
            if(!show || Time.unscaledTime<p.retryBody) return;
            // Inspect cached renderers, not visibility from a camera that may be looking away.
            if(p.vis && Renderable(p.bodyMeshes)) return;
            p.retryBody=Time.unscaledTime+1f;
            TraceAvatar(id,"recover visual",p.motion);
            ReplaceBody(p,rp.Outfit);
        }

        internal static bool ChangeOutfit(RemotePlayer rp, int outfit)
        {
            if (inst == null || rp == null || outfit != SoldierModel.NormalizeOutfit(outfit) || outfit == rp.Outfit ||
                Time.unscaledTime < rp.NextOutfit || !inst.puppets.TryGetValue(rp.ClientId, out var pp) ||
                pp.vis == null || !pp.vis.activeInHierarchy) return false;
            rp.NextOutfit = Time.unscaledTime + 1f;
            return ReplaceBody(pp,outfit);
        }

        static bool ReplaceBody(Puppet pp,int outfit)
        {
            var next=new GameObject("NewVisual");
            next.transform.SetParent(pp.t,false);
            try
            {
                var model=Phase1CharacterFactory.Attach(SoldierModel.OutfitName(outfit),next.transform,
                    Phase1CharacterFactory.StandingHeight,out var animator);
                if(!model && outfit!=0)
                {
                    model=Phase1CharacterFactory.Attach("PlayerSoldier",next.transform,Phase1CharacterFactory.StandingHeight,out animator);
                    if(model) SoldierModel.TintOutfit(model.GetComponentsInChildren<Renderer>(true),outfit);
                }
                if(!model && (!pp.vis || !Renderable(pp.bodyMeshes)))
                {
                    model=Phase1CharacterFactory.Attach("EnemySoldier",next.transform,Phase1CharacterFactory.StandingHeight,out animator);
                    if(!model) model=GlbLoader.Spawn("Enemy_Soldier",Phase1CharacterFactory.StandingHeight,
                        next.transform,next.transform.position,0,false,true);
                }
                if(!model) return false;
                var meshes=PrepareRemote(model);
                if(!Renderable(meshes)) return false;
                if(pp.vis)
                {
                    pp.vis.name="Retired";
                    pp.vis.SetActive(false);
                    pp.vis.transform.SetParent(null);
                    Destroy(pp.vis);
                }
                next.name="V";
                pp.vis=next;
                pp.bodyMeshes=meshes;
                pp.anim=animator;
                pp.rp.CabinVisual=next.transform;
                pp.rp.Outfit=outfit;
                return true;
            }
            catch(Exception error)
            {
                Debug.LogWarning("[Avatar] Body replacement failed: "+error.Message);
                return false;
            }
            finally
            {
                if(next && pp.vis!=next) { next.SetActive(false); Destroy(next); }
            }
        }

        void ApplyState(ulong id, Vector3 p, float yaw, bool alive, byte mode, Vector3? shell, ushort pose, bool dropping, byte aircraft, byte shellKind, Vector4? operatorPose,uint order,bool passenger)
        {
            Puppet pp;
            if (puppets.TryGetValue(id,out pp) && (!pp.t || !pp.rp))
            {
                if(pp.t) Destroy(pp.t.gameObject);
                puppets.Remove(id);
                TraceAvatar(id,"recreate missing root",order);
            }
            if (!puppets.TryGetValue(id, out pp))
            {
                pp = new Puppet();
                var root = new GameObject("Player_" + id);
                pp.rp = root.AddComponent<RemotePlayer>(); pp.rp.ClientId = id;
                pp.rp.Canopy = root.AddComponent<ParachuteView>();
                pp.cap = root.AddComponent<CapsuleCollider>();
                pp.cap.center = Vector3.up * (Phase1CharacterFactory.StandingHeight * .5f); pp.cap.height = Phase1CharacterFactory.StandingHeight; pp.cap.radius = .35f;
                // يجعل اللاعب الآخر هدفاً صالحاً للقفل والانقضاض والتصوير للطائرتين (دون تشغيل ذكاء العدو).
                pp.hp = root.AddComponent<Health>();
                pp.hp.Init(100f, 0f);
                ulong victimId = id; Health ph = pp.hp;
                pp.hp.Changed += hh =>
                {
                    float lost = ph.maxHealth - ph.health;
                    if (lost > .01f) { ph.health = ph.maxHealth; OnLocalHit(victimId, lost); }
                };
                pp.enemy = root.AddComponent<EnemyAI>();
                pp.enemy.enabled = false;
                EnemyAI.All.Add(pp.enemy);
                pp.vis = new GameObject("V"); pp.vis.transform.SetParent(root.transform, false);
                var real = Phase1CharacterFactory.Attach("PlayerSoldier", pp.vis.transform, Phase1CharacterFactory.StandingHeight, out pp.anim);
                if (real == null) real = Phase1CharacterFactory.Attach("EnemySoldier", pp.vis.transform, Phase1CharacterFactory.StandingHeight, out pp.anim);
                if (!real) real=GlbLoader.Spawn("Enemy_Soldier", Phase1CharacterFactory.StandingHeight, pp.vis.transform, pp.vis.transform.position, 0f, false, true);
                if(real) pp.bodyMeshes=PrepareRemote(real);
                pp.rp.CabinVisual=pp.vis.transform;
                pp.yOff = 0f;
                // Keep the factory height and collider scale identical on all clients.
                pp.t = root.transform; pp.pos = p;
                pp.t.position = p + Vector3.up * pp.yOff;
                root.AddComponent<RemoteHandsIK>();
                puppets[id] = pp;
            }
            if (shell.HasValue && grenadeSource != null)
            {
                bool first = pp.shell == null || !pp.shell.gameObject.activeSelf;
                if (pp.shell == null || pp.shellKind != shellKind)
                {
                    if (pp.shell) Destroy(pp.shell.gameObject);
                    pp.shellKind = shellKind;
                    pp.shell = grenadeSource.CreateReplica(pp.t,shellKind);
                    first = true;
                }
                pp.shellPos = shell.Value;
                if (first) { pp.shell.position = shell.Value; pp.shell.gameObject.SetActive(true); }
            }
            else if (pp.shell != null && pp.shell.gameObject.activeSelf) pp.shell.gameObject.SetActive(false);
            bool newRound=pp.epoch!=roundId;
            if(newRound || pp.rp.Alive!=alive || pp.airMode!=mode || pp.passengerBit!=passenger)
                TraceAvatar(id,alive ? "alive/mode change" : "death",order);
            pp.epoch=roundId;
            pp.motion=order;
            pp.passengerBit=passenger;
            bool switched=pp.remoteControl!=operatorPose.HasValue;
            pp.remoteControl=operatorPose.HasValue;
            if (pp.remoteControl)
            {
                pp.dronePos=p;
                pp.droneYaw=yaw;
                var body=operatorPose.Value;
                p=new Vector3(body.x,body.y,body.z);
                yaw=body.w;
            }
            if ((mode == 0 || pp.remoteControl) && !dropping) pp.lastGround = p;
            bool boarded=alive && dropping && mode==0 && aircraft!=0 && PlayerController.AtCabin(p);
            float interval=Time.unscaledTime-pp.last;
            bool resetPose=newRound || switched || pp.last<=0f || pp.airMode!=mode || pp.rp.Boarded!=boarded || interval>1.25f ||
                (p-pp.t.position).sqrMagnitude>400f || (!pp.rp.Alive && alive);
            if(resetPose)
            {
                pp.t.SetPositionAndRotation(p+Vector3.up*pp.yOff,Quaternion.Euler(0f,yaw,0f));
                if(localRideActive && localRide!=null && localRide.driver==id) ResetPassengerChase();
                pp.strideSpeed=0f;
                pp.rp.Reverse=false;
                pp.rp.LegAngle=0f;
                pp.contacts=default;
            }
            pp.segmentStart=pp.t.position;
            pp.startYaw=pp.t.eulerAngles.y;
            pp.segmentSeconds=resetPose ? 0f : Mathf.Clamp(interval,.075f,.22f);

            pp.rp.Dropping = dropping;
            pp.rp.Boarded = boarded;
            pp.aircraft=boarded ? aircraft : (byte)0;
            pp.flightPose = pose;
            pp.pos = p; pp.yaw = yaw; pp.last = Time.unscaledTime;
            if (pp.rp != null) { pp.rp.Alive = alive; pp.rp.AirMode = mode; }
            if (pp.enemy != null) pp.enemy.state = alive ? EnemyState.Patrol : EnemyState.Dead;
            if(!boarded) pp.cabin?.Hide();
            // LateUpdate owns body and collider after seat and rescue reconciliation.
            if (pp.airMode != mode || switched || newRound) SetAir(pp, mode);
            if (pp.remoteControl && pp.air && resetPose)
                pp.air.transform.SetPositionAndRotation(pp.dronePos,Quaternion.Euler(0,pp.droneYaw,0));
            if (mode!=2) pp.intercepted=false;
            bool showAir=alive && !pp.intercepted;
            if (pp.air != null && pp.air.activeSelf != showAir) pp.air.SetActive(showAir);
        }

        void SetAir(Puppet pp, int mode)
        {
            if (pp.air != null) { pp.air.SetActive(false); Destroy(pp.air); }
            pp.air = null; pp.props.Clear(); pp.airMode = mode;
            pp.jsound = null; pp.gDown = pp.gUp = null; pp.gearIsDown = true;
            if (mode == 0 || mode >= 4) return;
            if (mode == 3) { SetJetAir(pp); return; }
            GameObject g = null;
            if (mode == 1)
            {
                if (GlbLoader.Available("Prop_MiniDrone"))
                {
                    g = GlbLoader.Clone("Prop_MiniDrone", pp.t);
                    if (g != null) g.transform.localScale = Vector3.one * 1.5f;
                }
            }
            else
            {
                g = GlbLoader.Spawn("Prop_UAV", 7f, pp.t, pp.t.position, 0f, false, false);
                if (g != null)
                {
                    g.transform.localPosition = Vector3.zero;
                    g.transform.localRotation = Quaternion.identity;
                }
            }
            if (g == null) return;
            pp.air = g;
            foreach (var tr in g.GetComponentsInChildren<Transform>(true))
                if (tr.name.StartsWith("Prop") && tr != g.transform) pp.props.Add(tr);
            var au = g.AddComponent<AudioSource>();
            au.clip = Sfx.Get(mode == 1 ? "drone_motor" : "uav_large_motor");
            au.loop = true; au.playOnAwake = false;
            au.spatialBlend = 1f;
            au.rolloffMode = AudioRolloffMode.Linear;
            au.volume = mode == 1 ? .85f : .65f;
            au.minDistance = mode == 1 ? 4f : 18f;
            au.maxDistance = mode == 1 ? 170f : 650f;
            au.dopplerLevel = .1f;
            if (au.clip != null) au.Play();
        }

        // مجسم طائرة YF-23 للاعب الآخر: يميل حسب حركته ويُسمع محركه.
        internal static bool JetMarker(out Vector3 point)
        {
            point = default;
            var plane = JetFlight.Instance;
            if (!plane) return false;
            if (!plane.Taken || plane.Piloted) { point=plane.transform.position; return true; }
            if (inst)
                foreach (var p in inst.puppets.Values)
                    if (p.airMode==3 && p.air && p.air.activeInHierarchy && p.t)
                    { point=p.t.position; return true; }
            return false;
        }

        internal static void HideFlightReplica()
        {
            if (inst == null) return;
            foreach (var p in inst.puppets.Values)
                if (p.airMode == 3 && p.air != null) p.air.SetActive(false);
        }

        void SetJetAir(Puppet pp)
        {
            GameObject g = GlbLoader.Available("Jet_YF23")
                ? GlbLoader.Spawn("Jet_YF23", 17f, pp.t, pp.t.position, 90f, false) : null;
            if (g != null)
            {
                g.transform.localPosition = Vector3.zero;
                g.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                JetFlight.SortParts(g.transform, out pp.gDown, out pp.gUp);
            }
            else return;
            pp.air = g;
            pp.gearIsDown = (pp.flightPose & 16384) == 0; // Force the initial wheel refresh.
            if (JetFlight.Instance != null) JetFlight.Instance.SetTaken(true);
            pp.jsound = JetEngineLoop.Attach(g);
        }

        void ClearPuppets()
        {
            foreach (var kv in puppets) if (kv.Value.t != null) Destroy(kv.Value.t.gameObject);
            puppets.Clear();
        }

        // ---------------- الجولات ----------------
        void ShowBanner(string s, float t)
        {
            if (bannerText == null) return;
            bannerText.text = ArabicText.Fix(s);
            bannerStart = Time.unscaledTime;
            bannerUntil = bannerStart + Mathf.Max(t,.25f);
            banner.alpha = 0;
            banner.gameObject.SetActive(true);
        }

        void CheckRound()
        {
            if (teamMode)
            {
                ReconcileTeams();
                if (EndTeamRound()) { roundEnding = true; roundTask = StartCoroutine(RoundEndRoutine()); }
                return;
            }
            int total = 1 + puppets.Count;
            if (total < 2 && !zoneLive) return;
            int alive = (playerHp == null || !playerHp.IsDead) ? 1 : 0;
            foreach (var kv in puppets) if (kv.Value.rp != null && kv.Value.rp.Alive) alive++;
            if (alive <= 1) { roundEnding = true; roundTask = StartCoroutine(RoundEndRoutine()); }
        }

        System.Collections.IEnumerator RoundEndRoutine()
        {
            BroadcastRound(0); ToastRoundEnd();
            yield return new WaitForSecondsRealtime(4f);
            roundTask = null;
            if (!InRoom || session == null || nm == null || !nm.IsListening || !nm.IsServer) yield break;
            if(coopMatchFinished)
            {
                if(panel)panel.SetActive(true);
                SetStatus("فاز الفريق! ابدأ جولة جديدة عندما تكون جاهزا");
                yield break;
            }
            roundId++;
            BroadcastRound(1); DoRoundStart();
            roundEnding = false;
        }

        float lastEndCue=-10f;
        void ToastRoundEnd()
        {
            if (Time.unscaledTime-lastEndCue<1f) return;
            lastEndCue=Time.unscaledTime;
            bool a = teamMode ? winningTeam != NoTeam && winningTeam == TeamOf(nm.LocalClientId) :
                playerHp == null || !playerHp.IsDead;
            Sfx.Play2D(a ? "win" : "end",.6f);
            if(coopMatchFinished)
            {
                Toast("فاز الفريق! انتهت جولة البقاء",6f);
                return;
            }
            Toast(a ? (teamMode ? "فاز فريقك! جولة جديدة بعد قليل" : "فزت بالجولة! جولة جديدة بعد قليل") :
                "انتهت الجولة. جولة جديدة بعد قليل", 4f);
        }

        void DoRoundStart()
        {
            ResetBagSession();
            ResetTeamLocation();
            coopMatchFinished=false;
            ResetPassengers();
            ResetRescue();
            winningTeam = NoTeam;
            nextTeamSnapshot = 0f;
            ProximityProp.ResetSceneryDamage();
            SheetFx.ClearSceneryHorizon();
            if (Fleet.Live) Fleet.Live.ResetAmmo();
            remoteRockets?.Clear();
            ResetPowers();
            if (nm.IsServer)
                foreach(ulong id in nm.ConnectedClientsIds)
                    if (id!=nm.LocalClientId) SyncPowers(id);
            entryPending = false;
            if (roomWeapons != null) roomWeapons.SetLootMode(false);
            if (grenadeSource != null) grenadeSource.ResetRound();
            ResetCars();
            zoneLive = wasOutside = false;
            graceUntil = Time.unscaledTime + 4f;
            WeaponCrates.ResetAll();
            if (GameUI.Instance == null || pc == null) return;
            AllowRespawn = true;
            NetWorldSync.ResetJet(true);
            GameUI.Instance.RespawnNow();
            AllowRespawn = false;
            ResetCabinClock(false);
            entryPending=true;
            if (nm.IsServer) { PublishCabinSnapshot(true); EnterByParachute(); }
            Toast("بدأت جولة جديدة", 3f);
        }

        void BroadcastRound(byte phase)
        {
            foreach (var cid in nm.ConnectedClientsIds)
            {
                if (cid == NetworkManager.ServerClientId) continue;
                using (var w = new FastBufferWriter(8, Allocator.Temp))
                {
                    w.WriteValueSafe(phase); w.WriteValueSafe(roundId); w.WriteValueSafe(winningTeam);
                    nm.CustomMessagingManager.SendNamedMessage(MsgRound, cid, w, NetworkDelivery.ReliableSequenced);
                }
            }
        }

        void OnRoundMessage(ulong sender, FastBufferReader r)
        {
            if (!InRoom || sender != NetworkManager.ServerClientId) return;
            r.ReadValueSafe(out byte phase);
            r.ReadValueSafe(out uint epoch);
            if (!r.TryBeginRead(1)) return;
            r.ReadValueSafe(out byte winner);
            if (epoch < roundId || winner > TeamB) return;
            roundId = epoch;
            winningTeam = winner;
            roundEnding = phase == 0;
            if(roundEnding)
            {
                coopMatchFinished=coopMode && winner==TeamA;
                ToastRoundEnd();
                if(coopMatchFinished) StartCoroutine(ShowCoopVictoryPanel(epoch));
            }
            else DoRoundStart();
        }

        System.Collections.IEnumerator ShowCoopVictoryPanel(uint epoch)
        {
            yield return new WaitForSecondsRealtime(4f);
            if(InRoom && roundEnding && coopMatchFinished && epoch==roundId)
            {
                if(panel)panel.SetActive(true);
                SetStatus("فاز الفريق! انتظر المضيف لبدء جولة جديدة");
            }
        }

        // ---------------- صناديق الأسلحة ----------------
        /// The server decides, so two players can never take the same weapon.
        public static void UseCrate(int index, byte to)
        {
            var me = inst;
            if(index<0 || index>=WeaponCrates.Count || index>=CrateSync) return;
            if (!InRoom)
            {
                if ((me == null || !me.busy) && WeaponCrates.CanAdvance(index, to))
                    WeaponCrates.Apply(index, to, true);
                return;
            }
            if (me == null || me.nm == null || !me.nm.IsListening || me.roundEnding ||
                (!me.nm.IsServer && (!me.cratesSynced || !me.nm.IsConnectedClient))) return;
            if (!me.nm.IsServer && !me.bagReady) return;
            if (me.nm.IsServer) me.ServerCrate(me.nm.LocalClientId, (byte)index, to);
            else me.AskServer((byte)index, to);
        }

        void AskServer(byte index, byte to)
        {
            using (var w = new FastBufferWriter(8, Allocator.Temp))
            {
                w.WriteValueSafe(index); w.WriteValueSafe(to); w.WriteValueSafe(roundId);
                nm.CustomMessagingManager.SendNamedMessage(MsgCrateUse, NetworkManager.ServerClientId, w, NetworkDelivery.ReliableSequenced);
            }
        }

        void ServerCrate(ulong by, byte index, byte to)
        {
            if (!InRoom || roundEnding || index>=WeaponCrates.Count || to>WeaponCrates.Taken ||
                IsRidePassenger(by) || IsRescueDowned(by)) return;
            if(!WeaponCrates.CanAdvance(index,to))
            {
                // Return the authoritative prior result to a retrying peer.
                // Only the recorded recipient can receive a taken receipt.
                byte current=WeaponCrates.State(index);
                if(by!=nm.LocalClientId && current>=to && to!=WeaponCrates.Closed)
                    SendCrate(by,index,current,current==WeaponCrates.Taken?WeaponCrates.Recipient(index):ulong.MaxValue);
                return;
            }
            if (by == nm.LocalClientId)
            {
                if (pc == null || !pc.isActiveAndEnabled || (playerHp != null && playerHp.IsDead) ||
                    !WeaponCrates.Reachable(index, pc.transform.position, pc.transform)) return;
            }
            else if (!puppets.TryGetValue(by, out var pp) || pp.rp == null || !pp.rp.Alive ||
                pp.airMode != 0 || Time.unscaledTime - pp.last > .6f ||
                !WeaponCrates.Reachable(index, pp.pos, pp.t, .45f)) return;
            if(to==WeaponCrates.Taken && by!=nm.LocalClientId)
            {
                if(!bagPeers.TryGetValue(by,out var account) || account.Revision==0) return;
                account.Grant(index);
            }
            if(to==WeaponCrates.Taken) WeaponCrates.RecordRecipient(index,by);
            WeaponCrates.Apply(index, to, by == nm.LocalClientId);
            foreach (var cid in nm.ConnectedClientsIds)
                if (cid != NetworkManager.ServerClientId) SendCrate(cid, index, to, by);
        }

        void SendCrate(ulong target, byte index, byte state, ulong by)
        {
            using (var w = new FastBufferWriter(16, Allocator.Temp))
            {
                w.WriteValueSafe(index); w.WriteValueSafe(roundId); w.WriteValueSafe(state); w.WriteValueSafe(by);
                nm.CustomMessagingManager.SendNamedMessage(MsgCrate, target, w, NetworkDelivery.ReliableSequenced);
            }
        }

        void OnServerGotCrate(ulong sender, FastBufferReader r)
        {
            if(!InRoom || !nm || !nm.IsServer || !nm.ConnectedClients.ContainsKey(sender) || !r.TryBeginRead(6)) return;
            r.ReadValueSafe(out byte index); r.ReadValueSafe(out byte to);
            r.ReadValueSafe(out uint epoch);
            if (!InRoom) return;
            if (index != CrateSync)
            {
                if (epoch == roundId) ServerCrate(sender, index, to);
                return;
            }
            using (var w = new FastBufferWriter(16 + WeaponCrates.Count, Allocator.Temp))
            {
                w.WriteValueSafe(CrateSync); w.WriteValueSafe(roundId);
                w.WriteValueSafe(roundEnding); w.WriteValueSafe(WeaponCrates.Count);
                for (int i = 0; i < WeaponCrates.Count; i++) w.WriteValueSafe(WeaponCrates.State(i));
                w.WriteValueSafe(zoneLive && !roundEnding);
                nm.CustomMessagingManager.SendNamedMessage(MsgCrate, sender, w, NetworkDelivery.ReliableSequenced);
            }
            for (byte i = 0; i < drivers.Length; i++) SendCar(sender, Snapshot, i);
            PublishCabinSnapshot(true);
            SendZone(sender);
            SyncPowers(sender);
            SyncFleet(sender);
        }

        void OnClientGotCrate(ulong sender, FastBufferReader r)
        {
            if (!InRoom || sender != NetworkManager.ServerClientId || !r.TryBeginRead(5)) return;
            r.ReadValueSafe(out byte index); r.ReadValueSafe(out uint epoch);
            if (epoch < roundId) return;
            if (index == CrateSync)
            {
                if(!r.TryBeginRead(5)) return;
                r.ReadValueSafe(out bool ending); r.ReadValueSafe(out int count);
                if (count != WeaponCrates.Count || !r.TryBeginRead(count)) return;
                bool reset=!cratesSynced || epoch!=roundId;
                roundId = epoch;
                roundEnding = ending;
                // Repeated same-round snapshots are monotonic and do not clear
                // already-issued local inventory receipts.
                if(reset) WeaponCrates.ResetAll();
                for (int i = 0; i < count; ++i)
                {
                    r.ReadValueSafe(out byte value);
                    if (value != WeaponCrates.Closed) WeaponCrates.Apply(i, value, false, true);
                }
                bool waitForZone = false;
                if (r.TryBeginRead(1)) r.ReadValueSafe(out waitForZone);
                cratesSynced = true;
                awaitingZoneEntry=waitForZone;
                if (entryPending && !waitForZone && !ending && trainingRouteKnown) EnterByParachute();
                return;
            }
            if (!cratesSynced || epoch != roundId || !r.TryBeginRead(9)) return;
            r.ReadValueSafe(out byte state); r.ReadValueSafe(out ulong by);
            WeaponCrates.Apply(index, state, by == nm.LocalClientId && bagReady);
            if(by==nm.LocalClientId && state==WeaponCrates.Taken && bagReady) PublishBag();
        }

        void Update()
        {
            remoteRockets?.Tick(Time.deltaTime);
            CheckCars();
            TickZone();
            TickCabinRoster();
            if (puppets.Count > 0 && Time.unscaledTime > nextReveal)
            {
                nextReveal = Time.unscaledTime + .3f;
                bool airborne = (uavRef != null && uavRef.Flying) || miniRef != null;
                if (airborne)
                    foreach (var kv in puppets) if (kv.Value.enemy != null) kv.Value.enemy.RevealFor(.8f);
            }
            if (banner && bannerUntil > 0)
            {
                float remain = bannerUntil-Time.unscaledTime;
                if (remain <= 0)
                {
                    banner.gameObject.SetActive(false);
                    bannerUntil = 0;
                }
                else
                {
                    float fade = Mathf.Min((Time.unscaledTime-bannerStart)*8,remain*5);
                    banner.alpha = Mathf.SmoothStep(0,1,Mathf.Clamp01(fade));
                }
            }
            if (nm != null && nm.IsListening && nm.IsServer && session != null && InRoom && !roundEnding &&
                Time.unscaledTime > graceUntil && Time.unscaledTime > nextCheck)
            {
                nextCheck = Time.unscaledTime + .5f;
                CheckRound();
            }
            if (nm != null && nm.IsListening && session != null)
            {
                if (!handlersRegistered) RegisterHandlers();
                if (entryPending && InRoom && (nm.IsServer || (cratesSynced && (zoneLive || (trainingRouteKnown && !awaitingZoneEntry)))) && !roundEnding)
                    EnterByParachute();
                if (InRoom && !cratesSynced && !nm.IsServer && nm.IsConnectedClient && Time.unscaledTime > nextCrateAsk)
                {
                    nextCrateAsk = Time.unscaledTime + 2f;
                    AskServer(CrateSync, 0);
                }
                sendTimer += Time.unscaledDeltaTime;
                if (sendTimer >= SendInterval)
                {
                    sendTimer %= SendInterval;
                    try { SendMyState(); }
                    catch (Exception error)
                    {
                        if (Time.unscaledTime >= nextStateWarning)
                        {
                            nextStateWarning = Time.unscaledTime + 5f;
                            Debug.LogWarning("[Net] State send failed " + error);
                        }
                    }
                }
            }
            expired.Clear();
            var dead = expired;
            foreach (var kv in puppets)
            {
                var pp = kv.Value;
                if (pp.t == null || !pp.rp)
                {
                    if(pp.t) Destroy(pp.t.gameObject);
                    dead.Add(kv.Key); continue;
                }
                // Clients remove departed peers via the reliable cabin roster.
                // Keep a stale actor visible but never allow hits on a frozen collider.
                if (nm && nm.IsListening && nm.IsServer && !nm.ConnectedClients.ContainsKey(kv.Key))
                {
                    Destroy(pp.t.gameObject);
                    dead.Add(kv.Key);
                    continue;
                }
                if(pp.epoch!=roundId) continue;
                float k = 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime);
                Vector3 target = pp.pos + Vector3.up * pp.yOff;
                if(pp.rp && pp.rp.Boarded)
                {
                    // Presentation is committed by the cabin LateUpdate.
                    pp.contacts=default; pp.strideSpeed=0f;
                    continue;
                }
                bool showShell = pp.shell != null && pp.shell.gameObject.activeSelf;
                Vector3 oldShell = showShell ? pp.shell.position : Vector3.zero;
                Vector3 before = pp.t.position;
                // One bounded sample interval for ground avatars. No extrapolation
                // through walls. Gameplay queries continue to use the received pp.pos.
                bool stride=pp.airMode==0 && pp.rp && !pp.rp.Dropping && pp.segmentSeconds>0f;
                float progress=stride ? Mathf.Clamp01((Time.unscaledTime-pp.last)/pp.segmentSeconds) : 1f;
                bool passengerCar=FollowPassengerCar(kv.Key,pp);
                float rideDt=Mathf.Min(Time.unscaledDeltaTime,.1f);
                if(passengerCar && rideDt>0f)
                    pp.t.position=Vector3.SmoothDamp(before,target,ref chaseVelocity,RideSmoothTime,Mathf.Infinity,rideDt);
                else pp.t.position=stride ? Vector3.Lerp(pp.segmentStart,target,progress) : Vector3.Lerp(before,target,k);
                if (pp.airMode==0 && pp.rp && pp.rp.Alive && !pp.rp.Prone && (target-before).sqrMagnitude<9f)
                    pp.contacts.Sample(pp.t.position-Vector3.up*pp.yOff,pp.t.right,pp.rp.Dropping,pp.rp.Crouched,true);
                else pp.contacts=default;
                if (pp.airMode>=1 && pp.airMode<=3 && pp.rp && pp.rp.Alive)
                    pp.wake.Sample(pp.remoteControl ? pp.dronePos : pp.t.position,pp.airMode);
                else pp.wake=default;
                if (pp.anim != null)
                {
                    float dtu = Mathf.Max(.0001f, Time.unscaledDeltaTime);
                    Vector3 dv = pp.t.position - before; dv.y = 0f;
                    pp.spd = Mathf.Lerp(pp.spd, dv.magnitude / dtu, 1f - Mathf.Exp(-10f * dtu));
                    // Teleports and aerial displacement are not stride samples.
                    float strideLimit = Mathf.Max(1f, pc != null ? pc.sprintSpeed : PlayerController.DefaultSprintSpeed) * 1.25f;
                    if (pp.airMode != 0 || pp.rp.Dropping || dv.sqrMagnitude > 4f)
                        pp.strideSpeed = 0f;
                    else
                    {
                        float measured = Mathf.Min(strideLimit,dv.magnitude / dtu);
                        pp.strideSpeed = Mathf.Lerp(pp.strideSpeed, measured, 1f - Mathf.Exp(-16f * dtu));
                    }
                    Vector3 local = pp.t.InverseTransformDirection(dv);
                    float angle = !pp.rp.Dropping && !pp.rp.Prone && pp.airMode == 0 && pp.strideSpeed > .25f && dv.sqrMagnitude > .000001f
                        ? Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg : 0f;
                    if (!RemotePresentation.HoldHeading(stride && !pp.rp.Prone,pp.strideSpeed,dv.sqrMagnitude,Time.unscaledTime-pp.last))
                    {
                        pp.rp.Reverse = Mathf.Abs(angle) > (pp.rp.Reverse ? 94f : 108f);
                        if (pp.rp.Reverse) angle -= Mathf.Sign(angle) * 180f;
                        pp.rp.LegAngle = Mathf.LerpAngle(pp.rp.LegAngle, Mathf.Clamp(angle,-55f,55f), 1f-Mathf.Exp(-13f*dtu));
                    }
                    SoldierModel.DriveGait(pp.anim, pc, pp.airMode == 0 && !pp.rp.Dropping ? pp.strideSpeed : 0f, pp.rp.Prone,
                        pp.rp.Reverse, pp.rp.SupportsReverse, dtu);
                }
                if (pp.airMode == 3)
                {
                    float pitch = (pp.flightPose & 127) - 63;
                    float roll = ((pp.flightPose >> 7) & 127) - 63;
                    pp.t.rotation = Quaternion.Slerp(pp.t.rotation, Quaternion.Euler(-pitch, pp.yaw, roll), k);
                    if (pp.jsound != null) pp.jsound.SetLoad(pp.spd / 90f);
                    if (pp.gDown != null)
                    {
                        bool down = (pp.flightPose & 16384) != 0;
                        if (down != pp.gearIsDown)
                        {
                            pp.gearIsDown = down;
                            foreach (var r in pp.gDown) if (r != null) r.enabled = down;
                            foreach (var r in pp.gUp) if (r != null) r.enabled = !down;
                        }
                    }
                }
                else if(passengerCar && rideDt>0f)
                    pp.t.rotation=Quaternion.Euler(0f,Mathf.SmoothDampAngle(pp.t.eulerAngles.y,pp.yaw,
                        ref chaseYawSpeed,RideSmoothTime,Mathf.Infinity,rideDt),0f);
                else
                    pp.t.rotation = stride ? Quaternion.Euler(0,Mathf.LerpAngle(pp.startYaw,pp.yaw,progress),0) :
                        Quaternion.Slerp(pp.t.rotation, Quaternion.Euler(0, pp.yaw, 0), k);
                if (pp.airMode >= 4 && pp.airMode < 4 + drivers.Length && drivers[pp.airMode - 4] == kv.Key)
                {
                    var car = TrainingCar.At(pp.airMode - 4);
                    if (car != null) car.Place(pp.t.position, pp.t.eulerAngles.y);
                }
                if (showShell)
                {
                    if (Time.unscaledTime - pp.last > .55f) pp.shell.gameObject.SetActive(false);
                    else pp.shell.position = Vector3.Lerp(oldShell, pp.shellPos, k);
                }
                if (pp.remoteControl && pp.air)
                {
                    var drone=pp.air.transform;
                    drone.SetPositionAndRotation(Vector3.Lerp(drone.position,pp.dronePos,k),
                        Quaternion.Slerp(drone.rotation,Quaternion.Euler(0,pp.droneYaw,0),k));
                }
                for (int pi = 0; pi < pp.props.Count; pi++)
                    if (pp.props[pi] != null) pp.props[pi].Rotate(0f, 2400f * Time.unscaledDeltaTime, 0f, Space.Self);
            }
            foreach (var id in dead) puppets.Remove(id);
            TickTeams();
            TickCoopBots();
            TickPassengers();
            TickRescue();
        }

        // ---------------- الواجهة ----------------
        void SetStatus(string s) { status = s; if (statusText != null) statusText.text = ArabicText.Fix(s); }

        void BuildUi()
        {
            font = Resources.Load<Font>("Fonts/ArabicFont");
            if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Noto Sans Arabic", "Noto Naskh Arabic", "Droid Arabic Naskh", "Arial", "Roboto" }, 40);
            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem"); es.transform.SetParent(transform);
                es.AddComponent<EventSystem>(); es.AddComponent<StandaloneInputModule>();
            }
            var cgo = new GameObject("NetCanvas"); cgo.transform.SetParent(transform);
            var cv = cgo.AddComponent<Canvas>(); cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.sortingOrder = 400;
            var sc = cgo.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = .5f;
            cgo.AddComponent<GraphicRaycaster>();

            panel = new GameObject("Panel"); panel.transform.SetParent(cgo.transform, false);
            var prt = panel.AddComponent<RectTransform>();
            prt.anchorMin = prt.anchorMax = new Vector2(0, 1); prt.pivot = new Vector2(0, 1);
            prt.anchoredPosition = new Vector2(330, -120); prt.sizeDelta = new Vector2(620, 520);
            panel.AddComponent<Image>().color = new Color(.05f, .07f, .1f, .92f);

            statusText = MakeText(panel.transform, "", new Vector2(0, -20), new Vector2(580, 70), 30, Color.white);
            codeText = MakeText(panel.transform, "", new Vector2(0, -90), new Vector2(580, 80), 60, new Color(1f, .75f, .2f));
            var create = MakeButton(panel.transform, "إنشاء غرفة", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -250), new Vector2(520, 80), new Color(.15f, .55f, .2f, 1), 36);
            create.onClick.AddListener(CreateRoom);
            var zone = MakeButton(panel.transform, "بدء جولة هبوط", new Vector2(.5f, 1f),
                new Vector2(.5f, 1f), new Vector2(0, -177), new Vector2(520, 60),
                new Color(.1f, .38f, .45f, 1f), 30);
            zone.onClick.AddListener(BeginZone);

            var igo = new GameObject("Input"); igo.transform.SetParent(panel.transform, false);
            var irt = igo.AddComponent<RectTransform>();
            irt.anchorMin = irt.anchorMax = new Vector2(.5f, 1); irt.pivot = new Vector2(.5f, 1);
            irt.anchoredPosition = new Vector2(-130, -350); irt.sizeDelta = new Vector2(250, 80);
            igo.AddComponent<Image>().color = new Color(1, 1, 1, .95f);
            var ph = MakeText(igo.transform, "الرمز", Vector2.zero, new Vector2(240, 70), 30, new Color(.4f, .4f, .4f));
            var tx = MakeText(igo.transform, "", Vector2.zero, new Vector2(240, 70), 40, Color.black, false);
            input = igo.AddComponent<InputField>();
            input.textComponent = tx; input.placeholder = ph; input.characterLimit = 8;
            input.contentType = InputField.ContentType.Alphanumeric;

            var join = MakeButton(panel.transform, "دخول", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(150, -350), new Vector2(240, 80), new Color(.8f, .45f, .1f, 1), 36);
            join.onClick.AddListener(JoinRoom);
            var leave = MakeButton(panel.transform, "خروج من الغرفة", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(-130, -450), new Vector2(250, 60), new Color(.5f, .15f, .15f, 1), 28);
            leave.onClick.AddListener(LeaveRoom);
            var close = MakeButton(panel.transform, "إغلاق", new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(150, -450), new Vector2(240, 60), new Color(.3f, .3f, .35f, 1), 28);
            close.onClick.AddListener(() => panel.SetActive(false));
            BuildTeamUi(cgo.transform);
            BuildPassengerUi(cgo.transform);
            BuildRescueUi(cgo.transform);
            panel.SetActive(false);
            PanelReveal.Attach(panel);
            var notice = new GameObject("Round notice",typeof(RectTransform)).GetComponent<RectTransform>();
            notice.SetParent(cgo.transform,false);
            notice.anchorMin = notice.anchorMax = notice.pivot = new Vector2(.5f,1);
            notice.anchoredPosition = new Vector2(0,-110);
            notice.sizeDelta = new Vector2(1000,80);
            banner = notice.gameObject.AddComponent<CanvasGroup>();
            banner.blocksRaycasts = false;
            var plate = notice.gameObject.AddComponent<Image>();
            plate.color = new Color(.025f,.065f,.10f,.89f);
            plate.raycastTarget = false;
            bannerText = MakeText(notice,"",Vector2.zero,new Vector2(968,80),42,new Color(1f,.81f,.41f));
            bannerText.resizeTextForBestFit = true;
            bannerText.resizeTextMinSize = 22;
            bannerText.resizeTextMaxSize = 42;
            notice.gameObject.SetActive(false);
        }

        Text MakeText(Transform parent, string s, Vector2 pos, Vector2 size, int fs, Color col, bool fix = true)
        {
            var go = new GameObject("Text"); go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            if (parent.name == "Input") { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = new Vector2(8, 4); rt.offsetMax = new Vector2(-8, -4); }
            else { rt.anchorMin = rt.anchorMax = new Vector2(.5f, 1); rt.pivot = new Vector2(.5f, 1); rt.anchoredPosition = pos; rt.sizeDelta = size; }
            var t = go.AddComponent<Text>();
            t.font = font; t.fontSize = fs; t.color = col; t.alignment = TextAnchor.MiddleCenter; t.raycastTarget = false;
            t.text = fix ? ArabicText.Fix(s) : s;
            return t;
        }

        Button MakeButton(Transform parent, string label, Vector2 amin, Vector2 amax, Vector2 pos, Vector2 size, Color col, int fs)
        {
            var go = new GameObject("Btn"); go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = amin; rt.anchorMax = amax; rt.pivot = amin == new Vector2(0, 1) ? new Vector2(0, 1) : new Vector2(.5f, 1);
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            var img = go.AddComponent<Image>(); img.color = col;
            var b = go.AddComponent<Button>(); b.targetGraphic = img;
            var t = new GameObject("L"); t.transform.SetParent(go.transform, false);
            var trt = t.AddComponent<RectTransform>(); trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = trt.offsetMax = Vector2.zero;
            var tx = t.AddComponent<Text>(); tx.font = font; tx.fontSize = fs; tx.color = Color.white; tx.alignment = TextAnchor.MiddleCenter; tx.raycastTarget = false;
            tx.text = ArabicText.Fix(label);
            return b;
        }
    }
}
