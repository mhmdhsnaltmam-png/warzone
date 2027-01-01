using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    /// قارئ ملفات GLB (glTF 2.0 ثنائي) بدون أي حزم خارجية: مجسمات ثابتة + لون/صورة الألوان الأساسية.
    /// يوضع الملف في Resources/Real/ باسم  name.bytes  (أعد تسمية .glb إلى .bytes).
    public static class GlbLoader
    {
        // ---------- JSON صغير ----------
        sealed class Json
        {
            readonly string s; int i;
            public Json(string text) { s = text; }
            public object Parse() { Ws(); return Val(); }
            void Ws() { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }
            object Val()
            {
                Ws();
                char c = s[i];
                if (c == '{')
                {
                    i++; var d = new Dictionary<string, object>();
                    Ws(); if (s[i] == '}') { i++; return d; }
                    while (true)
                    {
                        Ws(); string k = Str(); Ws(); i++;   // ':'
                        d[k] = Val(); Ws();
                        if (s[i] == ',') { i++; continue; }
                        i++; return d;
                    }
                }
                if (c == '[')
                {
                    i++; var l = new List<object>();
                    Ws(); if (s[i] == ']') { i++; return l; }
                    while (true)
                    {
                        l.Add(Val()); Ws();
                        if (s[i] == ',') { i++; continue; }
                        i++; return l;
                    }
                }
                if (c == '"') return Str();
                if (c == 't') { i += 4; return true; }
                if (c == 'f') { i += 5; return false; }
                if (c == 'n') { i += 4; return null; }
                int st = i;
                while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
                return double.Parse(s.Substring(st, i - st), CultureInfo.InvariantCulture);
            }
            string Str()
            {
                i++; var sb = new StringBuilder();
                while (s[i] != '"')
                {
                    if (s[i] == '\\')
                    {
                        i++; char e = s[i];
                        if (e == 'n') sb.Append('\n'); else if (e == 't') sb.Append('\t');
                        else if (e == 'u') { sb.Append((char)Convert.ToInt32(s.Substring(i + 1, 4), 16)); i += 4; }
                        else sb.Append(e);
                    }
                    else sb.Append(s[i]);
                    i++;
                }
                i++; return sb.ToString();
            }
        }

        static Dictionary<string, object> O(object o) { return o as Dictionary<string, object>; }
        static List<object> A(object o) { return o as List<object>; }
        static bool Has(Dictionary<string, object> d, string k) { return d != null && d.ContainsKey(k) && d[k] != null; }
        static int I(Dictionary<string, object> d, string k, int def = 0) { return Has(d, k) ? (int)(double)d[k] : def; }
        static float Fl(object o) { return (float)(double)o; }

        sealed class Ctx
        {
            public Dictionary<string, object> root; public byte[] bin;
            public int binStart, binLength;

            public int Offset(int relative, long length)
            {
                if (relative < 0 || length < 0 || length > binLength - relative)
                    throw new FormatException("GLB range outside binary chunk");
                return binStart + relative;
            }
            public Material[] materials;
            public Dictionary<string, Texture2D> images = new Dictionary<string, Texture2D>();
        }

        // ---------- قراءة الأكسسورات ----------
        static void View(Ctx c, int accIndex, out int offset, out int stride, out int count, out int comp, out int ctype, out bool norm)
        {
            var acc = O(A(c.root["accessors"])[accIndex]);
            var bv = O(A(c.root["bufferViews"])[I(acc, "bufferView")]);
            ctype = I(acc, "componentType"); count = I(acc, "count");
            norm = Has(acc, "normalized") && (bool)acc["normalized"];
            string type = (string)acc["type"];
            comp = type == "SCALAR" ? 1 : type == "VEC2" ? 2 : type == "VEC3" ? 3 : type == "VEC4" ? 4 : 1;
            int csize = ctype == 5126 || ctype == 5125 ? 4 : ctype == 5123 || ctype == 5122 ? 2 : 1;
            offset = I(bv, "byteOffset") + I(acc, "byteOffset");
            stride = I(bv, "byteStride");
            if (stride == 0) stride = comp * csize;
            offset = c.Offset(offset, count == 0 ? 0L : (count - 1L) * stride + comp * csize);
        }

        static float ReadComp(byte[] b, int pos, int ctype, bool norm)
        {
            switch (ctype)
            {
                case 5126: return BitConverter.ToSingle(b, pos);
                case 5123: { float v = BitConverter.ToUInt16(b, pos); return norm ? v / 65535f : v; }
                case 5121: { float v = b[pos]; return norm ? v / 255f : v; }
                case 5122: { float v = BitConverter.ToInt16(b, pos); return norm ? Mathf.Max(v / 32767f, -1f) : v; }
                case 5120: { float v = (sbyte)b[pos]; return norm ? Mathf.Max(v / 127f, -1f) : v; }
                case 5125: return BitConverter.ToUInt32(b, pos);
            }
            return 0;
        }

        static float[] ReadFloats(Ctx c, int acc, out int comp, out int count)
        {
            View(c, acc, out int off, out int stride, out count, out comp, out int ct, out bool norm);
            var r = new float[count * comp];
            int csize = ct == 5126 || ct == 5125 ? 4 : ct == 5123 || ct == 5122 ? 2 : 1;
            for (int n = 0; n < count; n++)
                for (int k = 0; k < comp; k++)
                    r[n * comp + k] = ReadComp(c.bin, off + n * stride + k * csize, ct, norm);
            return r;
        }

        static int[] ReadIndices(Ctx c, int acc)
        {
            View(c, acc, out int off, out int stride, out int count, out int comp, out int ct, out bool norm);
            var r = new int[count];
            for (int n = 0; n < count; n++) r[n] = (int)ReadComp(c.bin, off + n * stride, ct, false);
            return r;
        }

        // ---------- بناء ----------
        static Texture2D LoadTexture(Ctx c, int texIndex, bool linear = false, bool readable = false)
        {
            if (!Has(c.root,"textures") || !Has(c.root,"images")) return null;
            var textures = A(c.root["textures"]);
            if ((uint)texIndex >= (uint)textures.Count) return null;
            var tex = O(textures[texIndex]);
            if (!Has(tex, "source")) return null;
            var images = A(c.root["images"]);
            if ((uint)I(tex,"source") >= (uint)images.Count) return null;
            var img = O(images[I(tex,"source")]);
            if (!Has(img, "bufferView")) return null;
            // materials often share one image: decode it once (saves a lot of memory)
            string key = I(tex, "source") + (readable ? "R" : linear ? "L" : "");
            Texture2D cached;
            if (c.images.TryGetValue(key, out cached)) return cached;
            var bv = O(A(c.root["bufferViews"])[I(img, "bufferView")]);
            int off = I(bv, "byteOffset"), len = I(bv, "byteLength");
            off = c.Offset(off, len);
            var bytes = new byte[len]; Buffer.BlockCopy(c.bin, off, bytes, 0, len);
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
            if (!t.LoadImage(bytes, !readable)) { UnityEngine.Object.Destroy(t); return null; }
            t.anisoLevel = 8; t.filterMode = FilterMode.Trilinear;   // أوضح عند النظر بزاوية
            t.wrapMode = TextureWrapMode.Repeat;
            c.images[key] = t;
            return t;
        }

        // glTF ORM stores roughness in G and metallic in B. Unity's
        // MetallicGlossMap expects metallic in R and smoothness in A.
        static Texture2D ConvertMetallicRoughness(Texture2D orm)
        {
            if (orm == null) return null;
            // Reuse one RGBA8 buffer. The source texture may be shared by other materials.
            var pixels = orm.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 pixel = pixels[i];
                byte metallic = pixel.b;
                pixels[i] = new Color32(metallic, metallic, metallic, (byte)(255 - pixel.g));
            }
            var result = new Texture2D(orm.width, orm.height, TextureFormat.RGBA32, true, true);
            result.SetPixels32(pixels);
            result.Apply(true, true);
            return result;
        }

        static void ConfigureSurface(Ctx c, Dictionary<string,object> source, Material mat, int mask)
        {
            if (Has(source,"doubleSided") && (bool)source["doubleSided"])
                mat.SetFloat("_Cull",(float)CullMode.Off);
            string mode = Has(source,"alphaMode") ? source["alphaMode"] as string : null;
            if (mode == "MASK")
            {
                mat.SetFloat("_Cutoff",Has(source,"alphaCutoff") ? Mathf.Clamp01(Fl(source["alphaCutoff"])) : .5f);
                mat.SetOverrideTag("RenderType","TransparentCutout");
                mat.renderQueue = (int)RenderQueue.AlphaTest;
            }
            else if (mode == "BLEND")
            {
                mat.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite",0);
                mat.SetOverrideTag("RenderType","Transparent");
                mat.renderQueue = (int)RenderQueue.Transparent;
                mat.SetShaderPassEnabled("ShadowCaster",false);
            }

            // Only use red for occlusion when the asset explicitly shares its ORM image.
            if (mask >= 0 && Has(source,"occlusionTexture"))
            {
                var ao = O(source["occlusionTexture"]);
                if (I(ao,"index",-1) == mask)
                    mat.SetFloat("_OcclusionStrength",Has(ao,"strength") ? Mathf.Clamp01(Fl(ao["strength"])) : 1f);
            }
            if (!Has(source,"emissiveFactor")) return;
            var rgb = A(source["emissiveFactor"]);
            if (rgb == null || rgb.Count < 3) return;
            Color color = new Color(Fl(rgb[0]),Fl(rgb[1]),Fl(rgb[2]));
            if (color.maxColorComponent <= 0) return;
            var ext = Has(source,"extensions") ? O(source["extensions"]) : null;
            if (Has(ext,"KHR_materials_emissive_strength"))
            {
                var khr = O(ext["KHR_materials_emissive_strength"]);
                if (Has(khr,"emissiveStrength")) color *= Mathf.Max(0,Fl(khr["emissiveStrength"]));
            }
            if (Has(source,"emissiveTexture"))
            {
                var glow = LoadTexture(c,I(O(source["emissiveTexture"]),"index",-1));
                if (!glow) return;
                mat.SetTexture("_EmissionMap",glow);
            }
            color.a = 1;
            mat.SetColor("_EmissionColor",color.gamma);
        }

        static Material MakeMaterial(Ctx c, int index)
        {
            Color col = Color.white;
            Texture2D baseColor = null, normal = null, orm = null;
            float metallic = 1f, roughness = 1f, normalScale = 1f;
            int maskIndex = -1;
            Dictionary<string,object> m = null;
            if (index >= 0 && Has(c.root, "materials"))
            {
                m = O(A(c.root["materials"])[index]);
                var pbr = Has(m, "pbrMetallicRoughness") ? O(m["pbrMetallicRoughness"]) : null;
                if (pbr != null)
                {
                    if (Has(pbr, "baseColorFactor"))
                    {
                        var f = A(pbr["baseColorFactor"]);
                        col = new Color(Fl(f[0]), Fl(f[1]), Fl(f[2]), f.Count > 3 ? Fl(f[3]) : 1f);
                    }
                    if (Has(pbr, "metallicFactor")) metallic = Fl(pbr["metallicFactor"]);
                    if (Has(pbr, "roughnessFactor")) roughness = Fl(pbr["roughnessFactor"]);
                    if (Has(pbr, "baseColorTexture"))
                        baseColor = LoadTexture(c, I(O(pbr["baseColorTexture"]), "index"));
                    if (Has(pbr, "metallicRoughnessTexture"))
                        maskIndex = I(O(pbr["metallicRoughnessTexture"]), "index",-1);
                }
                if (Has(m, "normalTexture"))
                {
                    var map = O(m["normalTexture"]);
                    normal = LoadTexture(c, I(map, "index",-1), true);
                    if (Has(map,"scale")) normalScale = Fl(map["scale"]);
                }
            }

            if (!Has(m,"alphaMode") || (string)m["alphaMode"] == "OPAQUE") col.a = 1;
            col = col.gamma;
            var mat = Gfx.NewMat(col, 1f - Mathf.Clamp01(roughness), Mathf.Clamp01(metallic));
            if (mat == null) return null;
            if (baseColor != null) mat.mainTexture = baseColor;
            bool raw = mat.HasProperty("_RawGLTF");
            if (raw)
            {
                mat.SetFloat("_RawGLTF",1f);
                ConfigureSurface(c,m,mat,maskIndex);
            }

            if (normal != null && mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", normal);
                if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", normalScale);
                mat.EnableKeyword("_NORMALMAP");
            }

            if (maskIndex >= 0 && mat.HasProperty("_MetallicGlossMap"))
                orm = LoadTexture(c, maskIndex, true, !raw);
            if (orm != null)
            {
                // The shared shader can sample glTF G/B directly, without duplicating the texture.
                Texture2D metallicGloss = raw ? orm : ConvertMetallicRoughness(orm);
                if (metallicGloss != null)
                {
                    mat.SetTexture("_MetallicGlossMap", metallicGloss);
                    mat.EnableKeyword("_METALLICGLOSSMAP");
                }
            }
            return mat;
        }

        static Mesh BuildPrimitive(Ctx c, Dictionary<string, object> prim)
        {
            if (I(prim, "mode", 4) != 4) return null;
            var at = O(prim["attributes"]);
            if (!Has(at, "POSITION")) return null;
            var pos = ReadFloats(c, I(at, "POSITION"), out int pc, out int vcount);
            var verts = new Vector3[vcount];
            for (int n = 0; n < vcount; n++) verts[n] = new Vector3(-pos[n * 3], pos[n * 3 + 1], pos[n * 3 + 2]);
            Vector3[] nrm = null;
            if (Has(at, "NORMAL"))
            {
                var nf = ReadFloats(c, I(at, "NORMAL"), out int nc, out int ncount);
                nrm = new Vector3[ncount];
                for (int n = 0; n < ncount; n++) nrm[n] = new Vector3(-nf[n * 3], nf[n * 3 + 1], nf[n * 3 + 2]);
            }
            Vector2[] uv = null;
            if (Has(at, "TEXCOORD_0"))
            {
                var uf = ReadFloats(c, I(at, "TEXCOORD_0"), out int uc, out int ucount);
                uv = new Vector2[ucount];
                for (int n = 0; n < ucount; n++) uv[n] = new Vector2(uf[n * 2], 1f - uf[n * 2 + 1]);
            }
            int[] idx;
            if (Has(prim, "indices")) idx = ReadIndices(c, I(prim, "indices"));
            else { idx = new int[vcount]; for (int n = 0; n < vcount; n++) idx[n] = n; }
            for (int n = 0; n + 2 < idx.Length; n += 3) { int t = idx[n + 1]; idx[n + 1] = idx[n + 2]; idx[n + 2] = t; }   // قلب الاتجاه

            var mesh = new Mesh();
            if (vcount > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts;
            if (uv != null && uv.Length == vcount) mesh.uv = uv;
            mesh.triangles = idx;
            if (nrm != null && nrm.Length == vcount) mesh.normals = nrm; else mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static void SetTangents(Ctx c, Dictionary<string,object> attributes, Mesh mesh)
        {
            if (Has(attributes,"TANGENT"))
            {
                var tf = ReadFloats(c,I(attributes,"TANGENT"),out int channels,out int count);
                if (channels == 4 && count == mesh.vertexCount)
                {
                    var tangents = new Vector4[count];
                    // Both X and texture V were reflected. Together they preserve handedness.
                    for (int i=0; i<count; i++)
                        tangents[i] = new Vector4(-tf[4*i],tf[4*i+1],tf[4*i+2],tf[4*i+3]);
                    mesh.tangents = tangents;
                    return;
                }
            }
            mesh.RecalculateTangents();
        }

        static void BuildNode(Ctx c, int nodeIndex, Transform parent, List<MeshFilter> meshCache)
        {
            var node = O(A(c.root["nodes"])[nodeIndex]);
            var go = new GameObject(Has(node, "name") ? (string)node["name"] : "node" + nodeIndex);
            go.transform.SetParent(parent, false);

            if (Has(node, "matrix"))
            {
                var m = A(node["matrix"]); var mm = new Matrix4x4();
                for (int k = 0; k < 16; k++) mm[k % 4, k / 4] = Fl(m[k]);
                // تحويل يمين → يسار: S*M*S مع S = diag(-1,1,1)
                var S = Matrix4x4.Scale(new Vector3(-1, 1, 1));
                mm = S * mm * S;
                go.transform.localPosition = new Vector3(mm.m03, mm.m13, mm.m23);
                var cz = new Vector3(mm.m02, mm.m12, mm.m22); var cy = new Vector3(mm.m01, mm.m11, mm.m21);
                var cx = new Vector3(mm.m00, mm.m10, mm.m20);
                go.transform.localScale = new Vector3(cx.magnitude, cy.magnitude, cz.magnitude);
                if (cz.sqrMagnitude > 1e-8f) go.transform.localRotation = Quaternion.LookRotation(cz, cy);
            }
            else
            {
                if (Has(node, "translation")) { var t = A(node["translation"]); go.transform.localPosition = new Vector3(-Fl(t[0]), Fl(t[1]), Fl(t[2])); }
                if (Has(node, "rotation")) { var r = A(node["rotation"]); go.transform.localRotation = new Quaternion(Fl(r[0]), -Fl(r[1]), -Fl(r[2]), Fl(r[3])); }
                if (Has(node, "scale")) { var sc = A(node["scale"]); go.transform.localScale = new Vector3(Fl(sc[0]), Fl(sc[1]), Fl(sc[2])); }
            }

            if (Has(node, "mesh"))
            {
                var mesh = O(A(c.root["meshes"])[I(node, "mesh")]);
                var prims = A(mesh["primitives"]);
                foreach (var po in prims)
                {
                    var prim = O(po);
                    var m = BuildPrimitive(c, prim);
                    if (m == null) continue;
                    var child = new GameObject("prim"); child.transform.SetParent(go.transform, false);
                    var filter = child.AddComponent<MeshFilter>();
                    filter.sharedMesh = m;
                    meshCache.Add(filter);
                    var mr = child.AddComponent<MeshRenderer>();
                    int mi = Has(prim, "material") ? I(prim, "material") : -1;
                    if (mi >= 0 && c.materials != null)
                    {
                        if (c.materials[mi] == null) c.materials[mi] = MakeMaterial(c, mi);
                        mr.sharedMaterial = c.materials[mi];
                        if (c.materials[mi] && c.materials[mi].IsKeywordEnabled("_NORMALMAP") &&
                            m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0))
                            SetTangents(c,O(prim["attributes"]),m);
                    }
                    else mr.sharedMaterial = Gfx.Mat(new Color(.7f, .7f, .7f));
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
            }
            if (Has(node, "children"))
                foreach (var ch in A(node["children"])) BuildNode(c, (int)(double)ch, go.transform, meshCache);
        }

        static GameObject Parse(byte[] data, string name)
        {
            if (data == null || data.Length < 20 || BitConverter.ToUInt32(data, 0) != 0x46546C67) return null;   // 'glTF'
            int pos = 12, start = -1, size = 0; string json = null;
            while (pos <= data.Length - 8)
            {
                int len = (int)BitConverter.ToUInt32(data, pos); uint type = BitConverter.ToUInt32(data, pos + 4);
                pos += 8;
                if (len < 0 || len > data.Length - pos) return null;
                if (type == 0x4E4F534A) json = Encoding.UTF8.GetString(data, pos, len);
                else if (type == 0x004E4942) { start = pos; size = len; }
                pos += len;
            }
            if (json == null || start < 0) return null;
            var root = O(new Json(json).Parse());
            // Share the input only for the duration of parsing. Templates keep no Ctx.
            var c = new Ctx { root = root, bin = data, binStart = start, binLength = size };
            if (Has(root, "materials")) c.materials = new Material[A(root["materials"]).Count];

            var holder = new GameObject(name);
            var scenes = A(root["scenes"]);
            int sceneIdx = Has(root, "scene") ? I(root, "scene") : 0;
            var meshes = new List<MeshFilter>();
            if (scenes != null && scenes.Count > 0)
                foreach (var n in A(O(scenes[sceneIdx])["nodes"])) BuildNode(c, (int)(double)n, holder.transform, meshes);
            // Only the fallback mask conversion needs CPU staging pixels.
            foreach (var texture in c.images.Values)
                if (texture && texture.isReadable) texture.Apply(false,true);
            BuildingLight.Apply(name,data.Length,meshes);
            BuildingEntrances.Apply(name,data.Length,meshes);
            DistanceMeshes.Attach(holder, data.Length, meshes);
            return holder;
        }

        static readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>();
        static Transform hidden;

        public static bool Available(string name)
        {
            if (templates.TryGetValue(name,out var cached) && cached) return true;
            return Resources.Load<TextAsset>("Real/" + name) != null;
        }

        static GameObject GetTemplate(string name)
        {
            if (!templates.TryGetValue(name, out var tpl))
            {
                var ta = Resources.Load<TextAsset>("Real/" + name);
                try { tpl = ta == null ? null : Parse(ta.bytes, name); }
                catch (Exception e) { Debug.LogError("GLB " + name + ": " + e.Message); tpl = null; }
                if (ta && name.StartsWith("wz_drop",StringComparison.Ordinal)) Resources.UnloadAsset(ta);
                if (tpl != null)
                {
                    if (hidden == null) { hidden = new GameObject("GlbTemplates").transform; hidden.position = new Vector3(0, -5000, 0); hidden.gameObject.SetActive(false); }
                    tpl.transform.SetParent(hidden, false);
                }
                templates[name] = tpl;
            }
            return tpl;
        }

        /// نسخة خام من النموذج بدون تغيير الحجم (للأسلحة).
        public static GameObject Clone(string name, Transform parent)
        {
            var tpl = GetTemplate(name);
            if (tpl == null) return null;
            var inst = UnityEngine.Object.Instantiate(tpl, parent, false);
            inst.name = "Mesh"; inst.SetActive(true);
            inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            return inst;
        }

        /// ينشئ نسخة من النموذج: أكبر بُعد أفقي (أو الطول) = targetSize، والقاعدة على الأرض.
        public static GameObject Spawn(string name, float targetSize, Transform parent, Vector3 pos, float yaw, bool collider = true, bool useHeight = false, bool meshCol = false, bool trim = false)
        {
            var tpl = GetTemplate(name);
            if (tpl == null) return null;

            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            var inst = UnityEngine.Object.Instantiate(tpl, root.transform, false);
            inst.name = "Mesh"; inst.SetActive(true);
            inst.transform.localPosition = Vector3.zero; inst.transform.localRotation = Quaternion.identity;
            inst.transform.localScale = Vector3.one;
            root.transform.position = Vector3.zero; root.transform.rotation = Quaternion.identity;

            var rs = inst.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) { UnityEngine.Object.Destroy(root); return null; }
            // Decorative GLB props (trees, distant landmarks, track pieces) do not
            // need realtime shadow maps. Keep their materials and visibility intact,
            // but remove shadow caster/receiver work when no gameplay collider is requested.
            if (collider && name == "Bld_Tower" && AdaptiveGraphics.ActiveQuality <= 1)
                foreach (var towerPart in rs)
                    if (towerPart != null) towerPart.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (!collider)
                for (int i = 0; i < rs.Length; i++)
                {
                    if (rs[i] == null) continue;
                    rs[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    rs[i].receiveShadows = false;
                }
            var keep = new System.Collections.Generic.List<Renderer>(rs);
            if (trim && rs.Length > 3)
            {
                // استبعاد الأجسام الخارجة عن الحجم (أرضية ضخمة، قبة سماء) التي تُصغِّر المبنى أو تدفنه
                for (int pass = 0; pass < 4 && keep.Count > 3; pass++)
                {
                    keep.Sort((x, y) => Mathf.Max(y.bounds.size.x, y.bounds.size.z).CompareTo(Mathf.Max(x.bounds.size.x, x.bounds.size.z)));
                    var b1 = keep[0].bounds; var b2 = keep[1].bounds;
                    float e1 = Mathf.Max(b1.size.x, b1.size.z), e2 = Mathf.Max(b2.size.x, b2.size.z) + .001f;
                    bool flat = b1.size.y < e1 * .15f;
                    if (e1 > e2 * 4f || (e1 > e2 * 2.2f && flat)) { keep[0].enabled = false; keep.RemoveAt(0); }
                    else break;
                }
            }
            Bounds b = keep[0].bounds;
            foreach (var r in keep) b.Encapsulate(r.bounds);
            float big = useHeight ? b.size.y : Mathf.Max(b.size.x, b.size.z);
            if (big < .0001f) { UnityEngine.Object.Destroy(root); return null; }
            float s = targetSize / big;
            inst.transform.localScale = Vector3.one * s;
            inst.transform.localPosition = new Vector3(-b.center.x * s, -b.min.y * s, -b.center.z * s);

            if (collider && meshCol)
            {
                // مبنى قابل للدخول: مصادم بشكل المجسم نفسه (جدران وأرضية) بدل صندوق مصمت
                foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
                {
                    var m = mf.sharedMesh; var mr = mf.GetComponent<Renderer>();
                    if (m == null || (mr != null && !mr.enabled)) continue;
                    long idx = 0; for (int k = 0; k < m.subMeshCount; k++) idx += m.GetIndexCount(k);
                    if (idx == 0) continue;
                    if (idx / 3 <= (name.StartsWith("Nb_Hangar") ? 40000 : 25000)) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = m;   // جدران وأرضية قابلة للدخول
                    else { var bc2 = mf.gameObject.AddComponent<BoxCollider>(); bc2.center = m.bounds.center; bc2.size = m.bounds.size; }   // مجسم ثقيل: صندوق (حماية الأداء)
                }
            }
            else if (collider)
            {
                var bc = root.AddComponent<BoxCollider>();
                bc.size = b.size * s; bc.center = new Vector3(0, b.size.y * s * .5f, 0);
            }
            BuildingEntrances.Attach(name, root.transform, s, collider && meshCol);
            root.transform.position = pos;
            root.transform.rotation = Quaternion.Euler(0, yaw, 0);
            return root;
        }
    }
}

