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

        // Round-local destruction of fictional scenery. Its existing Break/Restore
        // lifecycle owns the original model and colliders; no original assets are deleted.
        static readonly PowerDebris[] sceneryPieces=new PowerDebris[4];
        PowerDebris sceneryEffect;
        bool sceneryCollapsed;
        GameObject rubble;
        Mesh rubbleMesh;

        internal static void CollapseScenery(Vector3 point)
        {
            ProximityProp selected=null;
            float best=float.PositiveInfinity;
            foreach(var site in FindObjectsByType<ProximityProp>(FindObjectsSortMode.None))
            {
                if(!site || !site.enterable) continue;
                // Use the fixed scene footprint on every client, regardless of
                // whether its detailed scenery model is currently streamed in.
                Vector3 delta=site.transform.InverseTransformPoint(point);
                float extent=Mathf.Max(1f,site.size*.5f);
                if(Mathf.Abs(delta.x)>extent || Mathf.Abs(delta.z)>extent) continue;
                float score=delta.x*delta.x+delta.z*delta.z;
                if(score<best || (score==best && selected &&
                    string.CompareOrdinal(site.res,selected.res)<0)) { best=score; selected=site; }
            }
            if(!selected || selected.sceneryCollapsed) return;
            selected.sceneryCollapsed=true;
            // The fragment animation is optional and locally budgeted; the
            // collapsed scenery state must not depend on that budget.
            if(selected.inst && selected.inst.activeInHierarchy && Fx.DistanceSquared(point)<=300f*300f)
            {
                int slot=System.Array.FindIndex(sceneryPieces,e=>!e);
                if(slot>=0)
                {
                    var effect=new GameObject("Scenery visual fragments").AddComponent<PowerDebris>();
                    effect.transform.position=point;
                    if(effect.BeginSceneryVisual(selected.inst,point))
                    {
                        sceneryPieces[slot]=effect;
                        selected.sceneryEffect=effect;
                    }
                    else Destroy(effect.gameObject);
                }
            }
            selected.Break(null);
            selected.CreateRubble();
        }

        // Single, collision-free decorative rubble mesh per collapsed scene object.
        // Deterministic local art, not a structural or physical simulation.
        void CreateRubble()
        {
            if(rubble) return;
            const int chunks=18;
            float span=Mathf.Max(1.5f,size*.46f);
            var vertices=new System.Collections.Generic.List<Vector3>(chunks*6);
            var triangles=new System.Collections.Generic.List<int>(chunks*24);
            int[] faces={0,2,1,0,3,2,0,1,4,1,2,4,2,3,4,3,0,4,
                         0,5,3,3,5,2,2,5,1,1,5,0};
            for(int i=0;i<chunks;i++)
            {
                float angle=i*2.399963f;
                float radius=span*Mathf.Sqrt((i+.5f)/chunks)*.68f;
                Vector3 centre=new Vector3(Mathf.Cos(angle)*radius,.12f,Mathf.Sin(angle)*radius);
                float width=span*(.12f+.035f*(i%4));
                float length=width*(.75f+.2f*(i%3));
                float height=span*(.075f+.035f*(i%5));
                Quaternion rot=Quaternion.Euler(0,angle*Mathf.Rad2Deg,0);
                int offset=vertices.Count;
                foreach(Vector3 q in new[]{new Vector3(-width,0,-length),new Vector3(width,0,-length*.8f),
                    new Vector3(width*.8f,0,length),new Vector3(-width*.65f,0,length*.9f),
                    new Vector3(width*.2f,height,-length*.15f),new Vector3(0,-.04f,0)})
                    vertices.Add(centre+rot*q);
                foreach(int index in faces) triangles.Add(offset+index);
            }
            rubbleMesh=new Mesh {name="Decorative rubble"};
            rubbleMesh.SetVertices(vertices);
            rubbleMesh.SetTriangles(triangles,0);
            rubbleMesh.RecalculateNormals();
            rubbleMesh.RecalculateBounds();
            rubbleMesh.UploadMeshData(true);
            rubble=new GameObject("Collapsed scenery");
            rubble.transform.SetParent(transform,false);
            rubble.AddComponent<MeshFilter>().sharedMesh=rubbleMesh;
            var renderer=rubble.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=Gfx.Mat(new Color(.32f,.29f,.25f),.86f);
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void ReleaseRubble()
        {
            if(rubble) Destroy(rubble);
            if(rubbleMesh) Destroy(rubbleMesh);
            rubble=null; rubbleMesh=null;
            if(sceneryEffect) Destroy(sceneryEffect.gameObject);
            sceneryEffect=null;
        }

        internal static void ResetSceneryDamage()
        {
            foreach(var site in FindObjectsByType<ProximityProp>(FindObjectsSortMode.None))
            {
                if(!site || !site.sceneryCollapsed) continue;
                site.sceneryCollapsed=false;
                site.ReleaseRubble();
                site.Restore(false);
            }
        }

        void OnDestroy() => ReleaseRubble();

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
            // Preserve the operator's floor and stream the remote observation area too.
            if (PlayerController.RemoteView)
                d = Mathf.Min(d,(PlayerController.RemoteView.position-transform.position).sqrMagnitude);
            if (d < near * near)
            {
                if (inst == null)
                {
                    inst = GlbLoader.Spawn(res, size, transform, transform.position, transform.eulerAngles.y + yaw, createCollider, useHeight, enterable, enterable);
                    if (inst && enterable)
                        inst.transform.localScale = BuildingEntrances.ModelScale(res);
                    if (inst && FloorDrop.TryGetValue(res, out float drop))
                    {
                        // the model carries a ground slab below its floor: sink it so the floor meets the terrain
                        var body = inst.transform.Find("Mesh");
                        if (body) body.localPosition += Vector3.down * drop;
                    }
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

