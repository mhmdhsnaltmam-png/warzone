using UnityEngine;

namespace WarZone
{
    /// عنصر يُحمَّل من ملف GLB فقط عندما يقترب اللاعب منه، ويُحذف عند الابتعاد (لتخفيف الأداء).
    public class ProximityProp : MonoBehaviour
    {
        internal static readonly System.Collections.Generic.Dictionary<string, float> FloorDrop = new System.Collections.Generic.Dictionary<string, float>
        {
            { "Nb_HangarGray", 1.6f },
            { "Nb_HangarGreen", 1.6f },
            { "Nb_HangarRed", 1.6f },
            { "Nb_HangarRust", 1.6f },
            { "Nb_HangarTeal", 1.6f },
            { "Nb_Gas", 0.25f },
            { "Nb_Restaurant", 0.25f },
            { "Nb_Garden", 0.6f },
            { "Nb_Navy", 0.6f },
            { "Nb_Santorini", 1.6f },
            { "Nb_Terracotta", 1.6f },
        };
        public string res; public float size = 2f; public bool useHeight; public float yaw;
        public float near = 70f;
        [UnityEngine.Serialization.FormerlySerializedAs("collider")]
        public bool createCollider = true;
        public bool enterable;
        internal MeshRenderer exterior;
        static readonly int Exterior = Shader.PropertyToID("_WZExterior");
        // Both original flights have 0.375 m risers vs the controller's 0.35 m.
        // Add visible concrete tread caps and one outer tread, preserving the landing.
        static void FitBrickSteps(Transform building)
        {
            Material concrete=null;
            foreach (var part in building.GetComponentsInChildren<MeshFilter>())
            {
                if (!part.sharedMesh) continue;
                Vector3 extent=part.sharedMesh.bounds.size;
                if (extent.z>0 && extent.y/extent.z<.07f && extent.y/extent.z>.05f &&
                    extent.x/extent.z>1 && extent.x/extent.z<1.05f)
                {
                    concrete=part.GetComponent<MeshRenderer>().sharedMaterial;
                    break;
                }
            }
            if (!concrete) return;
            for (int side=-1;side<=1;side+=2)
            for (int i=0;i<3;i++)
            {
                float top=.286f*(i+1);
                float bottom=i==0 ? 0 : i==1 ? .389f : .765f;
                var tread=GameObject.CreatePrimitive(PrimitiveType.Cube);
                tread.name="Entry tread";
                tread.transform.SetParent(building,false);
                tread.transform.localPosition=new Vector3(side<0 ? 1.28f/1.08f : 0,
                    (top+bottom)*.5f,side*(9.84f-.425f*i)/1.08f);
                tread.transform.localScale=new Vector3((side<0 ? 3.4f : 4.04f)/1.08f,
                    top-bottom,.426f/1.08f);
                tread.GetComponent<MeshRenderer>().sharedMaterial=concrete;
            }
        }

        MeshRenderer[] details;
        MaterialPropertyBlock fade;
        float shell=1f, targetShell=1f;

        void BlendShell(float fraction)
        {
            shell=fraction;
            bool transition=fraction>0f && fraction<1f;
            if (fraction>0f) fade.SetFloat(Exterior,fraction);
            exterior.enabled=fraction>0;
            exterior.SetPropertyBlock(transition ? fade : null);
            for (int i=0; i<details.Length; i++)
                if (details[i])
                {
                    // Once the shell covers every pixel, skip submission of the whole
                    // interior. Keep its GameObject, colliders and interactions live.
                    details[i].forceRenderingOff = fraction >= 1f;
                    details[i].SetPropertyBlock(transition ? fade : null);
                }
        }
        public float orbitRadius; public Vector3 orbitCenter; float ang;
        GameObject inst; static Transform player;

        void Start() { InvokeRepeating(nameof(Tick), Random.value * .5f, .5f); ang = Random.value * 6.28f; }

        void Update()
        {
            if (exterior && details != null && fractures==0 && inst && inst.activeSelf && shell!=targetShell)
                BlendShell(Mathf.MoveTowards(shell,targetShell,Time.deltaTime*2.85f));
            if (orbitRadius <= 0f) return;
            ang += Time.deltaTime * .12f;
            var p = orbitCenter + new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * orbitRadius;
            transform.rotation = Quaternion.LookRotation(new Vector3(-Mathf.Sin(ang), 0, Mathf.Cos(ang)));
            transform.position = p;
        }

        int fractures;
        float restoreAt;
        internal void Break(PowerDebris effect)
        {
            if (++fractures!=1) return;
            if (exterior) exterior.enabled=false;
            if (!inst || !inst.activeSelf) return;
            if(effect) effect.Fracture(inst);
            inst.SetActive(false);
        }
        internal void Restore(bool rewind)
        {
            fractures=Mathf.Max(0,fractures-1);
            if(fractures!=0) return;
            restoreAt=rewind ? Time.time+1.25f : 0;
            if(!rewind) Tick();
        }

