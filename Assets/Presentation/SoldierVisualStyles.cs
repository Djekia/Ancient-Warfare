using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Presentation
{
    // Static helper that procedurally builds the faction/class soldier atlas (no external assets)
    // and resolves a per-instance UV window + reduced team tint for the instanced soldier shader.
    //
    // Layout is a fixed grid: one cell per (factionId, UnitClass). Column = faction index,
    // row = class index. The atlas is transparent-border-padded so bilinear sampling with
    // CLAMP wrapping never bleeds across cells.
    public static class SoldierVisualStyles
    {
        // Texture-space padding inside each cell (in texels) so filtered UVs stay in-cell.
        private const int CellPad = 9;

        private static Texture2D _atlas;
        private static bool _atlasAttempted;

        // Faction order also defines the atlas column order. Unknown ids fall back to column 0.
        // Keep this count in sync with ArmyPresets.AllFactions(); the atlas is one column per faction.
        private const int FactionCount = 8;
        private static readonly string[] FactionIds =
            { "rome", "carthage", "gauls", "greeks", "epirote", "seleucid", "parthia", "egypt" };

        // Base tunic cloth per faction (approx. the assignment's hex targets), plus a secondary
        // colour used for trim / shield / saddle details.
        private struct FactionPalette
        {
            public Color Tunic;
            public Color Detail;
            public FactionPalette(Color tunic, Color detail) { Tunic = tunic; Detail = detail; }
        }

        private static readonly FactionPalette[] FactionPalettes =
        {
            new FactionPalette(new Color(0.639f, 0.169f, 0.169f), new Color(0.42f, 0.11f, 0.11f)), // Rome  ~#A32B2B
            new FactionPalette(new Color(0.420f, 0.247f, 0.627f), new Color(0.28f, 0.15f, 0.44f)), // Carthage ~#6B3FA0
            new FactionPalette(new Color(0.353f, 0.420f, 0.227f), new Color(0.45f, 0.34f, 0.18f)), // Gaul  ~#5A6B3A
            new FactionPalette(new Color(0.847f, 0.824f, 0.761f), new Color(0.20f, 0.40f, 0.66f)), // Greece ~#D8D2C2 + blue trim
            new FactionPalette(new Color(0.286f, 0.553f, 0.780f), new Color(0.90f, 0.76f, 0.32f)), // Epirus ~#498EC7 + gold trim
            new FactionPalette(new Color(0.42f, 0.12f, 0.30f), new Color(0.92f, 0.74f, 0.30f)), // Seleucid ~#6B1F4D + gold trim
            new FactionPalette(new Color(0.24f, 0.28f, 0.56f), new Color(0.86f, 0.68f, 0.30f)), // Parthia ~#3D478F + gold trim
            new FactionPalette(new Color(0.84f, 0.82f, 0.74f), new Color(0.14f, 0.52f, 0.50f)), // Egypt ~#D6D1BC + teal trim
        };

        // 0 = Infantry, 1 = Cavalry, 2 = Archer (must match UnitClass enum order).
        private const int ClassRows = 3;

        // Team tint strength: how far the atlas cloth is pulled toward the team colour.
        public const float TeamTintStrength = 0.45f;

        public static Texture2D Atlas
        {
            get
            {
                if (!_atlasAttempted)
                {
                    _atlasAttempted = true;
                    _atlas = BuildAtlas();
                }
                return _atlas;
            }
        }

        // Resolve the atlas window (uv offset = .xy, uv scale = .zw) for a faction and class.
        // Falls back to the first faction column when the faction cannot be matched.
        public static Vector4 UvST(string factionId, UnitClass unitClass)
        {
            int col = FactionColumn(factionId);
            int row = ClassRow(unitClass);
            float cellW = 1f / FactionIds.Length;
            float cellH = 1f / ClassRows;
            float insetX = CellPad / (float)AtlasWidth;
            float insetY = CellPad / (float)AtlasHeight;
            return new Vector4(
                col * cellW + insetX,
                row * cellH + insetY,
                cellW - insetX * 2f,
                cellH - insetY * 2f);
        }

        private static int FactionColumn(string factionId)
        {
            if (string.IsNullOrEmpty(factionId)) return 0;
            for (int i = 0; i < FactionIds.Length; i++)
                if (FactionIds[i] == factionId) return i;
            return 0; // unknown faction: neutral-to-first column, still differentiated by class
        }

        private static int ClassRow(UnitClass unitClass)
        {
            switch (unitClass)
            {
                case UnitClass.Cavalry: return 1;
                case UnitClass.Archer: return 2;
                default: return 0; // Infantry / unknown
            }
        }

        // ---- atlas sizes (kept as constants so UV math and painting agree) -------------------

        private const int CellSize = 128;
        public const int AtlasWidth = CellSize * FactionCount;
        public const int AtlasHeight = CellSize * ClassRows;

        private static Texture2D BuildAtlas()
        {
            try
            {
                var tex = new Texture2D(AtlasWidth, AtlasHeight, TextureFormat.RGBA32, false);
                var px = new Color[AtlasWidth * AtlasHeight];
                for (int i = 0; i < px.Length; i++) px[i] = Color.clear;

                for (int col = 0; col < FactionIds.Length; col++)
                    for (int row = 0; row < ClassRows; row++)
                        PaintCell(px, col, row, FactionPalettes[col], (UnitClass)row);

                tex.SetPixels(px);
                tex.filterMode = FilterMode.Bilinear;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.Apply(false, false);
                return tex;
            }
            catch (System.Exception)
            {
                // Atlas creation is cosmetic: never let it break rendering. Callers see null and
                // SoldierRenderer keeps the flat-colour fallback.
                return null;
            }
        }

        private static void PaintCell(Color[] px, int col, int row, FactionPalette pal, UnitClass unitClass)
        {
            int ox = col * CellSize;
            int oy = row * CellSize;
            int lo = 2;
            int hi = CellSize - 2;

            // Deterministic per-cell hash so the "cloth noise" is stable across runs.
            int seed = (col * 73856093) ^ (row * 19349663) ^ 0x5bd1e995;
            var rng = new System.Random(seed);

            // Base cloth slab with a fine woven crosshatch so it reads as fabric, not flat paint.
            for (int y = lo; y < hi; y++)
                for (int x = lo; x < hi; x++)
                {
                        Color c = Cloth(pal.Tunic, rng);
                        float weave = (((x / 3) + (y / 3)) % 2 == 0) ? 1.0f : 0.93f;
                        float thread = ((x % 3 == 0) || (y % 3 == 0)) ? 0.96f : 1.0f;
                        float k = weave * thread;
                        px[(oy + y) * AtlasWidth + (ox + x)] =
                            new Color(c.r * k, c.g * k, c.b * k, 1f);
                    }

            switch (unitClass)
            {
                case UnitClass.Cavalry:
                    // Darker overall, a scale-armour chest and a horizontal saddle band.
                    DarkenRect(px, ox, oy, lo, hi, 0.26f);
                    PaintScales(px, ox, oy, lo, hi, CellSize / 2 - 18, 30, pal.Detail);
                    PaintHorizontalBand(px, ox, oy, lo, hi, CellSize / 2 + 14, 12, pal.Detail);
                    PaintHorizontalBand(px, ox, oy, lo, hi, hi - 10, 6, pal.Detail);
                    break;

                case UnitClass.Archer:
                    // Diagonal leather weave, a shoulder quiver strap and a faction trim hem.
                    PaintDiagonalStripes(px, ox, oy, lo, hi, pal.Detail, 10f, 0.34f);
                    PaintDiagonalBand(px, ox, oy, lo, hi, pal.Detail, 14);
                    PaintHorizontalBand(px, ox, oy, lo, hi, hi - 12, 7, pal.Detail);
                    break;

                default: // Infantry: segmented armour chest + central shield boss + trim hem.
                    PaintScales(px, ox, oy, lo, hi, CellSize / 2 - 22, 34, pal.Detail);
                    PaintDisc(px, ox, oy, CellSize / 2, CellSize / 2, 22, pal.Detail);
                    PaintDisc(px, ox, oy, CellSize / 2, CellSize / 2, 12, Cloth(pal.Tunic, rng));
                    PaintDisc(px, ox, oy, CellSize / 2, CellSize / 2, 5, pal.Detail);
                    PaintHorizontalBand(px, ox, oy, lo, hi, hi - 12, 7, pal.Detail);
                    break;
            }
        }

        // Rows of overlapping metallic scales (lorica-style) across a horizontal chest band.
        private static void PaintScales(Color[] px, int ox, int oy, int lo, int hi,
            int startY, int height, Color color)
        {
            int y0 = Mathf.Clamp(startY, lo, hi);
            int y1 = Mathf.Clamp(startY + height, lo, hi);
            int scaleW = 12, scaleH = 8;
            for (int y = y0; y < y1; y++)
                for (int x = lo; x < hi; x++)
                {
                    int rowIdx = (y - y0) / scaleH;
                    int shift = (rowIdx % 2) * (scaleW / 2);
                    int sx = (x + shift) % scaleW;
                    int sy = (y - y0) % scaleH;
                    // Rounded scale bottom edge + a bright rivet dot near the top.
                    float edge = (sx - scaleW / 2f) / (scaleW / 2f);
                    bool inScale = sy < scaleH - 2 || Mathf.Abs(edge) < 0.6f;
                    if (!inScale) continue;
                    float shade = 0.82f + 0.18f * (1f - sy / (float)scaleH);
                    var c = new Color(color.r * shade, color.g * shade, color.b * shade, 1f);
                    if (sy == 2 && sx == scaleW / 2) c = Color.Lerp(c, Color.white, 0.35f);
                    px[(oy + y) * AtlasWidth + (ox + x)] = c;
                }
        }

        // A single thick diagonal strap (quiver / baldric) across the cell.
        private static void PaintDiagonalBand(Color[] px, int ox, int oy, int lo, int hi,
            Color color, int width)
        {
            for (int y = lo; y < hi; y++)
                for (int x = lo; x < hi; x++)
                {
                    int d = Mathf.Abs((x - lo) - (y - lo) - (hi - lo) / 3);
                    if (d > width / 2) continue;
                    float k = 1f - 0.25f * (d / (width / 2f));
                    px[(oy + y) * AtlasWidth + (ox + x)] =
                        new Color(color.r * k, color.g * k, color.b * k, 1f);
                }
        }

        // Cloth sample: base tunic with a little per-texel value noise clamped to the cell edge.
        private static Color Cloth(Color baseColor, System.Random rng)
        {
            float n = (float)rng.NextDouble() - 0.5f;
            float k = 1f + n * 0.14f;
            return new Color(
                Mathf.Clamp01(baseColor.r * k),
                Mathf.Clamp01(baseColor.g * k),
                Mathf.Clamp01(baseColor.b * k),
                1f);
        }

        private static void DarkenRect(Color[] px, int ox, int oy, int lo, int hi, float amount)
        {
            float k = 1f - Mathf.Clamp01(amount);
            for (int y = lo; y < hi; y++)
                for (int x = lo; x < hi; x++)
                {
                    int idx = (oy + y) * AtlasWidth + (ox + x);
                    Color c = px[idx];
                    px[idx] = new Color(c.r * k, c.g * k, c.b * k, 1f);
                }
        }

        private static void PaintHorizontalBand(Color[] px, int ox, int oy, int lo, int hi,
            int startY, int height, Color color)
        {
            int y0 = Mathf.Clamp(startY, lo, hi);
            int y1 = Mathf.Clamp(startY + height, lo, hi);
            for (int y = y0; y < y1; y++)
                for (int x = lo; x < hi; x++)
                    px[(oy + y) * AtlasWidth + (ox + x)] = color;
        }

        private static void PaintDiagonalStripes(Color[] px, int ox, int oy, int lo, int hi,
            Color color, float period, float strength)
        {
            for (int y = lo; y < hi; y++)
                for (int x = lo; x < hi; x++)
                {
                    float v = Mathf.Repeat((x + y) / period, 1f);
                    if (v >= 0.5f) continue;
                    int idx = (oy + y) * AtlasWidth + (ox + x);
                    px[idx] = Color.Lerp(px[idx], color, strength);
                }
        }

        private static void PaintDisc(Color[] px, int ox, int oy, int cx, int cy, int radius, Color color)
        {
            int r2 = radius * radius;
            int x0 = Mathf.Max(2, cx - radius);
            int x1 = Mathf.Min(CellSize - 3, cx + radius);
            int y0 = Mathf.Max(2, cy - radius);
            int y1 = Mathf.Min(CellSize - 3, cy + radius);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int dx = x - cx, dy = y - cy;
                    if (dx * dx + dy * dy > r2) continue;
                    px[(oy + y) * AtlasWidth + (ox + x)] = color;
                }
        }
    }
}
