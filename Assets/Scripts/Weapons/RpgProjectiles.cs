using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    // An independent pool per shooter or remote view. Only the shooter owns impacts.
    internal sealed class RpgProjectiles
    {
        const float Speed = 60f;
        internal const float Radius = .045f;
        const int Mask = ~(1 << 2);
        readonly System.Action<Vector3, WeaponStats> impact;
        readonly Mesh shell;
        readonly Flight[] flights;
        int count;

        struct Flight
        {
            internal Transform tip;
            internal TrailRenderer trail;
            internal Vector3 direction;
            internal float remaining;
            internal WeaponStats payload;
        }

        internal RpgProjectiles(int shooters, System.Action<Vector3, WeaponStats> onImpact)
        {
            impact = onImpact;
            // Max upgraded range 148.8 m, one launch per 1.25 s. Allow an extra slot.
            flights = new Flight[3 * shooters];
            shell = CreateShell();
            for (int i = 0; i < flights.Length; i++) flights[i] = CreateFlight(shell);
        }

        static Flight CreateFlight(Mesh mesh)
        {
            var go = new GameObject("RPG");
            go.SetActive(false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var surface = go.AddComponent<MeshRenderer>();
            surface.sharedMaterial = Gfx.Mat(new Color(.26f, .29f, .18f), .38f, .55f);
            surface.shadowCastingMode = ShadowCastingMode.Off;
            var tail = new GameObject("Exhaust");
            tail.transform.SetParent(go.transform, false);
            tail.transform.localPosition = Vector3.back * .43f;
            var trail = tail.AddComponent<TrailRenderer>();
            trail.sharedMaterial = Fx.Mat;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.time = .13f;
            trail.minVertexDistance = .25f;
            trail.startWidth = .105f;
            trail.endWidth = .36f;
            trail.startColor = new Color(1f, .72f, .32f, .95f);
            trail.endColor = new Color(.63f, .62f, .59f, 0f);
            return new Flight { tip = go.transform, trail = trail };
        }

        internal bool TryLaunch(Vector3 origin, Vector3 target, WeaponStats payload = null)
        {
            Vector3 path = target - origin;
            float length = path.magnitude;
            if (count >= flights.Length || !(length > .0001f && length < 200f)) return false;
            if (impact != null && (payload == null || !(payload.range > 0f))) return false;
            ref Flight f = ref flights[count++];
            f.direction = path / length;
            // The crosshair only establishes aim. A moving target may leave the path.
            f.remaining = impact != null ? payload.range : length;
            f.payload = payload;
            f.tip.SetPositionAndRotation(origin, Quaternion.LookRotation(f.direction));
            f.tip.gameObject.SetActive(true);
            f.trail.Clear();
            return true;
        }

        internal void Tick(float dt)
        {
            if (dt <= 0f) return;
            for (int i = count - 1; i >= 0 && i < count; i--)
            {
                ref Flight f = ref flights[i];
                float step = Mathf.Min(f.remaining, Speed * dt);
                bool hit = Physics.SphereCast(f.tip.position, Radius, f.direction, out var contact,
                    step, Mask, QueryTriggerInteraction.Ignore);
                if (!hit)
                {
                    f.tip.position += f.direction * step;
                    f.remaining -= step;
                    if (f.remaining > 0f) continue;
                }
                var payload = f.payload;
                // Return first: the blast may disable the shooter or reset the round.
                Retire(i);
                if (hit && impact != null) impact(contact.point + contact.normal * .2f, payload);
            }
        }

        void Retire(int index)
        {
            Flight used = flights[index];
            if (used.tip) used.tip.gameObject.SetActive(false);
            used.payload = null;
            flights[index] = flights[--count];
            flights[count] = used;
        }

        internal void Clear()
        {
            while (count > 0) Retire(count - 1);
        }

        internal void Release()
        {
            count = 0;
            foreach (var f in flights) if (f.tip) Object.Destroy(f.tip.gameObject);
            if (shell) Object.Destroy(shell);
        }

        // Revolve the game's original projectile silhouette once, with the tip at +Z.
        static Mesh CreateShell()
        {
            const int sides = 12;
            float[] z = { -.43f, -.43f, -.39f, -.37f, -.24f, -.22f, -.16f, -.115f, -.025f, 0f };
            float[] r = { 0, .026f, .026f, .017f, .017f, .03f, .046f, .046f, .012f, 0 };
            var vertices = new Vector3[z.Length * sides];
            var triangles = new int[(z.Length - 2) * sides * 6];
            int k = 0;
            for (int ring = 0; ring < z.Length; ring++)
            for (int j = 0; j < sides; j++)
            {
                float angle = 2f * Mathf.PI * j / sides;
                int a = ring * sides + j, b = ring * sides + (j + 1) % sides;
                vertices[a] = new Vector3(Mathf.Cos(angle) * r[ring], Mathf.Sin(angle) * r[ring], z[ring]);
                if (ring == 0) continue;
                if (ring > 1)
                {
                    triangles[k++] = a - sides; triangles[k++] = b - sides; triangles[k++] = b;
                }
                if (ring < z.Length - 1)
                {
                    triangles[k++] = a - sides; triangles[k++] = b; triangles[k++] = a;
                }
            }
            var mesh = new Mesh { name = "RPG shell", vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
