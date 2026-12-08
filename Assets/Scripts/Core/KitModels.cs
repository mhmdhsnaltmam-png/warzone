using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace WarZone
{
    /// يقرأ مجسمات Kenney بصيغة OBJ/MTL (كنصوص من Resources/Kit) ويبني منها Mesh بنفسه:
    /// ألوان من MTL (أو من صورة الألوان للسيارات) + تظليل بسيط لكل وجه، كلها في خامة واحدة سريعة.
    public static class KitModels
    {
        const int AtlasW = 128;
        static Texture2D atlas; static Color32[] atlasPix; static Material atlasMat;
        static readonly Dictionary<int, int> atlasIndex = new Dictionary<int, int>();
        static int atlasCount; static bool atlasDirty;
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        static Texture2D carTex; static bool carTexTried;
        static readonly Vector3 Light = new Vector3(.35f, .85f, .4f).normalized;

        static void EnsureAtlas()
        {
            if (atlas != null) return;
            atlas = new Texture2D(AtlasW, AtlasW, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            atlasPix = new Color32[AtlasW * AtlasW];
            for (int i = 0; i < atlasPix.Length; i++) atlasPix[i] = new Color32(200, 200, 200, 255);
            var sh = Shader.Find("Unlit/Texture");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            atlasMat = new Material(sh);
            atlasMat.mainTexture = atlas;
            if (atlasMat.HasProperty("_BaseMap")) atlasMat.SetTexture("_BaseMap", atlas);
        }

        static Vector2 AtlasUV(Color c, float shade)
        {
            int r = Mathf.Clamp((int)(c.r * shade * 255f), 0, 255);
            int g = Mathf.Clamp((int)(c.g * shade * 255f), 0, 255);
            int b = Mathf.Clamp((int)(c.b * shade * 255f), 0, 255);
            int key = ((r >> 2) << 12) | ((g >> 2) << 6) | (b >> 2);
            if (!atlasIndex.TryGetValue(key, out int idx))
            {
                idx = Mathf.Min(atlasCount++, AtlasW * AtlasW - 1);
                atlasIndex[key] = idx;
                atlasPix[idx] = new Color32((byte)((r >> 2) << 2 | 2), (byte)((g >> 2) << 2 | 2), (byte)((b >> 2) << 2 | 2), 255);
                atlasDirty = true;
            }
            return new Vector2((idx % AtlasW + .5f) / AtlasW, (idx / AtlasW + .5f) / AtlasW);
        }

        static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }

        static Color SampleCarTex(Vector2 uv)
        {
            if (!carTexTried)
            {
                carTexTried = true;
                carTex = Resources.Load<Texture2D>("Kit/cars_tex");
            }
            if (carTex == null) return new Color(.7f, .7f, .7f);
            try { return carTex.GetPixelBilinear(uv.x, uv.y); }
            catch { return new Color(.7f, .7f, .7f); }
        }

        static Mesh BuildMesh(string folder, string name)
        {
            string key = folder + "/" + name;
            if (meshes.TryGetValue(key, out var cached)) return cached;
            var obj = Resources.Load<TextAsset>("Kit/" + folder + "/" + name);
            if (obj == null) { meshes[key] = null; return null; }
            EnsureAtlas();

            // MTL: اسم المادة -> (لون، هل لها صورة)
            var mats = new Dictionary<string, (Color c, bool tex)>();
            var mtl = Resources.Load<TextAsset>("Kit/" + folder + "/" + name + "_mtl");
            if (mtl != null)
            {
                string cur = null; Color kd = Color.gray; bool tex = false;
                foreach (var raw in mtl.text.Split('\n'))
                {
                    var t = raw.Trim().Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);
                    if (t.Length == 0) continue;
                    if (t[0] == "newmtl")
                    {
                        if (cur != null) mats[cur] = (kd, tex);
                        cur = t.Length > 1 ? t[1] : "_"; kd = Color.gray; tex = false;
                    }
                    else if (t[0] == "Kd" && t.Length >= 4) kd = new Color(F(t[1]), F(t[2]), F(t[3]));
                    else if (t[0] == "map_Kd") tex = true;
                }
                if (cur != null) mats[cur] = (kd, tex);
            }

            var vs = new List<Vector3>(); var vts = new List<Vector2>();
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            Color curColor = Color.gray; bool curTex = false;
            foreach (var raw in obj.text.Split('\n'))
            {
                var t = raw.Trim().Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);
                if (t.Length == 0) continue;
                switch (t[0])
                {
                    case "v": vs.Add(new Vector3(-F(t[1]), F(t[2]), F(t[3]))); break;   // OBJ يمين → Unity يسار: قلب x
                    case "vt": vts.Add(new Vector2(F(t[1]), F(t[2]))); break;
                    case "usemtl":
                        if (t.Length > 1 && mats.TryGetValue(t[1], out var m)) { curColor = m.c; curTex = m.tex; }
                        else { curColor = Color.gray; curTex = false; }
                        break;
                    case "f":
                        {
                            int n = t.Length - 1;
                            var pi = new int[n]; var ti = new int[n];
                            for (int i = 0; i < n; i++)
                            {
                                var p = t[i + 1].Split('/');
                                pi[i] = int.Parse(p[0]) - 1;
                                ti[i] = p.Length > 1 && p[1].Length > 0 ? int.Parse(p[1]) - 1 : -1;
                                if (pi[i] < 0) pi[i] += vs.Count + 1;
                            }
                            for (int i = 1; i < n - 1; i++)
                            {
                                int a = pi[0], b = pi[i], c = pi[i + 1];
                                Vector3 A = vs[a], B = vs[b], C = vs[c];
                                // ترتيب معكوس (a,c,b) بسبب قلب x
                                var nrm = Vector3.Cross(C - A, B - A).normalized;
                                float shade = .5f + .5f * Mathf.Max(0f, Vector3.Dot(nrm, Light));
                                shade = Mathf.Round(shade * 10f) / 10f;
                                Color col = curColor;
                                if (curTex && ti[0] >= 0 && ti[i] >= 0 && ti[i + 1] >= 0 && ti[0] < vts.Count && ti[i] < vts.Count && ti[i + 1] < vts.Count)
                                    col = SampleCarTex((vts[ti[0]] + vts[ti[i]] + vts[ti[i + 1]]) / 3f);
                                var uv = AtlasUV(col, shade);
                                int baseIdx = verts.Count;
                                verts.Add(A); verts.Add(C); verts.Add(B);
                                uvs.Add(uv); uvs.Add(uv); uvs.Add(uv);
                                tris.Add(baseIdx); tris.Add(baseIdx + 1); tris.Add(baseIdx + 2);
                            }
                            break;
                        }
                }
            }
            if (atlasDirty) { atlas.SetPixels32(atlasPix); atlas.Apply(false); atlasDirty = false; }
            if (verts.Count == 0) { meshes[key] = null; return null; }
            var mesh = new Mesh { name = name };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            // Kit meshes are immutable after creation; release their CPU-side readable copy.
            // Rendering and the cached bounds remain available, while runtime mesh memory is reduced.
            mesh.UploadMeshData(true);
            meshes[key] = mesh;
            return mesh;
        }

        public static bool Available(string folder, string name)
        {
            return Resources.Load<TextAsset>("Kit/" + folder + "/" + name) != null;
        }

        /// يُنشئ نموذجاً: أكبر بُعد أفقي = targetSize، القاعدة على الأرض، المركز عند pos.
        public static GameObject Spawn(string folder, string name, float targetSize, Transform parent,
            Vector3 pos, float yaw, bool collider = true)
        {
            var mesh = BuildMesh(folder, name);
            if (mesh == null) return null;
            Bounds b = mesh.bounds;
            float big = Mathf.Max(b.size.x, b.size.z);
            if (big < .0001f) return null;
            float s = targetSize / big;

            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            var vis = new GameObject("Mesh");
            vis.transform.SetParent(root.transform, false);
            vis.transform.localScale = Vector3.one * s;
            vis.transform.localPosition = new Vector3(-b.center.x * s, -b.min.y * s, -b.center.z * s);
            vis.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = vis.AddComponent<MeshRenderer>();
            mr.sharedMaterial = atlasMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            if (collider)
            {
                var bc = root.AddComponent<BoxCollider>();
                bc.size = new Vector3(b.size.x * s, b.size.y * s, b.size.z * s);
                bc.center = new Vector3(0, b.size.y * s * .5f, 0);
            }
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0, yaw, 0);
            return root;
        }
    }
}
