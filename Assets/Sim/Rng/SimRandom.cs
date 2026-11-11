namespace AncientWarfare.Sim
{
    // Deterministic seeded PRNG (SplitMix64). The sim owns one stream; fixed call order
    // gives reproducible battles. NextFloat uses the top 24 bits -> [0, 1).
    public struct SimRandom
    {
        private ulong _s;

        public SimRandom(ulong seed)
        {
            _s = seed == 0 ? 0x9E3779B97F4A7C15UL : seed;
        }

        public ulong NextULong()
        {
            ulong z = (_s += 0x9E3779B97F4A7C15UL);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public float NextFloat() => (NextULong() >> 40) * (1.0f / 16777216.0f);

        public float Range(float min, float max) => min + (max - min) * NextFloat();

        public int NextInt(int maxExclusive) =>
            maxExclusive <= 0 ? 0 : (int)(NextULong() % (ulong)maxExclusive);
    }
}