using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using AncientWarfare.Data;
using AncientWarfare.Sim;

namespace AncientWarfare.Presentation
{
    // Geometry half of the scenery view: turns a map definition into one combined mesh per
    // material family. Plain C#, no scene objects, so it can be exercised headless.
    public sealed class BattlefieldSceneryMeshBuilder
    {
        public const int FamilyCount = 7; // stone, timber, foliage, rock, canvas, banner, terracotta

        private const int Stone = 0;
        private const int Timber = 1;
        private const int Foliage = 2;
        private const int Rock = 3;
        private const int Canvas = 4;
        private const int Banner = 5;
        private const int Terracotta = 6;

        private readonly MeshBuilder[] _builders =
        {
            new MeshBuilder(), new MeshBuilder(), new MeshBuilder(), new MeshBuilder(),
            new MeshBuilder(), new MeshBuilder(), new MeshBuilder()
        };

        // Rebuild all families for one map. Deterministic: the same map always yields the same
        // geometry.
        public void Build(BattlefieldDefinition def, BattleTerrain terrain, TerrainEffects effects = null,
            HashSet<int> skipStructureIndices = null)
        {
            Clear();
            if (def == null || terrain == null) return;
            var rng = new System.Random(MapSeed(def));
            for (int i = 0; i < def.Structures.Count; i++)
            {
                // Breached siege gates are removed from the static mesh when the sim clears
                // their blocker cells, so the visual opening matches actual passability.
                if (skipStructureIndices != null && skipStructureIndices.Contains(i)) continue;
                AddStructure(def.Structures[i], terrain, rng);
            }
            AddGroundCover(def, terrain, effects, rng);
        }

        public int VertexCount(int family)
            => _builders[family].VertexCount;

        public int TriangleCount(int family)
            => _builders[family].TriangleCount;

        public void Clear()
        {
            for (int f = 0; f < _builders.Length; f++) _builders[f].Clear();
        }

        public Mesh ToMesh(int family, string meshName)
            => _builders[family].ToMesh(meshName);

        // Deterministic per map so the same battlefield always rebuilds identically.
        private static int MapSeed(BattlefieldDefinition def)
        {
            unchecked
            {
                int h = 17;
                string id = def.Id ?? "";
                for (int i = 0; i < id.Length; i++) h = h * 31 + id[i];
                h = h * 31 + def.TerrainSeed;
                h = h * 31 + (def.Structures != null ? def.Structures.Count : 0);
                return h;
            }
        }

        // ---- structure geometry --------------------------------------------

