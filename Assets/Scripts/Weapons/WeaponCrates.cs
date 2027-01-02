using UnityEngine;
using System.Collections.Generic;

namespace WarZone
{
    /// صناديق الأسلحة داخل المباني. أماكنها ومحتواها ثابتة على كل الأجهزة (محسوبة من Layout)،
    /// ويحفظ المضيف حالة الصندوق وإيصال المستلم بشكل مستقل عن عرض المجسم.
    public class WeaponCrates : MonoBehaviour
    {
        public const byte Closed = 0, Open = 1, Taken = 2;
        const float ShowRange = 70f, UseRange = 2.1f;

        class Crate
        {
            public Vector3 pos; public float yaw; public string weapon, secondWeapon; public int model;
            public GameObject root, gun, gun2, medicine, supplies; public Transform lid; public float angle;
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
            // Nb_*: floor spots measured offline from the model geometry (reachable from the door, clear of walls)
            { "Nb_HangarGray", new[] { new Vector4(-4.59f, 0.06f, -5.40f, 90f), new Vector4(4.86f, 0.06f, -4.59f, -180f), new Vector4(-2.43f, 0.06f, 0.81f, -180f) } },
            { "Nb_HangarGreen", new[] { new Vector4(5.13f, 0.06f, -2.16f, -90f) } },
            { "Nb_HangarRed", new[] { new Vector4(-6.48f, 0.06f, -2.43f, 0f), new Vector4(1.89f, 0.06f, -2.16f, -90f), new Vector4(7.56f, 0.06f, 1.08f, -90f) } },
            { "Nb_HangarRust", new[] { new Vector4(5.67f, 0.06f, -2.70f, -90f), new Vector4(1.62f, 0.00f, -8.10f, 0f), new Vector4(3.78f, 0.06f, 4.86f, 90f) } },
            { "Nb_HangarTeal", new[] { new Vector4(6.21f, 0.06f, -2.70f, -90f), new Vector4(-2.97f, 0.18f, 0.81f, -180f), new Vector4(4.32f, 0.06f, 4.86f, 90f) } },
            { "Nb_Blue", new[] { new Vector4(5.92f, 0.00f, -6.10f, -90f), new Vector4(5.92f, 0.00f, 0.92f, -90f) } },
            { "Nb_Container", new[] { new Vector4(-2.91f, 0.30f, 3.50f, -90f), new Vector4(6.00f, 0.00f, -1.63f, -90f) } },
            { "Nb_Garage", new[] { new Vector4(-5.43f, 0.15f, -4.00f, -180f), new Vector4(-2.73f, 0.15f, 5.72f, -90f) } },
            { "Nb_Gas", new[] { new Vector4(8.64f, 0.20f, -10.26f, -180f), new Vector4(-3.51f, 0.20f, -10.26f, -180f), new Vector4(1.62f, 0.20f, -3.51f, 0f) } },
            { "Nb_Restaurant", new[] { new Vector4(0.16f, 0.30f, 1.89f, -90f), new Vector4(-2.27f, 0.30f, -5.94f, -90f) } },
            { "Nb_Outpost", new[] { new Vector4(-5.18f, 0.25f, -2.21f, -90f), new Vector4(2.38f, 0.25f, -2.21f, -180f) } },
            { "Nb_Station", new[] { new Vector4(3.75f, 0.20f, 3.86f, -180f) } },
            { "Nb_TwoStory", new[] { new Vector4(-2.24f, 0.15f, -3.39f, 90f), new Vector4(5.86f, 0.15f, 4.71f, 0f), new Vector4(-0.89f, 0.15f, 4.71f, 0f) } },
        };

