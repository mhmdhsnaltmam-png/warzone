using UnityEngine;

namespace WarZone
{
    // One reusable projectile per actor. Its fuse survives switching weapons.
    [DefaultExecutionOrder(40)] // Refresh the preview after CameraRig.LateUpdate.
    public sealed class ThrowableGrenade : MonoBehaviour
    {
        WeaponSystem weapons;
        Rigidbody projectile;
        float detonates;
        bool thrown;
        static readonly string[] Models = { "grenade_gold", "grenade_mosaic", "grenade_fire", "grenade_emp" };
        static readonly string[] Labels = { "ذهبية", "فسيفساء", "حارقة", "نبض كهرومغناطيسي" };
        byte selected;
        internal byte InFlightKind { get; private set; }
        internal string Label => Labels[selected];
        internal static int Types => Models.Length;
        internal static string NameOf(int index) => Labels[index];
        internal static string Icon(int index) => "Grenade_" + Models[index].Substring("grenade_".Length);
        internal void Select(int index) { if(index>=0 && index<Models.Length) selected=(byte)index; }
        internal void Cycle() => selected = (byte)((selected+1)%Models.Length);

        static void Dress(Transform shell, byte kind)
        {
            if (kind >= Models.Length) kind = 0;
            Transform active = shell.Find(Models[kind]);
            if (!active)
            {
                var model = GlbLoader.Spawn(Models[kind],.18f,null,Vector3.zero,0,false,true);
                if (model)
                {
                    active = model.transform;
                    active.SetParent(shell,false);
                    active.localPosition = Vector3.down*.09f;
                    active.localRotation = Quaternion.identity;
                }
            }
            for (int i=0;i<shell.childCount;i++)
            {
                var child=shell.GetChild(i);
                child.gameObject.SetActive(child==active);
            }
            shell.GetComponent<MeshRenderer>().enabled = !active;
        }

        public int Count { get; private set; } = 2;
        // Virtual inventory only: one confirmed crate receipt adds three items.
        internal void RestoreGrenadeCount(int value) => Count=value;
        internal void AddCrateGrenades() { Count+=3; }

        public void Init(WeaponSystem owner)
        {
            weapons = owner;
            var shell = new GameObject("Throwable");
            shell.AddComponent<SphereCollider>().radius = .08f;
            shape = CreateShell();
            shell.AddComponent<MeshFilter>().sharedMesh = shape;
            finish = Gfx.NewMat(new Color(.28f, .34f, .18f), .4f, .45f);
            shell.AddComponent<MeshRenderer>().sharedMaterial = finish;
            projectile = shell.AddComponent<Rigidbody>();
            projectile.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            shell.SetActive(false);
        }

        internal Vector3? InFlight => thrown && projectile != null ? (Vector3?)projectile.position : null;

        internal Transform CreateReplica(Transform parent, byte kind)
        {
            var shell = new GameObject("RemoteThrowable");
            shell.transform.SetParent(parent, false);
            shell.AddComponent<MeshFilter>().sharedMesh = shape;
            shell.AddComponent<MeshRenderer>().sharedMaterial = finish;
            Dress(shell.transform,kind);
            return shell.transform;
        }

        public void ResetRound()
        {
            CancelPreview();
            Count = 2;
            thrown = false;
            if (projectile != null) projectile.gameObject.SetActive(false);
        }

        const float Fuse = 2.5f;
        const int Segments = 25, RingSteps = 24;
        LineRenderer arc, ring;
        Material guideMaterial;
        CameraRig preview;
        internal bool Nearby { get; set; }
        internal bool Previewing => isActiveAndEnabled && Ready(preview);

        bool Ready(CameraRig view) => !thrown && Count>0 && projectile && weapons &&
            weapons.isActiveAndEnabled && !weapons.Reloading && !weapons.Striking &&
            Time.timeScale>0f && view && view.cam && view.player && view.isActiveAndEnabled;

        LineRenderer Guide(string name, float width)
        {
            var go=new GameObject(name);
            go.transform.SetParent(transform,false);
            var line=go.AddComponent<LineRenderer>();
            line.enabled=false;
            line.useWorldSpace=true;
            if(!guideMaterial)
            {
                var shader=Shader.Find("Sprites/Default");
                if(shader) guideMaterial=new Material(shader) {mainTexture=Texture2D.whiteTexture,name="Game arc display"};
            }
            line.sharedMaterial=guideMaterial ? guideMaterial : Fx.Mat;
            line.startWidth=line.endWidth=width;
            line.numCapVertices=4;
            line.numCornerVertices=4;
            line.alignment=LineAlignment.View;
            line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows=false;
            return line;
        }

        internal bool BeginPreview(CameraRig view)
        {
            if(!Ready(view) || !Fx.Mat) return false;
            if(!arc)
            {
                arc=Guide("GrenadeArc",.085f);
                arc.endWidth=.13f;
                ring=Guide("GrenadeContact",.095f);
                ring.loop=true;
                ring.positionCount=RingSteps;
            }
            preview=view;
            return true;
        }

