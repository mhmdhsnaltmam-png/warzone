using UnityEngine;

namespace WarZone
{
    // One reusable projectile per actor. Its fuse survives switching weapons.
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
            Count = 2;
            thrown = false;
            if (projectile != null) projectile.gameObject.SetActive(false);
        }

        public bool TryThrow(CameraRig view)
        {
            if (thrown || Count <= 0 || projectile == null || weapons == null ||
                !weapons.isActiveAndEnabled || weapons.Reloading || weapons.Striking || Time.timeScale <= 0f ||
                view == null || view.cam == null || view.player == null || !view.isActiveAndEnabled)
                return false;
            var dir = view.CombatView().direction;
            var origin = view.player.transform.position + Vector3.up * view.player.EyeHeight;
            if (Physics.CheckSphere(origin, .09f, ~(1 << 2), QueryTriggerInteraction.Ignore) ||
                Physics.SphereCast(origin, .09f, dir, out _, .52f, ~(1 << 2),
                    QueryTriggerInteraction.Ignore)) return false;
            InFlightKind = selected;
            Dress(projectile.transform,InFlightKind);
            projectile.transform.position = origin + dir * .5f;
            projectile.gameObject.SetActive(true);
            projectile.velocity = dir * 12f + Vector3.up * 3f;
            projectile.angularVelocity = Vector3.right * 7f;
            detonates = Time.time + 2.5f;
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
            if (projectile != null) Destroy(projectile.gameObject);
            if (shape != null) Destroy(shape);
            if (finish != null) Destroy(finish);
        }
    }
}
