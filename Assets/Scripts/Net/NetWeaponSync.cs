using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace WarZone.Net
{
    /// يزامن السلاح الحالي لكل لاعب ويعرضه عند اللاعب الآخر.
    /// مستقل عن NetLobby: رسائل مسماة خاصة به، ويجد اللاعبين الآخرين عبر RemotePlayer.
    public class NetWeaponSync : MonoBehaviour
    {
        const string MsgToServer = "wz_wpn_c";
        const string MsgToClients = "wz_wpn_s";
        const float SendInterval = .5f;
        const float ScanInterval = .5f;

        class Held
        {
            public GameObject root;
            public int idx = -1;
            public Transform hand;
            public bool handSearched;
        }

        static WeaponStats[] catalog;
        static NetWeaponSync instance;

        readonly Dictionary<ulong, int> remoteWeapon = new Dictionary<ulong, int>();
        readonly Dictionary<ulong, Held> held = new Dictionary<ulong, Held>();
        readonly HashSet<ulong> present = new HashSet<ulong>();
        readonly List<ulong> stale = new List<ulong>();
        CustomMessagingManager registeredCmm;
        WeaponSystem localWeapons;
        RemotePlayer[] remotes = new RemotePlayer[0];
        float nextSend, nextScan;

        void Awake() { instance = this; }

        /// يعطي مكان سلاح لاعب آخر وبياناته، ليثبّت WeaponViewPolish يديه عليه.
        public static bool TryGetGun(ulong id, out Transform root, out WeaponStats stats)
        {
            root = null; stats = null;
            if (instance == null || catalog == null) return false;
            Held h;
            if (!instance.held.TryGetValue(id, out h) || h == null || h.root == null || !h.root.activeSelf) return false;
            if (h.idx < 0 || h.idx >= catalog.Length) return false;
            root = h.root.transform;
            stats = catalog[h.idx];
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindFirstObjectByType<NetWeaponSync>() != null) return;
            var go = new GameObject("NetWeaponSync");
            DontDestroyOnLoad(go);
            go.AddComponent<NetWeaponSync>();
        }

        // ---------------- الشبكة ----------------
        void Update()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening || !NetLobby.InRoom)
            {
                if (held.Count > 0) ClearAll();
                remoteWeapon.Clear();
                registeredCmm = null;
                return;
            }

            var cmm = nm.CustomMessagingManager;
            if (cmm != null && cmm != registeredCmm)
            {
                if (nm.IsServer) cmm.RegisterNamedMessageHandler(MsgToServer, OnServerGot);
                else cmm.RegisterNamedMessageHandler(MsgToClients, OnClientGot);
                registeredCmm = cmm;
            }

            if (Time.unscaledTime >= nextSend)
            {
                nextSend = Time.unscaledTime + SendInterval;
                if (localWeapons == null) localWeapons = FindFirstObjectByType<WeaponSystem>();
                if (localWeapons != null && localWeapons.index >= 0)
                    SendMine(nm, (byte)localWeapons.index);
            }

            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + ScanInterval;
                remotes = FindObjectsByType<RemotePlayer>(FindObjectsSortMode.None);
                present.Clear();
                for (int i = 0; i < remotes.Length; i++)
                    if (remotes[i] != null) present.Add(remotes[i].ClientId);
                stale.Clear();
                foreach (var kv in held) if (!present.Contains(kv.Key)) stale.Add(kv.Key);
                for (int i = 0; i < stale.Count; i++) DestroyHeld(stale[i]);
            }
        }

        void SendMine(NetworkManager nm, byte idx)
        {
            try
            {
                if (nm.IsServer) { BroadcastTo(nm, nm.LocalClientId, idx); return; }
                using (var w = new FastBufferWriter(8, Allocator.Temp))
                {
                    w.WriteValueSafe(idx);
                    nm.CustomMessagingManager.SendNamedMessage(MsgToServer, NetworkManager.ServerClientId, w, NetworkDelivery.ReliableSequenced);
                }
            }
            catch (System.Exception) { }
        }

        static void BroadcastTo(NetworkManager nm, ulong id, byte idx)
        {
            foreach (var cid in nm.ConnectedClientsIds)
            {
                if (cid == NetworkManager.ServerClientId || cid == id) continue;
                using (var w = new FastBufferWriter(16, Allocator.Temp))
                {
                    w.WriteValueSafe(id); w.WriteValueSafe(idx);
                    nm.CustomMessagingManager.SendNamedMessage(MsgToClients, cid, w, NetworkDelivery.ReliableSequenced);
                }
            }
        }

        void OnServerGot(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out byte idx);
            remoteWeapon[sender] = idx;
            var nm = NetworkManager.Singleton;
            if (nm != null) BroadcastTo(nm, sender, idx);
        }

        void OnClientGot(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out ulong id); r.ReadValueSafe(out byte idx);
            var nm = NetworkManager.Singleton;
            if (nm != null && id == nm.LocalClientId) return;
            remoteWeapon[id] = idx;
        }

        // ---------------- العرض ----------------
        void LateUpdate()
        {
            for (int i = 0; i < remotes.Length; i++)
            {
                var rp = remotes[i];
                if (rp == null) continue;
                Held h;
                held.TryGetValue(rp.ClientId, out h);

                int idx;
                bool show = rp.Alive && BodyVisible(rp) && remoteWeapon.TryGetValue(rp.ClientId, out idx) && ValidIndex(idx);
                if (!show)
                {
                    if (h != null && h.root != null && h.root.activeSelf) h.root.SetActive(false);
                    continue;
                }
                idx = remoteWeapon[rp.ClientId];

                if (h == null) { h = new Held(); held[rp.ClientId] = h; }
                if (h.root == null || h.idx != idx)
                {
                    if (h.root != null) Destroy(h.root);
                    h.root = BuildGun(idx);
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
                Vector3 pos = basePos + yaw * new Vector3(.18f, 1.2f, .25f);
                if (h.hand != null)
                {
                    float rel = h.hand.position.y - basePos.y;
                    if (rel > .8f && rel < 1.6f)
                    {
                        float gripZ = Mathf.Clamp(s.bodyLen * .3f, .05f, .16f);
                        pos = h.hand.position + yaw * new Vector3(0f, .12f, -gripZ);
                    }
                }
                h.root.transform.SetPositionAndRotation(pos, yaw);
            }
        }

        static bool BodyVisible(RemotePlayer rp)
        {
            var v = rp.transform.Find("V");
            return v != null && v.gameObject.activeSelf;
        }

        static bool ValidIndex(int idx)
        {
            if (catalog == null) catalog = WeaponStats.CreateAll();
            return idx >= 0 && idx < catalog.Length;
        }

        static GameObject BuildGun(int idx)
        {
            if (!ValidIndex(idx)) return null;
            var s = catalog[idx];
            var root = new GameObject("RemoteGun_" + s.nameEn);
            Transform muzzle = null;
            GameObject model = null;
            try { model = GunModels.Build(s, out muzzle); } catch (System.Exception) { model = null; }
            if (model == null)
            {
                model = GameObject.CreatePrimitive(PrimitiveType.Cube);
                float len = Mathf.Max(.3f, s.bodyLen + s.barrelLen);
                model.transform.localScale = new Vector3(.06f, .1f, len);
                model.transform.localPosition = new Vector3(0f, 0f, len * .5f);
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
            if (held.TryGetValue(id, out h) && h.root != null) Destroy(h.root);
            held.Remove(id);
        }

        void ClearAll()
        {
            foreach (var kv in held) if (kv.Value.root != null) Destroy(kv.Value.root);
            held.Clear();
        }
    }
}
