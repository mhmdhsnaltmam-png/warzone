namespace WarZone
{
    // Reusable 55-value subtractive sequence. Match seeded System.Random in Unity 2022
    // including its unchecked initial subtraction, so trunk locations stay reproducible.
    internal sealed class TreeScatterSequence
    {
        const int Count = 55;
        readonly int[] state = new int[Count];
        int cursor, offset;

        static int Difference(int a, int b)
        {
            int d = unchecked(a - b);
            return d < 0 ? d + int.MaxValue : d;
        }

        internal void Reset(int seed)
        {
            int magnitude = seed == int.MinValue ? int.MaxValue : System.Math.Abs(seed);
            int previous = 161803398 - magnitude;
            state[Count - 1] = previous;
            int term = 1;
            for (int i = 1; i < Count; i++)
            {
                state[(i * 21) % Count - 1] = term;
                int next = Difference(previous, term);
                previous = term;
                term = next;
            }
            for (int round = 0; round < 4; round++)
                for (int i = 0; i < Count; i++)
                    state[i] = Difference(state[i], state[(i + 31) % Count]);
            cursor = 0;
            offset = 21;
        }

        internal int Next()
        {
            int value = Difference(state[cursor], state[offset]);
            if (value == int.MaxValue) value--;
            state[cursor] = value;
            if (++cursor == Count) cursor = 0;
            if (++offset == Count) offset = 0;
            return value;
        }

        internal double NextDouble() => Next() * (1.0 / int.MaxValue);
    }
}
