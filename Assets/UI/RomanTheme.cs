using UnityEngine;

namespace AncientWarfare.UI
{
    // Shared "carved stone, bronze and laurel" ornament kit for the menu screens. IMGUI has no
    // stylesheet, so everything here is procedural: two small cached textures (a leaf and a
    // raised disc) plus rect helpers. Callers keep their own layout and interactive rects; this
    // only decorates rects they already own, so input behaviour never changes.
    public static class RomanTheme
    {
        public static readonly Color Gold = new Color(0.88f, 0.72f, 0.44f);
        public static readonly Color GoldDim = new Color(0.60f, 0.48f, 0.29f);
        public static readonly Color Bronze = new Color(0.42f, 0.31f, 0.17f);
        public static readonly Color BronzeDark = new Color(0.20f, 0.14f, 0.08f);
        public static readonly Color Cream = new Color(0.96f, 0.93f, 0.87f);
        public static readonly Color Wine = new Color(0.38f, 0.12f, 0.105f);
        public static readonly Color Stone = new Color(0.105f, 0.098f, 0.092f, 0.985f);
        public static readonly Color StoneRow = new Color(0.150f, 0.138f, 0.125f, 1f);
        public static readonly Color StoneRowAlt = new Color(0.128f, 0.119f, 0.110f, 1f);

        private static Texture2D _leaf;
        private static Texture2D _disc;
        private static Texture2D _ring;

        // Leaf silhouette, shaded lighter along the midrib. Drawn rotated by Laurel().
        private static Texture2D Leaf
        {
            get
            {
                if (_leaf != null) return _leaf;
                const int w = 20, h = 9;
                var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w * 2f - 1f;
                    float v = (y + 0.5f) / h * 2f - 1f;
                    float half = Mathf.Sqrt(Mathf.Max(0f, 1f - u * u)) * 0.92f;
                    float a = Mathf.Clamp01((half - Mathf.Abs(v)) * 6f);
                    float shade = 0.72f + 0.28f * Mathf.Clamp01(1f - Mathf.Abs(v));
                    t.SetPixel(x, y, new Color(shade, shade, shade, a));
                }
                t.Apply();
                return _leaf = t;
            }
        }

