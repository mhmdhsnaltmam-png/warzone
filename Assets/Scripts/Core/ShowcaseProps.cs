using UnityEngine;

namespace WarZone
{
    /// يُحمّل النموذج عند الاقتراب ويُعطّل عند الابتعاد لإعادة استخدامه.
    public class ProximityProp : MonoBehaviour
    {
        public string res; public float size = 2f; public bool useHeight; public float yaw;
        public float near = 70f; public bool collider = true, enterable;
        public float orbitRadius; public Vector3 orbitCenter; float ang;
        GameObject inst;

        void Start() { ang = Random.value * 6.28f; }

        // One world-owned scheduler. Never parse a template and cook its colliders on the same frame.
        internal static System.Collections.IEnumerator Stream(ProximityProp[] props, Transform observer)
        {
            var interval = new WaitForSeconds(.15f);
            yield return interval;
            for (int i = 0; i < props.Length; i++)
            {
                var prop = props[i];
                if (prop == null || (prop.res != "Bld_Garage" && prop.res != "Bld_Factory")
                    || GlbLoader.Prepared(prop.res)) continue;
                if (!GlbLoader.WarmUp(prop.res)) prop.enabled = false;
                yield return interval;
            }

            while (observer != null)
            {
                ProximityProp nearest = null;
                float best = float.MaxValue;
                Vector3 origin = observer.position;
                for (int i = 0; i < props.Length; i++)
                {
                    var prop = props[i];
                    if (prop == null || !prop.isActiveAndEnabled) continue;
                    float distance = (origin - prop.transform.position).sqrMagnitude;
                    if (prop.NeedsSpawn(distance) && distance < best)
                    {
                        nearest = prop;
                        best = distance;
                    }
                }
                if (nearest != null) nearest.LoadStep();
                yield return interval;
            }
        }

        void LoadStep()
        {
            if (!GlbLoader.Prepared(res))
            {
                if (!GlbLoader.WarmUp(res)) enabled = false;
                return;
            }
            inst = GlbLoader.Spawn(res, size, transform, transform.position,
                transform.eulerAngles.y + yaw, collider, useHeight, enterable, enterable);
            if (inst == null) enabled = false;
        }

        void Update()
        {
            if (orbitRadius <= 0f) return;
            ang += Time.deltaTime * .12f;
            var p = orbitCenter + new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * orbitRadius;
            transform.rotation = Quaternion.LookRotation(new Vector3(-Mathf.Sin(ang), 0, Mathf.Cos(ang)));
            transform.position = p;
        }

        bool NeedsSpawn(float d)
        {
            if (d < near * near)
            {
                if (inst == null) return true;
                // Reuse the parsed instance when the player returns.
                if (!inst.activeSelf)
                {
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
            return false;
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
            p.res = res; p.size = size; p.useHeight = height; p.yaw = yaw; p.near = near; p.collider = collider;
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
                p.res = "Prop_Phoenix"; p.size = 9f; p.near = 200f; p.collider = false;
                p.orbitRadius = 45f; p.orbitCenter = c;
            }
        }
    }
}