        void Tick()
        {
            if(fractures>0 || Time.time<restoreAt) return;
            if (player == null)
            {
                var pc = FindFirstObjectByType<PlayerController>();
                if (pc == null) return;
                player = pc.transform;
            }
            float d = (player.position - transform.position).sqrMagnitude;
            if (d < near * near)
            {
                if (inst == null)
                {
                    inst = GlbLoader.Spawn(res, size, transform, transform.position, transform.eulerAngles.y + yaw, createCollider, useHeight, enterable, enterable);
                    if (inst && enterable && res != "Bld_Tower")
                        inst.transform.localScale = new Vector3(1.08f,1f,1.08f);
                    if (inst && FloorDrop.TryGetValue(res, out float drop))
                    {
                        // the model carries a ground slab below its floor: sink it so the floor meets the terrain
                        var body = inst.transform.Find("Mesh");
                        if (body) body.localPosition += Vector3.down * drop;
                    }
                    if (inst && enterable && createCollider && res=="Bld_Brick" && Mathf.Approximately(size,20f))
                        FitBrickSteps(inst.transform);
                    if (inst && exterior)
                    {
                        details=inst.GetComponentsInChildren<MeshRenderer>(true);
                        fade=new MaterialPropertyBlock();
                    }
                    if (inst == null) enabled = false;   // ملف غير موجود
                }
                else if (!inst.activeSelf)
                {
                    // Reuse the parsed instance when the player returns; avoid repeated
                    // Instantiate/Destroy spikes while traversing the same area.
                    inst.transform.position = transform.position;
                    inst.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y + yaw, 0f);
                    inst.SetActive(true);
                }
            }
            else if (inst != null && d > (near + 40f) * (near + 40f) && inst.activeSelf)
            {
                // Keep the instance cached but inactive to reduce mobile loading stutter.
                inst.SetActive(false);
            }
            if (!exterior) return;
            if (details==null || !inst || !inst.activeSelf)
            {
                shell=targetShell=1f;
                exterior.SetPropertyBlock(null);
                exterior.enabled=true;
                return;
            }
            // Do not defer collider activation or extend gameplay range for a visual transition.
            // A distance band avoids reversing a full dissolve for tiny movements.
            if (d <= near * near) targetShell = 0f;
            else if (d >= (near+16f)*(near+16f)) targetShell = 1f;
            if (d < 64f*64f || Gfx.Unlit)
            {
                if (shell!=0f) BlendShell(0f);
                targetShell=0f;
            }
            else if (shell==1f && targetShell<1f) BlendShell(1f);
        }
    }

    public static class ShowcaseProps
    {
        static void Add(Transform parent, string res, float size, Vector3 pos, float yaw, bool height = false, float near = 70f, bool collider = true)
        {
            if (!GlbLoader.Available(res)) return;
            var g = new GameObject("Prop_" + res); g.transform.SetParent(parent, false);
            g.transform.position = pos;
            var p = g.AddComponent<ProximityProp>();
            p.res = res; p.size = size; p.useHeight = height; p.yaw = yaw; p.near = near; p.createCollider = collider;
        }

        /// معرض مجسمات حول ساحة البداية
        public static void Build(Transform root)
        {
            var props = new GameObject("Showcase").transform; props.SetParent(root, false);
            Add(props, "Prop_Greatsword", 1.8f, new Vector3(-20, 0, -8), 30f, true);
            Add(props, "Prop_Desk", 1.8f, new Vector3(-20, 0, -14), 90f);
            Add(props, "Prop_Interior", 3.5f, new Vector3(-14, 0, -20), 0f);
            Add(props, "Prop_Vest", .8f, new Vector3(-8, 0, -12), 0f, false, 70f, false);
            if (GlbLoader.Available("Prop_UAV")) UavFlight.Create(props, new Vector3(16, 0, -14));
            Add(props, "Prop_BR", 1.9f, new Vector3(2, 0, -22), 180f, true);
            Add(props, "Prop_Chicken", 1.2f, new Vector3(8, 0, -12), 0f);
            Add(props, "Prop_Suturwraith", 3f, new Vector3(21, 0, -6), -90f, true);
            Add(props, "Prop_Caligrath", 2.6f, new Vector3(21, 0, 2), -90f, true);
            Add(props, "Prop_Diosa", 2.4f, new Vector3(-21, 0, -22), 90f, true);
            if (GlbLoader.Available("Prop_Phoenix"))
            {
                var g = new GameObject("Prop_Phoenix"); g.transform.SetParent(props, false);
                var c = new Vector3(0, 28, 0);
                g.transform.position = c + new Vector3(45, 0, 0);
                var p = g.AddComponent<ProximityProp>();
                p.res = "Prop_Phoenix"; p.size = 9f; p.near = 200f; p.createCollider = false;
                p.orbitRadius = 45f; p.orbitCenter = c;
            }
        }
    }
}

