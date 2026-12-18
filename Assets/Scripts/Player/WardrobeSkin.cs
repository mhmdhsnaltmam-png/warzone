using System.IO;
using UnityEngine;

namespace WarZone
{
    // Packed player meshes use two normalized influences per vertex.
    public sealed class WardrobeSkin : MonoBehaviour
    {
        static readonly HumanBodyBones[] Slots = {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.Head,
            HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
            HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot
        };

        Mesh mesh;
        Material material;

        internal static bool Dress(GameObject model, Animator animator, string path)
        {
            var data = Resources.Load<TextAsset>(path);
            var texture = Resources.Load<Texture2D>(path + "Color");
            if (!data || !texture || !animator || !animator.isHuman) return false;
            var bones = new Transform[Slots.Length + 30];
            var bind = new Matrix4x4[bones.Length];
            // Match the same scaled, foot-aligned space used by the prefab before animator playback.
            Transform parent = model.transform.parent;
            if (!parent) return false;
            for (int i = 0; i < Slots.Length; i++)
            {
                bones[i] = animator.GetBoneTransform(Slots[i]);
                if (i == 2 && !bones[i]) bones[i] = bones[1];
                if (!bones[i]) return false;
                bind[i] = bones[i].worldToLocalMatrix * parent.localToWorldMatrix;
            }
            for (int i=0; i<30; i++)
                bones[Slots.Length+i] = animator.GetBoneTransform((HumanBodyBones)((int)HumanBodyBones.LeftThumbProximal+i));
            var built = ReadMesh(data.bytes, bind, parent, bones);
            if (!built) return false;
            var owner = model.AddComponent<WardrobeSkin>();
            owner.mesh = built;
            owner.material = Gfx.NewMat(Color.white, .24f);
            if (!owner.material) return false;
            owner.material.mainTexture = texture;
            foreach (var old in model.GetComponentsInChildren<Renderer>(true))
            {
                old.forceRenderingOff = true;
                old.enabled = false;
            }
            var body = new GameObject("WardrobeBody");
            body.layer = model.layer;
            body.transform.SetParent(model.transform, false);
            var skin = body.AddComponent<SkinnedMeshRenderer>();
            skin.bones = bones;
            skin.rootBone = bones[0];
            skin.sharedMesh = built;
            skin.sharedMaterial = owner.material;
            skin.quality = SkinQuality.Bone2;
            skin.updateWhenOffscreen = true;
            built.UploadMeshData(true);
            return true;
        }

        static void FitSleeves(Vector3[] points, BoneWeight[] weights, Matrix4x4[] bind, Transform parent, Transform[] bones)
        {
            // Estimate each sleeve centre near its own joint, excluding torso and accessories.
            var anchors=new Vector3[6];
            for(int slot=0;slot<6;slot++)
            {
                int part=slot%3;
                float x=(slot<3?-1f:1f)*(part==0?.20f:part==1?.50f:.72f);
                Vector3 sum=Vector3.zero;
                int n=0;
                for(int j=0;j<points.Length;j++)
                {
                    var w=weights[j];
                    if(w.boneIndex0!=slot+4 && w.boneIndex1!=slot+4) continue;
                    var p=points[j];
                    if(Mathf.Abs(p.x-x)>.065f || Mathf.Abs(p.y-1.413f)>.115f || Mathf.Abs(p.z)>.12f) continue;
                    sum+=p; n++;
                }
                anchors[slot]=n>=6 ? new Vector3(x,sum.y/n,sum.z/n) : new Vector3(x,1.413f,0);
            }
            // Packed sleeves are horizontal. Fit each segment to the donor skeleton
            // in model space, keeping the elbow and wrist seams continuous.
            for (int i=4;i<=9;i++)
            {
                int part=(i-4)%3;
                int start=part==2 ? i-1 : i;
                Vector3 pivot=parent.InverseTransformPoint(bones[i].position);
                Vector3 axis=parent.InverseTransformVector(bones[start+1].position-bones[start].position);
                if(axis.sqrMagnitude<.0001f) continue;
                Vector3 anchor=anchors[i-4];
                float length=part==2 ? 1 : Vector3.Distance(anchor,anchors[i-3]);
                Quaternion rotation=Quaternion.FromToRotation(part==2 ? anchors[i-4]-anchors[i-5] : anchors[i-3]-anchor,axis);
                float stretch=part==2 ? 1f : axis.magnitude/length;
                bind[i]=bind[i]*Matrix4x4.TRS(pivot,rotation,new Vector3(stretch,1,1))
                    *Matrix4x4.Translate(-anchor);
            }
        }

