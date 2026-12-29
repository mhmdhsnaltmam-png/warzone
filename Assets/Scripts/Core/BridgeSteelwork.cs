using UnityEngine;

namespace WarZone
{
    internal sealed class BridgeSteelwork : MonoBehaviour
    {
        Mesh mesh;

        internal void Build(Mesh cube, Material metal, float length)
        {
            if (!cube || !cube.isReadable || !metal) return;
            int spans = Mathf.CeilToInt((length - 4f) / 4f);
            var parts = new CombineInstance[2 * (spans + 2)];
            int i = 0;
            for (int side = -1; side <= 1; side += 2)
            {
                parts[i++] = Part(cube, new Vector3(side * 6.1f,-.39f,0), new Vector3(.36f,.24f,length));
                for (int j = 0; j <= spans; j++)
                {
                    float z = (length - 4f) * (j / (float)spans - .5f);
                    parts[i++] = Part(cube, new Vector3(side * 6.3f,.37f,z), new Vector3(.43f,1.42f,.16f));
                }
            }
            mesh = new Mesh { name = "Bridge trim" };
            mesh.CombineMeshes(parts, true, true);
            mesh.UploadMeshData(true);
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            gameObject.AddComponent<MeshRenderer>().sharedMaterial = metal;
        }

        static CombineInstance Part(Mesh block, Vector3 centre, Vector3 size) =>
            new CombineInstance { mesh = block, transform = Matrix4x4.TRS(centre, Quaternion.identity, size) };

        void OnDestroy() { if (mesh) Destroy(mesh); }
    }
}
