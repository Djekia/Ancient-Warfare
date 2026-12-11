using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Presentation
{
    // Builds a single terrain mesh from the sim heightfield, baking a warm surface palette into
    // vertex colors, and attaches a MeshCollider so input can raycast the ground. Presentation
    // only: the authoritative heightfield/blocked mask live in BattleTerrain.
    public class TerrainView : MonoBehaviour
    {
        private Mesh _mesh;
        private Mesh _horizonMesh;
        private MeshFilter _horizonFilter;
        private Material _mat;
        public MeshCollider Collider { get; private set; }

        // Shared defensive surface tone. Used when a mesh cell has no color stream at all
        // (the shader substitutes its own white sentinel) so a battlefield can never render
        // as untextured gray/transparent. Kept in sync with the shader's _FallbackColor.
        private static readonly Color FallbackSurface = new Color(0.36f, 0.42f, 0.22f, 1f); // Grass olive

        public void Build(BattleTerrain terrain, TerrainEffects effects, BattlefieldDefinition map = null, WeatherState weather = null)
        {
            if (terrain == null) return;
            if (_mat == null)
            {
                // Always end up with a usable, vertex-colour-aware material so the battlefield can
                // never render as an untextured gray/blank ground (missing-shader safety net).
                var shader = Shader.Find("AncientWarfare/TerrainVertexColor");
                if (shader == null) shader = Shader.Find("Legacy Shaders/VertexLit"); // honours COLOR
                if (shader == null) shader = Shader.Find("Legacy Shaders/Diffuse");
                if (shader == null) shader = Shader.Find("Standard");
                if (shader == null) return; // truly nothing available; leave renderer untouched
                _mat = new Material(shader);
                if (_mat.HasProperty("_Color")) _mat.SetColor("_Color", Color.white);
                if (_mat.HasProperty("_FallbackColor")) _mat.SetColor("_FallbackColor", FallbackSurface);
            }

            ApplyAtmosphere(_mat, weather);
            var mesh = BuildMesh(terrain, effects, map);
            if (map != null) RebuildHorizon(terrain, mesh, map);

            var mf = gameObject.GetComponent<MeshFilter>();
            if (mf == null) mf = gameObject.AddComponent<MeshFilter>();

            var mr = gameObject.GetComponent<MeshRenderer>();
            if (mr == null) mr = gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = true;
            mr.enabled = true;

            var collider = gameObject.GetComponent<MeshCollider>();
            if (collider == null) collider = gameObject.AddComponent<MeshCollider>();

            // Both consumers must release the old mesh before it is destroyed.
            var previous = _mesh;
            _mesh = mesh;
            mf.sharedMesh = _mesh;
            collider.sharedMesh = _mesh;
            Collider = collider;
            if (previous != null) Destroy(previous);
        }

        public static Mesh BuildMesh(BattleTerrain t, TerrainEffects fx, BattlefieldDefinition map = null)
        {
            // Extents can change independently of the terrain's cached cell metrics.
            int n = Mathf.Max(2, t.GridSize);
            float halfExtent = t.HalfExtent;
            float cell = (2f * halfExtent) / (n - 1);

            int surfaceCount = fx != null ? fx.Surfaces.Length : 0;
            bool haveHeights = t.Heights != null && t.Heights.Length >= n * n;

            int vcount = n * n;
            var verts = new Vector3[vcount];
            var colors = new Color[vcount];
            var uvs = new Vector2[vcount];
            var layers = new System.Collections.Generic.List<Vector4>(vcount);

            for (int gz = 0; gz < n; gz++)
            {
                float wz = -halfExtent + gz * cell;
                for (int gx = 0; gx < n; gx++)
                {
                    int idx = gz * n + gx;
                    float wx = -halfExtent + gx * cell;
                    float h = haveHeights ? t.Heights[idx] : 0f;
                    // Never let a NaN/inf height poison the mesh: finite bounds/normals are a hard
                    // render contract (non-finite vertices render gray/degenerate).
                    if (float.IsNaN(h) || float.IsInfinity(h)) h = 0f;
                    verts[idx] = new Vector3(wx, h, wz);
                    uvs[idx] = new Vector2((float)gx / (n - 1), (float)gz / (n - 1));
                    byte surface = 0;
                    if (fx != null && idx < surfaceCount) surface = fx.Surfaces[idx];
                    float slope = haveHeights ? SlopeAt(t, gx, gz, n, cell) : 0f;
                    colors[idx] = SurfaceColor(surface, h, wx, wz, slope) * (map != null ? map.GroundTint : Color.white);
                    var materialLayers = SurfaceLayers((BattlefieldDefinition.SurfaceType)surface);
                    if (surface == (int)BattlefieldDefinition.SurfaceType.Ford && map != null)
                        materialLayers.x = FordWaterWeight(map, new Vector2(wx, wz));
                    layers.Add(materialLayers);
                }
            }

            if (map != null) ShadeStructureFootprints(map, colors, n, cell, halfExtent);

            var tris = new int[(n - 1) * (n - 1) * 6];
            int ti = 0;
            for (int gz = 0; gz < n - 1; gz++)
            {
                for (int gx = 0; gx < n - 1; gx++)
                {
                    int a = gz * n + gx;
                    int b = a + 1;
                    int c = a + n;
                    int d = c + 1;
                    tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
                    tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
                }
            }

            var mesh = new Mesh { name = "BattleTerrain" };
            if (vcount > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.colors = colors;
            mesh.uv = uvs;
            mesh.SetUVs(1, layers);
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector4 SurfaceLayers(BattlefieldDefinition.SurfaceType surface)
        {
            switch (surface)
            {
                case BattlefieldDefinition.SurfaceType.Water: return new Vector4(1f, 0f, 0f, 0f);
                case BattlefieldDefinition.SurfaceType.Road: return new Vector4(0f, 1f, 0f, 0f);
                case BattlefieldDefinition.SurfaceType.Sand:
                case BattlefieldDefinition.SurfaceType.Ford: return new Vector4(0f, 0f, 1f, 0f);
                case BattlefieldDefinition.SurfaceType.Rock: return new Vector4(0f, 0f, 0f, 1f);
                default: return Vector4.zero;
            }
        }

        private static float FordWaterWeight(BattlefieldDefinition map, Vector2 point)
        {
            // A ford replaces Water in the movement mask. Its shallow water should
            // still connect visually across the stream, with the gravel showing through.
            foreach (var region in map.SurfaceRegions)
            {
                if (region.Surface != BattlefieldDefinition.SurfaceType.Water) continue;
                var delta = point - region.Center;
                float inside = region.Shape == BattlefieldDefinition.SurfaceRegion.RegionShape.Circle
                    ? region.Radius - delta.magnitude
                    : Mathf.Min(region.HalfExtent.x - Mathf.Abs(delta.x), region.HalfExtent.y - Mathf.Abs(delta.y));
                if (inside >= 0f) return Mathf.Lerp(0.32f, 0.72f, Mathf.Clamp01(inside * 0.55f));
            }
            return 0f;
        }

        private static void ShadeStructureFootprints(BattlefieldDefinition map, Color[] colors,
            int size, float cell, float half)
        {
            foreach (var structure in map.Structures)
            {
                if (!structure.BlocksPassability) continue;
                var center = structure.Position + new Vector2(-0.24f, 0.31f) * structure.Height;
                var radius = structure.Shape == BattlefieldDefinition.Structure.StructureShape.Rect
                    ? structure.RectHalfExtent + Vector2.one * 1.8f
                    : Vector2.one * (structure.Radius + 0.8f + 0.42f * structure.Height);
                int minX = Mathf.Max(0, Mathf.FloorToInt((center.x - radius.x + half) / cell));
                int maxX = Mathf.Min(size - 1, Mathf.CeilToInt((center.x + radius.x + half) / cell));
                int minZ = Mathf.Max(0, Mathf.FloorToInt((center.y - radius.y + half) / cell));
                int maxZ = Mathf.Min(size - 1, Mathf.CeilToInt((center.y + radius.y + half) / cell));
                for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                {
                    var delta = new Vector2(x * cell - half - center.x, z * cell - half - center.y);
                    float edge = Mathf.Clamp01(Vector2.Scale(delta,
                        new Vector2(1f / radius.x, 1f / radius.y)).magnitude);
                    int i = z * size + x;
                    Color color = colors[i];
                    color.a = Mathf.Min(color.a, Mathf.Lerp(0.62f, 1f, edge * edge));
                    colors[i] = color;
                }
            }
        }

        // A visual extension of the field removes the exposed square edge when zoomed out.
        // The shared boundary uses the exact battle vertex heights and colors. Rings stretch
        // far enough that the horizon fills the view at max zoom: the battlefield must read as
        // one continuous landscape, never as a square plate floating in empty background.
        private void RebuildHorizon(BattleTerrain terrain, Mesh field, BattlefieldDefinition map)
        {
            int size = terrain.GridSize;
            int perimeter = (size - 1) * 4;
            const int rings = 10;
            var points = new Vector3[perimeter * rings];
            var colors = new Color[points.Length];
            var layers = new Vector4[points.Length];
            var indices = new int[perimeter * (rings - 1) * 6];
            var fieldVertices = field.vertices;
            var fieldColors = field.colors;
            var fieldLayers = new System.Collections.Generic.List<Vector4>();
            field.GetUVs(1, fieldLayers);
            float seed = map.TerrainSeed % 543 * 0.31f;
            float relief = Mathf.Clamp((map.HeightAmplitude * 2.5f + 2.2f) * map.HorizonRelief, 3f, 32f);
            int ti = 0;
            int side = size - 1;
            for (int k = 0; k < perimeter; k++)
            {
                int j = k % side;
                int edge;
                switch (k / side)
                {
                    case 0: edge = j; break;
                    case 1: edge = j * size + side; break;
                    case 2: edge = side * size + side - j; break;
                    default: edge = (side - j) * size; break;
                }

                Vector3 origin = fieldVertices[edge];
                for (int ring = 0; ring < rings; ring++)
                {
                    int i = ring * perimeter + k;
                    float outward = ring / (rings - 1f);
                    float stretch = 1f + outward * 8f;
                    float x = origin.x * stretch, z = origin.z * stretch;
                    float shape = Mathf.PerlinNoise(x * 0.019f + seed, z * 0.018f - seed);
                    // Hills fade in and back out so the outermost rim settles onto a plain
                    // instead of ending in a raised wall at the view limit.
                    float rise = (shape - 0.29f) * relief * Mathf.Sin(outward * Mathf.PI);
                    float water = fieldLayers[edge].x;
                    points[i] = new Vector3(x, origin.y + rise * (1f - water), z);
                    var baseColor = SurfaceColor((int)map.BaseSurface, points[i].y, x, z, 0f) * map.GroundTint;
                    colors[i] = Color.Lerp(fieldColors[edge], baseColor, outward * (0.85f - water * 0.58f));
                    layers[i] = Vector4.Lerp(fieldLayers[edge], SurfaceLayers(map.BaseSurface), outward * (1f - water));
                    if (ring == rings - 1) continue;
                    int next = ring * perimeter + (k + 1) % perimeter;
                    indices[ti++] = i; indices[ti++] = next; indices[ti++] = i + perimeter;
                    indices[ti++] = next; indices[ti++] = next + perimeter; indices[ti++] = i + perimeter;
                }
            }

            var mesh = new Mesh { name = "Battlefield Surroundings", vertices = points, colors = colors, triangles = indices };
            mesh.SetUVs(1, layers);
            mesh.RecalculateNormals();
            if (_horizonFilter == null)
            {
                var horizon = new GameObject("Battlefield Surroundings");
                horizon.transform.SetParent(transform, false);
                _horizonFilter = horizon.AddComponent<MeshFilter>();
                var renderer = horizon.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _mat;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _horizonFilter.sharedMesh = mesh;
            if (_horizonMesh != null) Destroy(_horizonMesh);
            _horizonMesh = mesh;
        }

        internal static void ApplyAtmosphere(Material material, WeatherState weather)
        {
            if (!material.HasProperty("_AirColor")) return;
            material.SetColor("_AirColor", weather != null ? weather.FogColor : new Color(0.71f, 0.72f, 0.71f));
            material.SetFloat("_HazeStrength", weather != null ? Mathf.Clamp01(weather.FogDensity * 5f + 0.20f) : 0.20f);
        }

        // Warm, tactile palette (no neon). Slight height tint adds relief readability, plus a
        // static per-vertex grain so large surfaces read as ground instead of flat paint.
        // Any unknown/out-of-range surface id falls back to grass so every catalog map stays
        // colored instead of rendering a gray/blank ground.
        private static Color SurfaceColor(int surface, float height, float wx, float wz, float slope)
        {
            Color c;
            float grain;
            switch ((BattlefieldDefinition.SurfaceType)surface)
            {
                case BattlefieldDefinition.SurfaceType.Road: c = new Color(0.51f, 0.41f, 0.29f); grain = 0.010f; break;
                case BattlefieldDefinition.SurfaceType.Rock: c = new Color(0.42f, 0.40f, 0.37f); grain = 0.018f; break;
                case BattlefieldDefinition.SurfaceType.Sand: c = new Color(0.62f, 0.55f, 0.38f); grain = 0.016f; break;
                case BattlefieldDefinition.SurfaceType.Forest: c = new Color(0.20f, 0.28f, 0.14f); grain = 0.026f; break;
                case BattlefieldDefinition.SurfaceType.Water:
                    c = new Color(0.13f, 0.29f, 0.32f);
                    // Carved beds sit below the banks: deeper water reads darker.
                    float depthTint = Mathf.Clamp(height * 0.04f, -0.10f, 0.02f);
                    c.r += depthTint; c.g += depthTint; c.b += depthTint;
                    c.a = 1f;
                    return c;
                case BattlefieldDefinition.SurfaceType.Ford: c = new Color(0.55f, 0.50f, 0.35f); grain = 0.014f; break;
                case BattlefieldDefinition.SurfaceType.Dirt: c = new Color(0.40f, 0.32f, 0.22f); grain = 0.020f; break;
                default: c = FallbackSurface; grain = 0.024f; break; // Grass / unknown id
            }
            // Steep ground exposes weathered rock (the sandy ford crossing stays walkable-looking).
            if (surface != (int)BattlefieldDefinition.SurfaceType.Ford)
            {
                float rockMask = Mathf.Clamp01((slope - 0.28f) / 0.27f);
                if (rockMask > 0f)
                    c = Color.Lerp(c, new Color(0.42f, 0.40f, 0.37f), rockMask * 0.8f);
            }
            float tint = Mathf.Clamp(height * 0.02f, -0.06f, 0.08f) + GroundGrain(wx, wz) * grain;
            c.r += tint; c.g += tint; c.b += tint;
            c.a = 1f;
            return c;
        }

        // Heightfield gradient slope (0 = flat, →1 = vertical) from central differences. Used to
        // bake exposed-rock tint onto steep faces so relief reads as stone, not painted grass.
        private static float SlopeAt(BattleTerrain t, int gx, int gz, int n, float cell)
        {
            int xl = Mathf.Max(0, gx - 1), xr = Mathf.Min(n - 1, gx + 1);
            int zd = Mathf.Max(0, gz - 1), zu = Mathf.Min(n - 1, gz + 1);
            float hl = t.Heights[gz * n + xl], hr = t.Heights[gz * n + xr];
            float hd = t.Heights[zd * n + gx], hu = t.Heights[zu * n + gx];
            float dx = (hr - hl) / Mathf.Max(0.0001f, (xr - xl) * cell);
            float dz = (hu - hd) / Mathf.Max(0.0001f, (zu - zd) * cell);
            return 1f - 1f / Mathf.Sqrt(1f + dx * dx + dz * dz);
        }

        // Deterministic static hash noise in [-1, 1]; baked once per vertex, no per-frame cost.
        private static float GroundGrain(float wx, float wz)
        {
            unchecked
            {
                int h = (Mathf.RoundToInt(wx * 4f) * 73856093) ^ (Mathf.RoundToInt(wz * 4f) * 19349663);
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h & 0xFFFF) / 32768f) - 1f;
            }
        }

        private void OnDestroy()
        {
            if (_mat != null) Destroy(_mat);
            if (_mesh != null) Destroy(_mesh);
            if (_horizonMesh != null) Destroy(_horizonMesh);
            _mat = null;
            _mesh = null;
        }
    }
}