        // Raised disc with a rim and a lighter boss; used for studs and medallions.
        private static Texture2D Disc
        {
            get
            {
                if (_disc != null) return _disc;
                const int n = 64;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f;
                    float v = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Clamp01((1f - r) * 24f);
                    float ring = Mathf.SmoothStep(0.70f, 0.78f, r) * (1f - Mathf.SmoothStep(0.90f, 0.98f, r));
                    float shade = 0.55f + 0.35f * ring + 0.15f * Mathf.Clamp01(1f - r * 1.6f);
                    t.SetPixel(x, y, new Color(shade, shade, shade, a));
                }
                t.Apply();
                return _disc = t;
            }
        }

        public static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        // Thin circular outline (no fill) used for the modern monogram mark.
        private static Texture2D RingTexture
        {
            get
            {
                if (_ring != null) return _ring;
                const int n = 96;
                const float band = 0.11f;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f;
                    float v = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float outer = Mathf.Clamp01((1f - r) * 30f);
                    float inner = Mathf.Clamp01((r - (1f - band)) * 30f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, outer * inner));
                }
                t.Apply();
                return _ring = t;
            }
        }

        public static void Ring(Rect rect, Color tint)
        {
            Color previous = GUI.color;
            GUI.color = tint;
            GUI.DrawTexture(rect, RingTexture);
            GUI.color = previous;
        }

        public static void Frame(Rect rect, float thickness)
        {
            Color previous = GUI.color;
            GUI.color = Gold;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.y, thickness, rect.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        // Laconic Roman stone panel: matte obsidian-stone fill, clean outer gold hairline,
        // and subtle engraved inner line (no cluttered dots or heavy brackets).
        public static void Panel(Rect rect, Color fill)
        {
            Fill(rect, fill);
            Frame(rect, 1.5f);
            Color prev = GUI.color;
            GUI.color = new Color(Gold.r, Gold.g, Gold.b, 0.30f);
            var inner = new Rect(rect.x + 6f, rect.y + 6f, rect.width - 12f, rect.height - 12f);
            GUI.DrawTexture(new Rect(inner.x, inner.y, inner.width, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(inner.x, inner.yMax - 1f, inner.width, 1f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(inner.x, inner.y, 1f, inner.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(inner.xMax - 1f, inner.y, 1f, inner.height), Texture2D.whiteTexture);
            GUI.color = prev;
        }

        // Clean Roman engraved L-brackets in each corner (replaces floating corner dots).
        public static void CornerBrackets(Rect rect, float len = 16f, float thick = 2f, float inset = 8f)
        {
            Color previous = GUI.color;
            GUI.color = Gold;
            float x0 = rect.x + inset, y0 = rect.y + inset;
            float x1 = rect.xMax - inset, y1 = rect.yMax - inset;
            // Top-left
            GUI.DrawTexture(new Rect(x0, y0, len, thick), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x0, y0, thick, len), Texture2D.whiteTexture);
            // Top-right
            GUI.DrawTexture(new Rect(x1 - len, y0, len, thick), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x1 - thick, y0, thick, len), Texture2D.whiteTexture);
            // Bottom-left
            GUI.DrawTexture(new Rect(x0, y1 - thick, len, thick), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x0, y1 - len, thick, len), Texture2D.whiteTexture);
            // Bottom-right
            GUI.DrawTexture(new Rect(x1 - len, y1 - thick, len, thick), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x1 - thick, y1 - len, thick, len), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        // Corner studs. They are seated fully inside the rect (inset from the frame) so a disc
        // never hangs half outside the panel and reads as a stray dot on the background.
        public static void Studs(Rect rect, float size, float inset = 9f)
        {
            Color previous = GUI.color;
            GUI.color = Gold;
            float x0 = rect.x + inset;
            float y0 = rect.y + inset;
            float x1 = rect.xMax - inset - size;
            float y1 = rect.yMax - inset - size;
            GUI.DrawTexture(new Rect(x0, y0, size, size), Disc);
            GUI.DrawTexture(new Rect(x1, y0, size, size), Disc);
            GUI.DrawTexture(new Rect(x0, y1, size, size), Disc);
            GUI.DrawTexture(new Rect(x1, y1, size, size), Disc);
            GUI.color = previous;
        }

        // Bronze plate with a lit top/left edge and a shadowed bottom/right edge.
        public static void Plate(Rect rect, Color fill)
        {
            Fill(rect, fill);
            Color previous = GUI.color;
            GUI.color = new Color(1f, 0.92f, 0.75f, 0.30f);
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x, rect.y, 2f, rect.height), Texture2D.whiteTexture);
            GUI.color = new Color(0f, 0f, 0f, 0.38f);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - 2f, rect.width, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.xMax - 2f, rect.y, 2f, rect.height), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        public static void Medallion(Rect rect, Color tint)
        {
            Color previous = GUI.color;
            GUI.color = tint;
            GUI.DrawTexture(rect, Disc);
            GUI.color = previous;
        }

        // A laurel branch: leaves stepping up an arc, alternating sides. `flip` mirrors it so two
        // calls can frame a title or a medallion.
        public static void Laurel(Rect rect, bool flip, float alpha = 1f, int leaves = 7)
        {
            Matrix4x4 matrix = GUI.matrix;
            Color previous = GUI.color;
            try
            {
                float size = Mathf.Min(rect.width, rect.height);
                for (int i = 0; i < leaves; i++)
                {
                    float t = leaves > 1 ? i / (float)(leaves - 1) : 0f;
                    float side = flip ? -1f : 1f;
                    float cx = rect.x + rect.width * (0.5f + side * Mathf.Lerp(0.10f, 0.42f, t));
                    float cy = rect.y + rect.height * (1f - t);
                    float length = Mathf.Lerp(0.62f, 0.36f, t) * size;
                    var leaf = new Rect(cx - length * 0.5f, cy - length * 0.22f, length, length * 0.44f);
                    GUI.color = new Color(Gold.r, Gold.g, Gold.b, alpha * Mathf.Lerp(0.95f, 0.72f, t));
                    GUIUtility.RotateAroundPivot(side * Mathf.Lerp(55f, 20f, t), leaf.center);
                    GUI.DrawTexture(leaf, Leaf);
                    GUI.matrix = matrix;
                }
            }
            finally
            {
                GUI.matrix = matrix;
                GUI.color = previous;
            }
        }

        // Divider rule with a diamond in the middle.
        public static void Rule(Rect rect)
        {
            Color previous = GUI.color;
            Matrix4x4 matrix = GUI.matrix;
            try
            {
                float midY = rect.y + rect.height * 0.5f;
                float d = rect.height * 0.5f;
                GUI.color = GoldDim;
                GUI.DrawTexture(new Rect(rect.x, midY - 0.5f, rect.width * 0.5f - d - 8f, 1f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(rect.x + rect.width * 0.5f + d + 8f, midY - 0.5f,
                    rect.width * 0.5f - d - 8f, 1f), Texture2D.whiteTexture);
                GUI.color = Gold;
                var diamond = new Rect(rect.center.x - d, midY - d, d * 2f, d * 2f);
                GUIUtility.RotateAroundPivot(45f, diamond.center);
                GUI.DrawTexture(diamond, Texture2D.whiteTexture);
            }
            finally
            {
                GUI.matrix = matrix;
                GUI.color = previous;
            }
        }
    }
}
