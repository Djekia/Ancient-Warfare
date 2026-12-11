using UnityEngine;

namespace AncientWarfare.Sim
{
    // Pure slot-offset generators. Offset convention: x = right, y = forward (anchor local
    // space). All layouts center on the anchor in X. Ported from formation_layout.gd.
    public static class FormationLayout
    {
        public const float LooseFactor = 1.8f;
        public const float PhalanxFactor = 0.8f;
        public const float TestudoFactor = 0.7f;
        public const int TestudoFiles = 6;

        public static Vector2[] Line(int count, int files, float spacing)
        {
            if (files <= 0) files = 1;
            if (count <= 0) return System.Array.Empty<Vector2>();
            int ranks = Mathf.CeilToInt(count / (float)files);
            float width = (files - 1) * spacing;
            float depth = (ranks - 1) * spacing;
            var offsets = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                int file = i % files;
                int rank = i / files;
                float x = file * spacing - width * 0.5f;
                float y = -rank * spacing + depth * 0.5f;
                offsets[i] = new Vector2(x, y);
            }
            return offsets;
        }

        public static Vector2[] Column(int count, float spacing) => Line(count, 2, spacing);

        public static Vector2[] Square(int count, float spacing)
        {
            if (count <= 0) return System.Array.Empty<Vector2>();
            int files = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(count)));
            return Line(count, files, spacing);
        }

        public static Vector2[] Wedge(int count, float spacing)
        {
            if (count <= 0) return System.Array.Empty<Vector2>();
            var rows = new System.Collections.Generic.List<int>();
            int remaining = count;
            int r = 0;
            while (remaining > 0)
            {
                int size = Mathf.Min(r + 1, remaining);
                rows.Add(size);
                remaining -= size;
                r++;
            }
            float depth = (rows.Count - 1) * spacing;
            var offsets = new Vector2[count];
            int idx = 0;
            for (int row = 0; row < rows.Count; row++)
            {
                int size = rows[row];
                float width = (size - 1) * spacing;
                float y = depth * 0.5f - row * spacing;
                for (int c = 0; c < size; c++)
                {
                    float x = c * spacing - width * 0.5f;
                    offsets[idx++] = new Vector2(x, y);
                }
            }
            return offsets;
        }

        public static Vector2[] Loose(int count, int files, float spacing) =>
            Line(count, files, spacing * LooseFactor);

        // Long frontage with deep ranks in tight dressing: a quarter of the unit up front.
        public static Vector2[] Phalanx(int count, float spacing)
        {
            if (count <= 0) return System.Array.Empty<Vector2>();
            int files = Mathf.Clamp(Mathf.CeilToInt(count / 4f), 1, count);
            return Line(count, files, spacing * PhalanxFactor);
        }

        // Compact square-ish block fixed at six files in very tight dressing.
        public static Vector2[] Testudo(int count, float spacing)
        {
            if (count <= 0) return System.Array.Empty<Vector2>();
            int files = Mathf.Clamp(TestudoFiles, 1, count);
            return Line(count, files, spacing * TestudoFactor);
        }

        // File count a layout actually deploys for `count` members. Line/Loose honour the
        // requested width; fixed-width shapes derive their own (Wedge's widest triangular row).
        // Used by panel readouts so "files x ranks" matches the real geometry.
        public static int EffectiveFiles(Layout layout, int count, int files)
        {
            if (count <= 0) return Mathf.Max(1, files);
            switch (layout)
            {
                case Layout.Column: return Mathf.Min(2, count);
                case Layout.Square: return Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(count)));
                case Layout.Phalanx: return Mathf.Clamp(Mathf.CeilToInt(count / 4f), 1, count);
                case Layout.Testudo: return Mathf.Clamp(TestudoFiles, 1, count);
                case Layout.Wedge:
                {
                    // Widest row of the greedy triangle (rows of 1,2,3,... soldiers).
                    int n = (int)((Mathf.Sqrt(8f * count + 1f) - 1f) * 0.5f);
                    return Mathf.Clamp(n, 1, count);
                }
                default: return Mathf.Clamp(files, 1, count);
            }
        }
    }
}