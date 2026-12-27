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
        string openLabel, takeLabel;
        readonly RaycastHit[] obstacles = new RaycastHit[16];
        readonly List<int> moving = new List<int>(40);

        public static bool Reachable(int i, Vector3 position, Transform actor, float tolerance = 0f)
        {
            if (inst == null || i < 0 || i >= inst.crates.Count || actor == null) return false;
            var crate = inst.crates[i];
            Vector3 d = crate.pos - position;
            float range = UseRange + tolerance;
            if (!(Mathf.Abs(d.y) < 1.6f && d.x*d.x + d.z*d.z < range*range)) return false;
            Vector3 start = position + Vector3.up * .85f;
            Vector3 ray = crate.pos + Vector3.up * .32f - start;
            int count = Physics.RaycastNonAlloc(start, ray.normalized, inst.obstacles, ray.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == inst.obstacles.Length) return false;
            for (int j = 0; j < count; j++)
            {
                Transform hit = inst.obstacles[j].transform;
                if (hit.IsChildOf(actor) || (crate.root != null && hit.IsChildOf(crate.root.transform))) continue;
                return false;
            }
            return true;
        }

        public static int Count { get { return states.Length; } }
        public static byte State(int i) { return i >= 0 && i < states.Length ? states[i] : Closed; }
        public static bool CanAdvance(int i, byte to) { return i >= 0 && i < states.Length && to <= Taken && to == states[i] + 1; }

        public void Init(PlayerController player, Health health, WeaponSystem ws)
        {
            inst = this; pc = player; hp = health; weapons = ws;
            openLabel = ArabicText.Fix("افتح الصندوق");
            takeLabel = ArabicText.Fix("خذ السلاح");
            var all = WeaponStats.CreateAll();
            foreach (var b in GameBootstrap.Layout)
            {
                Vector4[] spots;
                if (!Spots.TryGetValue(b.res, out spots)) continue;
                var origin = new Vector3(b.x, IslandTerrainStreamer.SampleHeight(b.x, b.z) + .05f, b.z);
                var turn = Quaternion.Euler(0f, b.yaw, 0f);
                foreach (var s in spots)
                {
                    var w = all[(crates.Count * 3 + 1) % WeaponStats.StandardCount];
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
            inst.moving.Clear();
            inst.near = -1;
            inst.nextScan = 0;
            foreach (var c in inst.crates)
            {
                c.angle = 0f;
                if (c.lid != null) c.lid.localRotation = Quaternion.identity;
                Show(c, Closed);
            }
        }

        /// mine = this device's player did it, so he receives the weapon.
        public static void Apply(int i, byte state, bool mine, bool snapshot=false)
        {
            if (inst == null || i < 0 || i >= states.Length || state > Taken) return;
            if (state <= states[i]) return;
            states[i] = state;
            var crate = inst.crates[i];
            if (crate.root != null && crate.root.activeSelf)
            {
                inst.Refresh(crate, state);
                if (!snapshot && state==Open && Fx.DistanceSquared(crate.pos)<32f*32f)
                {
                    Sfx.Play("latch",crate.pos,.7f,1f,1f);
                    FlashLighting.Pulse(crate.pos+Vector3.up*.46f,new Color(1,.72f,.36f),1.65f,.94f,.37f);
                    Fx.Burst(crate.pos+Vector3.up*.25f,Vector3.up,new Color(1,.82f,.42f,.83f),
                        new Color(.98f,.62f,.21f,.25f),6,.85f,.035f,.48f,.04f,40,false);
                }
                if (crate.lid != null && !inst.moving.Contains(i)) inst.moving.Add(i);
            }
            if (mine && state == Taken && inst.weapons != null)
            {
                string name = inst.weapons.TakeFromCrate(inst.crates[i].weapon);
                if (name == null) return;
                bool heal = inst.hp != null && !inst.hp.IsDead && inst.hp.health < inst.hp.maxHealth;
                if (heal) inst.hp.Heal(25f);
                Net.NetLobby.Toast("أخذت " + name + (heal ? " مع إسعاف" : ""), 2f);
            }
        }

        static void Show(Crate c, byte state)
        {
            if (c.gun != null) c.gun.SetActive(state == Open);
        }

        void Refresh(Crate c, byte state)
        {
            if (state == Open && c.gun == null) c.gun = BuildGun(c);
            Show(c, state);
        }

        void Update()
        {
            if (pc == null) return;
            if (Time.unscaledTime >= nextScan) { nextScan = Time.unscaledTime + .25f; Scan(); }
            for (int j = moving.Count - 1; j >= 0; --j)
            {
                var c = crates[moving[j]];
                if (c.lid == null || !c.root.activeSelf) { moving.RemoveAt(j); continue; }
                c.angle = Mathf.MoveTowards(c.angle, -105f, 220f * Time.deltaTime);
                float eased = Mathf.SmoothStep(0f, -105f, c.angle / -105f);
                c.lid.localRotation = Quaternion.Euler(eased, 0f, 0f);
                if (c.angle == -105f) moving.RemoveAt(j);
            }
            // the last scan may be a quarter of a second old: check the state again
            if (near >= 0 && states[near] < Taken && Pressed() && pc.isActiveAndEnabled &&
                Time.timeScale > 0f && (hp == null || !hp.IsDead) && Reachable(near, pc.transform.position, pc.transform))
                Net.NetLobby.UseCrate(near, (byte)(states[near] + 1));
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
                if (c.root != null && c.root.activeSelf != visible)
                {
                    c.root.SetActive(visible);
                    if (visible)
                    {
                        c.angle = states[i] == Closed ? 0f : -105f;
                        if (c.lid != null) c.lid.localRotation = Quaternion.Euler(c.angle, 0f, 0f);
                        Refresh(c, states[i]);
                    }
                }
                if (able && states[i] != Taken && flat < best && Reachable(i, p, pc.transform))
                { best = flat; near = i; }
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
            c.root.transform.position = c.pos;
            c.root.transform.rotation = Quaternion.Euler(0f, c.yaw, 0f);
            c.angle = states[i] == Closed ? 0f : -105f;
            if (c.lid != null) c.lid.localRotation = Quaternion.Euler(c.angle, 0f, 0f);
            Refresh(c, states[i]);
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
            GUI.Box(button, states[near] == Closed ? openLabel : takeLabel, style);
        }
    }
}