        // Transform the donor joints back into the packed glove's rest space.
        // Leave seams, sleeves and vertices outside the finger envelope on their original bones.
        static void BindGlove(Vector3[] points, BoneWeight[] weights, Matrix4x4[] bind,
            Transform[] bones, int hand, int first)
        {
            var anchors = new Vector3[15];
            Matrix4x4 fromWorld = bones[hand].localToWorldMatrix * bind[hand];
            Matrix4x4 toMesh = fromWorld.inverse;
            for (int j=0; j<15; j++)
            {
                var joint = bones[first+j];
                if (!joint) joint = bones[first+j] = bones[hand];
                bind[first+j] = joint.worldToLocalMatrix * fromWorld;
                anchors[j] = toMesh.MultiplyPoint3x4(joint.position);
            }
            for (int i=0; i<points.Length; i++)
            {
                var w=weights[i];
                float influence=(w.boneIndex0==hand?w.weight0:0f)+(w.boneIndex1==hand?w.weight1:0f);
                if (influence < .98f) continue;
                float best = .022f*.022f;
                int nearest = -1;
                for (int j=0; j<15; j++)
                {
                    if (bones[first+j]==bones[hand]) continue;
                    float d=(anchors[j]-points[i]).sqrMagnitude;
                    if (d<best) { best=d; nearest=j; }
                }
                if (nearest<0) continue;
                float amount=Mathf.SmoothStep(1f,0f,Mathf.InverseLerp(.009f,.022f,Mathf.Sqrt(best)));
                weights[i] = new BoneWeight { boneIndex0=first+nearest, weight0=amount,
                    boneIndex1=hand, weight1=1f-amount };
            }
        }

        static Mesh ReadMesh(byte[] data, Matrix4x4[] bind, Transform parent, Transform[] bones)
        {
            if (data.Length < 8) return null;
            using (var input = new BinaryReader(new MemoryStream(data, false)))
            {
                int count = input.ReadInt32(), length = input.ReadInt32();
                if (count <= 0 || count >= 65535 || length <= 0 || length % 3 != 0 ||
                    data.Length != 8L + count * 23L + length * 2L) return null;
                var points = new Vector3[count];
                var uv = new Vector2[count];
                var weights = new BoneWeight[count];
                for (int i = 0; i < count; ++i)
                {
                    points[i] = new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());
                    uv[i] = new Vector2(input.ReadSingle(), input.ReadSingle());
                    int a = input.ReadByte(), b = input.ReadByte();
                    if (a >= Slots.Length || b >= Slots.Length) return null;
                    float t = input.ReadByte() / 255f;
                    weights[i] = new BoneWeight { boneIndex0 = a, boneIndex1 = b, weight0 = 1f-t, weight1 = t };
                }
                FitSleeves(points, weights, bind, parent, bones);
                BindGlove(points,weights,bind,bones,6,Slots.Length);
                BindGlove(points,weights,bind,bones,9,Slots.Length+15);
                var indices = new int[length];
                for (int i = 0; i < length; ++i)
                    if ((indices[i] = input.ReadUInt16()) >= count) return null;
                var mesh = new Mesh { name = "WardrobeSkin", vertices = points, uv = uv, triangles = indices,
                    bindposes = bind, boneWeights = weights };
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        void OnDestroy()
        {
            if (mesh) Destroy(mesh);
            if (material) Destroy(material);
        }
    }
}
