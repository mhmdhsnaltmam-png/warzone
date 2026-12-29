using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    // Only per-instance replacements belong here. Imported maps stay with the prefab.
    internal sealed class CharacterMaterials : MonoBehaviour
    {
        readonly List<Material> owned = new List<Material>(4);

        internal void Track(Material material) => owned.Add(material);

        void OnDestroy()
        {
            for (int i = owned.Count-1; i >= 0; i--) Gfx.ReleasePrivate(owned[i]);
            owned.Clear();
        }
    }
}
