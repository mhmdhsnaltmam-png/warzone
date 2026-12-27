using UnityEngine;

namespace WarZone
{
    internal enum ImpactKind : byte { Hard = 1, Soil, Water, Actor }

    // Cosmetic trailer on the existing first-pellet tracer. Zero also means a legacy packet.
    // No actor identity, damage, collision or hit decisions are inferred on receipt.
    internal static class ImpactCue
    {
        internal static byte Show(RaycastHit hit, bool actor)
        {
            ImpactKind kind = actor ? ImpactKind.Actor : ImpactKind.Hard;
            if (!actor && IslandTerrainStreamer.IsTerrain(hit.collider))
            {
                Vector3 p = hit.point;
                if (p.y < River.Level && River.Distance(p.x,p.z) < 12f) kind = ImpactKind.Water;
                else if (p.y < 42f && !ForestField.HardSurface(p.x,p.z)) kind = ImpactKind.Soil;
            }
            Fx.Contact(hit.point,hit.normal,kind);
            return Encode(kind,hit.normal);
        }

        internal static byte Encode(ImpactKind kind, Vector3 n)
        {
            float x = Mathf.Abs(n.x), y = Mathf.Abs(n.y), z = Mathf.Abs(n.z);
            int axis = y >= x && y >= z ? (n.y >= 0 ? 0 : 1) :
                x >= z ? (n.x >= 0 ? 2 : 3) : (n.z >= 0 ? 4 : 5);
            return (byte)(((int)kind << 3) | axis);
        }

        internal static bool Valid(byte code)
        {
            int kind = code >> 3;
            return kind >= (int)ImpactKind.Hard && kind <= (int)ImpactKind.Actor && (code & 7) < 6;
        }

        internal static void Replay(Vector3 point, byte code)
        {
            if (!Valid(code)) return;
            int axis = code & 7;
            Vector3 normal = axis < 2 ? Vector3.up : axis < 4 ? Vector3.right : Vector3.forward;
            Fx.Contact(point,(axis & 1) == 0 ? normal : -normal,(ImpactKind)(code >> 3));
        }
    }
}
