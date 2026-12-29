using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace WarZone.Net
{
    /// يزامن شكل كل لاعب: السلاح في اليد، السلاح على الظهر، والوقوف/الانحناء/الانبطاح.
    /// مستقل عن NetLobby: رسائل مسماة خاصة به، ويجد اللاعبين الآخرين عبر RemotePlayer.
    [DefaultExecutionOrder(120)] // Resolve the remote back pose after CharGroundSnap.
    public class NetWeaponSync : MonoBehaviour
    {
        const string MsgToServer = "wz_look_c";
        const string MsgToClients = "wz_look_s";
        const float SendInterval = .5f;
        const float ScanInterval = .5f;

        class Held
        {
            public readonly DanceMotion dance = new DanceMotion();
            public GameObject root;
            public int idx = -1, sight = -1, backSight = -1;
            public Transform hand, muzzle;
            public float reloadBlend;
            public bool swinging;
            public float insertAt = -1f;
            public AnimalCompanion companion;
            public float lastRifleShot = -1f;
            public bool handSearched;
            public GameObject back;
            public Vector3 backCenter;
            public Transform bag;
            public int bagIndex = -1;
            public int backIdx = -1;
        }

        const byte ReloadBit = 128;

        public static void Flash(ulong id)
        {
            if (instance == null || !instance.held.TryGetValue(id, out var h) ||
                h.muzzle == null || !h.muzzle.gameObject.activeInHierarchy) return;
            if (!ValidIndex(h.idx) || catalog[h.idx].series == 24 || Arsenal.Blade(catalog[h.idx].series)) return;
            if (catalog[h.idx].PrivateRifle || catalog[h.idx].series >= 0) h.lastRifleShot = Time.time;
            Fx.Muzzle(h.muzzle,catalog[h.idx]);
            SheetFx.EjectShell(h.muzzle,catalog[h.idx]);
        }

        struct Look { public byte weapon, carried, stance, gesture, companion, bagCode, dance; public uint danceStart; public float started; public ushort castTick, kit, backKit; }
        const byte None = 15;

        // Optional V5 trailer. Each word carries an independent model and sight.
        static ushort Pack(WeaponStats s) => s == null || s.series < 0 ? (ushort)0 :
            (ushort)(((s.series + 1) << 4) | (s.sight + 1));

        static int Decode(int legacy, ushort kit, out int sight)
        {
            sight = -1;
            if (kit == 0) return legacy < Arsenal.First ? legacy : -1;
            int n = (kit >> 4) - 1;
            sight = (kit & 15) - 1;
            return legacy == None && Arsenal.Valid(n, sight) ? Arsenal.First + n : -1;
        }

        static void ReadKits(FastBufferReader reader, ref Look view)
        {
            // Optional bag code before the two kit words. Legacy packets have 0 or 4 bytes.
            int left = reader.Length - reader.Position;
            // Six-byte extension precedes the optional bag and kit fields.
            if (left == 6 || left == 7 || left == 10 || left == 11)
            {
                reader.ReadValueSafe(out byte marker);
                reader.ReadValueSafe(out byte id);
                reader.ReadValueSafe(out uint start);
                if (marker == 0xDA && id > 0 && id <= DanceMotion.Count)
                {
                    view.dance = id;
                    view.danceStart = start;
                }
                left -= 6;
            }
            if (left == 1 || left == 5)
            {
                reader.ReadValueSafe(out byte code);
                if (code <= BackPack.Models.Length) view.bagCode = code;
            }
            if (reader.Length - reader.Position != 4) return;
            reader.ReadValueSafe(out view.kit);
            reader.ReadValueSafe(out view.backKit);
            if (Decode(view.weapon & 15, view.kit, out _) < 0) view.kit = 0;
            if (Decode(view.carried & 15, view.backKit, out _) < 0) view.backKit = 0;
        }


        class Body
        {
            public PowerHands hands;
            public Transform rArm,rElbow,rHand,lArm,lElbow,lHand;
            public Transform visual, hips, spine, chest, lThigh, lCalf, lFoot, rThigh, rCalf, rFoot;
            public Quaternion backBasis;
            public CharGroundSnap snap;
            public CapsuleCollider capsule;
            public float crouch, prone, phase, crawl, aim, impact;
            public bool seen, hitParity, jumpParity, canJump;
            public float pitch;
            public Vector3 previous;
            public Animator animator;
        }

        readonly Dictionary<ulong, Body> bodies = new Dictionary<ulong, Body>();
        PlayerController localPlayer;
        Look lastSent;

        static WeaponStats[] catalog;
        static NetWeaponSync instance;

        readonly Dictionary<ulong, Look> looks = new Dictionary<ulong, Look>();
        readonly Dictionary<ulong, Held> held = new Dictionary<ulong, Held>();
        readonly HashSet<ulong> present = new HashSet<ulong>();
        readonly List<ulong> stale = new List<ulong>();
        CustomMessagingManager registeredCmm;
        WeaponSystem localWeapons;
        AnimalCompanion localCompanion;
        readonly List<RemotePlayer> remotes = RemotePlayer.Active;
        float nextSend, nextScan, nextPitch;
        byte viewAngle;

        void Awake() { instance = this; }

        /// يعطي مكان سلاح لاعب آخر وبياناته، ليثبّت WeaponViewPolish يديه عليه.
        public static bool TryGetGun(ulong id, out Transform root, out WeaponStats stats) =>
            TryGetGun(id, out root, out stats, out _);

        internal static bool TryGetGun(ulong id, out Transform root, out WeaponStats stats, out PowerHands hands)
        {
            hands = null;
            root = null; stats = null;
            if (instance == null || catalog == null) return false;
            Held h;
            if (!instance.held.TryGetValue(id, out h) || h == null || h.root == null || !h.root.activeSelf) return false;
            if (h.idx < 0 || h.idx >= catalog.Length) return false;
            root = h.root.transform;
            stats = catalog[h.idx];
            if (instance.bodies.TryGetValue(id, out var body)) hands = body.hands;
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (instance != null) return;
            var go = new GameObject("NetWeaponSync");
            DontDestroyOnLoad(go);
            go.AddComponent<NetWeaponSync>();
        }

        // ---------------- الشبكة ----------------
        internal static void BindLocal(PlayerController player, WeaponSystem weapons, AnimalCompanion companion)
        {
            Boot();
            instance.localWeapons = weapons;
            instance.localPlayer = player;
            instance.localCompanion = companion;
        }

        // Separate from the legacy appearance packet so #228 can still decode kits and dances.
        const string MotionMessage = "wz_motion_v1";
        byte lastMotion;
        float nextMotion;

        void SendMotion(NetworkManager nm, ulong origin, byte selection)
        {
            using (var w = new FastBufferWriter(9, Allocator.Temp))
            {
                if (nm.IsServer) w.WriteValueSafe(origin);
                w.WriteValueSafe(selection);
                if (!nm.IsServer)
                {
                    registeredCmm.SendNamedMessage(MotionMessage, NetworkManager.ServerClientId, w, NetworkDelivery.ReliableSequenced);
                    return;
                }
                foreach (var id in nm.ConnectedClientsIds)
                    if (id != origin && id != NetworkManager.ServerClientId)
                        registeredCmm.SendNamedMessage(MotionMessage, id, w, NetworkDelivery.ReliableSequenced);
            }
        }

        void ReceiveMotion(ulong sender, FastBufferReader reader)
        {
            var nm = NetworkManager.Singleton;
            if (!nm || !nm.IsListening || !NetLobby.InRoom || registeredCmm == null) return;
            if (reader.Length - reader.Position != (nm.IsServer ? 1 : 9)) return;
            ulong origin = sender;
            if (!nm.IsServer)
            {
                if (sender != NetworkManager.ServerClientId) return;
                reader.ReadValueSafe(out origin);
            }
            if (origin == nm.LocalClientId) return;
            reader.ReadValueSafe(out byte value);
            if (value >= 190) return;
            for (int i = 0; i < remotes.Count; i++)
            {
                var player = remotes[i];
                if (!player || player.ClientId != origin) continue;
                player.MotionSelection = value;
                if (nm.IsServer) SendMotion(nm, origin, value);
                break;
            }
        }

        void UnbindMotion()
        {
            if (registeredCmm == null) return;
            registeredCmm.UnregisterNamedMessageHandler(MotionMessage);
            registeredCmm = null;
        }

        void OnDestroy() => UnbindMotion();

        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening || !NetLobby.InRoom)
            {
                if (held.Count > 0) ClearAll();
                looks.Clear();
                UnbindMotion();
                return;
            }

            var cmm = nm.CustomMessagingManager;
            if (cmm != null && cmm != registeredCmm)
            {
                if (nm.IsServer) cmm.RegisterNamedMessageHandler(MsgToServer, OnServerGot);
                else cmm.RegisterNamedMessageHandler(MsgToClients, OnClientGot);
                UnbindMotion();
                cmm.RegisterNamedMessageHandler(MotionMessage, ReceiveMotion);
                registeredCmm = cmm;
                nextMotion = 0f;
            }

            if (registeredCmm != null && localPlayer && (nm.IsServer || nm.IsConnectedClient))
            {
                byte selection = MoveFx.Selection;
                if (selection != lastMotion || Time.unscaledTime >= nextMotion)
                {
                    lastMotion = selection;
                    nextMotion = Time.unscaledTime + 2f;
                    SendMotion(nm, nm.LocalClientId, selection);
                }
            }

            if (localWeapons != null && localWeapons.index >= 0 && localPlayer != null)
            {
                int carried = localWeapons.CarriedIndex;
                if (Time.unscaledTime >= nextPitch)
                {
                    nextPitch = Time.unscaledTime + .1f;
                    viewAngle = (byte)(Mathf.Clamp(Mathf.RoundToInt(localWeapons.AimPitch/10f),-7,7)+7);
                }
                var ui = GameUI.Instance;
                float progress = ui ? ui.CastProgress : -1f;
                var mine = new Look
                {
                    dance = localWeapons.Dance.Id,
                    danceStart = localWeapons.Dance.Started,
                    bagCode = (byte)(BackPack.Selected + 1),
                    companion = localCompanion ? localCompanion.State : (byte)0,
                    gesture = progress>=0 && progress<1 ? ui.CastingSkill : (byte)0,
                    kit = Pack(localWeapons.Current?.s),
                    backKit = carried < 0 ? (ushort)0 : Pack(localWeapons.slots[carried].s),
                    // Low four bits: weapon. Bits 4/5/6: jump, ADS and hit. Bit 7: fourth outfit bit.
                    weapon = (byte)((localWeapons.index >= Arsenal.First ? None : localWeapons.index) | (localWeapons.JumpParity ? 16 : 0) | (localWeapons.Aiming ? 32 : 0) |
                        (localWeapons.HitParity ? 64 : 0) | ((localWeapons.Outfit & 8) << 4)),
                    carried = (byte)((viewAngle << 4) | (carried < 0 || carried >= Arsenal.First ? None : carried)),
                    stance = (byte)((byte)localPlayer.stance | (localWeapons.Reloading ? ReloadBit : 0) |
                        ((localWeapons.Outfit & 7) << 2) | (localWeapons.Striking ? 32 : 0) | (localPlayer.ChuteOpen ? 64 : 0))
                };
                if (mine.gesture != 0)
                    mine.castTick = unchecked((ushort)((long)(nm.ServerTime.Time * 1000d) -
                        Mathf.RoundToInt(progress * GameUI.CastDuration(mine.gesture) * 1000f)));
                // a change goes out at once; the repeat is for players who joined later
                bool changed = mine.dance != lastSent.dance || mine.danceStart != lastSent.danceStart || mine.bagCode != lastSent.bagCode || mine.kit != lastSent.kit || mine.backKit != lastSent.backKit || mine.companion != lastSent.companion || mine.gesture != lastSent.gesture || mine.weapon != lastSent.weapon || mine.carried != lastSent.carried || mine.stance != lastSent.stance;
                if (changed || Time.unscaledTime >= nextSend)
                {
                    nextSend = Time.unscaledTime + SendInterval;
                    lastSent = mine;
                    SendMine(nm, mine);
                }
            }

            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + ScanInterval;
                present.Clear();
                for (int i = 0; i < remotes.Count; i++)
                    if (remotes[i] != null) present.Add(remotes[i].ClientId);
                stale.Clear();
                foreach (var kv in held) if (!present.Contains(kv.Key)) stale.Add(kv.Key);
                for (int i = 0; i < stale.Count; i++) DestroyHeld(stale[i]);
            }
        }

        static void WriteAppearance(FastBufferWriter w, Look look)
        {
            bool extra = look.kit != 0 || look.backKit != 0;
            if (look.dance != 0 || look.bagCode != 0 || extra || look.gesture != 0 || look.companion != 0)
            {
                w.WriteValueSafe(look.gesture);
                w.WriteValueSafe(look.companion);
            }
            if (look.gesture != 0) w.WriteValueSafe(look.castTick);
            if (look.dance != 0)
            {
                w.WriteValueSafe((byte)0xDA);
                w.WriteValueSafe(look.dance);
                w.WriteValueSafe(look.danceStart);
            }
            if (look.bagCode != 0) w.WriteValueSafe(look.bagCode);
            if (extra) { w.WriteValueSafe(look.kit); w.WriteValueSafe(look.backKit); }
        }

        void SendMine(NetworkManager nm, Look look)
        {
            try
            {
                if (nm.IsServer) { BroadcastTo(nm, nm.LocalClientId, look); return; }
                using (var w = new FastBufferWriter(18, Allocator.Temp))
                {
                    w.WriteValueSafe(look.weapon); w.WriteValueSafe(look.carried); w.WriteValueSafe(look.stance);
                    WriteAppearance(w, look);
                    nm.CustomMessagingManager.SendNamedMessage(MsgToServer, NetworkManager.ServerClientId, w, NetworkDelivery.ReliableSequenced);
                }
            }
            catch (System.Exception) { }
        }

        static void BroadcastTo(NetworkManager nm, ulong id, Look look)
        {
            foreach (var cid in nm.ConnectedClientsIds)
            {
                if (cid == NetworkManager.ServerClientId || cid == id) continue;
                using (var w = new FastBufferWriter(26, Allocator.Temp))
                {
                    w.WriteValueSafe(id); w.WriteValueSafe(look.weapon); w.WriteValueSafe(look.carried); w.WriteValueSafe(look.stance);
                    WriteAppearance(w, look);
                    nm.CustomMessagingManager.SendNamedMessage(MsgToClients, cid, w, NetworkDelivery.ReliableSequenced);
                }
            }
        }

        // Cosmetic only. Power effects still require the signed request in NetLobby.
        void ReadGesture(ulong id, FastBufferReader reader, ref Look look)
        {
            if(reader.Position>=reader.Length) return;
            reader.ReadValueSafe(out byte skill);
            // Optional trailer. A zero gesture preserves the old message layout.
            if (reader.Position < reader.Length)
            {
                reader.ReadValueSafe(out byte state);
                look.companion = state;
            }
            if (skill == 0) { ReadKits(reader, ref look); return; }
            if (!PowerField.Allowed(skill)) return;
            // Millisecond clock wraps every 65.536 s. Gestures last less than a second.
            var manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsListening) return;
            ushort now = unchecked((ushort)(long)(manager.ServerTime.Time * 1000d));
            bool timed = reader.Length - reader.Position >= 2;
            ushort tick = now;
            if (timed) reader.ReadValueSafe(out tick);
            ReadKits(reader, ref look);
            int elapsed = unchecked((short)(now - tick));
            if (elapsed < -250 || elapsed > 1200) return;
            look.gesture = skill;
            look.castTick = tick;
            look.started = Time.time - Mathf.Max(0,elapsed)*.001f;
            if (looks.TryGetValue(id,out var previous) && previous.gesture==skill &&
                (!timed || Mathf.Abs(unchecked((short)(previous.castTick-tick))) < 60))
            {
                look.started = previous.started;
                look.castTick = previous.castTick;
            }
        }

        void OnServerGot(ulong sender, FastBufferReader r)
        {
            var look = new Look();
            r.ReadValueSafe(out look.weapon); r.ReadValueSafe(out look.carried); r.ReadValueSafe(out look.stance);
            ReadGesture(sender,r,ref look);
            looks[sender] = look;
            var nm = NetworkManager.Singleton;
            if (nm != null) BroadcastTo(nm, sender, look);
        }

        void OnClientGot(ulong sender, FastBufferReader r)
        {
            if (sender != NetworkManager.ServerClientId) return;
            var look = new Look();
            r.ReadValueSafe(out ulong id);
            r.ReadValueSafe(out look.weapon); r.ReadValueSafe(out look.carried); r.ReadValueSafe(out look.stance);
            var nm = NetworkManager.Singleton;
            if (nm != null && id == nm.LocalClientId) return;
            ReadGesture(id,r,ref look);
            looks[id] = look;
        }

        // ---------------- العرض ----------------
        void LateUpdate()
        {
            for (int i = 0; i < remotes.Count; i++)
            {
                var rp = remotes[i];
                if (rp == null) continue;
                Held h;
                held.TryGetValue(rp.ClientId, out h);

                Look look;
                bool known = looks.TryGetValue(rp.ClientId, out look);
                if (rp.Canopy != null) rp.Canopy.Show(known && rp.Alive && rp.AirMode == 0 && (look.stance & 64) != 0);
                int outfit = SoldierModel.NormalizeOutfit(((look.stance >> 2) & 7) | ((look.weapon & 128) >> 4));
                if (known && rp.Outfit != outfit && NetLobby.ChangeOutfit(rp, outfit))
                {
                    if (bodies.ContainsKey(rp.ClientId) && rp.Alive && rp.AirMode==0)
                        Fx.OutfitChange(rp.transform.position,rp.Outfit);
                    bodies.Remove(rp.ClientId);
                    if (h != null) { h.hand = null; h.handSearched = false; }
                }
                int poseIndex = look.stance & 3;
                var stance = known && poseIndex <= (int)Stance.Prone ? (Stance)poseIndex : Stance.Stand;
                rp.Crouched = stance == Stance.Crouch;
                rp.Prone = stance == Stance.Prone;
                var body = Pose(rp, stance, known, look.weapon, ((look.carried >> 4)-7)*10f);
                bool visible = known && rp.Alive && body != null && body.visual.gameObject.activeSelf;
                if ((look.companion & 3) != 0 && known)
                {
                    if (h == null) { h = new Held(); held[rp.ClientId] = h; }
                    if (!h.companion) h.companion = rp.gameObject.AddComponent<AnimalCompanion>();
                }
                if (h != null && h.companion)
                    h.companion.Receive(look.companion, body != null ? body.lArm : null,
                        !visible || rp.Dropping || rp.AirMode != 0, rp.Prone);
                if (h == null && visible && (look.bagCode != 0 || look.dance != 0))
                {
                    h = new Held();
                    held[rp.ClientId] = h;
                }
                bool dancing = false;
                if (h != null)
                {
                    if (visible && body != null && look.dance != 0 && look.gesture == 0 &&
                        stance == Stance.Stand && !rp.Dropping && rp.AirMode == 0)
                        dancing = h.dance.Sample(body.animator, look.dance, look.danceStart);
                    else h.dance.Stop();
                    BackPack.UpdateModel(ref h.bag, ref h.bagIndex, look.bagCode - 1);
                }
                var backPose = body != null
                    ? SoldierModel.BackPose(body.visual, body.chest, body.backBasis)
                    : SoldierModel.BackPose(rp.transform, null, Quaternion.identity);
                if (h != null && h.bag != null)
                {
                    if (h.bag.gameObject.activeSelf != visible) h.bag.gameObject.SetActive(visible);
                    if (visible) BackPack.Place(h.bag, backPose, rp.Outfit);
                }
                int idx = Decode(look.weapon & 15, look.kit, out int sight);
                if (!visible || !ValidIndex(idx))
                {
                    if (h != null && h.root != null && h.root.activeSelf) h.root.SetActive(false);
                    if (h != null && h.back != null) h.back.SetActive(false);
                    continue;
                }

                if (h == null) { h = new Held(); held[rp.ClientId] = h; }
                int back = Decode(look.carried & 15, look.backKit, out int backSight);
                ShowCarried(rp, h, backPose, back, backSight);
                if (dancing)
                {
                    if (h.root && h.root.activeSelf) h.root.SetActive(false);
                    continue;
                }
                if (body!=null && look.gesture!=0 && !rp.Dropping && rp.AirMode==0)
                {
                    float fraction=(Time.time-look.started)/GameUI.CastDuration(look.gesture);
                    if(fraction>=0f && fraction<1f && body.rHand && body.lHand)
                    {
                        if(h.root && h.root.activeSelf) h.root.SetActive(false);
                        SoldierModel.PoseGesture(Quaternion.Euler(body.pitch,rp.transform.eulerAngles.y,0f),
                            fraction,look.gesture,body.rArm,body.rElbow,body.rHand,body.lArm,body.lElbow,body.lHand,
                            body.hands);
                        continue;
                    }
                }
                if (h.root == null || h.idx != idx || h.sight != sight)
                {
                    if (h.root != null) Destroy(h.root);
                    h.root = BuildGun(idx, sight, out h.muzzle);
                    h.sight = sight;
                    h.reloadBlend = 0f;
                    h.insertAt = -1f;
                    h.lastRifleShot = -1f;
                    h.idx = idx;
                    if (h.root == null) continue;
                }
                if (!h.root.activeSelf) h.root.SetActive(true);

                if (!h.handSearched)
                {
                    h.handSearched = true;
                    var anim = rp.GetComponentInChildren<Animator>(true);
                    if (anim != null && anim.isHuman) h.hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
                }

                var s = catalog[idx];
                Quaternion yaw = Quaternion.Euler(0f, rp.transform.eulerAngles.y, 0f);
                Vector3 basePos = rp.transform.position;
                float standHeight = stance == Stance.Prone ? .35f : stance == Stance.Crouch ? .8f : 1.2f;
                Vector3 pos = basePos + yaw * new Vector3(.18f, standHeight, stance == Stance.Prone ? .5f : .25f);
                if (h.hand != null)
                {
                    float rel = h.hand.position.y - basePos.y;
                    if (rel > (stance == Stance.Stand ? .8f : .1f) && rel < 1.6f)
                    {
                        float gripZ = Mathf.Clamp(s.bodyLen * .3f, .05f, .16f);
                        pos = h.hand.position + yaw * new Vector3(0f, .12f, -gripZ);
                    }
                }
                // Reuse the existing reload bit. Empty-mag status is local only.
                if ((look.stance & ReloadBit) == 0) h.insertAt = -1f;
                else if (h.insertAt < 0f)
                {
                    h.insertAt = Time.time + .6f * s.reloadTime;
                    Sfx.Play("release", pos, .43f, 1f, 1f);
                }
                else if (Time.time >= h.insertAt)
                {
                    h.insertAt = float.PositiveInfinity;
                    Sfx.Play("seat", pos, .51f, 1f, 1f);
                }
                h.reloadBlend = Mathf.MoveTowards(h.reloadBlend,
                    (look.stance & ReloadBit) != 0 ? 1f : 0f, Time.unscaledDeltaTime * 6f);
                rp.ReloadBlend = h.reloadBlend;
                float strike = (look.stance & 32) != 0 ? 1f : 0f;
                if (strike > 0f && !h.swinging && Arsenal.Blade(s.series))
                    Sfx.Play(s.sound, pos, .56f, 1f, 1f);
                h.swinging = strike > 0f;
                float aimBlend = body != null ? body.aim * (1f - h.reloadBlend) : 0f;
                pos += yaw * new Vector3(-.055f * aimBlend, .065f * aimBlend, strike * .2f + .035f * aimBlend);
                Quaternion tilt = Quaternion.Euler((body != null ? body.pitch : 0f) - 22f * h.reloadBlend, -strike * 24f, 32f * h.reloadBlend);
                Quaternion aim=yaw*tilt;
                if (body != null && body.rArm && body.lArm && strike == 0f)
                {
                    s.GetGrips(true, out _, out Vector3 support);
                    pos = SoldierModel.HoldOrigin(body.rArm.position, body.lArm.position,
                        body.hands?.LeftReach ?? 0f, aim, s, support, body.prone);
                }
                if ((s.PrivateRifle || s.series >= 0) && h.lastRifleShot >= 0f)
                {
                    float kick = Mathf.Clamp01(1f - 7f * (Time.time - h.lastRifleShot)) * s.VisualKick;
                    pos -= aim * Vector3.forward * (.05f * kick);
                    aim *= Quaternion.Euler(-3f * kick, 0f, 0f);
                    if (kick <= 0f) h.lastRifleShot = -1f;
                }
                h.root.transform.SetPositionAndRotation(pos,aim);
            }
        }

        /// يحني جسم اللاعب الآخر أو يمدده حسب وضعه، ويضبط مكان إصابته على ذلك.
        Body Pose(RemotePlayer rp, Stance stance, bool known, byte flags, float pitch)
        {
            Body b;
            if (!bodies.TryGetValue(rp.ClientId, out b) || b.visual == null)
            {
                var visual = rp.transform.Find("V");
                if (visual == null) return null;
                b = new Body { visual = visual, capsule = rp.GetComponent<CapsuleCollider>(), snap = visual.GetComponentInChildren<CharGroundSnap>(true) };
                var anim = visual.GetComponentInChildren<Animator>(true);
                b.animator = anim;
                b.previous = rp.transform.position;
                if (anim != null && anim.isHuman)
                {
                    rp.SupportsReverse = false;
                    foreach (var param in anim.parameters)
                    {
                        if (param.name == "AnimSpeed") rp.SupportsReverse = true;
                        if (param.name == "Jump" && param.type == AnimatorControllerParameterType.Trigger) b.canJump = true;
                    }
                    b.hands = new PowerHands(anim);
                    b.rArm=anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
                    b.rElbow=anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
                    b.rHand=anim.GetBoneTransform(HumanBodyBones.RightHand);
                    b.lArm=anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                    b.lElbow=anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                    b.lHand=anim.GetBoneTransform(HumanBodyBones.LeftHand);
                    b.spine = anim.GetBoneTransform(HumanBodyBones.Spine);
                    b.hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                    b.chest = anim.GetBoneTransform(HumanBodyBones.Chest);
                    if (b.chest == null) b.chest = anim.GetBoneTransform(HumanBodyBones.Spine);
                    b.backBasis = SoldierModel.BindBack(visual, b.chest, b.hips, b.lArm, b.rArm);
                    b.lThigh = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                    b.lCalf = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                    b.lFoot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
                    b.rThigh = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                    b.rCalf = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                    b.rFoot = anim.GetBoneTransform(HumanBodyBones.RightFoot);
                }
                bodies[rp.ClientId] = b;
            }

            b.crouch = Mathf.MoveTowards(b.crouch, stance == Stance.Crouch ? 1f : 0f, Time.deltaTime * 3.5f);
            b.prone = Mathf.MoveTowards(b.prone, stance == Stance.Prone ? 1f : 0f, Time.deltaTime * 2.8f);
            if (b.snap != null) b.snap.suspended = b.prone > .01f;

            bool rigged = b.hips != null && b.lThigh != null && b.lCalf != null && b.lFoot != null &&
                          b.rThigh != null && b.rCalf != null && b.rFoot != null;
            b.visual.localRotation = Quaternion.Euler(SoldierModel.ProneAngle * b.prone, 0f, 0f);
            b.visual.localPosition = SoldierModel.ProneOffset * b.prone;
            b.visual.localScale = new Vector3(1f, rigged ? 1f : 1f - .28f * b.crouch, 1f);
            Vector3 step = rp.transform.position - b.previous;
            b.previous = rp.transform.position;
            step.y = 0f;
            float distance = step.magnitude;
            bool posing = rigged && b.animator != null && b.animator.isActiveAndEnabled &&
                b.animator.speed > 0f && Time.deltaTime > 0f;
            bool jumped = (flags & 16) != 0;
            if (known && b.seen && b.jumpParity != jumped && posing && b.canJump && rp.Alive && rp.AirMode == 0)
            {
                b.animator.SetTrigger("Jump");
                Sfx.Play("fabric",rp.transform.position,.15f,1.65f,1f);
            }
            b.jumpParity = jumped;
            b.pitch = Mathf.Lerp(b.pitch, known ? pitch : 0f, 1f-Mathf.Exp(-16f*Time.deltaTime));
            bool hit = (flags & 64) != 0;
            if (known && b.seen && hit != b.hitParity) b.impact = 1f;
            b.seen = known;
            b.hitParity = hit;
            b.impact = Mathf.MoveTowards(b.impact, 0f, Time.deltaTime * 5f);
            b.aim = Mathf.MoveTowards(b.aim, known && (flags & 32) != 0 ? 1f : 0f, Time.deltaTime * 8f);
            bool onFoot = posing && rp.Alive && rp.AirMode == 0;
            if (onFoot && !rp.Dropping)
                SoldierModel.AlignPelvis(b.visual, b.hips, b.lThigh, b.rThigh);
            if (onFoot && b.prone < .05f && b.spine != null)
            {
                Quaternion turn = Quaternion.AngleAxis(rp.LegAngle, rp.transform.up);
                b.hips.rotation = turn * b.hips.rotation;
                b.spine.rotation = Quaternion.Inverse(turn) * b.spine.rotation;
                if (!rp.Dropping)
                    SoldierModel.AlignJacket(rp.transform,b.spine,b.lArm,b.rArm);
                if (b.chest != null)
                    b.chest.rotation = Quaternion.AngleAxis(Mathf.Clamp(b.pitch,-60f,60f)*.45f - 3f*b.impact, rp.transform.right) * b.chest.rotation;
            }
            if (posing && b.prone > .05f)
            {
                if (distance < .65f) b.phase = Mathf.Repeat(b.phase + distance * (2f * Mathf.PI), 2f * Mathf.PI);
                b.crawl = Mathf.MoveTowards(b.crawl, Mathf.Clamp01(distance / Time.deltaTime), 6f * Time.deltaTime);
                if (b.crawl > .01f) SoldierModel.Crawl(rp.transform, b.phase, b.crawl * b.prone,
                    b.lThigh, b.lCalf, b.lFoot, b.rThigh, b.rCalf, b.rFoot);
            }
            else b.crawl = 0f;
            if (posing && b.crouch > .001f)
            {
                Vector3 left = b.lFoot.position, right = b.rFoot.position;
                Quaternion leftRot = b.lFoot.rotation, rightRot = b.rFoot.rotation;
                b.hips.position += Vector3.down * (.42f * b.crouch);
                SoldierModel.SolveTwoBone(b.lThigh, b.lCalf, b.lFoot, left, rp.transform.forward, 1f);
                SoldierModel.SolveTwoBone(b.rThigh, b.rCalf, b.rFoot, right, rp.transform.forward, 1f);
                b.lFoot.rotation = leftRot;
                b.rFoot.rotation = rightRot;
            }

            if (b.capsule != null)
            {
                bool lying = stance == Stance.Prone;
                float height = stance == Stance.Crouch ? 1.2f : Phase1CharacterFactory.StandingHeight;
                b.capsule.direction = lying ? 2 : 1;
                b.capsule.height = height;
                b.capsule.radius = lying ? .3f : .35f;
                b.capsule.center = new Vector3(0f, lying ? .3f : height * .5f, 0f);
            }
            return b;
        }

        void ShowCarried(RemotePlayer rp, Held h, Pose backPose, int idx, int sight)
        {
            if (!ValidIndex(idx))
            {
                if (h.back != null) h.back.SetActive(false);
                return;
            }
            if (h.back == null || h.backIdx != idx || h.backSight != sight)
            {
                if (h.back != null) Destroy(h.back);
                h.back = BuildGun(idx, sight, out _);
                h.backSight = sight;
                h.backIdx = idx;
                if (h.back == null) return;
                h.back.transform.localScale = Vector3.one * .72f;
                // Collection models expose Pivot directly. Standard guns have a RemoteGun wrapper.
                Transform model = h.back.transform;
                if (catalog[idx].series < 0 && model.childCount == 1) model = model.GetChild(0);
                h.backCenter = SoldierModel.SlingCenter(model);
            }
            if (!h.back.activeSelf) h.back.SetActive(true);
            SoldierModel.PlaceSling(h.back.transform, h.backCenter, backPose, rp.Outfit, h.bag != null ? h.bagIndex : -1);
        }

        static bool ValidIndex(int idx)
        {
            if (catalog == null) catalog = WeaponStats.CreateAll();
            return idx >= 0 && idx < catalog.Length;
        }

        static GameObject BuildGun(int idx, int sight, out Transform muzzle)
        {
            muzzle = null;
            if (!ValidIndex(idx)) return null;
            var s = catalog[idx];
            if (s.series >= 0) return Arsenal.Build(Arsenal.Create(s.series, sight), out muzzle);
            var root = new GameObject("RemoteGun_" + s.nameEn);

            GameObject model = null;
            try { model = GunModels.Build(s, out muzzle); } catch (System.Exception) { model = null; }
            if (model == null)
            {
                return root;
            }
            model.transform.SetParent(root.transform, false);
            // لا نريد أن تعترض أجزاء السلاح الرصاص أو الاصطدام.
            foreach (var c in model.GetComponentsInChildren<Collider>(true)) Destroy(c);
            model.SetActive(true);
            return root;
        }

        void DestroyHeld(ulong id)
        {
            Held h;
            if (held.TryGetValue(id, out h))
            {
                if (h.root != null) Destroy(h.root);
                if (h.back != null) Destroy(h.back);
                h.dance.Stop();
                if (h.bag != null) Destroy(h.bag.gameObject);
                if (h.companion) Destroy(h.companion);
            }
            held.Remove(id);
            bodies.Remove(id);
            looks.Remove(id);
        }

        void ClearAll()
        {
            foreach (var kv in held)
            {
                if (kv.Value.root != null) Destroy(kv.Value.root);
                if (kv.Value.back != null) Destroy(kv.Value.back);
                kv.Value.dance.Stop();
                if (kv.Value.bag != null) Destroy(kv.Value.bag.gameObject);
                if (kv.Value.companion) Destroy(kv.Value.companion);
            }
            held.Clear();
            bodies.Clear();
            lastSent = new Look();
        }
    }
}
