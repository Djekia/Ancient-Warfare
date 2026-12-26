using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Presentation
{
    // Builds the battlefield terrain mesh (with feathered visual surface blending), continuous
    // world-space rolling horizon hills (no radial edge streaking), a level reflective water
    // surface on aquatic maps, and a lightweight procedural Rome II sky dome. Presentation only.
    public class TerrainView : MonoBehaviour
    {
        private Mesh _mesh;
        private Mesh _horizonMesh;
        private MeshFilter _horizonFilter;
        private Mesh _waterMesh;
        private MeshFilter _waterFilter;
        private Mesh _skyMesh;
        private MeshFilter _skyFilter;
        private Mesh _sunMesh;
        private MeshFilter _sunFilter;
        private Mesh _cloudMesh;
        private MeshFilter _cloudFilter;
        private Transform _cloudTransform;
        private Material _mat;
        private Material _skyMat;
        private Material _sunMat;
        private Material _cloudMat;
        private Texture2D _sunTex;
        private float _cloudDriftDegPerSec = 0.24f;
        public MeshCollider Collider { get; private set; }

        private static readonly Color FallbackSurface = new Color(0.36f, 0.42f, 0.22f, 1f); // Grass olive

        public void Build(BattleTerrain terrain, TerrainEffects effects, BattlefieldDefinition map = null, WeatherState weather = null)
        {
            if (terrain == null) return;
            if (_mat == null)
            {
                var shader = Shader.Find("AncientWarfare/TerrainVertexColor");
                if (shader == null) shader = Shader.Find("Legacy Shaders/VertexLit");
                if (shader == null) shader = Shader.Find("Legacy Shaders/Diffuse");
                if (shader == null) shader = Shader.Find("Standard");
                if (shader == null) return;
                _mat = new Material(shader);
                if (_mat.HasProperty("_Color")) _mat.SetColor("_Color", Color.white);
                if (_mat.HasProperty("_FallbackColor")) _mat.SetColor("_FallbackColor", FallbackSurface);
            }

            ApplyAtmosphere(_mat, weather);
            var mesh = BuildMesh(terrain, effects, map);
            if (map != null)
            {
                RebuildHorizon(terrain, mesh, map);
                RebuildWaterPlane(terrain, map);
            }
            RebuildSkyDome(weather);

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

            var previous = _mesh;
            _mesh = mesh;
            mf.sharedMesh = _mesh;
            collider.sharedMesh = _mesh;
            Collider = collider;
            if (previous != null) Destroy(previous);
        }

        public static Mesh BuildMesh(BattleTerrain t, TerrainEffects fx, BattlefieldDefinition map = null)
        {
            int n = Mathf.Max(2, t.GridSize);
            float halfExtent = t.HalfExtent;
            float cell = (2f * halfExtent) / (n - 1);

            int surfaceCount = fx != null ? fx.Surfaces.Length : 0;
            bool haveHeights = t.Heights != null && t.Heights.Length >= n * n;

            int vcount = n * n;
            var verts = new Vector3[vcount];
            var rawColors = new Color[vcount];
            var uvs = new Vector2[vcount];
            var rawLayers = new Vector4[vcount];

            for (int gz = 0; gz < n; gz++)
            {
                float wz = -halfExtent + gz * cell;
                for (int gx = 0; gx < n; gx++)
                {
                    int idx = gz * n + gx;
                    float wx = -halfExtent + gx * cell;
                    float h = haveHeights ? t.Heights[idx] : 0f;
                    if (float.IsNaN(h) || float.IsInfinity(h)) h = 0f;
                    verts[idx] = new Vector3(wx, h, wz);
                    uvs[idx] = new Vector2((float)gx / (n - 1), (float)gz / (n - 1));
                    byte surface = 0;
                    if (fx != null && idx < surfaceCount) surface = fx.Surfaces[idx];
                    float slope = haveHeights ? SlopeAt(t, gx, gz, n, cell) : 0f;
                    rawColors[idx] = SurfaceColor(surface, h, wx, wz, slope) * (map != null ? map.GroundTint : Color.white);
                    var materialLayers = SurfaceLayers((BattlefieldDefinition.SurfaceType)surface);
                    if (surface == (int)BattlefieldDefinition.SurfaceType.Ford && map != null)
                        materialLayers.x = FordWaterWeight(map, new Vector2(wx, wz));
                    rawLayers[idx] = materialLayers;
                }
            }

            // 1-pass visual feathering softens jagged 1m road/plaza/oasis/dirt borders without
            // modifying sim TerrainEffects.Surfaces.
            var colors = new Color[vcount];
            var layers = new System.Collections.Generic.List<Vector4>(vcount);
            for (int gz = 0; gz < n; gz++)
            {
                int z0 = Mathf.Max(0, gz - 1);
                int z1 = Mathf.Min(n - 1, gz + 1);
                for (int gx = 0; gx < n; gx++)
                {
                    int x0 = Mathf.Max(0, gx - 1);
                    int x1 = Mathf.Min(n - 1, gx + 1);
                    int idx = gz * n + gx;
                    Color c = rawColors[idx] * 0.52f
                        + (rawColors[gz * n + x0] + rawColors[gz * n + x1]
                           + rawColors[z0 * n + gx] + rawColors[z1 * n + gx]) * 0.12f;
                    // Guard white-sentinel contract in TerrainVertexColor.shader.
                    c.r = Mathf.Min(c.r, 0.99f);
                    c.g = Mathf.Min(c.g, 0.99f);
                    c.b = Mathf.Min(c.b, 0.99f);
                    c.a = 1f;
                    colors[idx] = c;

                    Vector4 l = rawLayers[idx] * 0.56f
                        + (rawLayers[gz * n + x0] + rawLayers[gz * n + x1]
                           + rawLayers[z0 * n + gx] + rawLayers[z1 * n + gx]) * 0.11f;
                    layers.Add(l);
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

        // Continuous Rome II surrounding landscape: ring 0 welds seamlessly onto the battlefield
        // perimeter, then blends swiftly (within rings 1-2) into world-space multi-octave hills
        // and valleys so perimeter features NEVER smear into radial pizza-slice stripes.
        private void RebuildHorizon(BattleTerrain terrain, Mesh field, BattlefieldDefinition map)
        {
            int size = terrain.GridSize;
            int perimeter = (size - 1) * 4;
            const int rings = 12;
            var points = new Vector3[perimeter * rings];
            var colors = new Color[points.Length];
            var layers = new Vector4[points.Length];
            var indices = new int[perimeter * (rings - 1) * 6];
            var fieldVertices = field.vertices;
            var fieldColors = field.colors;
            var fieldLayers = new System.Collections.Generic.List<Vector4>();
            field.GetUVs(1, fieldLayers);
            float seed = (map.TerrainSeed % 543) * 0.31f;
            float relief = Mathf.Clamp((map.HeightAmplitude * 2.8f + 3.5f) * map.HorizonRelief, 4f, 44f);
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
                float edgeWater = fieldLayers[edge].x;
                bool riverChannelEdge = edgeWater > 0.45f && Mathf.Abs(origin.x) >= terrain.HalfExtent - 1f && Mathf.Abs(origin.z) < terrain.HalfExtent * 0.45f;
                for (int ring = 0; ring < rings; ring++)
                {
                    int i = ring * perimeter + k;
                    float outward = ring / (rings - 1f);
                    // Non-linear ring spacing concentrates mesh resolution in the 200..550m foothills
                    // belt while extending cleanly past the horizon mist veil.
                    float stretch = 1f + Mathf.Pow(outward, 1.55f) * 5.2f;
                    // Rivers flowing off the east/west edges continue straight at constant channel
                    // width instead of fanning radially into a giant wedge at the boundary.
                    float x = origin.x * stretch;
                    float z = riverChannelEdge ? origin.z : origin.z * stretch;

                    // Multi-octave world-space rolling hills & distant layered ridges framing the
                    // battlefield basin just outside the playable edge before dissolving into mist.
                    float n1 = Mathf.PerlinNoise(x * 0.0055f + seed, z * 0.0055f - seed);
                    float n2 = Mathf.PerlinNoise(x * 0.014f - seed * 0.7f, z * 0.014f + seed * 1.3f);
                    float ridge = 1f - Mathf.Abs(n1 * 2f - 1f);
                    float shape = ridge * 0.62f + n2 * 0.38f;
                    float envelope = Mathf.Sin(outward * Mathf.PI) * Mathf.SmoothStep(0f, 0.14f, outward);
                    float distantRidge = Mathf.SmoothStep(0.10f, 0.52f, outward) * (1f - Mathf.SmoothStep(0.78f, 1f, outward));
                    float heightDecay = Mathf.SmoothStep(0f, 0.14f, outward) * (1f - edgeWater);
                    float y = origin.y * (1f - heightDecay)
                        + ((shape - 0.24f) * relief * 1.40f * envelope + ridge * relief * 0.65f * distantRidge) * (1f - edgeWater);
                    points[i] = new Vector3(x, y, z);

                    // Swiftly transition out of edge color/layers in ring 1 so rock/road features
                    // on the border never streak into radial bands across the outer landscape.
                    float colorBlend = Mathf.SmoothStep(0f, 0.12f, outward);
                    float hillSlope = Mathf.Clamp01((shape - 0.52f) * 1.6f * envelope);
                    var baseColor = SurfaceColor((int)map.BaseSurface, y, x, z, hillSlope * 0.50f) * map.GroundTint;
                    if (edgeWater > 0.5f)
                    {
                        var seaColor = SurfaceColor((int)BattlefieldDefinition.SurfaceType.Water, y - 1.2f, x, z, 0f) * map.GroundTint;
                        colors[i] = Color.Lerp(fieldColors[edge], seaColor, colorBlend * 0.65f);
                        layers[i] = Vector4.Lerp(fieldLayers[edge], new Vector4(1f, 0f, 0f, 0f), colorBlend);
                    }
                    else
                    {
                        colors[i] = Color.Lerp(fieldColors[edge], baseColor, colorBlend);
                        Vector4 farLayer = SurfaceLayers(map.BaseSurface);
                        farLayer.w = Mathf.Max(farLayer.w, hillSlope * 0.55f);
                        layers[i] = Vector4.Lerp(fieldLayers[edge], farLayer, colorBlend);
                    }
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

        // Dedicated flat water sheet on river/coast/oasis maps so water sits level and gleaming
        // across carved channels instead of tilting down terrain triangles.
        private void RebuildWaterPlane(BattleTerrain terrain, BattlefieldDefinition map)
        {
            bool hasWater = false;
            for (int i = 0; i < map.SurfaceRegions.Count; i++)
            {
                if (map.SurfaceRegions[i] != null && map.SurfaceRegions[i].Surface == BattlefieldDefinition.SurfaceType.Water)
                { hasWater = true; break; }
            }
            if (!hasWater)
            {
                if (_waterFilter != null) _waterFilter.gameObject.SetActive(false);
                return;
            }

            var verts = new System.Collections.Generic.List<Vector3>();
            var cols = new System.Collections.Generic.List<Color>();
            var lays = new System.Collections.Generic.List<Vector4>();
            var tris = new System.Collections.Generic.List<int>();

            float half = terrain.HalfExtent;
            for (int r = 0; r < map.SurfaceRegions.Count; r++)
            {
                var reg = map.SurfaceRegions[r];
                if (reg == null || reg.Surface != BattlefieldDefinition.SurfaceType.Water) continue;
                float minX, maxX, minZ, maxZ;
                if (reg.Shape == BattlefieldDefinition.SurfaceRegion.RegionShape.Rect)
                {
                    minX = Mathf.Max(-half, reg.Center.x - reg.HalfExtent.x);
                    maxX = Mathf.Min(half, reg.Center.x + reg.HalfExtent.x);
                    minZ = Mathf.Max(-half, reg.Center.y - reg.HalfExtent.y);
                    maxZ = Mathf.Min(half, reg.Center.y + reg.HalfExtent.y);
                }
                else
                {
                    minX = Mathf.Max(-half, reg.Center.x - reg.Radius);
                    maxX = Mathf.Min(half, reg.Center.x + reg.Radius);
                    minZ = Mathf.Max(-half, reg.Center.y - reg.Radius);
                    maxZ = Mathf.Min(half, reg.Center.y + reg.Radius);
                }
                if (maxX - minX < 1f || maxZ - minZ < 1f) continue;

                // Sample typical submerged bed + edge to place level water cleanly inside the carved channel.
                float centerH = terrain.SampleHeight(reg.Center);
                float waterY = centerH + 0.35f;
                // Cap water level below nearby dry banks so it never floods bridges/fords.
                waterY = Mathf.Min(waterY, -0.58f);

                const int seg = 16;
                int baseV = verts.Count;
                Color wc = new Color(0.11f, 0.27f, 0.31f, 1f) * map.GroundTint;
                for (int iz = 0; iz <= seg; iz++)
                {
                    float vz = Mathf.Lerp(minZ, maxZ, iz / (float)seg);
                    for (int ix = 0; ix <= seg; ix++)
                    {
                        float vx = Mathf.Lerp(minX, maxX, ix / (float)seg);
                        verts.Add(new Vector3(vx, waterY, vz));
                        cols.Add(wc);
                        lays.Add(new Vector4(1f, 0f, 0f, 0f));
                    }
                }
                int stride = seg + 1;
                for (int iz = 0; iz < seg; iz++)
                for (int ix = 0; ix < seg; ix++)
                {
                    int a = baseV + iz * stride + ix;
                    int b = a + 1;
                    int c = a + stride;
                    int d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }

            if (verts.Count == 0)
            {
                if (_waterFilter != null) _waterFilter.gameObject.SetActive(false);
                return;
            }

            var mesh = new Mesh { name = "BattlefieldWater" };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetUVs(1, lays);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (_waterFilter == null)
            {
                var go = new GameObject("BattlefieldWater");
                go.transform.SetParent(transform, false);
                _waterFilter = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = true;
            }
            _waterFilter.gameObject.SetActive(true);
            _waterFilter.sharedMesh = mesh;
            if (_waterMesh != null) Destroy(_waterMesh);
            _waterMesh = mesh;
        }

        // Procedural sky dome + crisp sun/moon disc & corona + soft drifting cumulus clouds
        // using always-included Sprites/Default (unlit, vertex-colored + alpha). Explicit render
        // queues keep Sky (2990) -> Sun (2992) -> Clouds (2994) sorted cleanly behind opaque
        // terrain/structures (2000) with zero z-fighting.
        public void RebuildSkyDome(WeatherState weather)
        {
            if (_skyMat == null)
            {
                var sh = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
                if (sh == null) return;
                _skyMat = new Material(sh) { renderQueue = 2990 };
                _sunMat = new Material(sh) { renderQueue = 2992 };
                _sunTex = CreateSunTexture();
                _sunMat.mainTexture = _sunTex;
                _cloudMat = new Material(sh) { renderQueue = 2994 };
            }
            float tod = weather != null ? weather.TimeOfDay : 12.5f;
            float sunUp = Mathf.Clamp01(Mathf.Sin((tod - 6f) / 12f * Mathf.PI));
            bool isNight = sunUp <= 0.04f;
            float warmEdge = isNight ? 0f : Mathf.Clamp01(1f - Mathf.Abs(sunUp - 0.35f) * 2.4f);
            Color baseSky = weather != null ? weather.SkyColor : new Color(0.45f, 0.62f, 0.84f);
            float fogDensity = weather != null ? weather.FogDensity : 0f;

            Color zenith = Color.Lerp(new Color(0.05f, 0.07f, 0.14f), baseSky * 0.78f, Mathf.Lerp(0.18f, 1f, sunUp));
            Color midSky = Color.Lerp(new Color(0.09f, 0.12f, 0.21f), Color.Lerp(baseSky, new Color(0.60f, 0.74f, 0.90f), 0.30f), Mathf.Lerp(0.22f, 1f, sunUp));
            Color horizon = ComputeHorizonColor(weather);
            Color sunGlow = isNight
                ? new Color(0.72f, 0.80f, 0.94f)
                : Color.Lerp(new Color(1.00f, 0.94f, 0.76f), new Color(1.00f, 0.74f, 0.42f), warmEdge);

            float yawRad = (weather != null ? weather.LightYawDeg : -32f) * Mathf.Deg2Rad;
            float pitchDeg = isNight ? 28f : Mathf.Lerp(16f, 64f, sunUp);
            float pitchRad = pitchDeg * Mathf.Deg2Rad;
            Vector3 sunDir = new Vector3(
                -Mathf.Sin(yawRad) * Mathf.Cos(pitchRad),
                Mathf.Sin(pitchRad),
                -Mathf.Cos(yawRad) * Mathf.Cos(pitchRad)).normalized;

            const int segs = 36;
            const int rings = 14;
            const float radius = 2100f;
            var verts = new Vector3[(rings + 1) * (segs + 1)];
            var cols = new Color[verts.Length];
            var tris = new int[rings * segs * 6];

            int vi = 0;
            for (int r = 0; r <= rings; r++)
            {
                float v = r / (float)rings;
                float elev = Mathf.Lerp(-0.10f, Mathf.PI * 0.5f, v);
                float cosE = Mathf.Cos(elev);
                float sinE = Mathf.Sin(elev);
                for (int s = 0; s <= segs; s++)
                {
                    float az = (s / (float)segs) * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Cos(az) * cosE, sinE, Mathf.Sin(az) * cosE);
                    verts[vi] = dir * radius;
                    float sinClamped = Mathf.Clamp01(sinE);
                    // Keep horizon mist low (~8 deg) so rich Mediterranean blue sky dominates the view.
                    Color c = sinClamped < 0.14f
                        ? Color.Lerp(horizon, midSky, Mathf.SmoothStep(0f, 0.14f, sinClamped))
                        : Color.Lerp(midSky, zenith, Mathf.Pow((sinClamped - 0.14f) / 0.86f, 0.72f));
                    float sunDot = Mathf.Max(0f, Vector3.Dot(dir, sunDir));
                    float halo = Mathf.Pow(sunDot, 7f) * 0.28f + Mathf.Pow(sunDot, 42f) * 0.55f;
                    float haloVis = Mathf.Clamp01(1f - fogDensity * 1.4f) * (isNight ? 0.40f : 0.45f + 0.55f * sunUp);
                    c = Color.Lerp(c, sunGlow, Mathf.Clamp01(halo * haloVis));
                    c.a = 1f;
                    cols[vi] = c;
                    vi++;
                }
            }
            int ti = 0;
            int row = segs + 1;
            for (int r = 0; r < rings; r++)
            for (int s = 0; s < segs; s++)
            {
                int a = r * row + s;
                int b = a + 1;
                int c = a + row;
                int d = c + 1;
                // Inward-facing winding so the inside of the dome is visible from the camera.
                tris[ti++] = a; tris[ti++] = b; tris[ti++] = c;
                tris[ti++] = b; tris[ti++] = d; tris[ti++] = c;
            }

            var mesh = new Mesh { name = "BattleSkyDome", vertices = verts, colors = cols, triangles = tris };
            mesh.RecalculateBounds();
            if (_skyFilter == null)
            {
                var go = new GameObject("BattleSkyDome");
                go.transform.SetParent(transform, false);
                _skyFilter = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _skyMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            _skyFilter.sharedMesh = mesh;
            if (_skyMesh != null) Destroy(_skyMesh);
            _skyMesh = mesh;

            RebuildSunDisc(sunDir, isNight, warmEdge, fogDensity);
            RebuildClouds(weather, sunDir, horizon, isNight, warmEdge);
        }

        private void RebuildSunDisc(Vector3 sunDir, bool isNight, float warmEdge, float fogDensity)
        {
            // Concentric inward-facing radial disc with UV-mapped procedural solar texture
            // (photosphere limb darkening + warm corona + delicate starburst rays).
            float visibility = Mathf.Clamp01(1f - fogDensity * 1.35f);
            const float dist = 1960f;
            float coreR = isNight ? 48f : 72f;
            float innerR = isNight ? 115f : 185f;
            float outerR = isNight ? 240f : 420f;
            const int segs = 24;

            Vector3 center = sunDir * dist;
            Vector3 right = Vector3.Cross(Vector3.up, sunDir);
            if (right.sqrMagnitude < 0.001f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(sunDir, right).normalized;

            Color tint = isNight
                ? new Color(0.84f, 0.90f, 1.00f, visibility)
                : Color.Lerp(new Color(1.00f, 0.97f, 0.86f, visibility), new Color(1.00f, 0.82f, 0.56f, visibility), warmEdge);
            Color outerTint = new Color(tint.r, tint.g, tint.b, 0f);

            var verts = new Vector3[1 + segs * 3];
            var uvs = new Vector2[verts.Length];
            var cols = new Color[verts.Length];
            var tris = new int[segs * 3 + segs * 6 * 2];

            verts[0] = center;
            uvs[0] = new Vector2(0.5f, 0.5f);
            cols[0] = tint;
            float[] radii = { coreR, innerR, outerR };
            Color[] ringCols = { tint, tint, outerTint };
            for (int r = 0; r < 3; r++)
            {
                int baseIdx = 1 + r * segs;
                float uvRad = (radii[r] / outerR) * 0.5f;
                for (int s = 0; s < segs; s++)
                {
                    float a = (s / (float)segs) * Mathf.PI * 2f;
                    float ca = Mathf.Cos(a);
                    float sa = Mathf.Sin(a);
                    verts[baseIdx + s] = center + (right * ca + up * sa) * radii[r];
                    uvs[baseIdx + s] = new Vector2(0.5f + ca * uvRad, 0.5f + sa * uvRad);
                    cols[baseIdx + s] = ringCols[r];
                }
            }

            int ti = 0;
            for (int s = 0; s < segs; s++)
            {
                int next = (s + 1) % segs;
                // Winding faces -sunDir (toward battlefield origin).
                tris[ti++] = 0; tris[ti++] = 1 + next; tris[ti++] = 1 + s;
            }
            for (int r = 0; r < 2; r++)
            {
                int r0 = 1 + r * segs;
                int r1 = 1 + (r + 1) * segs;
                for (int s = 0; s < segs; s++)
                {
                    int next = (s + 1) % segs;
                    tris[ti++] = r0 + s; tris[ti++] = r0 + next; tris[ti++] = r1 + next;
                    tris[ti++] = r0 + s; tris[ti++] = r1 + next; tris[ti++] = r1 + s;
                }
            }

            var mesh = new Mesh { name = "BattleSun", vertices = verts, uv = uvs, colors = cols, triangles = tris };
            mesh.RecalculateBounds();
            if (_sunFilter == null)
            {
                var go = new GameObject("BattleSun");
                go.transform.SetParent(transform, false);
                _sunFilter = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _sunMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            _sunFilter.sharedMesh = mesh;
            if (_sunMesh != null) Destroy(_sunMesh);
            _sunMesh = mesh;
        }

        private static Texture2D CreateSunTexture()
        {
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "BattleSunTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var px = new Color[size * size];
            float inv = 1f / (size - 1);
            for (int y = 0; y < size; y++)
            {
                float dy = y * inv * 2f - 1f;
                for (int x = 0; x < size; x++)
                {
                    float dx = x * inv * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);

                    // Crisp photosphere disc (r <= 0.145) with subtle solar limb darkening + warm rim.
                    float disc = 1f - Mathf.SmoothStep(0.115f, 0.155f, r);
                    float limb = Mathf.Clamp01(1f - (r / 0.155f) * (r / 0.155f));
                    float limbShade = Mathf.Lerp(0.84f, 1.0f, Mathf.Sqrt(limb));

                    // Smooth inner corona + wide atmospheric aureole.
                    float corona = Mathf.Exp(-r * 5.2f) * 0.78f + Mathf.Exp(-r * 2.2f) * 0.24f;
                    // Delicate multi-frequency solar rays radiating past the photosphere.
                    float rayA = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 6f + 0.35f)), 7f);
                    float rayB = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 10f - 0.85f)), 11f) * 0.65f;
                    float rays = (rayA + rayB) * Mathf.SmoothStep(0.08f, 0.20f, r) * Mathf.Exp(-r * 2.9f) * 0.42f;

                    float edgeFade = 1f - Mathf.SmoothStep(0.76f, 1.0f, r);
                    float alpha = Mathf.Clamp01((disc + corona + rays) * edgeFade);
                    Color col = Color.Lerp(
                        new Color(1.00f, 0.82f, 0.44f, alpha),
                        new Color(1.00f, 0.99f, 0.94f, alpha) * limbShade,
                        Mathf.Clamp01(disc * 1.15f + Mathf.Exp(-r * 9.0f) * 0.55f));
                    col.a = alpha;
                    px[y * size + x] = col;
                }
            }
            tex.SetPixels(px);
            tex.Apply(false, true);
            return tex;
        }

        private void RebuildClouds(WeatherState weather, Vector3 sunDir, Color horizon, bool isNight, float warmEdge)
        {
            var preset = weather != null ? weather.WeatherPreset : WeatherState.Preset.Clear;
            bool heavy = preset == WeatherState.Preset.Overcast || preset == WeatherState.Preset.Rain || preset == WeatherState.Preset.Storm;
            int clusterCount = heavy ? 32 : preset == WeatherState.Preset.Fog ? 18 : 24;
            _cloudDriftDegPerSec = Mathf.Clamp((weather != null ? weather.WindSpeed : 3f) * 0.08f, 0.14f, 0.75f);

            Color topBase = isNight
                ? new Color(0.28f, 0.33f, 0.46f)
                : heavy
                    ? Color.Lerp(new Color(0.68f, 0.71f, 0.76f), new Color(0.46f, 0.49f, 0.56f), preset == WeatherState.Preset.Storm ? 0.7f : 0.25f)
                    : Color.Lerp(new Color(0.98f, 0.97f, 0.95f), new Color(1.00f, 0.85f, 0.68f), warmEdge * 0.85f);
            Color baseShadow = isNight
                ? new Color(0.14f, 0.17f, 0.26f)
                : heavy
                    ? Color.Lerp(new Color(0.46f, 0.49f, 0.54f), new Color(0.28f, 0.30f, 0.36f), preset == WeatherState.Preset.Storm ? 0.75f : 0.3f)
                    : Color.Lerp(Color.Lerp(horizon, new Color(0.70f, 0.76f, 0.84f), 0.55f), new Color(0.76f, 0.58f, 0.52f), warmEdge * 0.65f);
            float maxAlpha = isNight ? 0.38f : heavy ? 0.86f : 0.76f;

            var verts = new System.Collections.Generic.List<Vector3>(clusterCount * 7 * 9);
            var cols = new System.Collections.Generic.List<Color>(clusterCount * 7 * 9);
            var tris = new System.Collections.Generic.List<int>(clusterCount * 7 * 24);

            const int puffSegs = 8;
            for (int c = 0; c < clusterCount; c++)
            {
                float h0 = CloudHash(c * 17 + 3);
                float h1 = CloudHash(c * 31 + 11);
                float h2 = CloudHash(c * 47 + 29);
                float az = ((c + (h0 - 0.5f) * 0.65f) / clusterCount) * Mathf.PI * 2f;
                float elevDeg = Mathf.Lerp(heavy ? 8f : 11f, heavy ? 58f : 48f, h1);
                float elev = elevDeg * Mathf.Deg2Rad;
                float dist = Mathf.Lerp(1520f, 1820f, h2);

                Vector3 dir = new Vector3(Mathf.Cos(az) * Mathf.Cos(elev), Mathf.Sin(elev), Mathf.Sin(az) * Mathf.Cos(elev));
                Vector3 clusterCenter = dir * dist;
                Vector3 tangentR = Vector3.Cross(Vector3.up, dir).normalized;
                Vector3 tangentU = Vector3.Cross(dir, tangentR).normalized;

                float sunSide = Mathf.Clamp01(Vector3.Dot(dir, sunDir) * 0.5f + 0.5f);
                float clusterScale = Mathf.Lerp(heavy ? 1.15f : 0.85f, heavy ? 1.75f : 1.45f, CloudHash(c * 59 + 7));
                int puffs = 5 + (c % 3);

                for (int p = 0; p < puffs; p++)
                {
                    float t = puffs > 1 ? (p / (float)(puffs - 1)) * 2f - 1f : 0f;
                    float ph = CloudHash(c * 101 + p * 19);
                    float ox = t * 185f * clusterScale + (ph - 0.5f) * 42f;
                    float crown = (1f - t * t) * 44f * clusterScale;
                    float oy = crown + (CloudHash(c * 73 + p * 23) - 0.35f) * 26f * clusterScale;
                    float rx = Mathf.Lerp(95f, 170f, 1f - Mathf.Abs(t) * 0.45f) * clusterScale;
                    float ry = Mathf.Lerp(42f, 84f, (1f - Mathf.Abs(t) * 0.5f) * (0.65f + 0.35f * ph)) * clusterScale;

                    Vector3 puffCenter = clusterCenter + tangentR * ox + tangentU * oy;
                    float litFactor = Mathf.Clamp01(0.45f + (oy / (70f * clusterScale + 1f)) * 0.45f + sunSide * 0.20f);
                    Color centerCol = Color.Lerp(baseShadow, topBase, litFactor);
                    centerCol.a = maxAlpha * Mathf.Lerp(0.72f, 1f, 1f - Mathf.Abs(t) * 0.32f);
                    Color edgeCol = new Color(centerCol.r, centerCol.g, centerCol.b, 0f);

                    int centerIdx = verts.Count;
                    verts.Add(puffCenter);
                    cols.Add(centerCol);
                    for (int s = 0; s < puffSegs; s++)
                    {
                        float a = (s / (float)puffSegs) * Mathf.PI * 2f;
                        float ca = Mathf.Cos(a);
                        float sa = Mathf.Sin(a);
                        // Flatten underside slightly like real cumulus cloud bases.
                        float yScale = sa < 0f ? 0.62f : 1.0f;
                        verts.Add(puffCenter + tangentR * (ca * rx) + tangentU * (sa * ry * yScale));
                        cols.Add(edgeCol);
                    }
                    for (int s = 0; s < puffSegs; s++)
                    {
                        int next = (s + 1) % puffSegs;
                        tris.Add(centerIdx);
                        tris.Add(centerIdx + 1 + next);
                        tris.Add(centerIdx + 1 + s);
                    }
                }
            }

            var mesh = new Mesh { name = "BattleClouds", vertices = verts.ToArray(), colors = cols.ToArray(), triangles = tris.ToArray() };
            mesh.RecalculateBounds();
            if (_cloudFilter == null)
            {
                var go = new GameObject("BattleClouds");
                go.transform.SetParent(transform, false);
                _cloudTransform = go.transform;
                _cloudFilter = go.AddComponent<MeshFilter>();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _cloudMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            _cloudFilter.sharedMesh = mesh;
            if (_cloudMesh != null) Destroy(_cloudMesh);
            _cloudMesh = mesh;
        }

        private static float CloudHash(int seed)
        {
            unchecked
            {
                int h = seed * 374761393 + 668265263;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }

        private void Update()
        {
            if (_cloudTransform != null)
                _cloudTransform.Rotate(0f, _cloudDriftDegPerSec * Time.deltaTime, 0f, Space.Self);
        }

        public static Color ComputeHorizonColor(WeatherState weather)
        {
            float tod = weather != null ? weather.TimeOfDay : 12.5f;
            float sunUp = Mathf.Clamp01(Mathf.Sin((tod - 6f) / 12f * Mathf.PI));
            float warmEdge = sunUp <= 0.04f ? 0f : Mathf.Clamp01(1f - Mathf.Abs(sunUp - 0.35f) * 2.4f);
            Color fogCol = weather != null ? weather.FogColor : new Color(0.76f, 0.78f, 0.79f);
            Color horizon = Color.Lerp(new Color(0.10f, 0.13f, 0.21f), fogCol, Mathf.Lerp(0.25f, 1f, sunUp));
            return Color.Lerp(horizon, new Color(0.95f, 0.67f, 0.42f), warmEdge * 0.55f);
        }

        internal static void ApplyAtmosphere(Material material, WeatherState weather)
        {
            if (!material.HasProperty("_AirColor")) return;
            material.SetColor("_AirColor", ComputeHorizonColor(weather));
            material.SetFloat("_HazeStrength", weather != null ? Mathf.Clamp01(weather.FogDensity * 3.4f + 0.20f) : 0.20f);
        }

        private static Color SurfaceColor(int surface, float height, float wx, float wz, float slope)
        {
            Color c;
            float grain;
            switch ((BattlefieldDefinition.SurfaceType)surface)
            {
                case BattlefieldDefinition.SurfaceType.Road: c = new Color(0.50f, 0.43f, 0.34f); grain = 0.012f; break;
                case BattlefieldDefinition.SurfaceType.Rock: c = new Color(0.43f, 0.40f, 0.36f); grain = 0.018f; break;
                case BattlefieldDefinition.SurfaceType.Sand: c = new Color(0.64f, 0.56f, 0.39f); grain = 0.016f; break;
                case BattlefieldDefinition.SurfaceType.Forest: c = new Color(0.21f, 0.29f, 0.14f); grain = 0.024f; break;
                case BattlefieldDefinition.SurfaceType.Water:
                    c = new Color(0.12f, 0.28f, 0.32f);
                    float depthTint = Mathf.Clamp(height * 0.04f, -0.10f, 0.02f);
                    c.r += depthTint; c.g += depthTint; c.b += depthTint;
                    c.a = 1f;
                    return c;
                case BattlefieldDefinition.SurfaceType.Ford: c = new Color(0.54f, 0.49f, 0.35f); grain = 0.014f; break;
                case BattlefieldDefinition.SurfaceType.Dirt: c = new Color(0.45f, 0.38f, 0.28f); grain = 0.018f; break;
                default: c = FallbackSurface; grain = 0.022f; break;
            }
            if (surface != (int)BattlefieldDefinition.SurfaceType.Ford)
            {
                float rockMask = Mathf.Clamp01((slope - 0.26f) / 0.27f);
                if (rockMask > 0f)
                    c = Color.Lerp(c, new Color(0.42f, 0.39f, 0.35f), rockMask * 0.8f);
            }
            float tint = Mathf.Clamp(height * 0.02f, -0.06f, 0.08f) + GroundGrain(wx, wz) * grain;
            c.r += tint; c.g += tint; c.b += tint;
            c.a = 1f;
            return c;
        }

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
            if (_skyMat != null) Destroy(_skyMat);
            if (_sunMat != null) Destroy(_sunMat);
            if (_sunTex != null) Destroy(_sunTex);
            if (_cloudMat != null) Destroy(_cloudMat);
            if (_mesh != null) Destroy(_mesh);
            if (_horizonMesh != null) Destroy(_horizonMesh);
            if (_waterMesh != null) Destroy(_waterMesh);
            if (_skyMesh != null) Destroy(_skyMesh);
            if (_sunMesh != null) Destroy(_sunMesh);
            if (_cloudMesh != null) Destroy(_cloudMesh);
            _mat = null;
            _skyMat = null;
            _sunMat = null;
            _cloudMat = null;
            _mesh = null;
        }
    }
}
