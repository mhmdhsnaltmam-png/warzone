using UnityEngine;

namespace WarZone
{
    // One visual per flight. GlbLoader caches the mesh and materials across instances.
    internal sealed class DropAircraft
    {
        static readonly string[] Names = { "FireDragon", "BlueDragon", "RedOni" };
        // GlbLoader grounds the mesh. Offset half the measured height at a 54 m span.
        static readonly float[] Centers = { 8.76f, 6.20f, 6.69f };
        internal byte Index { get; private set; }
        GameObject model;
        internal bool Visible => model && model.activeSelf;

        internal bool Select(byte index, Transform parent)
        {
            if (index >= Names.Length) return false;
            if (model && Index == index) return true;
            var next = GlbLoader.Spawn(Names[index], 54f, parent, Vector3.zero, 0f, false);
            if (!next) return false;
            var filter = next.GetComponentInChildren<MeshFilter>();
            var mesh = filter ? filter.sharedMesh : null;
            if (mesh && !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent))
                mesh.RecalculateTangents();
            Clear();
            model = next;
            model.SetActive(false);
            Index = index;
            return true;
        }

        internal void Place(Vector3 cabin)
        {
            if (!model) return;
            model.transform.SetPositionAndRotation(cabin - Vector3.up * Centers[Index], Quaternion.identity);
            if (!model.activeSelf) model.SetActive(true);
        }

        internal void Hide() { if (Visible) model.SetActive(false); }
        internal void Clear()
        {
            Hide();
            if (model) Object.Destroy(model);
            model = null;
        }
    }
}
