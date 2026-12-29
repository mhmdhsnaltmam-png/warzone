#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone.EditorTools
{
    // Import only. Bake flexible rear edges in UV4, never change the FBX, skin weights or bind pose.
    sealed class OutfitMotionMask : AssetPostprocessor
    {
        public override uint GetVersion() => 2;

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith("Assets/WarZoneOutfits/")) return;
            string name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            if (name != "Hero6_Humanoid" && name != "Hero9_Humanoid" &&
                name != "Hero10_Humanoid" && name != "Hero14_Humanoid") return;
            var nodes = new Dictionary<string,Transform>();
            foreach (var node in root.GetComponentsInChildren<Transform>(true)) nodes[node.name] = node;
            if (!nodes.TryGetValue("Hips",out var hips) || !nodes.TryGetValue("Head",out var head) ||
                !nodes.TryGetValue("LeftUpperArm",out var left) || !nodes.TryGetValue("RightUpperArm",out var right) ||
                !nodes.TryGetValue("LeftFoot",out var ankle) || !nodes.TryGetValue("LeftToes",out var toes)) return;
            Vector3 axis = head.position-hips.position;
            float length = axis.magnitude;
            Vector3 forward = Vector3.Cross(right.position-left.position,axis).normalized;
            if (length < .0001f || forward.sqrMagnitude < .9f) return;
            if (Vector3.Dot(toes.position-ankle.position,forward) < 0) forward = -forward;

            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skin.sharedMesh;
                if (!mesh || mesh.HasVertexAttribute(VertexAttribute.TexCoord3)) continue;
                var weights = mesh.boneWeights;
                if (weights.Length != mesh.vertexCount) continue;
                var bones = skin.bones;
                var channels = new Vector2[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    if (!bones[i]) continue;
                    switch (bones[i].name)
                    {
                        case "Hips": case "Chest": case "Spine": case "UpperChest": channels[i].x=1; break;
                        case "Head": case "Neck": channels[i].y=1; break;
                    }
                }
                var vertices = mesh.vertices;
                var mask = new List<Vector2>(vertices.Length);
                for (int i = 0; i < vertices.Length; i++)
                {
                    BoneWeight w = weights[i];
                    Vector2 influence = channels[w.boneIndex0]*w.weight0 + channels[w.boneIndex1]*w.weight1 +
                        channels[w.boneIndex2]*w.weight2 + channels[w.boneIndex3]*w.weight3;
                    Vector3 local = skin.transform.TransformPoint(vertices[i])-hips.position;
                    float height = Vector3.Dot(local,axis)/(length*length);
                    float rear = Vector3.Dot(axis*height-local,forward)/length;
                    float fabric = Mathf.InverseLerp(.62f,.96f,influence.x)*Mathf.InverseLerp(.20f,.47f,rear)*
                        Mathf.InverseLerp(.97f,.65f,height);
                    float hair = Mathf.InverseLerp(.62f,.96f,influence.y)*Mathf.InverseLerp(.126f,.34f,rear)*
                        Mathf.InverseLerp(1.04f,.71f,height);
                    mask.Add(new Vector2(fabric,hair));
                }
                // UV and hard-normal seams can split a single point into several vertices.
                // Use the most restrained response at each split so a seam cannot tear open.
                var seams = new Dictionary<Vector3,Vector2>(vertices.Length);
                for (int i=0; i<vertices.Length; i++)
                    seams[vertices[i]] = seams.TryGetValue(vertices[i],out var pair)
                        ? Vector2.Min(pair,mask[i]) : mask[i];
                for (int i=0; i<vertices.Length; i++) mask[i] = seams[vertices[i]];
                mesh.SetUVs(3,mask);
            }
        }
    }
}
#endif
