using UnityEngine;
using System.Collections.Generic;

namespace WarZone
{
    /// صناديق الأسلحة داخل المباني. أماكنها ومحتواها ثابتة على كل الأجهزة (محسوبة من Layout)،
    /// وحالتها (مغلق / مفتوح / مأخوذ) هي الشيء الوحيد الذي يُزامن عبر الشبكة (NetLobby).
    public class WeaponCrates : MonoBehaviour
    {
        public const byte Closed = 0, Open = 1, Taken = 2;
        const float ShowRange = 70f, UseRange = 2.1f;

        class Crate
        {
            public Vector3 pos; public float yaw; public string weapon; public int model;
            public GameObject root, gun; public Transform lid; public float angle;
        }

        // Free floor spots inside each building, in the building's own space:
        // x, floor height, z, facing. Checked offline: reachable on foot (or by a hop) and clear of furniture.
        static readonly Dictionary<string, Vector4[]> Spots = new Dictionary<string, Vector4[]>
        {
            { "Bld_House1", new[] { new Vector4(-.75f, .5f, 3.75f, 180f), new Vector4(2.85f, .5f, -.15f, 90f) } },
            { "Bld_House2", new[] { new Vector4(-3.05f, .5f, 2.55f, 0f), new Vector4(3.05f, .5f, .35f, 0f) } },
            { "Bld_House3", new[] { new Vector4(-3.15f, .5f, -3.05f, 180f), new Vector4(-3.15f, .5f, 1.95f, 0f) } },
            { "Bld_House4", new[] { new Vector4(-2.95f, .5f, 2.45f, 0f), new Vector4(2.95f, .5f, .25f, 90f) } },
            { "Bld_Brick", new[] { new Vector4(-8.85f, 1.2f, 5.65f, 0f), new Vector4(-8.85f, 1.2f, .75f, 180f) } },
            { "Bld_Office", new[] { new Vector4(-7.2f, .3f, -4.5f, 180f), new Vector4(-3.3f, .3f, -4.5f, 90f) } },
        };

        static WeaponCrates inst;
        static byte[] states = new byte[0];
        readonly List<Crate> crates = new List<Crate>();
        PlayerController pc; Health hp; WeaponSystem weapons;
        int near = -1; float nextScan;
        GUIStyle style; Rect button;

        public static int Count { get { return states.Length; } }
        public static byte State(int i) { return i >= 0 && i < states.Length ? states[i] : Closed; }
        public static bool CanAdvance(int i, byte to) { return i >= 0 && i < states.Length && to <= Taken && to == states[i] + 1; }

        public void Init(PlayerController player, Health health, WeaponSystem ws)
        {
            inst = this; pc = player; hp = health; weapons = ws;
            var all = WeaponStats.CreateAll();
            foreach (var b in GameBootstrap.Layout)
            {
                Vector4[] spots;
                if (!Spots.TryGetValue(b.res, out spots)) continue;
                var origin = new Vector3(b.x, IslandTerrainStreamer.SampleHeight(b.x, b.z) + .05f, b.z);
                var turn = Quaternion.Euler(0f, b.yaw, 0f);
                foreach (var s in spots)
                {
                    var w = all[(crates.Count * 3 + 1) % all.Length];
                    bool big = w.id == "ice_sniper" || w.id == "launcher" || w.id == "lmg";
                    crates.Add(new Crate
                    {
                        pos = origin + turn * new Vector3(s.x, s.y, s.z),
                        yaw = b.yaw + s.w + 180f,          // back against the nearest wall
                        weapon = w.id,
                        model = big ? 4 : 1 + crates.Count % 3
                    });
                }
            }
            states = new byte[crates.Count];
        }

        public static void ResetAll()
        {
            for (int i = 0; i < states.Length; i++) states[i] = Closed;
            if (inst == null) return;
            foreach (var c in inst.crates)
            {
                c.angle = 0f;
                if (c.lid != null) c.lid.localRotation = Quaternion.identity;
                Show(c, Closed);
            }
        }

        /// mine = this device's player did it, so he receives the weapon.
        public static void Apply(int i, byte state, bool mine)
        {
            if (inst == null || i < 0 || i >= states.Length || state > Taken) return;
            states[i] = state;
            Show(inst.crates[i], state);
            if (mine && state == Taken && inst.weapons != null)
            {
                string name = inst.weapons.TakeFromCrate(inst.crates[i].weapon);
                if (name != null) Net.NetLobby.Toast("أخذت " + name, 2f);
            }
        }

