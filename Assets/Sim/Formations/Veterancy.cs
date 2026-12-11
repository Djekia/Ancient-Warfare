using UnityEngine;

namespace AncientWarfare.Sim
{
    // Formation veterancy. Experience is earned by dealing damage and landing kills during a
    // battle; rank is a pure function of experience. Every multiplier is applied AFTER the
    // deterministic hit/block rolls, so ranking up mid-battle never changes which RNG draws
    // happen or their order.
    public static class Veterancy
    {
        public const int MaxRank = 4;

        // Experience needed for ranks 1..4.
        public static readonly float[] Thresholds = { 0f, 60f, 180f, 420f, 900f };
        public static readonly string[] RankNames = { "Recruit", "Seasoned", "Veteran", "Elite", "Legendary" };

        public static int RankFor(float experience)
        {
            int rank = 0;
            for (int i = Thresholds.Length - 1; i > 0; i--)
                if (experience >= Thresholds[i]) { rank = i; break; }
            return rank;
        }

        public static float NextThreshold(int rank)
            => rank >= MaxRank ? float.PositiveInfinity : Thresholds[rank + 1];

        // Progress toward the next rank, 0..1.
        public static float Progress(float experience, int rank)
        {
            if (rank >= MaxRank) return 1f;
            float from = Thresholds[rank];
            float to = Thresholds[rank + 1];
            return Mathf.Clamp01((experience - from) / Mathf.Max(1f, to - from));
        }

        public static float DamageMult(int rank) => 1f + 0.06f * rank;
        public static float MoraleShockMult(int rank) => 1f - 0.06f * rank;
        public static float FatigueDrainMult(int rank) => 1f - 0.05f * rank;

        // Record a landed blow into the formation's battle ledger and award experience.
        // `victimRank` rewards killing hardened enemies more than green ones.
        public static void Record(FormationData formation, float damage, bool killed, int victimRank = 0)
        {
            if (formation == null || damage <= 0f) return;
            formation.DamageDealt += damage;
            if (killed) formation.Kills++;
            formation.Experience += damage * 0.02f + (killed ? 8f + 4f * victimRank : 0f);
            formation.Rank = RankFor(formation.Experience);
        }

        // Score used for the post-battle MVP: kills weigh heavily, damage breaks ties.
        public static float Score(FormationData f) => f.Kills * 3f + f.DamageDealt * 0.05f;
    }
}
