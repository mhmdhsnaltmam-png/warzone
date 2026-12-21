using UnityEngine;

namespace WarZone
{
    // Measured on the imported body before the first-person arms are added.
    [DisallowMultipleComponent]
    public sealed class HeroFit : MonoBehaviour
    {
        public float soleY;
        public float bodyHeight;
        public float visibleHeight;
    }
}
