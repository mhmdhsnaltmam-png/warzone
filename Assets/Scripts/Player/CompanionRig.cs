using System.IO;
using UnityEngine;

namespace WarZone
{
    // Shared rest mesh and material. Each actor owns only its bones and spatial voice.
    internal sealed class CompanionRig
    {
        internal readonly Mesh mesh;
        internal readonly Material material;
        internal readonly AudioClip call;
        readonly Vector3[] pivots;
        static readonly CompanionRig[] cache = new CompanionRig[4];
        internal static string Name(byte id) => id == 1 ? "Lion" : id == 2 ? "Tiger" : "Falcon";

        internal static CompanionRig Get(byte id)
        {
            if (id < 1 || id > 3) return null;
            if (cache[id] != null && cache[id].mesh && cache[id].material) return cache[id];
            string path = "Companions/" + Name(id);
            var data = Resources.Load<TextAsset>(path);
            var coat = Resources.Load<Texture2D>(path + "Coat");
            if (!data || !coat) return null;
            var rig = new CompanionRig(data.bytes, coat, Resources.Load<AudioClip>(id == 2 ? "Companions/LionCall" : path + "Call"), id == 3);
            if (!rig.mesh || !rig.material) return null;
            cache[id] = rig;
            return rig;
        }

        static Vector3 ReadPoint(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        CompanionRig(byte[] bytes, Texture2D coat, AudioClip clip, bool bird)
        {
            if (bytes.Length < 12) return;
            call = clip;
            using (var r = new BinaryReader(new MemoryStream(bytes, false)))
            {
                int count = r.ReadInt32(), length = r.ReadInt32(), joints = r.ReadInt32();
                if (count < 3 || count > 65534 || length <= 0 || length % 3 != 0 || joints != (bird ? 5 : 15)
                    || bytes.Length != 12L + joints * 12 + count * 35L + length * 2L) return;
                pivots = new Vector3[joints];
                var bind = new Matrix4x4[joints];
                for (int i = 0; i < joints; i++)
                {
                    pivots[i] = ReadPoint(r);
                    bind[i] = Matrix4x4.Translate(-pivots[i]);
                }
                var points = new Vector3[count];
                var normals = new Vector3[count];
                var uv = new Vector2[count];
                var weights = new BoneWeight[count];
                for (int i = 0; i < count; i++)
                {
                    points[i] = ReadPoint(r);
                    normals[i] = ReadPoint(r);
                    uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    int a = r.ReadByte(), b = r.ReadByte();
                    if (a >= joints || b >= joints) return;
                    float w = r.ReadByte() / 255f;
                    weights[i] = new BoneWeight { boneIndex0 = a, boneIndex1 = b, weight0 = w, weight1 = 1f - w };
                }
                var indices = new int[length];
                for (int i = 0; i < length; i++)
                    if ((indices[i] = r.ReadUInt16()) >= count) return;
                material = Gfx.NewMat(Color.white, .32f);
                if (!material) return;
                material.mainTexture = coat;
                mesh = new Mesh { name = "Companion", vertices = points, normals = normals, uv = uv,
                    triangles = indices, bindposes = bind, boneWeights = weights };
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
            }
        }

        internal void Bind(SkinnedMeshRenderer skin, Transform[] bones)
        {
            for (int i = 0; i < bones.Length; i++)
            {
                int parent = i > 3 && (i - 3) % 3 != 0 && pivots.Length == 15 ? i - 1 : 0;
                bones[i].SetParent(i == 0 ? skin.transform : bones[parent], false);
                bones[i].localPosition = i < pivots.Length ? pivots[i] - pivots[parent] : Vector3.zero;
                bones[i].localRotation = Quaternion.identity;
            }
            skin.sharedMesh = null;
            if (pivots.Length == bones.Length) skin.bones = bones;
            else skin.bones = new[] { bones[0], bones[1], bones[2], bones[3], bones[4] };
            skin.rootBone = bones[0];
            skin.sharedMaterial = material;
            skin.quality = SkinQuality.Bone2;
            skin.sharedMesh = mesh;
            skin.localBounds = new Bounds(Vector3.up * .45f, new Vector3(2f, 2f, 2.6f));
        }
    }
}
