using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    // Authored in metres in the standing character frame. Bind once, then follow the head.
    internal static class RoyalHeadcloth
    {
        static Mesh cloth;
        static Material blue, gold;

        internal static void Attach(Animator rig)
        {
            if (rig == null || !rig.isHuman) return;
            var head = rig.GetBoneTransform(HumanBodyBones.Head);
            if (head == null || head.Find("RoyalHeadcloth") != null) return;
            if (cloth == null) cloth = Build();
            if (blue == null) blue = Gfx.NewMat(new Color(.035f, .12f, .28f));
            if (gold == null) gold = Gfx.NewMat(new Color(.9f, .58f, .16f));
            var go = new GameObject("RoyalHeadcloth");
            go.layer = head.gameObject.layer;
            go.transform.SetPositionAndRotation(head.position, rig.transform.rotation);
            go.transform.SetParent(head, true);
            go.AddComponent<MeshFilter>().sharedMesh = cloth;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { blue, gold };
        }

        static Mesh Build()
        {
            var points = new List<Vector3>();
            var bands = new List<int>[] { new List<int>(), new List<int>() };
            void Panel(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int band)
            {
                for (int i = 0; i < 2; i++)
                {
                    int start = points.Count;
                    points.Add(a); points.Add(i == 0 ? b : d);
                    points.Add(c); points.Add(i == 0 ? d : b);
                    var indices = bands[band];
                    indices.Add(start); indices.Add(start+1); indices.Add(start+2);
                    indices.Add(start); indices.Add(start+2); indices.Add(start+3);
                }
            }
            Vector3 Crown(int i, int j)
            {
                float angle = i * Mathf.PI / 16f;
                float arc = j * Mathf.PI / 20f;
                float radius = Mathf.Cos(arc);
                return new Vector3(.175f * Mathf.Sin(angle) * radius,
                    .105f + .167f * Mathf.Sin(arc), .193f * Mathf.Cos(angle) * radius);
            }
            for (int i = 0; i < 32; i++)
                for (int j = 0; j < 10; j++)
                    Panel(Crown(i,j), Crown(i+1,j), Crown(i+1,j+1), Crown(i,j+1), j == 0 ? 1 : i / 2 % 2);
            Vector3 Pleat(int side, int i, int j)
            {
                float u = i / 10f, v = j / 22f;
                float a = Mathf.Lerp(.82f, Mathf.PI, u);
                float flare = Mathf.Sin(v * Mathf.PI);
                return new Vector3(side * Mathf.Sin(a) * (.175f + .091f*flare + v*.042f),
                    .105f - v*(.42f - .15f*u), .193f*Mathf.Cos(a) + v*.069f + .009f*Mathf.Sin(i*2f)*flare);
            }
            for (int side = -1; side <= 1; side += 2)
                for (int i = 0; i < 10; i++)
                    for (int j = 0; j < 22; j++)
                        Panel(Pleat(side,i,j), Pleat(side,i+1,j), Pleat(side,i+1,j+1),
                              Pleat(side,i,j+1), i == 0 || j == 21 ? 1 : j % 2);
            var mesh = new Mesh { name = "Striped headcloth" };
            mesh.SetVertices(points);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(bands[0], 0);
            mesh.SetTriangles(bands[1], 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