        internal void CancelPreview()
        {
            preview=null;
            if(arc) arc.enabled=false;
            if(ring) ring.enabled=false;
        }

        void OnDisable() => CancelPreview();

        bool LaunchPose(CameraRig view,out Vector3 start,out Vector3 velocity)
        {
            var dir=view.CombatView().direction;
            var origin=view.player.transform.position+Vector3.up*view.player.EyeHeight;
            start=origin+dir*.5f;
            velocity=dir*(Nearby?6f:12f)+Vector3.up*3f;
            return !Physics.CheckSphere(origin,.09f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                && !Physics.SphereCast(origin,.09f,dir,out _,.52f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        void LateUpdate()
        {
            if(!preview) { if(arc && arc.enabled) CancelPreview(); return; }
            if(!Previewing) { CancelPreview(); return; }
            if(!LaunchPose(preview,out var start,out var velocity))
            {
                arc.enabled=ring.enabled=false;
                return;
            }
            arc.enabled=ring.enabled=true;
            arc.positionCount=Segments+1;
            arc.SetPosition(0,start);
            var end=start;
            var normal=Vector3.up;
            bool contact=false;
            var gravity=Physics.gravity;
            for(int i=1;i<=Segments;i++)
            {
                float t=i*Fuse/Segments;
                // Match the Rigidbody's semi-implicit gravity steps until first contact.
                var next=start+velocity*t+gravity*(.5f*t*(t+Time.fixedDeltaTime));
                var step=next-end;
                float length=step.magnitude;
                if(length>.0001f && Physics.SphereCast(end,.08f,step/length,out var hit,length,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                {
                    normal=hit.normal;
                    end=hit.point+normal*.035f;
                    arc.SetPosition(i,end);
                    arc.positionCount=i+1;
                    contact=true;
                    break;
                }
                end=next;
                arc.SetPosition(i,end);
            }
            var color=contact ? new Color(.12f,1f,.3f) : new Color(1f,.65f,.1f);
            // Presentation styling only; retain the existing game preview points.
            arc.startColor=new Color(1f,.19f,.09f,1f);
            arc.endColor=new Color(1f,.53f,.23f,1f);
            ring.startColor=ring.endColor=color;
            var plane=Quaternion.FromToRotation(Vector3.up,normal);
            for(int i=0;i<RingSteps;i++)
            {
                float angle=i*(2f*Mathf.PI/RingSteps);
                ring.SetPosition(i,end+plane*new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*.28f);
            }
        }

        public bool TryThrow(CameraRig view)
        {
            if(!Ready(view) || !LaunchPose(view,out var start,out var velocity)) return false;
            CancelPreview();
            InFlightKind = selected;
            Dress(projectile.transform,InFlightKind);
            projectile.transform.position = start;
            projectile.gameObject.SetActive(true);
            projectile.velocity = velocity;
            projectile.angularVelocity = Vector3.right * 7f;
            detonates = Time.time + Fuse;
            Count--;
            thrown = true;
            return true;
        }

        void Update()
        {
            if (!thrown || Time.time < detonates || projectile == null) return;
            thrown = false;
            var pos = projectile.position;
            projectile.gameObject.SetActive(false);
            if (weapons != null) weapons.DetonateThrowable(pos, InFlightKind);
        }

        Mesh shape;
        Material finish;

        static Mesh CreateShell()
        {
            // Revolve a ribbed casing with a narrow collar. Only built on initialization.
            const int sides = 24;
            float[] widths = { 0, 34, 47, 50, 46, 51, 52, 47, 52, 51, 46, 50, 45, 34, 22, 22, 28, 28, 0 };
            float[] heights = { -68, -68, -54, -41, -38, -35, -15, -12, -9, 11, 14, 17, 30, 42, 46, 56, 57, 69, 69 };
            var points = new Vector3[sides * widths.Length];
            var faces = new int[sides * (widths.Length - 1) * 6];
            int n = 0;
            for (int i = 0; i < widths.Length; i++)
                for (int j = 0; j < sides; j++)
                {
                    float angle = j * 2f * Mathf.PI / sides;
                    int a = i * sides + j, b = i * sides + (j + 1) % sides;
                    float radius = widths[i] * (j % 2 == 0 ? 1f : .94f);
                    points[a] = new Vector3(Mathf.Cos(angle) * radius, heights[i], Mathf.Sin(angle) * radius) * .001f;
                    if (i == 0) continue;
                    faces[n++] = a - sides; faces[n++] = a; faces[n++] = b;
                    faces[n++] = a - sides; faces[n++] = b; faces[n++] = b - sides;
                }
            var mesh = new Mesh { name = "Ribbed casing", vertices = points, triangles = faces };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        void OnDestroy()
        {
            if(guideMaterial) Destroy(guideMaterial);
            if (projectile != null) Destroy(projectile.gameObject);
            if (shape != null) Destroy(shape);
            if (finish != null) Destroy(finish);
        }
    }
}