        private void AddStructure(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            if (s == null) return;
            float ground = terrain.SampleHeight(s.Position);
            switch (s.Kind)
            {
                case BattlefieldDefinition.Structure.StructureKind.Tree:
                    AddTree(s, ground, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Rock:
                    AddRock(s, ground, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Wall:
                    AddWall(s, terrain, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Gate:
                    AddGate(s, terrain, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Fence:
                    AddFence(s, terrain, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Tower:
                    AddTower(s, terrain, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Bridge:
                    if (s.Masonry) AddStoneBridge(s, terrain, rng);
                    else AddBridge(s, terrain, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Barricade:
                    AddBarricade(s, terrain, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.FordMarker:
                    AddFord(s, terrain, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Shrine:
                    AddShelter(s, ground, true, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Shelter:
                    AddShelter(s, ground, false, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Palm:
                    AddPalm(s, ground, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Ruin:
                    AddRuin(s, terrain, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Camp:
                    AddCamp(s, terrain, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Palisade:
                    AddPalisade(s, terrain, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.House:
                    AddHouse(s, terrain, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Tent:
                    AddTent(s, terrain, rng);
                    break;
            }
        }

        // ---- ground cover (grass tufts / pebbles / low bushes) ------------------------------
        // Deterministic scatter baked into the static scenery meshes (no per-frame cost, no new
        // draw calls). Tufts avoid water, sand, roads, fords, steep faces, blocked cells and the
        // deployment rectangles so they never read as obstacles or clutter the spawn areas.
        private void AddGroundCover(BattlefieldDefinition def, BattleTerrain terrain,
            TerrainEffects effects, System.Random rng)
        {
            int grassLevel = GameSettings.GrassDetail;
            if (grassLevel <= 0) return;
            float half = terrain.HalfExtent;
            float spacing = grassLevel == 1 ? 2.2f : grassLevel == 2 ? 1.42f : 1.15f;
            int n = Mathf.CeilToInt((2f * half) / spacing);
            for (int gz = 0; gz < n; gz++)
            {
                for (int gx = 0; gx < n; gx++)
                {
                    float wx = -half + (gx + (float)rng.NextDouble()) * spacing;
                    float wz = -half + (gz + (float)rng.NextDouble()) * spacing;
                    if (wx < -half || wx > half || wz < -half || wz > half) continue;
                    var p = new Vector2(wx, wz);

                    int surf = effects != null ? effects.SurfaceAt(p) : (int)def.BaseSurface;
                    if (surf == (int)BattlefieldDefinition.SurfaceType.Water
                        || surf == (int)BattlefieldDefinition.SurfaceType.Road
                        || surf == (int)BattlefieldDefinition.SurfaceType.Ford) continue;
                    if (terrain.SampleSlope(p) > 0.5f) continue;   // keep off steep rock faces
                    if (terrain.BlockedAt(p)) continue;            // stay out of structure footprints
                    if (InZone(p, def.DeploymentZoneA, def.DeploymentHalfExtent)
                        || InZone(p, def.DeploymentZoneB, def.DeploymentHalfExtent)) continue;

                    bool forest = surf == (int)BattlefieldDefinition.SurfaceType.Forest;
                    bool sand = surf == (int)BattlefieldDefinition.SurfaceType.Sand;
                    float patch = Mathf.PerlinNoise(wx * 0.11f + 21f, wz * 0.11f + 37f);
                    float density = sand ? 0.20f : forest ? 0.80f + patch * 0.18f : 0.24f + patch * 0.72f;
                    if (rng.NextDouble() > density) continue;

                    float ground = terrain.SampleHeight(p);
                    var pos = new Vector3(wx, ground, wz);
                    if (!sand) AddGrassTuft(pos, rng, grassLevel >= 3 ? 5 : 4);
                    else if (patch > 0.45f)
                        _builders[Foliage].AddBlob(pos + Vector3.up * 0.12f, 0.32f, 6, 3, 0.50f, 0.36f,
                            rng, Shade(0.74f, rng));

                    // Occasional low bush or pebble breaks up the meadow monotony.
                    float roll = (float)rng.NextDouble();
                    if (roll < 0.07f)
                        _builders[Foliage].AddBlob(pos + Vector3.up * 0.18f, 0.24f + 0.14f * (float)rng.NextDouble(),
                            6, 3, 0.68f, 0.32f, rng, Shade(0.82f, rng));
                    else if (roll < (sand ? 0.31f : 0.14f))
                        _builders[Rock].AddBoulder(pos, 0.13f + 0.10f * (float)rng.NextDouble(),
                            0.10f + 0.08f * (float)rng.NextDouble(), 5, 0.4f, rng, Shade(0.9f, rng));
                }
            }
        }

        private static bool InZone(Vector2 p, Vector2 center, Vector2 half)
            => Mathf.Abs(p.x - center.x) <= half.x + 1f && Mathf.Abs(p.y - center.y) <= half.y + 1f;

        // A tuft is a cluster of organic leaning blades rising from the ground with varied sun-baked tones.
        private void AddGrassTuft(Vector3 pos, System.Random rng, int maxBlades = 4)
        {
            var fol = _builders[Foliage];
            int blades = maxBlades + rng.Next(0, 3);
            float h = 0.30f + 0.38f * (float)rng.NextDouble();
            float toneBias = 0.82f + 0.34f * (float)rng.NextDouble();
            for (int b = 0; b < blades; b++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float rad = 0.18f * (float)rng.NextDouble();
                var basePos = pos + new Vector3(Mathf.Cos(ang) * rad, 0.01f, Mathf.Sin(ang) * rad);
                float lean = 0.18f * (float)rng.NextDouble();
                var tip = basePos + new Vector3(Mathf.Cos(ang) * lean,
                    h * (0.66f + 0.38f * (float)rng.NextDouble()), Mathf.Sin(ang) * lean);
                fol.AddGrassBlade(basePos, tip, 0.072f, Shade(toneBias, rng));
            }
        }

        private void AddShelter(BattlefieldDefinition.Structure s, float ground, bool shrine, System.Random rng)
        {
            var origin = new Vector3(s.Position.x, ground, s.Position.y);
            var half = s.RectHalfExtent;
            float eave = s.Height * 0.71f;
            float rise = s.Height - eave;
            var support = _builders[shrine ? Stone : Timber];
            var roof = _builders[shrine ? Terracotta : Timber];
            if (shrine)
            {
                // Classical Rome-II style Capitolium / Temple: 3-stepped stone podium + pediment.
                support.AddBox(origin + Vector3.up * 0.10f, new Vector3(half.x * 2.18f, 0.22f, half.y * 2.18f),
                    Quaternion.identity, Shade(0.96f, rng));
                support.AddBox(origin + Vector3.up * 0.28f, new Vector3(half.x * 2.02f, 0.18f, half.y * 2.02f),
                    Quaternion.identity, Shade(1.06f, rng));
                support.AddBox(origin + Vector3.up * 0.44f, new Vector3(half.x * 1.88f, 0.16f, half.y * 1.88f),
                    Quaternion.identity, Shade(1.14f, rng));
                // Inner cella sanctuary walls
                support.AddBox(origin + Vector3.up * (0.48f + (eave - 0.48f) * 0.5f),
                    new Vector3(half.x * 1.25f, eave - 0.48f, half.y * 1.15f),
                    Quaternion.identity, Shade(1.02f, rng));
                // Architrave cornice band
                support.AddBox(origin + Vector3.up * (eave + 0.08f),
                    new Vector3(half.x * 2.04f, 0.26f, half.y * 2.04f),
                    Quaternion.identity, Shade(1.10f, rng));
            }

            for (int side = -1; side <= 1; side += 2)
            {
                for (int bay = -1; bay <= 1; bay++)
                {
                    var foot = origin + new Vector3(side * half.x * 0.84f, 0.12f, bay * half.y * 0.77f);
                    float radius = shrine ? 0.19f : 0.075f;
                    support.AddTaperedCylinder(foot, radius, radius * 0.8f, eave - 0.12f, 8, Shade(1.0f, rng));
                    if (shrine) support.AddBox(foot + Vector3.up * (eave - 0.18f), new Vector3(0.48f, 0.20f, 0.48f),
                        Quaternion.identity, Shade(1.12f, rng));
                }

                float slope = Mathf.Atan2(rise, half.x);
                float length = Mathf.Sqrt(half.x * half.x + rise * rise);
                int tiles = shrine ? 8 : 3;
                for (int i = 0; i < tiles; i++)
                {
                    var panel = origin + new Vector3(side * half.x * 0.5f, eave + rise * 0.5f,
                        (i + 0.5f) * 2f * half.y / tiles - half.y);
                    roof.AddBox(panel, new Vector3(length, shrine ? 0.16f : 0.07f, 2f * half.y / tiles),
                        Quaternion.Euler(0f, 0f, -side * slope * Mathf.Rad2Deg), Shade(shrine ? 0.82f : 1.32f, rng));
                }
            }
            var ridge = origin + Vector3.up * s.Height;
            roof.AddBeam(ridge - Vector3.forward * half.y, ridge + Vector3.forward * half.y,
                shrine ? 0.18f : 0.09f, Shade(1.04f, rng));
        }

        private void AddPalm(BattlefieldDefinition.Structure s, float ground, System.Random rng)
        {
            var basePoint = new Vector3(s.Position.x, ground, s.Position.y);
            var top = basePoint + Vector3.up * s.Height;
            _builders[Timber].AddTaperedCylinder(basePoint, s.Radius, s.Radius * 0.42f, s.Height, 8, 0.9f);
            for (int i = 0; i < 11; i++)
            {
                float azimuth = i * 2.39996f;
                var outward = new Vector3(Mathf.Cos(azimuth), 0f, Mathf.Sin(azimuth));
                float span = 1.5f + 0.85f * (float)rng.NextDouble();
                var ridge = top + outward * span * 0.47f + Vector3.up * 0.45f;
                var tip = top + outward * span - Vector3.up * (0.36f + 0.48f * (float)rng.NextDouble());
                _builders[Foliage].AddBeam(top, ridge, 0.18f, Shade(1.45f, rng));
                _builders[Foliage].AddGrassBlade(ridge, tip, 0.48f, Shade(1.24f, rng));
                var feather = Vector3.Cross(outward, Vector3.up);
                for (int j = 0; j < 4; j++)
                {
                    float blend = (j + 1f) / 5f;
                    var point = Vector3.Lerp(ridge, tip, blend);
                    _builders[Foliage].AddGrassBlade(point, point + outward * 0.30f + feather * 0.38f,
                        0.16f, Shade(1.28f, rng));
                    _builders[Foliage].AddGrassBlade(point, point + outward * 0.30f - feather * 0.38f,
                        0.16f, Shade(1.28f, rng));
                }
            }
        }

        // Tree: varied Mediterranean oak & Italian cypress silhouettes with root flare,
        // spreading boughs and layered sunlit foliage crowns above head height.
        private void AddTree(BattlefieldDefinition.Structure s, float ground, System.Random rng)
        {
            float r = Mathf.Max(0.15f, s.Radius);
            float h = Mathf.Max(2.8f, s.Height);
            var c = new Vector3(s.Position.x, ground, s.Position.y);
            var timber = _builders[Timber];
            var foliage = _builders[Foliage];
            int detail = GameSettings.SceneryDetail;
            bool cypress = rng.NextDouble() < 0.28;

            // Root flare + tapered trunk.
            timber.AddTaperedCylinder(c, r * 1.12f, r * 0.85f, h * 0.14f, 7, Shade(0.76f, rng));
            float trunkTop = h * (cypress ? 0.72f : 0.56f);
            timber.AddTaperedCylinder(c, r * 0.88f, r * 0.48f, trunkTop, 7, Shade(0.88f, rng));

            if (cypress)
            {
                // Tall slender Mediterranean cypress (tiered conical crown).
                int tiers = detail >= 2 ? 5 : 4;
                for (int t = 0; t < tiers; t++)
                {
                    float frac = t / (float)(tiers - 1);
                    float y = Mathf.Lerp(Mathf.Max(2.0f, h * 0.30f), h * 0.96f, frac);
                    float tr = r * Mathf.Lerp(1.35f, 0.38f, frac * frac);
                    foliage.AddBlob(c + Vector3.up * y, tr, 9, 5, 1.35f, 0.24f, rng,
                        Shade(Mathf.Lerp(0.78f, 1.12f, frac), rng));
                }
                return;
            }

            int branches = detail >= 2 ? 5 : 3;
            for (int i = 0; i < branches; i++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0) + i * (6.28f / branches);
                float len = r * (2.3f + 1.4f * (float)rng.NextDouble());
                float rise = h * 0.26f;
                var dir = new Vector3(Mathf.Cos(ang), rise / len, Mathf.Sin(ang)).normalized;
                var start = c + Vector3.up * Mathf.Max(trunkTop * 0.88f, 1.90f);
                var tip = start + dir * len;
                timber.AddBeam(start, tip, r * 0.24f, Shade(0.80f, rng));
                // Foliated cluster anchored at each bough tip for broad natural canopy.
                float cr = r * (1.05f + 0.75f * (float)rng.NextDouble());
                foliage.AddBlob(tip + Vector3.up * (cr * 0.25f), cr, 9, 5, 0.58f, 0.28f, rng,
                    Shade(0.92f + 0.16f * (i % 2), rng));
            }

            // Central upper sunlit crown dome.
            int topBlobs = detail >= 2 ? 4 : 2;
            for (int i = 0; i < topBlobs; i++)
            {
                float cr = r * (1.15f + 0.85f * (float)rng.NextDouble());
                float cy = Mathf.Max(h * (0.78f + 0.18f * (float)rng.NextDouble()) - cr * 0.45f, 2.2f + cr * 0.45f);
                var cc = c + new Vector3(
                    ((float)rng.NextDouble() - 0.5f) * r * 1.5f,
                    cy,
                    ((float)rng.NextDouble() - 0.5f) * r * 1.5f);
                foliage.AddBlob(cc, cr, 10, 5, 0.56f, 0.28f, rng, Shade(1.06f, rng));
            }
        }

        // Rock: irregular faceted boulder. The base ring sits exactly on the blocker circle and
        // the upper rings are jittered but never wider, so the silhouette matches the sim.
        private void AddRock(BattlefieldDefinition.Structure s, float ground, System.Random rng)
        {
            float r = Mathf.Max(0.2f, s.Radius);
            float h = Mathf.Max(0.6f, s.Height);
            var c = new Vector3(s.Position.x, ground, s.Position.y);
            _builders[Rock].AddBoulder(c, r, h, 7, 0.3f, rng, Shade(0.95f, rng));
        }

        // Fortified curtain wall: coursed masonry with projecting parapet walkway and battlement merlons.
        private void AddWall(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float len = (alongX ? half.x : half.y) * 2f;
            float thick = (alongX ? half.y : half.x) * 2f;
            float h = Mathf.Max(1.2f, s.Height);
            float footing = Footing(terrain, s, 0.14f);

            var stone = _builders[Stone];
            float bodyH = h * 0.80f;
            int courses = 4;
            int blocks = Mathf.Max(2, Mathf.RoundToInt(len / 1.6f));
            float blockLen = len / blocks;
            for (int c = 0; c < courses; c++)
            {
                float courseH = bodyH / courses;
                for (int i = 0; i < blocks; i++)
                {
                    float along = -len * 0.5f + (i + 0.5f) * blockLen;
                    float inset = ((float)rng.NextDouble() - 0.5f) * 0.05f;
                    var center = alongX
                        ? new Vector3(s.Position.x + along, footing + c * courseH + courseH * 0.5f, s.Position.y)
                        : new Vector3(s.Position.x, footing + c * courseH + courseH * 0.5f, s.Position.y + along);
                    var size = alongX
                        ? new Vector3(blockLen - 0.04f, courseH, thick - inset)
                        : new Vector3(thick - inset, courseH, blockLen - 0.04f);
                    stone.AddBox(center, size, Quaternion.identity, Shade(0.88f + 0.06f * (c % 2), rng));
                }
            }
            // Battered stone plinth base so walls sit planted into the terrain.
            var plinthSize = alongX ? new Vector3(len + 0.12f, 0.42f, thick + 0.38f) : new Vector3(thick + 0.38f, 0.42f, len + 0.12f);
            stone.AddBox(new Vector3(s.Position.x, footing + 0.21f, s.Position.y),
                plinthSize, Quaternion.identity, Shade(0.76f, rng));
            // Parapet cornice ledge + alternating battlement merlons along the crest.
            var corniceSize = alongX ? new Vector3(len, 0.18f, thick + 0.22f) : new Vector3(thick + 0.22f, 0.18f, len);
            stone.AddBox(new Vector3(s.Position.x, footing + bodyH + 0.09f, s.Position.y),
                corniceSize, Quaternion.identity, Shade(1.02f, rng));
            float merlonH = h * 0.24f;
            int merlons = Mathf.Max(2, Mathf.RoundToInt(len / 1.45f));
            float step = len / merlons;
            for (int i = 0; i < merlons; i += 2)
            {
                float along = -len * 0.5f + (i + 0.5f) * step;
                var mc = alongX
                    ? new Vector3(s.Position.x + along, footing + bodyH + 0.18f + merlonH * 0.5f, s.Position.y)
                    : new Vector3(s.Position.x, footing + bodyH + 0.18f + merlonH * 0.5f, s.Position.y + along);
                var ms = alongX ? new Vector3(step * 0.92f, merlonH, thick * 0.55f) : new Vector3(thick * 0.55f, merlonH, step * 0.92f);
                stone.AddBox(mc, ms, Quaternion.identity, Shade(0.95f, rng));
            }
            AddRubble(s, footing, 0.24f, 3, rng);
        }

        // Siege gate: two timber leaves with iron bands. The whole footprint is a sim blocker
        // while intact; the siege view skips this structure once the gate is breached.
        private void AddGate(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float width = (alongX ? half.x : half.y) * 2f;
            float thick = (alongX ? half.y : half.x) * 2f;
            float h = Mathf.Max(1.5f, s.Height);
            float footing = Footing(terrain, s, 0.1f);
            var timber = _builders[Timber];
            var iron = _builders[Stone];

            for (int leaf = 0; leaf < 2; leaf++)
            {
                float along = (leaf == 0 ? -0.25f : 0.25f) * width;
                var center = alongX
                    ? new Vector3(s.Position.x + along, footing + h * 0.5f, s.Position.y)
                    : new Vector3(s.Position.x, footing + h * 0.5f, s.Position.y + along);
                var size = alongX
                    ? new Vector3(width * 0.48f, h, thick)
                    : new Vector3(thick, h, width * 0.48f);
                timber.AddBox(center, size, Quaternion.identity, Shade(0.85f, rng));

                // Two horizontal bands and three vertical straps read as reinforced doors.
                for (int band = 1; band <= 2; band++)
                {
                    float by = footing + h * band / 3f;
                    var bandSize = alongX
                        ? new Vector3(size.x * 0.92f, 0.16f, thick * 1.12f)
                        : new Vector3(thick * 1.12f, 0.16f, size.z * 0.92f);
                    iron.AddBox(center + Vector3.up * (by - center.y), bandSize,
                        Quaternion.identity, Shade(0.62f, rng));
                }
                for (int strap = -1; strap <= 1; strap++)
                {
                    float offset = strap * size.x * 0.28f * (alongX ? 1f : 0f);
                    float zOffset = strap * size.z * 0.28f * (alongX ? 0f : 1f);
                    var strapSize = alongX
                        ? new Vector3(0.14f, h * 0.92f, thick * 1.14f)
                        : new Vector3(thick * 1.14f, h * 0.92f, 0.14f);
                    iron.AddBox(center + new Vector3(offset, 0f, zOffset), strapSize,
                        Quaternion.identity, Shade(0.58f, rng));
                }
            }

            // Monumental stone gatehouse piers, battlements, lintel, and twin banners flanking the big wooden doors.
            var stone = _builders[Stone];
            var banner = _builders[Banner];
            for (int side = -1; side <= 1; side += 2)
            {
                float offset = side * width * 0.52f;
                var jambCenter = alongX
                    ? new Vector3(s.Position.x + offset, footing + h * 0.62f, s.Position.y)
                    : new Vector3(s.Position.x, footing + h * 0.62f, s.Position.y + offset);
                var jambSize = alongX
                    ? new Vector3(1.35f, h * 1.24f, thick * 2.15f)
                    : new Vector3(thick * 2.15f, h * 1.24f, 1.35f);
                stone.AddBox(jambCenter, jambSize, Quaternion.identity, Shade(0.84f, rng));

                var poleBase = jambCenter + Vector3.up * (h * 0.62f);
                var poleTop = poleBase + Vector3.up * 2.2f;
                timber.AddBeam(poleBase, poleTop, 0.06f, Shade(0.70f, rng));
                var hi = poleTop - Vector3.up * 0.10f;
                var lo = poleTop - Vector3.up * 0.95f;
                var sideV = (alongX ? Vector3.right : Vector3.forward) * 0.55f;
                banner.AddQuad(hi, lo, lo + sideV, hi + sideV, Shade(0.95f, rng));
                banner.AddQuad(lo, hi, hi + sideV, lo + sideV, Shade(0.85f, rng));
            }
            var lintelCenter = new Vector3(s.Position.x, footing + h * 1.14f, s.Position.y);
            var lintelSize = alongX
                ? new Vector3(width + 2.8f, 0.72f, thick * 2.2f)
                : new Vector3(thick * 2.2f, 0.72f, width + 2.8f);
            stone.AddBox(lintelCenter, lintelSize, Quaternion.identity, Shade(0.90f, rng));
            var thresholdSize = alongX
                ? new Vector3(width + 2.2f, 0.28f, thick * 2.2f)
                : new Vector3(thick * 2.2f, 0.28f, width + 2.2f);
            stone.AddBox(new Vector3(s.Position.x, footing + 0.14f, s.Position.y),
                thresholdSize, Quaternion.identity, Shade(0.76f, rng));
        }

        // Fence: posts and two rails along the long axis of the rect.
        private void AddFence(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float len = (alongX ? half.x : half.y) * 2f;
            float h = Mathf.Max(0.7f, s.Height);
            float footing = Footing(terrain, s, 0.08f);

            var timber = _builders[Timber];
            int posts = Mathf.Max(2, Mathf.RoundToInt(len / 1.6f));
            for (int i = 0; i < posts; i++)
            {
                float t = posts == 1 ? 0.5f : i / (float)(posts - 1);
                float along = -len * 0.5f + t * len;
                float ph = h * (0.92f + 0.12f * (float)rng.NextDouble());
                var center = alongX
                    ? new Vector3(s.Position.x + along, footing + ph * 0.5f, s.Position.y)
                    : new Vector3(s.Position.x, footing + ph * 0.5f, s.Position.y + along);
                timber.AddBox(center, new Vector3(0.14f, ph, 0.14f), Quaternion.identity, Shade(0.85f, rng));
            }
            for (int r = 0; r < 2; r++)
            {
                float y = footing + h * (0.38f + 0.42f * r);
                var a = alongX
                    ? new Vector3(s.Position.x - len * 0.5f, y, s.Position.y)
                    : new Vector3(s.Position.x, y, s.Position.y - len * 0.5f);
                var b = alongX
                    ? new Vector3(s.Position.x + len * 0.5f, y, s.Position.y)
                    : new Vector3(s.Position.x, y, s.Position.y + len * 0.5f);
                timber.AddBeam(a, b, 0.09f, Shade(0.8f, rng));
            }
        }

        // Palisade: a row of sharpened stakes bound by two rails, with a little height variation.
        private void AddPalisade(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float len = (alongX ? half.x : half.y) * 2f;
            float h = Mathf.Max(1.4f, s.Height);
            float footing = Footing(terrain, s, 0.1f);
            var timber = _builders[Timber];

            int stakes = Mathf.Max(4, Mathf.RoundToInt(len / 0.42f));
            for (int i = 0; i < stakes; i++)
            {
                float along = -len * 0.5f + (i + 0.5f) * (len / stakes);
                float sh = h * (0.9f + 0.16f * (float)rng.NextDouble());
                float lean = ((float)rng.NextDouble() - 0.5f) * 0.06f;
                var basePos = alongX
                    ? new Vector3(s.Position.x + along, footing, s.Position.y + lean)
                    : new Vector3(s.Position.x + lean, footing, s.Position.y + along);
                timber.AddTaperedCylinder(basePos, 0.13f, 0.035f, sh, 5, Shade(0.82f, rng));
            }
            for (int r = 0; r < 2; r++)
            {
                float y = footing + h * (0.30f + 0.36f * r);
                var a = alongX
                    ? new Vector3(s.Position.x - len * 0.5f, y, s.Position.y)
                    : new Vector3(s.Position.x, y, s.Position.y - len * 0.5f);
                var b = alongX
                    ? new Vector3(s.Position.x + len * 0.5f, y, s.Position.y)
                    : new Vector3(s.Position.x, y, s.Position.y + len * 0.5f);
                timber.AddBeam(a, b, 0.10f, Shade(0.72f, rng));
            }
        }

        // Tent: canvas cone on a pole with a dark doorway.
        private void AddTent(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            float ground = terrain.SampleHeight(s.Position);
            float r = Mathf.Max(0.9f, s.Radius);
            float h = Mathf.Max(1.5f, s.Height);
            var canvas = _builders[Canvas];
            var timber = _builders[Timber];
            var basePos = new Vector3(s.Position.x, ground, s.Position.y);
            canvas.AddTaperedCylinder(basePos, r, 0.07f, h, 8, Shade(0.92f, rng));
            timber.AddBeam(basePos, basePos + new Vector3(0f, h + 0.35f, 0f), 0.07f, Shade(0.75f, rng));

            float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            var door = basePos + dir * (r * 0.93f) + new Vector3(0f, h * 0.22f, 0f);
            timber.AddBox(door, new Vector3(0.34f, h * 0.44f, 0.06f),
                Quaternion.LookRotation(dir, Vector3.up), Shade(0.45f, rng));
        }

        // Fortified camp: stake ring with a gate gap, three tents, a fire and two standards.
        private void AddCamp(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            float ground = terrain.SampleHeight(s.Position);
            float r = Mathf.Max(3f, s.Radius);
            var center = new Vector3(s.Position.x, ground, s.Position.y);
            var timber = _builders[Timber];

            int stakes = Mathf.Max(18, Mathf.RoundToInt(2f * Mathf.PI * r / 0.55f));
            float gate = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            for (int i = 0; i < stakes; i++)
            {
                float a = i / (float)stakes * Mathf.PI * 2f;
                if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, gate * Mathf.Rad2Deg)) < 22f) continue;
                float sh = 1.9f + 0.35f * (float)rng.NextDouble();
                timber.AddTaperedCylinder(center + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r),
                    0.13f, 0.035f, sh, 5, Shade(0.8f, rng));
            }
            const int rails = 24;
            for (int i = 0; i < rails; i++)
            {
                float a0 = i / (float)rails * Mathf.PI * 2f;
                float a1 = (i + 1) / (float)rails * Mathf.PI * 2f;
                float mid = (a0 + a1) * 0.5f * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(mid, gate * Mathf.Rad2Deg)) < 24f) continue;
                timber.AddBeam(center + new Vector3(Mathf.Cos(a0) * r, 1.25f, Mathf.Sin(a0) * r),
                    center + new Vector3(Mathf.Cos(a1) * r, 1.25f, Mathf.Sin(a1) * r), 0.09f, Shade(0.7f, rng));
            }

            for (int t = 0; t < 3; t++)
            {
                float a = gate + Mathf.PI + (t - 1) * 1.15f;
                AddTent(new BattlefieldDefinition.Structure
                {
                    Kind = BattlefieldDefinition.Structure.StructureKind.Tent,
                    Position = s.Position + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (r * 0.46f),
                    Radius = 1.05f, Height = 1.85f,
                }, terrain, rng);
            }

            for (int i = 0; i < 7; i++)
            {
                float a = i / 7f * Mathf.PI * 2f;
                _builders[Rock].AddBoulder(center + new Vector3(Mathf.Cos(a) * 0.42f, 0f, Mathf.Sin(a) * 0.42f),
                    0.13f, 0.11f, 5, 0.35f, rng, Shade(0.8f, rng));
            }
            for (int i = 0; i < 3; i++)
            {
                float a = i / 3f * Mathf.PI;
                var off = new Vector3(Mathf.Cos(a) * 0.34f, 0f, Mathf.Sin(a) * 0.34f);
                timber.AddBeam(center + off + new Vector3(0f, 0.06f, 0f),
                    center - off + new Vector3(0f, 0.16f, 0f), 0.07f, Shade(0.45f, rng));
            }

            var banner = _builders[Banner];
            for (int i = 0; i < 2; i++)
            {
                float a = gate + 0.5f + i * 0.45f;
                var basePos = center + new Vector3(Mathf.Cos(a) * (r * 0.82f), 0f, Mathf.Sin(a) * (r * 0.82f));
                var top = basePos + new Vector3(0f, 3.4f, 0f);
                timber.AddBeam(basePos, top, 0.07f, Shade(0.7f, rng));
                var side = new Vector3(Mathf.Cos(a + 1.57f), 0f, Mathf.Sin(a + 1.57f)) * 0.42f;
                var hi = top - new Vector3(0f, 0.1f, 0f);
                var lo = top - new Vector3(0f, 0.95f, 0f);
                banner.AddQuad(hi, lo, lo + side, hi + side, Shade(0.95f, rng));
                banner.AddQuad(lo, hi, hi + side, lo + side, Shade(0.85f, rng));
            }
        }

        // Mediterranean / Rome-II style urban house: 3 distinct variants (Domus, 2-story Insula, Shopfront)
        // with warm plaster walls, terracotta tiled roofs, timber framing, shutters and crates.
        private void AddHouse(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            int variant = rng.Next(3); // 0 = Domus, 1 = tall 2-story Insula, 2 = Merchant Shopfront
            float h = Mathf.Max(2.4f, s.Height) * (variant == 1 ? 1.48f : variant == 2 ? 1.12f : 1.0f);
            float footing = Footing(terrain, s, 0.12f);
            var center = new Vector3(s.Position.x, footing, s.Position.y);
            var stone = _builders[Stone];
            var timber = _builders[Timber];
            var roof = _builders[Terracotta];

            float wallH = h * (variant == 1 ? 0.72f : 0.62f);
            stone.AddBox(center + new Vector3(0f, 0.18f, 0f),
                new Vector3(half.x * 2f + 0.18f, 0.36f, half.y * 2f + 0.18f), Quaternion.identity, Shade(0.78f, rng));
            stone.AddBox(center + new Vector3(0f, wallH * 0.5f, 0f),
                new Vector3(half.x * 2f, wallH, half.y * 2f), Quaternion.identity, Shade(0.98f, rng));

            if (variant == 1)
            {
                // Mid-floor timber belt & upper shuttered windows on 2-story Roman insula
                timber.AddBox(center + new Vector3(0f, wallH * 0.52f, 0f),
                    new Vector3(half.x * 2.08f, 0.16f, half.y * 2.08f), Quaternion.identity, Shade(0.62f, rng));
                for (int side = -1; side <= 1; side += 2)
                {
                    var uWin = alongX
                        ? new Vector3(center.x + side * half.x * 0.48f, footing + wallH * 0.78f, center.z + half.y + 0.03f)
                        : new Vector3(center.x + half.x + 0.03f, footing + wallH * 0.78f, center.z + side * half.y * 0.48f);
                    var uSz = alongX ? new Vector3(0.40f, 0.46f, 0.06f) : new Vector3(0.06f, 0.46f, 0.40f);
                    timber.AddBox(uWin, uSz, Quaternion.identity, Shade(0.36f, rng));
                }
            }
            else if (variant == 2)
            {
                // Canvas shop awning projecting over the street front
                var awningPos = alongX
                    ? new Vector3(center.x, footing + wallH * 0.56f, center.z + half.y + 0.42f)
                    : new Vector3(center.x + half.x + 0.42f, footing + wallH * 0.56f, center.z);
                var awningSz = alongX ? new Vector3(half.x * 1.6f, 0.09f, 0.85f) : new Vector3(0.85f, 0.09f, half.y * 1.6f);
                _builders[Canvas].AddBox(awningPos, awningSz, Quaternion.identity, Shade(0.95f, rng));
            }

            float y0 = footing + wallH;
            float y1 = footing + h;
            float over = 0.28f;
            float rx = half.x + over, rz = half.y + over;
            if (alongX)
            {
                var a = new Vector3(center.x - rx, y0, center.z - rz);
                var b = new Vector3(center.x + rx, y0, center.z - rz);
                var c = new Vector3(center.x + rx, y1, center.z);
                var d = new Vector3(center.x - rx, y1, center.z);
                var e = new Vector3(center.x - rx, y0, center.z + rz);
                var f = new Vector3(center.x + rx, y0, center.z + rz);
                roof.AddQuad(a, b, c, d, Shade(0.96f, rng));
                roof.AddQuad(b, a, d, c, Shade(0.82f, rng));
                roof.AddQuad(f, e, d, c, Shade(0.92f, rng));
                roof.AddQuad(e, f, c, d, Shade(0.78f, rng));
                stone.AddTriFlat(new Vector3(center.x - half.x, y0, center.z - half.y),
                    new Vector3(center.x - half.x, y0, center.z + half.y),
                    new Vector3(center.x - half.x, y1, center.z), Shade(0.94f, rng));
                stone.AddTriFlat(new Vector3(center.x - half.x, y0, center.z + half.y),
                    new Vector3(center.x - half.x, y0, center.z - half.y),
                    new Vector3(center.x - half.x, y1, center.z), Shade(0.94f, rng));
                stone.AddTriFlat(new Vector3(center.x + half.x, y0, center.z + half.y),
                    new Vector3(center.x + half.x, y0, center.z - half.y),
                    new Vector3(center.x + half.x, y1, center.z), Shade(0.94f, rng));
                stone.AddTriFlat(new Vector3(center.x + half.x, y0, center.z - half.y),
                    new Vector3(center.x + half.x, y0, center.z + half.y),
                    new Vector3(center.x + half.x, y1, center.z), Shade(0.94f, rng));
            }
            else
            {
                var a = new Vector3(center.x - rx, y0, center.z - rz);
                var b = new Vector3(center.x - rx, y0, center.z + rz);
                var c = new Vector3(center.x, y1, center.z + rz);
                var d = new Vector3(center.x, y1, center.z - rz);
                var e = new Vector3(center.x + rx, y0, center.z - rz);
                var f = new Vector3(center.x + rx, y0, center.z + rz);
                roof.AddQuad(b, a, d, c, Shade(0.96f, rng));
                roof.AddQuad(a, b, c, d, Shade(0.82f, rng));
                roof.AddQuad(e, f, c, d, Shade(0.92f, rng));
                roof.AddQuad(f, e, d, c, Shade(0.78f, rng));
                stone.AddTriFlat(new Vector3(center.x - half.x, y0, center.z - half.y),
                    new Vector3(center.x + half.x, y0, center.z - half.y),
                    new Vector3(center.x, y1, center.z - half.y), Shade(0.92f, rng));
                stone.AddTriFlat(new Vector3(center.x + half.x, y0, center.z - half.y),
                    new Vector3(center.x - half.x, y0, center.z - half.y),
                    new Vector3(center.x, y1, center.z - half.y), Shade(0.92f, rng));
                stone.AddTriFlat(new Vector3(center.x + half.x, y0, center.z + half.y),
                    new Vector3(center.x - half.x, y0, center.z + half.y),
                    new Vector3(center.x, y1, center.z + half.y), Shade(0.92f, rng));
                stone.AddTriFlat(new Vector3(center.x - half.x, y0, center.z + half.y),
                    new Vector3(center.x + half.x, y0, center.z + half.y),
                    new Vector3(center.x, y1, center.z + half.y), Shade(0.92f, rng));
            }

            // Door, shuttered windows, timber corner posts, ridge beam and stone chimney.
            var doorPos = alongX
                ? new Vector3(center.x, footing + 0.58f, center.z + half.y + 0.03f)
                : new Vector3(center.x + half.x + 0.03f, footing + 0.58f, center.z);
            var doorSize = alongX ? new Vector3(0.56f, 1.16f, 0.08f) : new Vector3(0.08f, 1.16f, 0.56f);
            timber.AddBox(doorPos, doorSize, Quaternion.identity, Shade(0.45f, rng));
            // Shuttered windows on both sides of the facade
            for (int side = -1; side <= 1; side += 2)
            {
                var winPos = alongX
                    ? new Vector3(center.x + side * half.x * 0.52f, footing + wallH * 0.62f, center.z + half.y + 0.03f)
                    : new Vector3(center.x + half.x + 0.03f, footing + wallH * 0.62f, center.z + side * half.y * 0.52f);
                var winSize = alongX ? new Vector3(0.38f, 0.42f, 0.06f) : new Vector3(0.06f, 0.42f, 0.38f);
                timber.AddBox(winPos, winSize, Quaternion.identity, Shade(0.38f, rng));
            }
            // Timber corner beams
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                timber.AddBox(new Vector3(center.x + sx * half.x, footing + wallH * 0.5f, center.z + sz * half.y),
                    new Vector3(0.14f, wallH, 0.14f), Quaternion.identity, Shade(0.58f, rng));
            // Door lintel + stacked supply crates beside the entrance for lived-in city detail
            var lintelPos = doorPos + Vector3.up * 0.64f;
            var lintelSz = alongX ? new Vector3(0.76f, 0.14f, 0.16f) : new Vector3(0.16f, 0.14f, 0.76f);
            timber.AddBox(lintelPos, lintelSz, Quaternion.identity, Shade(0.55f, rng));
            if (rng.NextDouble() < 0.55)
            {
                var cratePos = alongX
                    ? new Vector3(center.x + half.x * 0.68f, footing + 0.24f, center.z + half.y + 0.28f)
                    : new Vector3(center.x + half.x + 0.28f, footing + 0.24f, center.z + half.y * 0.68f);
                timber.AddBox(cratePos, new Vector3(0.46f, 0.44f, 0.46f), Quaternion.identity, Shade(0.72f, rng));
            }
            // Ridge beam + chimney
            var r0 = alongX ? new Vector3(center.x - rx, y1, center.z) : new Vector3(center.x, y1, center.z - rz);
            var r1 = alongX ? new Vector3(center.x + rx, y1, center.z) : new Vector3(center.x, y1, center.z + rz);
            timber.AddBeam(r0, r1, 0.10f, Shade(0.65f, rng));
            stone.AddBox(new Vector3(center.x + (alongX ? half.x * 0.5f : 0f), y1 + 0.12f,
                center.z + (alongX ? 0f : half.y * 0.5f)),
                new Vector3(0.36f, 0.78f, 0.36f), Quaternion.identity, Shade(0.85f, rng));
        }

        // Fortified watchtower: battered stone shaft, projecting crenellated parapet, timber roof deck and banner.
        private void AddTower(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            float h = Mathf.Max(2.5f, s.Height);
            float footing = Footing(terrain, s, 0.15f);
            var stone = _builders[Stone];
            var timber = _builders[Timber];
            var banner = _builders[Banner];

            float shaftH = h * 0.84f;
            int courses = 5;
            for (int c = 0; c < courses; c++)
            {
                float t = c / (float)courses;
                float scale = Mathf.Lerp(1.02f, 0.88f, t);
                float courseH = shaftH / courses;
                float y = footing + c * courseH + courseH * 0.5f;
                stone.AddBox(new Vector3(s.Position.x, y, s.Position.y),
                    new Vector3(half.x * 2f * scale, courseH, half.y * 2f * scale),
                    Quaternion.identity, Shade(0.86f + 0.06f * (c % 2), rng));
            }
            // Battered stone base plinth + dark arrow-slit embrasures on all 4 faces.
            stone.AddBox(new Vector3(s.Position.x, footing + 0.24f, s.Position.y),
                new Vector3(half.x * 2.22f, 0.48f, half.y * 2.22f), Quaternion.identity, Shade(0.74f, rng));
            float slitY = footing + shaftH * 0.62f;
            float sxSlit = half.x * 0.93f;
            float szSlit = half.y * 0.93f;
            timber.AddBox(new Vector3(s.Position.x, slitY, s.Position.y + szSlit), new Vector3(0.16f, 0.72f, 0.08f), Quaternion.identity, Shade(0.28f, rng));
            timber.AddBox(new Vector3(s.Position.x, slitY, s.Position.y - szSlit), new Vector3(0.16f, 0.72f, 0.08f), Quaternion.identity, Shade(0.28f, rng));
            timber.AddBox(new Vector3(s.Position.x + sxSlit, slitY, s.Position.y), new Vector3(0.08f, 0.72f, 0.16f), Quaternion.identity, Shade(0.28f, rng));
            timber.AddBox(new Vector3(s.Position.x - sxSlit, slitY, s.Position.y), new Vector3(0.08f, 0.72f, 0.16f), Quaternion.identity, Shade(0.28f, rng));
            // Projecting parapet cornice + 4 corner merlons + timber fighting platform.
            float topY = footing + shaftH;
            float px = half.x * 1.02f, pz = half.y * 1.02f;
            stone.AddBox(new Vector3(s.Position.x, topY + 0.14f, s.Position.y),
                new Vector3(px * 2f, 0.28f, pz * 2f), Quaternion.identity, Shade(1.02f, rng));
            timber.AddBox(new Vector3(s.Position.x, topY + 0.30f, s.Position.y),
                new Vector3(px * 1.75f, 0.10f, pz * 1.75f), Quaternion.identity, Shade(0.75f, rng));
            float merlonH = h * 0.16f;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                stone.AddBox(new Vector3(s.Position.x + sx * (px - 0.26f), topY + 0.28f + merlonH * 0.5f,
                        s.Position.y + sz * (pz - 0.26f)),
                    new Vector3(0.52f, merlonH, 0.52f), Quaternion.identity, Shade(0.96f, rng));
            // Garrison standard flying from the tower top.
            var poleBase = new Vector3(s.Position.x + px * 0.55f, topY + 0.30f, s.Position.y);
            var poleTop = poleBase + Vector3.up * 2.4f;
            timber.AddBeam(poleBase, poleTop, 0.06f, Shade(0.72f, rng));
            var hi = poleTop - Vector3.up * 0.08f;
            var lo = poleTop - Vector3.up * 0.85f;
            var sideV = Vector3.right * 0.52f;
            banner.AddQuad(hi, lo, lo + sideV, hi + sideV, Shade(0.95f, rng));
            banner.AddQuad(lo, hi, hi + sideV, lo + sideV, Shade(0.85f, rng));
            AddRubble(s, footing, 0.26f, 3, rng);
        }

        private void AddStoneBridge(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            var half = s.RectHalfExtent;
            var stone = _builders[Stone];
            int courses = Mathf.CeilToInt(half.y * 4f);
            float run = 2f * half.y / courses;
            for (int row = 0; row < courses; row++)
            {
                float z = s.Position.y - half.y + run * (row + 0.5f);
                float level = terrain.SampleHeight(new Vector2(s.Position.x, z));
                for (int pier = 0; pier < 7; pier++)
                {
                    float x = s.Position.x + ((pier + 0.5f) / 7f - 0.5f) * 2f * half.x;
                    stone.AddBox(new Vector3(x, level - 0.035f, z),
                        new Vector3(half.x * 2f / 7f - 0.018f, 0.13f, run - 0.014f),
                        Quaternion.identity, Shade(1.05f, rng));
                }

                for (int side = -1; side <= 1; side += 2)
                {
                    float x = s.Position.x + side * (half.x - 0.19f);
                    stone.AddBox(new Vector3(x, level + 0.22f, z), new Vector3(0.37f, 0.62f, run - 0.012f),
                        Quaternion.identity, Shade(0.89f, rng));
                    stone.AddBox(new Vector3(x, level + 0.58f, z), new Vector3(0.45f, 0.17f, run),
                        Quaternion.identity, Shade(1.04f, rng));
                    float relative = z - (s.Position.y - half.y);
                    float arch = Mathf.Clamp01(1f - Mathf.Abs(Mathf.Repeat(relative, 7f) - 3.5f) / 3.5f);
                    float depth = Mathf.Lerp(1.55f, 0.14f, Mathf.Sqrt(arch));
                    stone.AddBox(new Vector3(x, level - depth * 0.5f, z),
                        new Vector3(0.43f, depth, run), Quaternion.identity, Shade(0.73f, rng));
                }
            }

            for (int side = -1; side <= 1; side += 2)
            for (int end = -1; end <= 1; end += 2)
            {
                var post = s.Position + new Vector2(side * (half.x - 0.36f), end * (half.y - 0.42f));
                float ground = terrain.SampleHeight(post);
                stone.AddBox(new Vector3(post.x, ground + 0.52f, post.y),
                    new Vector3(0.73f, 1.10f, 0.73f), Quaternion.identity, Shade(1.1f, rng));
            }
        }

        // Bridge: timber deck with railings. The deck top follows the sampled ground height so
        // troops wading the passable ford under it are neither floating nor clipping the planks.
        private void AddBridge(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float span = (alongX ? half.x : half.y) * 2f;
            float width = (alongX ? half.y : half.x) * 2f;
            var timber = _builders[Timber];

            const int samples = 9;
            var profile = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)(samples - 1);
                float along = -span * 0.5f + t * span;
                profile[i] = terrain.SampleHeight(AxisPoint(s.Position, alongX, along));
            }
            for (int i = 1; i < samples - 1; i++)
                profile[i] = (profile[i - 1] + profile[i] * 2f + profile[i + 1]) * 0.25f;

            int planks = Mathf.Max(6, Mathf.RoundToInt(span / 0.42f));
            for (int p = 0; p < planks; p++)
            {
                float t = (p + 0.5f) / planks;
                float along = -span * 0.5f + t * span;
                // deck top sits just above the sampled ground so troops crossing the ford
                // neither sink into the planks nor float above them
                float y = ProfileAt(profile, t) - 0.02f;
                var center = AxisPoint3(s.Position, alongX, along, y);
                var size = alongX
                    ? new Vector3(span / planks * 0.88f, 0.12f, width)
                    : new Vector3(width, 0.12f, span / planks * 0.88f);
                timber.AddBox(center, size, Quaternion.identity, Shade(0.82f, rng));
            }

            float railH = 0.85f;
            int posts = Mathf.Max(2, Mathf.RoundToInt(span / 1.6f));
            for (int side = -1; side <= 1; side += 2)
            {
                float edge = side * (width * 0.5f - 0.1f);
                for (int i = 0; i < posts; i++)
                {
                    float t = posts == 1 ? 0.5f : i / (float)(posts - 1);
                    float along = -span * 0.5f + t * span;
                    float y = ProfileAt(profile, t);
                    var center = alongX
                        ? new Vector3(s.Position.x + along, y + railH * 0.5f, s.Position.y + edge)
                        : new Vector3(s.Position.x + edge, y + railH * 0.5f, s.Position.y + along);
                    timber.AddBox(center, new Vector3(0.12f, railH, 0.12f), Quaternion.identity, Shade(0.8f, rng));
                }
                for (int i = 0; i < samples - 1; i++)
                {
                    float t0 = i / (float)(samples - 1);
                    float t1 = (i + 1) / (float)(samples - 1);
                    float a0 = -span * 0.5f + t0 * span;
                    float a1 = -span * 0.5f + t1 * span;
                    float y0 = ProfileAt(profile, t0) + railH;
                    float y1 = ProfileAt(profile, t1) + railH;
                    var p0 = alongX
                        ? new Vector3(s.Position.x + a0, y0, s.Position.y + edge)
                        : new Vector3(s.Position.x + edge, y0, s.Position.y + a0);
                    var p1 = alongX
                        ? new Vector3(s.Position.x + a1, y1, s.Position.y + edge)
                        : new Vector3(s.Position.x + edge, y1, s.Position.y + a1);
                    timber.AddBeam(p0, p1, 0.1f, Shade(0.78f, rng));
                }
            }
        }

        // Barricade: sharpened stakes leaning over two beams, with rubble at the foot.
        private void AddBarricade(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float len = (alongX ? half.x : half.y) * 2f;
            float h = Mathf.Max(0.9f, s.Height);
            float footing = Footing(terrain, s, 0.1f);

            var timber = _builders[Timber];
            int stakes = Mathf.Max(4, Mathf.RoundToInt(len / 0.5f));
            for (int i = 0; i < stakes; i++)
            {
                float along = -len * 0.5f + (i + 0.5f) * len / stakes;
                float lean = (i % 2 == 0 ? 1f : -1f) * (18f + 12f * (float)rng.NextDouble());
                var rot = alongX ? AxisAngle(Vector3.forward, lean) : AxisAngle(Vector3.right, lean);
                var center = alongX
                    ? new Vector3(s.Position.x + along, footing + h * 0.5f, s.Position.y)
                    : new Vector3(s.Position.x, footing + h * 0.5f, s.Position.y + along);
                timber.AddBox(center, new Vector3(0.13f, h * 1.05f, 0.13f), rot, Shade(0.8f, rng));
            }
            for (int b = 0; b < 2; b++)
            {
                float y = footing + h * (0.36f + 0.34f * b);
                var a = alongX
                    ? new Vector3(s.Position.x - len * 0.5f, y, s.Position.y)
                    : new Vector3(s.Position.x, y, s.Position.y - len * 0.5f);
                var c = alongX
                    ? new Vector3(s.Position.x + len * 0.5f, y, s.Position.y)
                    : new Vector3(s.Position.x, y, s.Position.y + len * 0.5f);
                timber.AddBeam(a, c, 0.13f, Shade(0.75f, rng));
            }
            AddRubble(s, footing, 0.22f, 3, rng);
        }

        // Ford marker: a stony crossing of flat stepping stones with two marker posts. Kept low
        // so troops wading across never intersect the stones.
        private void AddFord(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float len = (alongX ? half.x : half.y) * 2f;
            float width = (alongX ? half.y : half.x) * 2f;
            float footing = Footing(terrain, s, 0.02f);

            var stone = _builders[Stone];
            int stones = Mathf.CeilToInt(len * width * 1.6f);
            for (int i = 0; i < stones; i++)
            {
                float along = ((float)rng.NextDouble() - 0.5f) * len * 0.96f;
                float across = ((float)rng.NextDouble() - 0.5f) * width * 0.90f;
                var p = alongX
                    ? s.Position + new Vector2(along, across)
                    : s.Position + new Vector2(across, along);
                float ground = terrain.SampleHeight(p);
                float radius = Mathf.Lerp(0.11f, 0.34f, (float)rng.NextDouble());
                stone.AddBoulder(new Vector3(p.x, ground - 0.017f, p.y), radius,
                    radius * 0.26f, 5, 0.38f, rng, Shade(0.84f, rng));
            }
            // marker posts at the two ends of the crossing
            var timber = _builders[Timber];
            for (int side = -1; side <= 1; side += 2)
            {
                float along = side * (len * 0.5f - 0.15f);
                float across = width * 0.45f;
                var center = alongX
                    ? new Vector3(s.Position.x + along, footing + 0.3f, s.Position.y + across)
                    : new Vector3(s.Position.x + across, footing + 0.3f, s.Position.y + along);
                timber.AddBox(center, new Vector3(0.1f, 0.6f, 0.1f), Quaternion.identity, Shade(0.8f, rng));
            }
        }

        // Ruin: a broken wall - the standing part keeps a jagged crest, the collapsed part is
        // choked with rubble so the sim blocker and the visible remains agree.
        private void AddRuin(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float len = (alongX ? half.x : half.y) * 2f;
            float thick = (alongX ? half.y : half.x) * 2f;
            float h = Mathf.Max(1f, s.Height);
            float footing = Footing(terrain, s, 0.12f);

            var stone = _builders[Stone];
            float standing = len * 0.62f;
            int courses = 3;
            int blocks = Mathf.Max(2, Mathf.RoundToInt(standing / 1.05f));
            float blockLen = standing / blocks;
            for (int c = 0; c < courses; c++)
            {
                float courseH = h / courses;
                for (int i = 0; i < blocks; i++)
                {
                    if (c == courses - 1 && (i % 2 == 1)) continue; // broken crest
                    float bh = courseH;
                    if (c == courses - 1) bh = courseH * (0.45f + 0.55f * (float)rng.NextDouble());
                    float along = -len * 0.5f + (i + 0.5f) * blockLen;
                    float inset = ((float)rng.NextDouble() - 0.5f) * 0.1f;
                    var center = alongX
                        ? new Vector3(s.Position.x + along, footing + c * courseH + bh * 0.5f, s.Position.y)
                        : new Vector3(s.Position.x, footing + c * courseH + bh * 0.5f, s.Position.y + along);
                    var size = alongX
                        ? new Vector3(blockLen - 0.08f, bh, thick - inset)
                        : new Vector3(thick - inset, bh, blockLen - 0.08f);
                    stone.AddBox(center, size, Quaternion.identity, Shade(0.88f, rng));
                }
            }
            AddRubble(s, footing, 0.4f, 6, rng);
        }

        // Loose stones at the foot of a structure. Always inside the blocker footprint so the
        // visible remains never reach past the sim blocker.
        private void AddRubble(BattlefieldDefinition.Structure s, float footing, float maxHeight, int count, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float len = (alongX ? half.x : half.y) * 2f;
            float thick = (alongX ? half.y : half.x) * 2f;
            var stone = _builders[Stone];
            for (int i = 0; i < count; i++)
            {
                float along = ((float)rng.NextDouble() - 0.5f) * len * 0.9f;
                float across = ((float)rng.NextDouble() - 0.5f) * thick * 0.7f;
                float size = 0.14f + 0.2f * (float)rng.NextDouble();
                float hh = size * (0.5f + 0.5f * (float)rng.NextDouble()) * maxHeight * 3f;
                var center = alongX
                    ? new Vector3(s.Position.x + along, footing + hh * 0.5f, s.Position.y + across)
                    : new Vector3(s.Position.x + across, footing + hh * 0.5f, s.Position.y + along);
                stone.AddBox(center, new Vector3(size, hh, size),
                    AxisAngle(Vector3.up, (float)rng.NextDouble() * 60f), Shade(0.82f, rng));
            }
        }

        // Lowest ground under a footprint, sunk slightly so nothing floats on a slope.
        private static float Footing(BattleTerrain terrain, BattlefieldDefinition.Structure s, float sink)
        {
            Vector2 half = s.RectHalfExtent;
            float min = terrain.SampleHeight(s.Position);
            min = Mathf.Min(min, terrain.SampleHeight(s.Position + new Vector2(half.x, half.y)));
            min = Mathf.Min(min, terrain.SampleHeight(s.Position - new Vector2(half.x, half.y)));
            min = Mathf.Min(min, terrain.SampleHeight(s.Position + new Vector2(half.x, -half.y)));
            min = Mathf.Min(min, terrain.SampleHeight(s.Position - new Vector2(half.x, -half.y)));
            return min - sink;
        }

        private static Vector2 AxisPoint(Vector2 center, bool alongX, float along)
            => alongX ? new Vector2(center.x + along, center.y) : new Vector2(center.x, center.y + along);

        private static Vector3 AxisPoint3(Vector2 center, bool alongX, float along, float y)
            => alongX
                ? new Vector3(center.x + along, y, center.y)
                : new Vector3(center.x, y, center.y + along);

        private static float ProfileAt(float[] profile, float t)
        {
            if (profile.Length == 1) return profile[0];
            float f = Mathf.Clamp01(t) * (profile.Length - 1);
            int i = Mathf.Min(profile.Length - 2, Mathf.FloorToInt(f));
            return Mathf.Lerp(profile[i], profile[i + 1], f - i);
        }

        // Per-vertex shade jitter. Kept below 1 so the terrain shader never mistakes a vertex
        // colour for "no colour stream" and swaps in its grass fallback.
        private static float Shade(float baseShade, System.Random rng)
            => Mathf.Clamp(baseShade + ((float)rng.NextDouble() - 0.5f) * 0.16f, 0.4f, 0.98f);

        // Rotation about an axis, built by hand: Quaternion.Euler is an engine call, and the
        // scenery geometry should stay deterministic and headless-testable.
        private static Quaternion AxisAngle(Vector3 axis, float degrees)
        {
            axis = axis.normalized;
            float half = degrees * Mathf.Deg2Rad * 0.5f;
            float s = Mathf.Sin(half);
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, Mathf.Cos(half));
        }

        // ---- mesh assembly --------------------------------------------------

        // Accumulates flat-shaded geometry for one material family.
        private sealed class MeshBuilder
        {
            private readonly List<Vector3> _v = new List<Vector3>();
            private readonly List<Vector3> _n = new List<Vector3>();
            private readonly List<Vector2> _uv = new List<Vector2>();
            private readonly List<Color> _c = new List<Color>();
            private readonly List<int> _t = new List<int>();

            public int VertexCount => _v.Count;
            public int TriangleCount => _t.Count / 3;

            public void Clear()
            {
                _v.Clear();
                _n.Clear();
                _uv.Clear();
                _c.Clear();
                _t.Clear();
            }

            private int AddVert(Vector3 p, Vector3 n, float shade)
            {
                _v.Add(p);
                _n.Add(n);
                _uv.Add(new Vector2(p.x * 0.25f, p.z * 0.25f));
                float s = Mathf.Clamp(shade, 0.35f, 0.98f);
                _c.Add(new Color(s, s, s, 1f));
                return _v.Count - 1;
            }

            private void AddTri(int a, int b, int c)
            {
                _t.Add(a);
                _t.Add(b);
                _t.Add(c);
            }

            // Winding: (b - a) x (c - a) is the outward face normal. Each triangle carries its
            // own vertices so a non-planar quad still shades flat and correctly.
            public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float shade)
            {
                AddTriFlat(a, b, c, shade);
                AddTriFlat(a, c, d, shade);
            }

            public void AddTriFlat(Vector3 a, Vector3 b, Vector3 c, float shade)
            {
                Vector3 cross = Vector3.Cross(b - a, c - a);
                if (cross.sqrMagnitude < 1e-8f) return; // collapsed triangle
                Vector3 n = cross.normalized;
                int ia = AddVert(a, n, shade);
                int ib = AddVert(b, n, shade);
                int ic = AddVert(c, n, shade);
                AddTri(ia, ib, ic);
            }

            public void AddBox(Vector3 center, Vector3 size, Quaternion rot, float shade)
            {
                Vector3 h = size * 0.5f;
                var c = new Vector3[8];
                for (int i = 0; i < 8; i++)
                    c[i] = center + rot * new Vector3(
                        (i & 1) == 0 ? -h.x : h.x,
                        (i & 2) == 0 ? -h.y : h.y,
                        (i & 4) == 0 ? -h.z : h.z);
                AddQuad(c[1], c[3], c[7], c[5], shade); // +X
                AddQuad(c[4], c[6], c[2], c[0], shade); // -X
                AddQuad(c[6], c[7], c[3], c[2], shade); // +Y
                AddQuad(c[0], c[1], c[5], c[4], shade); // -Y
                AddQuad(c[4], c[5], c[7], c[6], shade); // +Z
                AddQuad(c[1], c[0], c[2], c[3], shade); // -Z
            }

            // Square beam between two points. Built from an explicit basis instead of a
            // quaternion so the geometry stays deterministic and free of engine calls.
            public void AddBeam(Vector3 from, Vector3 to, float thickness, float shade)
            {
                Vector3 d = to - from;
                float len = d.magnitude;
                if (len < 0.001f) return;
                Vector3 axis = d / len;
                Vector3 side = Vector3.Cross(axis, Vector3.right);
                if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(axis, Vector3.forward);
                side = side.normalized;
                Vector3 up = Vector3.Cross(axis, side).normalized;
                float h = thickness * 0.5f;
                Vector3 a0 = from + side * h + up * h;
                Vector3 a1 = from - side * h + up * h;
                Vector3 a2 = from - side * h - up * h;
                Vector3 a3 = from + side * h - up * h;
                Vector3 b0 = to + side * h + up * h;
                Vector3 b1 = to - side * h + up * h;
                Vector3 b2 = to - side * h - up * h;
                Vector3 b3 = to + side * h - up * h;
                AddQuad(a0, a1, b1, b0, shade); // +up
                AddQuad(a2, a3, b3, b2, shade); // -up
                AddQuad(a0, b0, b3, a3, shade); // +side
                AddQuad(a1, a2, b2, b1, shade); // -side
                AddQuad(b0, b1, b2, b3, shade); // far cap
                AddQuad(a3, a2, a1, a0, shade); // near cap
            }

            // A single double-sided grass blade: a thin triangle from a base edge to a tip.
            // Two opposite windings keep it visible from any camera azimuth.
            public void AddGrassBlade(Vector3 basePos, Vector3 tip, float width, float shade)
            {
                Vector3 up = tip - basePos;
                Vector3 side = Vector3.Cross(up, Vector3.up);
                if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
                side = side.normalized * (width * 0.5f);
                Vector3 a = basePos - side, b = basePos + side;
                AddTriFlat(a, b, tip, shade);
                AddTriFlat(b, a, tip, shade);
            }

            // Tapered cylinder standing on the ground.
            public void AddTaperedCylinder(Vector3 baseCenter, float rBottom, float rTop, float height,
                int segments, float shade)
            {
                if (segments < 3) segments = 3;
                for (int s = 0; s < segments; s++)
                {
                    float a0 = s / (float)segments * Mathf.PI * 2f;
                    float a1 = (s + 1) / (float)segments * Mathf.PI * 2f;
                    Vector3 b0 = baseCenter + new Vector3(Mathf.Cos(a0) * rBottom, 0f, Mathf.Sin(a0) * rBottom);
                    Vector3 b1 = baseCenter + new Vector3(Mathf.Cos(a1) * rBottom, 0f, Mathf.Sin(a1) * rBottom);
                    Vector3 t0 = baseCenter + new Vector3(Mathf.Cos(a0) * rTop, height, Mathf.Sin(a0) * rTop);
                    Vector3 t1 = baseCenter + new Vector3(Mathf.Cos(a1) * rTop, height, Mathf.Sin(a1) * rTop);
                    AddQuad(b0, t0, t1, b1, shade);
                }
                Vector3 top = baseCenter + new Vector3(0f, height, 0f);
                var ring = new int[segments];
                for (int s = 0; s < segments; s++)
                {
                    float a = s / (float)segments * Mathf.PI * 2f;
                    ring[s] = AddVert(top + new Vector3(Mathf.Cos(a) * rTop, 0f, Mathf.Sin(a) * rTop),
                        Vector3.up, shade);
                }
                int cap = AddVert(top, Vector3.up, shade);
                for (int s = 0; s < segments; s++)
                    AddTri(cap, ring[(s + 1) % segments], ring[s]);
            }

            // Lumpy ellipsoid used for tree crowns.
            public void AddBlob(Vector3 center, float radius, int segments, int bands,
                float verticalSquash, float jitter, System.Random rng, float shade)
            {
                if (segments < 4) segments = 4;
                if (bands < 2) bands = 2;
                var rings = new List<int[]>();
                for (int b = 1; b < bands; b++)
                {
                    float phi = Mathf.PI * b / bands;
                    float y = -Mathf.Cos(phi) * radius * verticalSquash;
                    float rr = Mathf.Sin(phi) * radius;
                    var ring = new int[segments];
                    for (int s = 0; s < segments; s++)
                    {
                        float ang = s / (float)segments * Mathf.PI * 2f;
                        float j = 1f + ((float)rng.NextDouble() - 0.5f) * 2f * jitter;
                        var p = center + new Vector3(Mathf.Cos(ang) * rr * j, y, Mathf.Sin(ang) * rr * j);
                        var n = new Vector3(Mathf.Cos(ang) * rr, y, Mathf.Sin(ang) * rr).normalized;
                        ring[s] = AddVert(p, n, shade);
                    }
                    rings.Add(ring);
                }
                int bottom = AddVert(center - Vector3.up * (radius * verticalSquash), Vector3.down, shade);
                int top = AddVert(center + Vector3.up * (radius * verticalSquash), Vector3.up, shade);
                for (int s = 0; s < segments; s++)
                    AddTri(bottom, rings[0][s], rings[0][(s + 1) % segments]);
                for (int b = 0; b < rings.Count - 1; b++)
                {
                    for (int s = 0; s < segments; s++)
                    {
                        int s1 = (s + 1) % segments;
                        int a0 = rings[b][s], a1 = rings[b][s1];
                        int c0 = rings[b + 1][s], c1 = rings[b + 1][s1];
                        AddTri(a0, c0, c1);
                        AddTri(a0, c1, a1);
                    }
                }
                int last = rings.Count - 1;
                for (int s = 0; s < segments; s++)
                    AddTri(top, rings[last][(s + 1) % segments], rings[last][s]);
            }

            // Irregular faceted boulder. The widest (base) ring matches the sim blocker circle
            // exactly; the upper rings are jittered but never grow past it.
            public void AddBoulder(Vector3 baseCenter, float radius, float height, int segments,
                float jitter, System.Random rng, float shade)
            {
                if (segments < 5) segments = 5;
                int bands = 3;
                var levels = new float[] { 0f, 0.38f, 0.72f };
                var scales = new float[] { 1f, 0.86f, 0.5f };
                var ringPts = new List<Vector3[]>();
                for (int b = 0; b < bands; b++)
                {
                    var pts = new Vector3[segments];
                    for (int s = 0; s < segments; s++)
                    {
                        float ang = s / (float)segments * Mathf.PI * 2f + b * 0.31f;
                        float j = b == 0 ? 1f : 1f + ((float)rng.NextDouble() - 0.5f) * 2f * jitter;
                        // never wider than the blocker circle the boulder stands in
                        float rr = Mathf.Min(radius, radius * scales[b] * j);
                        pts[s] = baseCenter + new Vector3(
                            Mathf.Cos(ang) * rr, height * levels[b], Mathf.Sin(ang) * rr);
                    }
                    ringPts.Add(pts);
                }
                for (int b = 0; b < bands - 1; b++)
                {
                    for (int s = 0; s < segments; s++)
                    {
                        int s1 = (s + 1) % segments;
                        AddQuad(ringPts[b][s], ringPts[b + 1][s], ringPts[b + 1][s1], ringPts[b][s1], shade);
                    }
                }
                Vector3 apex = baseCenter + Vector3.up * height;
                var topRing = ringPts[bands - 1];
                for (int s = 0; s < segments; s++)
                {
                    int s1 = (s + 1) % segments;
                    Vector3 n = Vector3.Cross(topRing[s1] - apex, topRing[s] - apex).normalized;
                    int c = AddVert(apex, n, shade);
                    int a = AddVert(topRing[s], n, shade);
                    int b2 = AddVert(topRing[s1], n, shade);
                    AddTri(c, b2, a);
                }
            }

            public Mesh ToMesh(string meshName)
            {
                var m = new Mesh { name = meshName };
                if (_v.Count > 65535) m.indexFormat = IndexFormat.UInt32;
                m.SetVertices(_v);
                m.SetNormals(_n);
                m.SetUVs(0, _uv);
                m.SetColors(_c);
                m.SetTriangles(_t, 0);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
