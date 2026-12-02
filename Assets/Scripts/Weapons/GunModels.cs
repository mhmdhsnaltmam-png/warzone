using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// زر تصحيح اتجاه نموذج السلاح (يُحفظ في الجهاز).
    public class GunFlip : MonoBehaviour
    {
        public string key; public Transform pivot; public int bits;
        public void Apply()
        {
            if (pivot == null) return;
            var q = Quaternion.identity;
            if ((bits & 1) != 0) q = q * Quaternion.Euler(0, 180f, 0);
            if ((bits & 2) != 0) q = q * Quaternion.Euler(0, 0, 180f);
            pivot.localRotation = q;
        }
        public void Toggle(int bit) { bits ^= bit; PlayerPrefs.SetInt("gf_" + key, bits); Apply(); }
    }

    /// يحمّل نماذج الأسلحة الحقيقية (FBX من Resources/Guns) ويوجّهها تلقائياً:
    /// الماسورة نحو +Z، والأعلى نحو +Y، ويضبط الحجم على أبعاد السلاح.
    public static class GunModels
    {
        static readonly Color[] Palette =
        {
            new Color(.16f, .16f, .17f), new Color(.38f, .27f, .16f), new Color(.07f, .07f, .07f),
            new Color(.5f, .5f, .52f), new Color(.2f, .2f, .22f)
        };

        static Vector3 Axis(int i) { return i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward; }

        public static GameObject Build(WeaponStats s, out Transform muzzle)
        {
            muzzle = null;
            if (string.IsNullOrEmpty(s.model)) return null;
            var root = new GameObject(s.nameEn).transform;
            var pivot = new GameObject("Pivot").transform; pivot.SetParent(root, false);
            GameObject inst = null; bool real = false;
            if (GlbLoader.Available(s.model)) { inst = GlbLoader.Clone(s.model, pivot); real = inst != null; }
            if (inst == null)
            {
                var prefab = Resources.Load<GameObject>("Guns/" + s.model);
                if (prefab == null) { Object.Destroy(root.gameObject); return null; }
                inst = Object.Instantiate(prefab, pivot, false);
                inst.name = "Mesh";
                inst.transform.localPosition = Vector3.zero;
                inst.transform.localRotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;
            }
            foreach (var c in inst.GetComponentsInChildren<Collider>()) Object.Destroy(c);

            // نقاط المجسم داخل فضاء الجذر
            var pts = new List<Vector3>();
            Matrix4x4 w2l = inst.transform.worldToLocalMatrix;
            foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh;
                if (m == null || !m.isReadable) continue;
                Matrix4x4 mat = w2l * mf.transform.localToWorldMatrix;
                var vs = m.vertices;
                int step = Mathf.Max(1, vs.Length / 4000);
                for (int i = 0; i < vs.Length; i += step) pts.Add(mat.MultiplyPoint3x4(vs[i]));
            }
            if (pts.Count < 8) { Object.Destroy(root.gameObject); return null; }

            Vector3 mn = pts[0], mx = pts[0], sum = Vector3.zero;
            foreach (var p in pts) { mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); sum += p; }
            Vector3 ext = mx - mn, cen = sum / pts.Count, off = cen - (mn + mx) * .5f;
            int lng = 0, sht = 0;
            for (int i = 1; i < 3; i++) { if (ext[i] > ext[lng]) lng = i; if (ext[i] < ext[sht]) sht = i; }
            if (lng == sht) sht = (lng + 1) % 3;
            int up = 3 - lng - sht;
            Vector3 fwd = Axis(lng) * (off[lng] > 0f ? -1f : 1f);
            Vector3 upv = Axis(up) * (off[up] >= 0f ? 1f : -1f);
            Quaternion q = Quaternion.Inverse(Quaternion.LookRotation(fwd, upv));

            Vector3 mn2 = q * pts[0], mx2 = mn2;
            foreach (var p in pts) { Vector3 r = q * p; mn2 = Vector3.Min(mn2, r); mx2 = Vector3.Max(mx2, r); }
            Vector3 size2 = mx2 - mn2;
            if (size2.z < 1e-4f) { Object.Destroy(root.gameObject); return null; }

            float length = s.stockLen + s.bodyLen + s.barrelLen;
            float scale = length / size2.z;
            inst.transform.localRotation = q;
            inst.transform.localScale = Vector3.one * scale;
            inst.transform.localPosition = -scale * (mn2 + mx2) * .5f;
            pivot.localPosition = new Vector3(0, .045f - scale * size2.y * .5f, (s.bodyLen + s.barrelLen - s.stockLen) * .5f);

            foreach (var r in inst.GetComponentsInChildren<MeshRenderer>())
            {
                var mf = r.GetComponent<MeshFilter>();
                int n = mf != null && mf.sharedMesh != null ? Mathf.Max(1, mf.sharedMesh.subMeshCount) : 1;
                if (!real)
                {
                    var ms = new Material[n];
                    for (int i = 0; i < n; i++) ms[i] = Gfx.Mat(Palette[i % Palette.Length], .5f, .6f);
                    r.sharedMaterials = ms;
                }
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            var mz = new GameObject("Muzzle").transform; mz.SetParent(root, false);
            mz.localPosition = new Vector3(0, .01f, s.bodyLen + s.barrelLen + .02f);
            muzzle = mz;

            var gf = root.gameObject.AddComponent<GunFlip>();
            gf.key = s.model; gf.pivot = pivot; gf.bits = PlayerPrefs.GetInt("gf_" + s.model, 0); gf.Apply();
            return root.gameObject;
        }
    }
}
