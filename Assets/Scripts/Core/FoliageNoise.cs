namespace WarZone
{
    // Per-plant variation only. Keep the island's authored scatter and solid trunk positions unchanged.
    internal struct FoliageNoise
    {
        uint state;
        internal FoliageNoise(int seed) { state = unchecked((uint)seed) ^ 0x9e3779b9u; }
        internal float Next()
        {
            state = unchecked(state * 1664525u + 1013904223u);
            return (state >> 8) * (1f / 16777216f);
        }
    }
}