        static void Show(Crate c, byte state)
        {
            if (c.gun != null) c.gun.SetActive(state == Open);
        }

        void Update()
        {
            if (pc == null) return;
            if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + .25f; Scan(); }
            for (int i = 0; i < crates.Count; i++)
            {
                var c = crates[i];
                if (c.lid == null || !c.root.activeSelf) continue;
                float want = states[i] == Closed ? 0f : -105f;
                c.angle = Mathf.MoveTowards(c.angle, want, 220f * Time.deltaTime);
                c.lid.localRotation = Quaternion.Euler(c.angle, 0f, 0f);
            }
            // the last scan may be a quarter of a second old: check the state again
            if (near >= 0 && states[near] < Taken && Pressed()) Net.NetLobby.UseCrate(near, (byte)(states[near] + 1));
        }

        bool Pressed()
        {
            if (Input.GetKeyDown(KeyCode.E)) return true;
            for (int i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase == TouchPhase.Began && button.Contains(new Vector2(t.position.x, Screen.height - t.position.y))) return true;
            }
            return Input.touchCount == 0 && Input.GetMouseButtonDown(0) &&
                   button.Contains(new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y));
        }

        void Scan()
        {
            Vector3 p = pc.transform.position;
            bool able = pc.enabled && (hp == null || !hp.IsDead);
            near = -1; float best = UseRange * UseRange;
            for (int i = 0; i < crates.Count; i++)
            {
                var c = crates[i];
                Vector3 d = c.pos - p;
                float flat = d.x * d.x + d.z * d.z;
                bool visible = flat < ShowRange * ShowRange;
                if (visible && c.root == null) Build(i);
                if (c.root != null && c.root.activeSelf != visible) c.root.SetActive(visible);
                if (able && states[i] != Taken && flat < best && Mathf.Abs(d.y) < 1.6f) { best = flat; near = i; }
            }
        }

        void Build(int i)
        {
            var c = crates[i];
            c.root = new GameObject("WeaponCrate" + i);
            c.root.transform.SetParent(transform, false);
            var mesh = GlbLoader.Clone("Crate_" + c.model, c.root.transform);
            if (mesh != null)
                foreach (var t in mesh.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Lid") c.lid = t;
            var box = c.root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, .12f, 0f);
            box.size = new Vector3(c.model == 4 ? 1.3f : .94f, .24f, .5f);
            c.gun = BuildGun(c);
            c.root.transform.position = c.pos;
            c.root.transform.rotation = Quaternion.Euler(0f, c.yaw, 0f);
            c.angle = states[i] == Closed ? 0f : -105f;
            if (c.lid != null) c.lid.localRotation = Quaternion.Euler(c.angle, 0f, 0f);
            Show(c, states[i]);
        }

        /// A copy of the weapon model lying flat inside the crate.
        GameObject BuildGun(Crate c)
        {
            if (weapons == null || weapons.slots == null) return null;
            WeaponSystem.Slot slot = null;
            foreach (var s in weapons.slots) if (s != null && s.s != null && s.s.id == c.weapon) slot = s;
            if (slot == null || slot.model == null) return null;

            var holder = new GameObject("Gun").transform;
            var copy = Instantiate(slot.model, holder, false);
            copy.SetActive(true);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);    // barrel along the crate
            foreach (var col in copy.GetComponentsInChildren<Collider>(true)) Destroy(col);
            foreach (var t in copy.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;

            var renderers = copy.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length > 0)
            {
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                float scale = (c.model == 4 ? 1.15f : .8f) / Mathf.Max(.01f, bounds.size.x);
                copy.transform.localScale *= scale;
                copy.transform.localPosition = -(bounds.center - holder.position) * scale;
            }
            holder.SetParent(c.root.transform, false);
            holder.localPosition = new Vector3(0f, .24f, 0f);
            return holder.gameObject;
        }

        void OnGUI()
        {
            if (near < 0 || near >= crates.Count || states[near] == Taken) return;
            float s = Screen.height / 1080f;
            button = new Rect(Screen.width * .5f - 230f * s, Screen.height * .66f, 460f * s, 100f * s);
            if (style == null) style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            style.fontSize = Mathf.RoundToInt(40f * s);
            style.normal.textColor = Color.white;
            string label = states[near] == Closed ? "افتح الصندوق" : "خذ السلاح";
            GUI.Box(button, ArabicText.Fix(label), style);
        }
    }
}