        static WeaponCrates inst;
        static byte[] states = new byte[0];
        static bool[] awarded = new bool[0];
        internal static bool HasReceipt(int i) => awarded[i];
        internal static void RestoreReceipt(int i) => awarded[i]=true;
        static ulong[] recipients = new ulong[0];
        readonly List<Crate> crates = new List<Crate>();
        PlayerController pc; Health hp; WeaponSystem weapons;
        int near = -1; float nextScan;
        GUIStyle style; Rect button;
        string openLabel, takeLabel, waitingLabel;
        int pendingIndex=-1; byte pendingState; float nextRetry, pendingDeadline;
        readonly RaycastHit[] obstacles = new RaycastHit[32];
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
                if(!hit) continue;
                // Other avatars may stand next to a crate. They must not block
                // an inventory interaction; solid scene walls still do.
                if(hit.GetComponentInParent<PlayerController>() || hit.GetComponentInParent<Net.RemotePlayer>() ||
                    hit.GetComponentInParent<EnemyAI>()) continue;
                if (hit.IsChildOf(actor) || (crate.root != null && hit.IsChildOf(crate.root.transform))) continue;
                return false;
            }
            return true;
        }

        public static int Count { get { return states.Length; } }
        public static byte State(int i) { return i >= 0 && i < states.Length ? states[i] : Closed; }
        public static bool CanAdvance(int i, byte to) { return i >= 0 && i < states.Length && to <= Taken && to == states[i] + 1; }
        internal static ulong Recipient(int i) => i>=0 && i<recipients.Length ? recipients[i] : ulong.MaxValue;
        internal static void RecordRecipient(int i,ulong owner)
        { if(i>=0 && i<recipients.Length) recipients[i]=owner; }

        public void Init(PlayerController player, Health health, WeaponSystem ws)
        {
            inst = this; pc = player; hp = health; weapons = ws;
            openLabel = ArabicText.Fix("افتح الصندوق");
            takeLabel = ArabicText.Fix("خذ سلاحين + ذخيرة + دواء + ٣ قنابل");
            waitingLabel = ArabicText.Fix("جاري تأكيد الصندوق...");
            var all = WeaponStats.CreateAll();
            foreach (var b in GameBootstrap.Layout)
            {
                Vector4[] spots;
                if (!Spots.TryGetValue(b.res, out spots)) continue;
                var origin = new Vector3(b.x, IslandTerrainStreamer.SampleHeight(b.x, b.z) + .05f, b.z);
                var turn = Quaternion.Euler(0f, b.yaw, 0f);
                var stretch = BuildingEntrances.LayoutScale(b.res);
                foreach (var s in spots)
                {
                    int first=(crates.Count*5+1)%WeaponStats.StandardCount;
                    int second=(first+1+(crates.Count/WeaponStats.StandardCount)%(WeaponStats.StandardCount-1))%WeaponStats.StandardCount;
                    var w=all[first]; var w2=all[second];
                    bool big=LargeLoot(w.id)||LargeLoot(w2.id);
                    int model = big ? 4 : 1 + crates.Count % 3;
                    if (b.res.StartsWith("Nb_", System.StringComparison.Ordinal))
                    {
                        int[] cases = { 6, 7, 6, 5, 8 };   // industrial, sci-fi, industrial, military, gold
                        model = big ? 5 : cases[crates.Count % cases.Length];
                    }
                    crates.Add(new Crate
                    {
                        pos = origin + turn * Vector3.Scale(new Vector3(s.x, s.y, s.z), stretch),
                        yaw = b.yaw + s.w + 180f,          // back against the nearest wall
                        weapon = w.id,
                        secondWeapon=w2.id,
                        model = model
                    });
                }
            }
            states = new byte[crates.Count];
            awarded = new bool[crates.Count];
            recipients=new ulong[crates.Count];
            for(int i=0;i<recipients.Length;i++) recipients[i]=ulong.MaxValue;
        }

        static bool LargeLoot(string id) => id=="ice_sniper" || id=="launcher" || id=="lmg";

        public static void ResetAll()
        {
            for (int i = 0; i < states.Length; i++) { states[i] = Closed; awarded[i]=false; recipients[i]=ulong.MaxValue; }
            if (inst == null) return;
            inst.moving.Clear();
            inst.pendingIndex=-1;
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
        public static void Apply(int i, byte state, bool mine, bool snapshot=false, bool recovering=false)
        {
            if (inst == null || i < 0 || i >= states.Length || state > Taken) return;
            bool changed=state>states[i];
            var crate=inst.crates[i];
            if(changed)
            {
                states[i]=state;
                if(crate.root && crate.root.activeSelf)
                {
                    inst.Refresh(crate,state);
                    if(!snapshot && state==Open && Fx.DistanceSquared(crate.pos)<32f*32f)
                    {
                        Sfx.Play("latch",crate.pos,.7f,1f,1f);
                        FlashLighting.Pulse(crate.pos+Vector3.up*.46f,new Color(1,.72f,.36f),1.65f,.94f,.37f);
                        Fx.Burst(crate.pos+Vector3.up*.25f,Vector3.up,new Color(1,.82f,.42f,.83f),
                            new Color(.98f,.62f,.21f,.25f),6,.85f,.035f,.48f,.04f,40,false);
                    }
                    if(crate.lid && !inst.moving.Contains(i)) inst.moving.Add(i);
                }
            }
            if(inst.pendingIndex==i && states[i]>=inst.pendingState) inst.pendingIndex=-1;

            // A reliable receipt is independent of the visual snapshot. A
            // duplicate or delayed receipt must never award inventory twice.
            if(!mine || snapshot || state!=Taken || awarded[i]) return;
            awarded[i]=true;
            bool medicine=GameUI.Instance && GameUI.Instance.AddMedicineFromCrate(inst.hp);
            bool grenades=GameUI.Instance && GameUI.Instance.AddGrenadesFromCrate(inst.hp);
            string first=null, second=null;
            if(inst.weapons)
            {
                first=inst.weapons.TakeFromCrate(crate.weapon);
                second=inst.weapons.TakeFromCrate(crate.secondWeapon);
                inst.weapons.RefillAmmo(true);
            }
            bool heal=!recovering && inst.hp && !inst.hp.IsDead && inst.hp.health<inst.hp.maxHealth;
            if(heal) inst.hp.Heal(50f);
            string names=(first??"")+(first!=null&&second!=null?" + ":"")+(second??"");
            Net.NetLobby.Toast((names.Length>0?"أخذت "+names+" + ":"")+"ذخيرة"+
                (medicine?" + دواء":"")+(grenades?" + ٣ قنابل":"")+(heal?" + علاج":""),3.5f);
        }

        static void Show(Crate c, byte state)
        {
            if (c.gun != null) c.gun.SetActive(state == Open);
            if (c.gun2 != null) c.gun2.SetActive(state == Open);
            if (c.supplies != null) c.supplies.SetActive(state == Open);
            if (c.medicine != null) c.medicine.SetActive(state == Open);
        }

        void Refresh(Crate c, byte state)
        {
            if (state == Open && c.gun == null) c.gun = BuildGun(c,c.weapon,-.10f);
            if (state == Open && c.gun2 == null) c.gun2 = BuildGun(c,c.secondWeapon,.075f);
            if (state == Open && c.supplies == null) c.supplies = BuildSupplies(c);
            if (state == Open && c.medicine == null) c.medicine = BuildMedicine(c);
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
            TickPending();
            if(pendingIndex<0 && near>=0 && states[near]<Taken && Pressed() && pc.isActiveAndEnabled &&
                Time.timeScale>0f && (hp==null || (!hp.IsDead && !hp.IsDowned)) &&
                Reachable(near,pc.transform.position,pc.transform))
            {
                pendingIndex=near; pendingState=(byte)(states[near]+1);
                pendingDeadline=Time.unscaledTime+2.4f;
                nextRetry=Time.unscaledTime+.35f;
                Net.NetLobby.UseCrate(pendingIndex,pendingState);
            }
        }

        void TickPending()
        {
            if(pendingIndex<0) return;
            if(states[pendingIndex]>=pendingState || !pc.isActiveAndEnabled ||
                (hp && (hp.IsDead || hp.IsDowned)) ||
                !Reachable(pendingIndex,pc.transform.position,pc.transform))
            { pendingIndex=-1; return; }
            float now=Time.unscaledTime;
            if(now>=pendingDeadline)
            {
                pendingIndex=-1;
                Net.NetLobby.Toast("لم يصل تأكيد الصندوق، اقترب وحاول مجدداً",2f);
                return;
            }
            if(now<nextRetry) return;
            // A tap can arrive before the host receives the latest walking pose.
            // Retry the same idempotent state transition, not the inventory grant.
            nextRetry=now+.35f;
            Net.NetLobby.UseCrate(pendingIndex,pendingState);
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
            bool able = pc.enabled && (hp == null || (!hp.IsDead && !hp.IsDowned));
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

        static bool Wide(int model) { return model == 4 || model == 5 || model == 8; }

        void Build(int i)
        {
            var c = crates[i];
            c.root = new GameObject("WeaponCrate" + i);
            c.root.transform.SetParent(transform, false);
            var mesh = c.model == 5 && i % 3 == 0
                ? GlbLoader.Clone("airdrop_crate", c.root.transform) : null;
            // Equal Y/Z scales keep the lid rigid as it rotates about X.
            if (mesh)
            {
                mesh.name = "SupplyMesh";
                mesh.transform.localScale = new Vector3(1.38f, .45f, .45f);
            }
            else mesh = GlbLoader.Clone("Crate_" + c.model, c.root.transform);
            if (mesh != null)
                foreach (var t in mesh.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Lid") c.lid = t;
            var box = c.root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, .12f, 0f);
            bool wide = Wide(c.model);
            if (c.model >= 5) { box.center = new Vector3(0f, .2f, 0f); box.size = new Vector3(wide ? 1.5f : 1.2f, .4f, .7f); }
            else box.size = new Vector3(c.model == 4 ? 1.3f : .94f, .24f, .5f);
            c.root.transform.position = c.pos;
            c.root.transform.rotation = Quaternion.Euler(0f, c.yaw, 0f);
            c.angle = states[i] == Closed ? 0f : -105f;
            if (c.lid != null) c.lid.localRotation = Quaternion.Euler(c.angle, 0f, 0f);
            Refresh(c, states[i]);
        }

        /// A copy of the weapon model lying flat inside the crate.
        GameObject BuildGun(Crate c,string id,float side)
        {
            if (weapons == null || weapons.slots == null) return null;
            WeaponSystem.Slot slot = null;
            foreach (var s in weapons.slots) if (s != null && s.s != null && s.s.id == id) slot = s;
            if (slot == null || slot.model == null) return null;

            var holder = new GameObject("Gun").transform;
            var copy = Instantiate(slot.model, holder, false);
            copy.SetActive(true);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);    // barrel along the crate
            foreach (var col in copy.GetComponentsInChildren<Collider>(true)) { col.enabled=false; Destroy(col); }
            foreach (var t in copy.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;

            var renderers = copy.GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length > 0)
            {
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                float scale = Mathf.Min((Wide(c.model)?1.05f:.72f)/Mathf.Max(.01f,bounds.size.x),.15f/Mathf.Max(.01f,bounds.size.z));
                copy.transform.localScale *= scale;
                copy.transform.localPosition = -(bounds.center - holder.position) * scale;
            }
            holder.SetParent(c.root.transform, false);
            holder.localPosition = new Vector3(0f, c.lid && c.lid.parent.name == "SupplyMesh" ? .31f : .24f, side);
            return holder.gameObject;
        }

        // A lightweight first-aid case, with a green cross and no physics or extra network state.
        GameObject BuildMedicine(Crate c)
        {
            var holder = new GameObject("MedicineCase").transform;
            holder.SetParent(c.root.transform, false);
            float surface = c.lid && c.lid.parent.name == "SupplyMesh" ? .31f : .24f;
            holder.localPosition = new Vector3(Wide(c.model) ? .46f : .32f, surface + .025f, .15f);
            Material caseMaterial = Gfx.Mat(new Color(.92f, .94f, .96f), .35f);
            Material crossMaterial = Gfx.Mat(new Color(.04f, .53f, .22f), .3f);
            MedicinePart(holder, "Case", Vector3.zero, new Vector3(.17f, .065f, .13f), caseMaterial);
            MedicinePart(holder, "CrossLong", new Vector3(0f, .034f, 0f),
                new Vector3(.022f, .003f, .076f), crossMaterial);
            MedicinePart(holder, "CrossWide", new Vector3(0f, .036f, 0f),
                new Vector3(.076f, .003f, .022f), crossMaterial);
            return holder.gameObject;
        }

        // Small game inventory icons for the additional supplies, no physics.
        GameObject BuildSupplies(Crate c)
        {
            var holder=new GameObject("CrateSupplies").transform;
            holder.SetParent(c.root.transform,false);
            float surface=c.lid && c.lid.parent.name=="SupplyMesh" ? .31f : .24f;
            holder.localPosition=new Vector3(-(Wide(c.model) ? .45f : .29f),surface+.035f,.165f);
            Material ammo=Gfx.Mat(new Color(.36f,.30f,.17f),.65f);
            Material icon=Gfx.Mat(new Color(.18f,.38f,.22f),.65f);
            MedicinePart(holder,"AmmoCase",new Vector3(0,0,-.14f),new Vector3(.16f,.069f,.105f),ammo);
            for(int j=0;j<3;j++)
                MedicinePart(holder,"GrenadeSupply"+j,new Vector3((j-1)*.062f,0,.01f),
                    new Vector3(.051f,.065f,.06f),icon);
            return holder.gameObject;
        }

        static void MedicinePart(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            var collider = part.GetComponent<Collider>();
            if (collider) { collider.enabled = false; Destroy(collider); }
            part.GetComponent<Renderer>().sharedMaterial = material;
        }

        void OnGUI()
        {
            if (near < 0 || near >= crates.Count || states[near] == Taken) return;
            float s = Screen.height / 1080f;
            button = new Rect(Screen.width * .5f - 390f * s, Screen.height * .66f, 780f * s, 100f * s);
            if (style == null) style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            style.fontSize = Mathf.RoundToInt(32f * s);
            style.normal.textColor = Color.white;
            GUI.Box(button,pendingIndex==near?waitingLabel:states[near]==Closed?openLabel:takeLabel,style);
        }
    }
}
