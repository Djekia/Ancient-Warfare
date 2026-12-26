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
        public const int FamilyCount = 12; // stone, timber, foliage, rock, canvas, banner, terracotta, plaster, marble, iron, thatch, grass

        private const int Stone = 0;
        private const int Timber = 1; // pinned by TerrainRenderingRegressionTests
        private const int Foliage = 2;
        private const int Rock = 3;
        private const int Canvas = 4;
        private const int Banner = 5;
        private const int Terracotta = 6;
        private const int Plaster = 7;
        private const int Marble = 8;
        private const int Iron = 9;
        private const int Thatch = 10;
        public const int GroundCover = 11; // non-shadow-casting grass blades (massive shadow-pass win)

        private readonly MeshBuilder[] _builders =
        {
            new MeshBuilder(), new MeshBuilder(), new MeshBuilder(), new MeshBuilder(),
            new MeshBuilder(), new MeshBuilder(), new MeshBuilder(), new MeshBuilder(),
            new MeshBuilder(), new MeshBuilder(), new MeshBuilder(), new MeshBuilder()
        };

        private string _currentMapId = "";
        private bool _isDesertBiome;
        private bool _isTimberTown;

        // Rebuild all families for one map. Deterministic: the same map always yields the same
        // geometry.
        public void Build(BattlefieldDefinition def, BattleTerrain terrain, TerrainEffects effects = null,
            HashSet<int> skipStructureIndices = null)
        {
            BuildFiltered(def, terrain, effects, skipStructureIndices,
                includeGates: true, includeNonGates: true, includeGroundCover: true);
        }

        // Build only static non-gate scenery + ground cover (built once per map load).
        public void BuildStatic(BattlefieldDefinition def, BattleTerrain terrain, TerrainEffects effects = null)
        {
            BuildFiltered(def, terrain, effects, null,
                includeGates: false, includeNonGates: true, includeGroundCover: true);
        }

        // Build ONLY destructible siege gates (2-3 structures total) so breaching a gate mid-battle
        // updates the doorway in <0.5 ms without re-baking walls, trees, houses, or 121k grass tufts.
        public void BuildGatesOnly(BattlefieldDefinition def, BattleTerrain terrain,
            HashSet<int> breachedIndices = null)
        {
            BuildFiltered(def, terrain, null, breachedIndices,
                includeGates: true, includeNonGates: false, includeGroundCover: false);
        }

        private void BuildFiltered(BattlefieldDefinition def, BattleTerrain terrain, TerrainEffects effects,
            HashSet<int> skipStructureIndices, bool includeGates, bool includeNonGates, bool includeGroundCover)
        {
            Clear();
            if (def == null || terrain == null) return;
            _currentMapId = def.Id ?? "";
            _isDesertBiome = def.BaseSurface == BattlefieldDefinition.SurfaceType.Sand
                || _currentMapId == "desert" || _currentMapId == "desertoutpost"
                || _currentMapId == "zama" || _currentMapId == "gaugamela";
            _isTimberTown = _currentMapId == "hillfort";

            var rng = new System.Random(MapSeed(def));
            for (int i = 0; i < def.Structures.Count; i++)
            {
                var st = def.Structures[i];
                bool isGate = st != null && st.Kind == BattlefieldDefinition.Structure.StructureKind.Gate;
                if (isGate && !includeGates) continue;
                if (!isGate && !includeNonGates) continue;

                bool breached = skipStructureIndices != null && skipStructureIndices.Contains(i);
                // Keep permanent Roman/Celtic gatehouses standing when a siege gate is breached;
                // only the destructible wooden doors shatter into open splintered debris!
                if (breached && isGate)
                {
                    AddGate(st, terrain, rng, true);
                    continue;
                }
                if (breached) continue;
                AddStructure(st, terrain, rng);
            }
            if (includeGroundCover)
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
                    AddRock(s, terrain, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Wall:
                    AddWall(s, terrain, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Gate:
                    AddGate(s, terrain, rng, false);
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
                    AddShelter(s, terrain, true, rng);
                    break;
                case BattlefieldDefinition.Structure.StructureKind.Shelter:
                    AddShelter(s, terrain, false, rng);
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
        // Deterministic scatter baked into the dedicated non-shadow-casting GroundCover mesh
        // covering the ENTIRE red playable battlefield (including deployment zones) while keeping
        // bushes/pebbles out of spawn boxes and avoiding water, roads, fords, steep rock, and walls.
        private void AddGroundCover(BattlefieldDefinition def, BattleTerrain terrain,
            TerrainEffects effects, System.Random rng)
        {
            int grassLevel = GameSettings.GrassDetail;
            if (grassLevel <= 0) return;
            float half = terrain.HalfExtent - 1.5f;
            float spacing = grassLevel == 1 ? 2.5f : grassLevel == 2 ? 1.85f : 1.55f;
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
                    if (terrain.BlockedAt(p)) continue;            // stay out of structure footprints
                    if (terrain.SampleSlope(p) > 0.5f) continue;   // keep off steep rock faces

                    bool forest = surf == (int)BattlefieldDefinition.SurfaceType.Forest;
                    bool sand = surf == (int)BattlefieldDefinition.SurfaceType.Sand;
                    bool inDeploy = InZone(p, def.DeploymentZoneA, def.DeploymentHalfExtent)
                        || InZone(p, def.DeploymentZoneB, def.DeploymentHalfExtent);
                    float patch = Mathf.PerlinNoise(wx * 0.09f + 21f, wz * 0.09f + 37f);
                    float density = sand ? 0.18f : forest ? 0.78f + patch * 0.18f : 0.34f + patch * 0.62f;
                    if (rng.NextDouble() > density) continue;

                    float ground = terrain.SampleHeight(p);
                    var pos = new Vector3(wx, ground, wz);
                    if (!sand) AddGrassTuft(pos, rng, grassLevel >= 3 ? 4 : 3);
                    else if (!inDeploy && patch > 0.45f)
                        _builders[GroundCover].AddBlob(pos + Vector3.up * 0.08f, 0.30f, 5, 3, 0.48f, 0.34f,
                            rng, Shade(0.74f, rng));

                    // Occasional low bush or pebble outside deployment rectangles.
                    if (inDeploy) continue;
                    float roll = (float)rng.NextDouble();
                    if (roll < 0.06f)
                        _builders[GroundCover].AddBlob(pos + Vector3.up * 0.14f, 0.24f + 0.14f * (float)rng.NextDouble(),
                            5, 3, 0.64f, 0.30f, rng, Shade(0.82f, rng));
                    else if (roll < (sand ? 0.28f : 0.12f))
                        _builders[Rock].AddBoulder(pos - Vector3.up * 0.04f, 0.13f + 0.10f * (float)rng.NextDouble(),
                            0.10f + 0.08f * (float)rng.NextDouble(), 5, 0.4f, rng, Shade(0.9f, rng));
                }
            }
        }

        private static bool InZone(Vector2 p, Vector2 center, Vector2 half)
            => Mathf.Abs(p.x - center.x) <= half.x + 1f && Mathf.Abs(p.y - center.y) <= half.y + 1f;

        // A tuft is a cluster of crossed leaning blades rising from the ground with varied sun-baked tones.
        private void AddGrassTuft(Vector3 pos, System.Random rng, int maxBlades = 3)
        {
            var fol = _builders[GroundCover];
            int blades = maxBlades + rng.Next(0, 2);
            float h = 0.32f + 0.36f * (float)rng.NextDouble();
            float toneBias = 0.82f + 0.34f * (float)rng.NextDouble();
            for (int b = 0; b < blades; b++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float rad = 0.22f * (float)rng.NextDouble();
                var basePos = pos + new Vector3(Mathf.Cos(ang) * rad, -0.02f, Mathf.Sin(ang) * rad);
                float lean = 0.20f * (float)rng.NextDouble();
                var tip = basePos + new Vector3(Mathf.Cos(ang) * lean,
                    h * (0.68f + 0.36f * (float)rng.NextDouble()), Mathf.Sin(ang) * lean);
                fol.AddGrassBlade(basePos, tip, 0.115f, Shade(toneBias, rng));
            }
        }

        private void AddShelter(BattlefieldDefinition.Structure s, BattleTerrain terrain, bool shrine, System.Random rng)
        {
            float footing = Footing(terrain, s, 0.24f);
            var origin = new Vector3(s.Position.x, footing, s.Position.y);
            var half = s.RectHalfExtent;
            float eave = s.Height * 0.72f;
            float rise = s.Height - eave;
            var support = _builders[shrine ? (_isTimberTown ? Timber : Marble) : (_isTimberTown ? Timber : Stone)];
            var roof = _builders[_isTimberTown ? Thatch : Terracotta];
            var trim = _builders[shrine ? (_isTimberTown ? Rock : Stone) : Timber];

            // Deep grounded foundation apron extending below footing so hillside corners never levitate.
            _builders[Stone].AddBox(origin - Vector3.up * 0.42f,
                new Vector3(half.x * (shrine ? 2.26f : 2.08f), 0.90f, half.y * (shrine ? 2.26f : 2.08f)),
                Quaternion.identity, Shade(0.76f, rng));

            if (shrine)
            {
                // Rome II Monumental Capitolium / Marble Temple: 3-stepped podium, peristyle
                // colonnade, inner cella sanctuary, entablature frieze and triangular pediments.
                support.AddBox(origin + Vector3.up * 0.14f, new Vector3(half.x * 2.22f, 0.28f, half.y * 2.22f),
                    Quaternion.identity, Shade(0.88f, rng));
                support.AddBox(origin + Vector3.up * 0.36f, new Vector3(half.x * 2.06f, 0.20f, half.y * 2.06f),
                    Quaternion.identity, Shade(0.93f, rng));
                support.AddBox(origin + Vector3.up * 0.54f, new Vector3(half.x * 1.92f, 0.18f, half.y * 1.92f),
                    Quaternion.identity, Shade(0.96f, rng));
                // Inner cella sanctuary
                support.AddBox(origin + Vector3.up * (0.62f + (eave - 0.62f) * 0.5f),
                    new Vector3(half.x * 1.18f, eave - 0.62f, half.y * 1.12f),
                    Quaternion.identity, Shade(0.92f, rng));
                // Dark recessed sanctuary doorway
                _builders[Timber].AddBox(origin + new Vector3(0f, 0.62f + (eave - 0.62f) * 0.36f, -half.y * 0.57f),
                    new Vector3(half.x * 0.42f, (eave - 0.62f) * 0.72f, 0.12f), Quaternion.identity, Shade(0.42f, rng));
                // Entablature architrave & frieze band
                support.AddBox(origin + Vector3.up * (eave + 0.14f),
                    new Vector3(half.x * 2.04f, 0.32f, half.y * 2.04f),
                    Quaternion.identity, Shade(0.95f, rng));
                // Front and back triangular marble tympanum pediments (anchored to origin.y!)
                float pedBase = origin.y + eave + 0.22f;
                float pedTop = origin.y + s.Height - 0.02f;
                for (int end = -1; end <= 1; end += 2)
                {
                    float pz = origin.z + end * half.y * 0.96f;
                    var pL = new Vector3(origin.x - half.x * 1.02f, pedBase, pz);
                    var pR = new Vector3(origin.x + half.x * 1.02f, pedBase, pz);
                    var pT = new Vector3(origin.x, pedTop, pz);
                    support.AddTriFlat(pL, pR, pT, Shade(0.94f, rng));
                    support.AddTriFlat(pR, pL, pT, Shade(0.90f, rng));
                }
            }
            else
            {
                // Roman forum stoa / market colonnade plinth
                trim.AddBox(origin + Vector3.up * 0.08f, new Vector3(half.x * 2.04f, 0.16f, half.y * 2.04f),
                    Quaternion.identity, Shade(0.82f, rng));
            }

            int bays = shrine ? 2 : 1;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int bay = -bays; bay <= bays; bay++)
                {
                    float bz = bays > 0 ? (bay / (float)bays) * half.y * 0.82f : 0f;
                    var foot = origin + new Vector3(side * half.x * 0.84f, shrine ? 0.60f : 0.14f, bz);
                    float colH = eave - (shrine ? 0.60f : 0.14f);
                    float radius = shrine ? 0.21f : 0.11f;
                    support.AddTaperedCylinder(foot, radius, radius * 0.82f, colH, 8, Shade(0.94f, rng));
                    support.AddBox(foot + Vector3.up * (colH - 0.08f), new Vector3(radius * 2.4f, 0.18f, radius * 2.4f),
                        Quaternion.identity, Shade(0.96f, rng));
                }

                float slope = Mathf.Atan2(rise, half.x);
                float length = Mathf.Sqrt(half.x * half.x + rise * rise) + 0.22f;
                int tiles = shrine ? 8 : 4;
                for (int i = 0; i < tiles; i++)
                {
                    var panel = origin + new Vector3(side * half.x * 0.52f, eave + rise * 0.52f,
                        (i + 0.5f) * 2f * half.y / tiles - half.y);
                    roof.AddBox(panel, new Vector3(length, shrine ? 0.18f : 0.10f, 2f * half.y / tiles + 0.04f),
                        Quaternion.Euler(0f, 0f, -side * slope * Mathf.Rad2Deg), Shade(shrine ? 0.88f : 0.90f, rng));
                }
            }
            var ridge = origin + Vector3.up * (s.Height + 0.06f);
            roof.AddBeam(ridge - Vector3.forward * (half.y + 0.15f), ridge + Vector3.forward * (half.y + 0.15f),
                shrine ? 0.22f : 0.12f, Shade(0.92f, rng));
        }

        private void AddPalm(BattlefieldDefinition.Structure s, float ground, System.Random rng)
        {
            var basePoint = new Vector3(s.Position.x, ground - 0.24f, s.Position.y);
            var top = new Vector3(s.Position.x, ground + s.Height, s.Position.y);
            _builders[Timber].AddTaperedCylinder(basePoint, s.Radius, s.Radius * 0.42f, s.Height + 0.24f, 8, 0.9f);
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

        // Tree: Rome II Mediterranean silhouettes — Italian Cypress spires, tall Umbrella Stone
        // Pines, and spreading Olive / Holm Oaks with realistic slender trunks decoupled from
        // large map scaling so trees never look like squat broccoli.
        private void AddTree(BattlefieldDefinition.Structure s, float ground, System.Random rng)
        {
            float trunkR = Mathf.Clamp(s.Radius * 0.52f, 0.22f, 0.46f);
            float h = Mathf.Clamp(s.Height * 1.45f, 6.2f, 13.5f);
            var c = new Vector3(s.Position.x, ground, s.Position.y);
            var timber = _builders[Timber];
            var foliage = _builders[Foliage];
            int detail = GameSettings.SceneryDetail;
            double pick = rng.NextDouble();
            bool cypress = pick < 0.28;
            bool umbrellaPine = !cypress && pick < 0.62;

            // Root flare sunk 0.28m into sloped ground + slender tapered trunk.
            var rooted = c - Vector3.up * 0.28f;
            timber.AddTaperedCylinder(rooted, trunkR * 1.38f, trunkR * 0.92f, h * 0.11f + 0.28f, 7, Shade(0.74f, rng));

            if (cypress)
            {
                float ch = h * 1.15f;
                timber.AddTaperedCylinder(c, trunkR * 0.82f, trunkR * 0.30f, ch * 0.58f, 6, Shade(0.84f, rng));
                int tiers = detail >= 2 ? 6 : 4;
                for (int t = 0; t < tiers; t++)
                {
                    float frac = t / (float)(tiers - 1);
                    float y = Mathf.Lerp(ch * 0.24f, ch * 0.95f, frac);
                    float tr = trunkR * Mathf.Lerp(2.85f, 0.65f, frac * frac);
                    foliage.AddBlob(c + Vector3.up * y, tr, 8, 4, 1.55f, 0.18f, rng,
                        Shade(Mathf.Lerp(0.68f, 0.95f, frac), rng));
                }
                return;
            }

            if (umbrellaPine)
            {
                // Iconic Roman stone pine: tall straight bare trunk + high wide flat umbrella crown.
                float trunkTop = h * 0.72f;
                timber.AddTaperedCylinder(c, trunkR * 0.92f, trunkR * 0.50f, trunkTop, 7, Shade(0.90f, rng));
                int boughs = detail >= 2 ? 5 : 3;
                float canopySpread = h * 0.32f;
                for (int i = 0; i < boughs; i++)
                {
                    float ang = (float)(rng.NextDouble() * 0.6) + i * (6.283f / boughs);
                    var dir = new Vector3(Mathf.Cos(ang) * canopySpread, h * 0.16f, Mathf.Sin(ang) * canopySpread);
                    var start = c + Vector3.up * (trunkTop * 0.92f);
                    var tip = start + dir;
                    timber.AddBeam(start, tip, trunkR * 0.32f, Shade(0.82f, rng));
                    float cr = canopySpread * (0.48f + 0.22f * (float)rng.NextDouble());
                    foliage.AddBlob(tip + Vector3.up * (cr * 0.20f), cr, 9, 4, 0.38f, 0.22f, rng,
                        Shade(0.80f + 0.14f * (i % 2), rng));
                }
                foliage.AddBlob(c + Vector3.up * (h * 0.92f), canopySpread * 0.76f, 10, 5, 0.36f, 0.20f, rng,
                    Shade(0.95f, rng));
                return;
            }

            // Spreading Mediterranean oak / olive tree.
            float oakTrunkTop = h * 0.48f;
            timber.AddTaperedCylinder(c, trunkR * 0.96f, trunkR * 0.56f, oakTrunkTop, 7, Shade(0.86f, rng));
            int branches = detail >= 2 ? 5 : 3;
            float spread = h * 0.30f;
            for (int i = 0; i < branches; i++)
            {
                float ang = (float)(rng.NextDouble() * 0.55) + i * (6.283f / branches);
                var start = c + Vector3.up * Mathf.Max(oakTrunkTop * 0.85f, 1.95f);
                var tip = start + new Vector3(Mathf.Cos(ang) * spread, h * 0.24f, Mathf.Sin(ang) * spread);
                timber.AddBeam(start, tip, trunkR * 0.34f, Shade(0.78f, rng));
                float cr = spread * (0.46f + 0.24f * (float)rng.NextDouble());
                foliage.AddBlob(tip + Vector3.up * (cr * 0.20f), cr, 9, 4, 0.62f, 0.26f, rng,
                    Shade(0.82f + 0.14f * (i % 2), rng));
            }

            int topBlobs = detail >= 2 ? 3 : 2;
            for (int i = 0; i < topBlobs; i++)
            {
                float cr = spread * (0.52f + 0.22f * (float)rng.NextDouble());
                var cc = c + new Vector3(
                    ((float)rng.NextDouble() - 0.5f) * spread * 0.7f,
                    h * (0.76f + 0.14f * (float)rng.NextDouble()),
                    ((float)rng.NextDouble() - 0.5f) * spread * 0.7f);
                foliage.AddBlob(cc, cr, 9, 4, 0.56f, 0.24f, rng, Shade(0.94f, rng));
            }
        }

        // Rock: multi-boulder natural crag cluster grounded individually to the hillside slope.
        private void AddRock(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            float r = Mathf.Max(0.25f, s.Radius);
            float h = Mathf.Max(0.6f, s.Height);
            float ground = terrain.SampleHeight(s.Position);
            var rock = _builders[Rock];
            rock.AddBoulder(new Vector3(s.Position.x, ground - 0.22f, s.Position.y),
                r * 0.88f, h * 0.82f + 0.22f, 7, 0.32f, rng, Shade(0.92f, rng));
            int lobes = r >= 1.0f ? 3 : 2;
            for (int i = 0; i < lobes; i++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0) + i * 2.1f;
                float offR = r * (0.34f + 0.22f * (float)rng.NextDouble());
                float lr = Mathf.Max(0.18f, r - offR) * (0.68f + 0.25f * (float)rng.NextDouble());
                float lh = h * (0.38f + 0.42f * (float)rng.NextDouble());
                float lx = s.Position.x + Mathf.Cos(ang) * offR;
                float lz = s.Position.y + Mathf.Sin(ang) * offR;
                float ly = terrain.SampleHeight(new Vector2(lx, lz)) - 0.20f;
                rock.AddBoulder(new Vector3(lx, ly, lz), lr, lh + 0.18f, 6, 0.34f, rng, Shade(0.84f + 0.08f * (i % 2), rng));
            }
        }

        // Rome II fortified stone curtain wall: continuous battered masonry body, stone stringcourse,
        // flat paved rampart walkway, outer-side-only battlements (so garrisoned archers stand
        // cleanly behind merlons without clipping), low inner parapet and periodic buttresses.
        private void AddWall(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float len = (alongX ? half.x : half.y) * 2f;
            float thick = (alongX ? half.y : half.x) * 2f;
            float h = Mathf.Max(1.6f, s.Height);
            float footing = Footing(terrain, s, 0.16f);

            var stone = _builders[Stone];
            float walkwayY = footing + h * 0.82f;
            float bodyH = h * 0.82f;

            // Solid battered lower masonry talus / plinth extending 0.7m down so sloped terrain never exposes gaps.
            float plinthH = Mathf.Min(1.05f, bodyH * 0.32f);
            var plinthSize = alongX
                ? new Vector3(len + 0.16f, plinthH + 0.70f, thick + 0.46f)
                : new Vector3(thick + 0.46f, plinthH + 0.70f, len + 0.16f);
            stone.AddBox(new Vector3(s.Position.x, footing + plinthH * 0.5f - 0.35f, s.Position.y),
                plinthSize, Quaternion.identity, Shade(0.76f, rng));

            // Main continuous coursed stone curtain (segmented smoothly with zero air gaps).
            int segs = Mathf.Max(1, Mathf.RoundToInt(len / 4.2f));
            float segLen = len / segs;
            for (int i = 0; i < segs; i++)
            {
                float along = -len * 0.5f + (i + 0.5f) * segLen;
                var center = alongX
                    ? new Vector3(s.Position.x + along, footing + bodyH * 0.5f, s.Position.y)
                    : new Vector3(s.Position.x, footing + bodyH * 0.5f, s.Position.y + along);
                var size = alongX
                    ? new Vector3(segLen + 0.04f, bodyH, thick)
                    : new Vector3(thick, bodyH, segLen + 0.04f);
                stone.AddBox(center, size, Quaternion.identity, Shade(0.88f + 0.04f * (i % 2), rng));
            }

            // Projecting cornice stringcourse & flat walkway paving slab.
            var corniceSize = alongX
                ? new Vector3(len + 0.12f, 0.24f, thick + 0.32f)
                : new Vector3(thick + 0.32f, 0.24f, len + 0.12f);
            stone.AddBox(new Vector3(s.Position.x, walkwayY + 0.04f, s.Position.y),
                corniceSize, Quaternion.identity, Shade(0.95f, rng));

            // Outer-facing parapet & alternating merlons (facing away from city center (0,0)) so
            // wall-garrisoned archers stand cleanly on the walkway behind the shield wall.
            float outerSign = alongX
                ? (s.Position.y >= 0f ? 1f : -1f)
                : (s.Position.x >= 0f ? 1f : -1f);
            float parapetThick = Mathf.Clamp(thick * 0.24f, 0.34f, 0.55f);
            float outerOff = outerSign * (thick * 0.5f - parapetThick * 0.45f);
            float innerOff = -outerSign * (thick * 0.5f - 0.16f);

            // Continuous chest-high outer breastwork + low inner walkway rail.
            float breastH = h * 0.10f;
            var breastPos = alongX
                ? new Vector3(s.Position.x, walkwayY + 0.16f + breastH * 0.5f, s.Position.y + outerOff)
                : new Vector3(s.Position.x + outerOff, walkwayY + 0.16f + breastH * 0.5f, s.Position.y);
            var breastSz = alongX
                ? new Vector3(len, breastH, parapetThick)
                : new Vector3(parapetThick, breastH, len);
            stone.AddBox(breastPos, breastSz, Quaternion.identity, Shade(0.92f, rng));

            var innerRailPos = alongX
                ? new Vector3(s.Position.x, walkwayY + 0.16f + 0.24f, s.Position.y + innerOff)
                : new Vector3(s.Position.x + innerOff, walkwayY + 0.16f + 0.24f, s.Position.y);
            var innerRailSz = alongX
                ? new Vector3(len, 0.48f, 0.26f)
                : new Vector3(0.26f, 0.48f, len);
            stone.AddBox(innerRailPos, innerRailSz, Quaternion.identity, Shade(0.86f, rng));

            // Crenellated merlons with coping caps along the outer breastwork.
            float merlonH = Mathf.Clamp(h * 0.16f, 0.55f, 1.05f);
            int merlons = Mathf.Max(2, Mathf.RoundToInt(len / 1.55f));
            float step = len / merlons;
            for (int i = 0; i < merlons; i += 2)
            {
                float along = -len * 0.5f + (i + 0.5f) * step;
                float my = walkwayY + 0.16f + breastH + merlonH * 0.5f;
                var mc = alongX
                    ? new Vector3(s.Position.x + along, my, s.Position.y + outerOff)
                    : new Vector3(s.Position.x + outerOff, my, s.Position.y + along);
                var ms = alongX
                    ? new Vector3(step * 0.88f, merlonH, parapetThick)
                    : new Vector3(parapetThick, merlonH, step * 0.88f);
                stone.AddBox(mc, ms, Quaternion.identity, Shade(0.94f, rng));
            }

            // Periodic stone buttresses on the inner wall face for architectural rhythm.
            if (len >= 7f && h >= 4f)
            {
                int buttresses = Mathf.Max(2, Mathf.RoundToInt(len / 6.5f));
                for (int i = 0; i < buttresses; i++)
                {
                    float along = -len * 0.42f + (i / (float)Mathf.Max(1, buttresses - 1)) * (len * 0.84f);
                    float bOff = -outerSign * (thick * 0.5f + 0.24f);
                    var bc = alongX
                        ? new Vector3(s.Position.x + along, footing + bodyH * 0.48f, s.Position.y + bOff)
                        : new Vector3(s.Position.x + bOff, footing + bodyH * 0.48f, s.Position.y + along);
                    var bs = alongX ? new Vector3(0.68f, bodyH * 0.96f, 0.55f) : new Vector3(0.55f, bodyH * 0.96f, 0.68f);
                    stone.AddBox(bc, bs, Quaternion.identity, Shade(0.84f, rng));
                }
            }
        }

        // Rome II Monumental Gatehouse (stone city) or Celtic Timber Gatehouse (Hillfort).
        // Permanent arched gatehouse & overhead gallery stay standing even after the wooden doors
        // are smashed open — zero giant protruding flat grey slabs across the road!
        private void AddGate(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng, bool breached)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float width = (alongX ? half.x : half.y) * 2f;
            float thick = Mathf.Clamp((alongX ? half.y : half.x) * 2f, 1.5f, 3.2f);
            float footing = Footing(terrain, s, 0.12f);

            if (_isTimberTown)
            {
                AddTimberGatehouse(s, footing, alongX, width, thick, rng, breached);
                return;
            }

            // Stone Roman City Gatehouse: flanking piers, vaulted semicircular voussoir arch,
            // crenellated overhead bridge gallery, iron portcullis teeth, banners, and recessed
            // iron-bound oak double doors (or shattered door splinters when breached).
            float archSpringY = footing + 3.4f;
            float archRadius = Mathf.Clamp(width * 0.36f, 2.2f, 4.2f);
            float archCrownY = archSpringY + archRadius * 0.55f; // gentle Roman segmental/elliptical vault
            float galleryFloorY = Mathf.Max(footing + Mathf.Max(5.2f, s.Height), archCrownY + 0.65f);
            float galleryTopY = galleryFloorY + 1.35f;
            float gateDepth = Mathf.Clamp(thick + 0.75f, 2.4f, 3.6f);

            var stone = _builders[Stone];
            var timber = _builders[Timber];
            var iron = _builders[Iron];
            var banner = _builders[Banner];

            // 1) Twin flanking monumental stone piers integrated cleanly at the door edges.
            float pierW = 1.65f;
            float pierH = galleryTopY - footing + 0.35f;
            for (int side = -1; side <= 1; side += 2)
            {
                float along = side * (width * 0.5f + pierW * 0.28f);
                var pierPos = AxisPoint3(s.Position, alongX, along, footing + pierH * 0.5f);
                var pierSz = alongX
                    ? new Vector3(pierW, pierH, gateDepth + 0.36f)
                    : new Vector3(gateDepth + 0.36f, pierH, pierW);
                stone.AddBox(pierPos, pierSz, Quaternion.identity, Shade(0.86f, rng));

                // Base plinth & pier capital cornice
                var plinthPos = AxisPoint3(s.Position, alongX, along, footing + 0.34f);
                var plinthSz = alongX
                    ? new Vector3(pierW + 0.32f, 0.68f, gateDepth + 0.68f)
                    : new Vector3(gateDepth + 0.68f, 0.68f, pierW + 0.32f);
                stone.AddBox(plinthPos, plinthSz, Quaternion.identity, Shade(0.74f, rng));

                var capPos = AxisPoint3(s.Position, alongX, along, footing + pierH + 0.14f);
                var capSz = alongX
                    ? new Vector3(pierW + 0.28f, 0.28f, gateDepth + 0.60f)
                    : new Vector3(gateDepth + 0.60f, 0.28f, pierW + 0.28f);
                stone.AddBox(capPos, capSz, Quaternion.identity, Shade(0.95f, rng));

                // Tall crimson Roman standard flying from each gatehouse pier
                var poleBase = AxisPoint3(s.Position, alongX, along, footing + pierH + 0.28f);
                var poleTop = poleBase + Vector3.up * 2.8f;
                timber.AddBeam(poleBase, poleTop, 0.065f, Shade(0.72f, rng));
                var hi = poleTop - Vector3.up * 0.12f;
                var lo = poleTop - Vector3.up * 1.15f;
                var sideV = (alongX ? Vector3.right : Vector3.forward) * (0.62f * side);
                banner.AddQuad(hi, lo, lo + sideV, hi + sideV, Shade(0.95f, rng));
                banner.AddQuad(lo, hi, hi + sideV, lo + sideV, Shade(0.84f, rng));
            }

            // 2) Vaulted semicircular Roman stone arch (voussoirs + prominent projecting keystone)
            //    with spandrel wall rising smoothly into the crenellated bridge gallery.
            float halfOpen = width * 0.5f - 0.15f;
            float archRise = archCrownY - archSpringY;
            const int voussoirs = 11;
            for (int v = 0; v < voussoirs; v++)
            {
                float t0 = v / (float)voussoirs;
                float t1 = (v + 1) / (float)voussoirs;
                float tm = (t0 + t1) * 0.5f;
                float ang = Mathf.Lerp(Mathf.PI, 0f, tm);
                float ax = Mathf.Cos(ang) * halfOpen;
                float ay = archSpringY + Mathf.Sin(ang) * archRise;
                float nextX = Mathf.Cos(Mathf.Lerp(Mathf.PI, 0f, t1)) * halfOpen;
                float prevX = Mathf.Cos(Mathf.Lerp(Mathf.PI, 0f, t0)) * halfOpen;
                float segW = Mathf.Max(0.65f, Mathf.Abs(nextX - prevX) + 0.18f);
                bool isKeystone = v == voussoirs / 2;

                // Arch ring voussoir block (slightly deeper on faces for sculptural relief)
                float vH = isKeystone ? 0.96f : 0.72f;
                float vD = isKeystone ? gateDepth + 0.34f : gateDepth + 0.16f;
                float slopeDeg = Mathf.Atan2(Mathf.Cos(ang) * archRise, Mathf.Sin(ang) * halfOpen + 0.01f) * Mathf.Rad2Deg * 0.45f;
                var vRot = alongX ? AxisAngle(Vector3.forward, -slopeDeg) : AxisAngle(Vector3.right, slopeDeg);
                var vPos = AxisPoint3(s.Position, alongX, ax, ay + vH * 0.35f);
                var vSz = alongX ? new Vector3(segW, vH, vD) : new Vector3(vD, vH, segW);
                stone.AddBox(vPos, vSz, vRot, Shade(isKeystone ? 0.96f : 0.90f, rng));

                // Spandrel stone fill above arch curve up to gallery floor
                float spandrelBot = ay + vH * 0.45f;
                float spandrelH = galleryFloorY - spandrelBot;
                if (spandrelH > 0.10f)
                {
                    var spPos = AxisPoint3(s.Position, alongX, ax, spandrelBot + spandrelH * 0.5f);
                    var spSz = alongX ? new Vector3(segW + 0.06f, spandrelH, gateDepth) : new Vector3(gateDepth, spandrelH, segW + 0.06f);
                    stone.AddBox(spPos, spSz, Quaternion.identity, Shade(0.86f, rng));
                }
            }

            // 3) Overhead gatehouse bridge cornice & crenellated battlements (front & back faces).
            var bridgeCornicePos = new Vector3(s.Position.x, galleryFloorY + 0.14f, s.Position.y);
            var bridgeCorniceSz = alongX
                ? new Vector3(width + pierW * 1.4f, 0.28f, gateDepth + 0.44f)
                : new Vector3(gateDepth + 0.44f, 0.28f, width + pierW * 1.4f);
            stone.AddBox(bridgeCornicePos, bridgeCorniceSz, Quaternion.identity, Shade(0.95f, rng));

            for (int face = -1; face <= 1; face += 2)
            {
                float fOff = face * (gateDepth * 0.5f - 0.14f);
                var breastPos = alongX
                    ? new Vector3(s.Position.x, galleryFloorY + 0.55f, s.Position.y + fOff)
                    : new Vector3(s.Position.x + fOff, galleryFloorY + 0.55f, s.Position.y);
                var breastSz = alongX
                    ? new Vector3(width + pierW * 0.5f, 0.55f, 0.36f)
                    : new Vector3(0.36f, 0.55f, width + pierW * 0.5f);
                stone.AddBox(breastPos, breastSz, Quaternion.identity, Shade(0.90f, rng));

                int gMerlons = Mathf.Max(4, Mathf.RoundToInt(width / 1.5f));
                float gStep = width / gMerlons;
                for (int m = 0; m < gMerlons; m += 2)
                {
                    float along = -width * 0.5f + (m + 0.5f) * gStep;
                    var mc = alongX
                        ? new Vector3(s.Position.x + along, galleryFloorY + 1.15f, s.Position.y + fOff)
                        : new Vector3(s.Position.x + fOff, galleryFloorY + 1.15f, s.Position.y + along);
                    var ms = alongX
                        ? new Vector3(gStep * 0.85f, 0.68f, 0.38f)
                        : new Vector3(0.38f, 0.68f, gStep * 0.85f);
                    stone.AddBox(mc, ms, Quaternion.identity, Shade(0.94f, rng));
                }
            }

            // 4) Raised iron portcullis spikes peeking beneath the upper arch throat.
            int spikes = Mathf.Max(5, Mathf.RoundToInt(width / 1.1f));
            for (int sp = 0; sp < spikes; sp++)
            {
                float f = (sp + 0.5f) / spikes;
                float along = Mathf.Lerp(-halfOpen * 0.86f, halfOpen * 0.86f, f);
                float norm = along / Mathf.Max(halfOpen, 0.1f);
                float archY = archSpringY + Mathf.Sqrt(Mathf.Max(0f, 1f - norm * norm)) * archRise;
                var spPos = AxisPoint3(s.Position, alongX, along, archY - 0.34f);
                iron.AddBox(spPos, new Vector3(0.11f, 0.72f, 0.11f), Quaternion.identity, Shade(0.75f, rng));
            }

            // 5) Destructible recessed double oak doors (intact) OR shattered open timber debris (breached).
            float doorThick = 0.42f;
            float doorH = archSpringY - footing + 0.35f;
            if (!breached)
            {
                for (int leaf = 0; leaf < 2; leaf++)
                {
                    float along = (leaf == 0 ? -0.25f : 0.25f) * (width - 0.24f);
                    float leafW = (width - 0.32f) * 0.495f;
                    var center = AxisPoint3(s.Position, alongX, along, footing + doorH * 0.5f);
                    var size = alongX
                        ? new Vector3(leafW, doorH, doorThick)
                        : new Vector3(doorThick, doorH, leafW);
                    timber.AddBox(center, size, Quaternion.identity, Shade(0.84f, rng));

                    // Forged dark Iron horizontal hinge bands, center seam bar & ring handles.
                    for (int band = 0; band < 3; band++)
                    {
                        float by = footing + doorH * (0.20f + band * 0.30f);
                        var bPos = AxisPoint3(s.Position, alongX, along, by);
                        var bSz = alongX
                            ? new Vector3(leafW * 0.96f, 0.16f, doorThick + 0.12f)
                            : new Vector3(doorThick + 0.12f, 0.16f, leafW * 0.96f);
                        iron.AddBox(bPos, bSz, Quaternion.identity, Shade(0.72f, rng));
                    }
                    for (int strap = -1; strap <= 1; strap++)
                    {
                        float sOff = along + strap * leafW * 0.32f;
                        var sPos = AxisPoint3(s.Position, alongX, sOff, footing + doorH * 0.5f);
                        var sSz = alongX
                            ? new Vector3(0.14f, doorH * 0.94f, doorThick + 0.10f)
                            : new Vector3(doorThick + 0.10f, doorH * 0.94f, 0.14f);
                        iron.AddBox(sPos, sSz, Quaternion.identity, Shade(0.68f, rng));
                    }
                    // Heavy bronze/iron door knockers near center seam
                    float handleAlong = (leaf == 0 ? -0.45f : 0.45f);
                    var hPos = AxisPoint3(s.Position, alongX, handleAlong, footing + doorH * 0.44f);
                    iron.AddBox(hPos, new Vector3(0.28f, 0.32f, doorThick + 0.22f), Quaternion.identity, Shade(0.85f, rng));
                }
                // Upper arched timber tympanum panel sealing the vault cleanly above the rectangular doors.
                const int upperSegs = 7;
                for (int u = 0; u < upperSegs; u++)
                {
                    float f = (u + 0.5f) / upperSegs;
                    float along = Mathf.Lerp(-halfOpen * 0.90f, halfOpen * 0.90f, f);
                    float norm = along / Mathf.Max(halfOpen, 0.1f);
                    float topY = archSpringY + Mathf.Sqrt(Mathf.Max(0f, 1f - norm * norm)) * archRise;
                    float segH = topY - (footing + doorH) + 0.18f;
                    if (segH <= 0.08f) continue;
                    var uPos = AxisPoint3(s.Position, alongX, along, footing + doorH + segH * 0.5f - 0.08f);
                    var uSz = alongX
                        ? new Vector3((width * 0.92f) / upperSegs + 0.08f, segH, doorThick * 0.92f)
                        : new Vector3(doorThick * 0.92f, segH, (width * 0.92f) / upperSegs + 0.08f);
                    timber.AddBox(uPos, uSz, Quaternion.identity, Shade(0.76f, rng));
                }
            }
            else
            {
                // Breached gate: splintered wooden planks and torn iron bands pushed back against
                // the inner jamb piers, leaving the entire vaulted roadway cleanly open!
                float innerSign = alongX
                    ? (s.Position.y >= 0f ? -1f : 1f)
                    : (s.Position.x >= 0f ? -1f : 1f);
                for (int side = -1; side <= 1; side += 2)
                {
                    float along = side * (width * 0.44f);
                    float inOff = innerSign * (gateDepth * 0.55f);
                    var debBase = alongX
                        ? new Vector3(s.Position.x + along, footing + 0.24f, s.Position.y + inOff)
                        : new Vector3(s.Position.x + inOff, footing + 0.24f, s.Position.y + along);
                    for (int p = 0; p < 3; p++)
                    {
                        var jitter = new Vector3(((float)rng.NextDouble() - 0.5f) * 0.7f, p * 0.16f, ((float)rng.NextDouble() - 0.5f) * 0.7f);
                        var rot = AxisAngle(Vector3.up, (float)rng.NextDouble() * 140f) * AxisAngle(Vector3.forward, 12f * (p - 1));
                        timber.AddBox(debBase + jitter, new Vector3(1.55f, 0.20f, 0.44f), rot, Shade(0.70f, rng));
                    }
                    iron.AddBox(debBase + Vector3.up * 0.18f, new Vector3(1.2f, 0.12f, 0.18f),
                        AxisAngle(Vector3.up, 35f * side), Shade(0.66f, rng));
                }
            }
        }

        // Celtic / Hillfort fortified timber-and-earth gatehouse matching tall 5.2m wooden city walls.
        private void AddTimberGatehouse(BattlefieldDefinition.Structure s, float footing,
            bool alongX, float width, float thick, System.Random rng, bool breached)
        {
            var timber = _builders[Timber];
            var iron = _builders[Iron];
            var thatch = _builders[Thatch];
            var banner = _builders[Banner];
            float clearH = 4.55f;
            float deckY = footing + clearH;
            float depth = Mathf.Clamp(thick + 0.95f, 2.4f, 3.4f);

            // Twin flanking heavy fortified log gatehouse bastions with thatch roofs & standards.
            for (int side = -1; side <= 1; side += 2)
            {
                float along = side * (width * 0.5f + 0.95f);
                var towerPos = AxisPoint3(s.Position, alongX, along, footing);
                // Earth-and-timber base plinth
                thatch.AddBox(towerPos + Vector3.up * 0.45f, new Vector3(2.35f, 0.90f, 2.35f),
                    Quaternion.identity, Shade(0.76f, rng));
                // Solid heavy timber shaft up to gallery + overhanging upper blockhouse
                timber.AddBox(towerPos + Vector3.up * (clearH * 0.5f + 0.2f), new Vector3(1.92f, clearH + 0.4f, 1.92f),
                    Quaternion.identity, Shade(0.80f, rng));
                for (int px = -1; px <= 1; px += 2)
                for (int pz = -1; pz <= 1; pz += 2)
                    timber.AddTaperedCylinder(towerPos + new Vector3(px * 0.92f, 0f, pz * 0.92f),
                        0.24f, 0.18f, clearH + 2.6f, 6, Shade(0.74f, rng));
                timber.AddBox(towerPos + Vector3.up * (clearH + 1.05f), new Vector3(2.28f, 1.65f, 2.28f),
                    Quaternion.identity, Shade(0.86f, rng));
                thatch.AddTaperedCylinder(towerPos + Vector3.up * (clearH + 2.55f), 1.85f, 0.14f, 1.75f, 6, Shade(0.90f, rng));
                var poleBase = towerPos + Vector3.up * (clearH + 3.95f);
                timber.AddBeam(poleBase, poleBase + Vector3.up * 2.1f, 0.065f, Shade(0.72f, rng));
                var hi = poleBase + Vector3.up * 2.0f;
                var lo = poleBase + Vector3.up * 1.0f;
                var sideV = (alongX ? Vector3.right : Vector3.forward) * (0.62f * side);
                banner.AddQuad(hi, lo, lo + sideV, hi + sideV, Shade(0.94f, rng));
                banner.AddQuad(lo, hi, hi + sideV, lo + sideV, Shade(0.82f, rng));
            }

            // Overhead heavy timber watch-bridge + crenellated wooden battlements.
            var bridgeSz = alongX ? new Vector3(width + 2.0f, 0.48f, depth) : new Vector3(depth, 0.48f, width + 2.0f);
            timber.AddBox(new Vector3(s.Position.x, deckY + 0.24f, s.Position.y), bridgeSz, Quaternion.identity, Shade(0.82f, rng));
            for (int face = -1; face <= 1; face += 2)
            {
                float fOff = face * (depth * 0.5f - 0.18f);
                var breastPos = alongX
                    ? new Vector3(s.Position.x, deckY + 0.72f, s.Position.y + fOff)
                    : new Vector3(s.Position.x + fOff, deckY + 0.72f, s.Position.y);
                var breastSz = alongX
                    ? new Vector3(width + 0.6f, 0.56f, 0.34f)
                    : new Vector3(0.34f, 0.56f, width + 0.6f);
                timber.AddBox(breastPos, breastSz, Quaternion.identity, Shade(0.86f, rng));

                int gMerlons = Mathf.Max(4, Mathf.RoundToInt(width / 1.45f));
                float gStep = width / gMerlons;
                for (int m = 0; m < gMerlons; m += 2)
                {
                    float along = -width * 0.5f + (m + 0.5f) * gStep;
                    var mc = alongX
                        ? new Vector3(s.Position.x + along, deckY + 1.32f, s.Position.y + fOff)
                        : new Vector3(s.Position.x + fOff, deckY + 1.32f, s.Position.y + along);
                    var ms = alongX
                        ? new Vector3(gStep * 0.84f, 0.72f, 0.36f)
                        : new Vector3(0.36f, 0.72f, gStep * 0.84f);
                    timber.AddBox(mc, ms, Quaternion.identity, Shade(0.90f, rng));
                }
            }

            // Recessed heavy oak doors (intact) or smashed splinters (breached).
            if (!breached)
            {
                float doorH = clearH - 0.10f;
                for (int leaf = 0; leaf < 2; leaf++)
                {
                    float along = (leaf == 0 ? -0.25f : 0.25f) * (width - 0.2f);
                    float leafW = (width - 0.28f) * 0.495f;
                    var pos = AxisPoint3(s.Position, alongX, along, footing + doorH * 0.5f);
                    var sz = alongX ? new Vector3(leafW, doorH, 0.44f) : new Vector3(0.44f, doorH, leafW);
                    timber.AddBox(pos, sz, Quaternion.identity, Shade(0.84f, rng));
                    for (int b = 0; b < 3; b++)
                    {
                        var bPos = AxisPoint3(s.Position, alongX, along, footing + doorH * (0.20f + b * 0.30f));
                        var bSz = alongX ? new Vector3(leafW * 0.94f, 0.16f, 0.54f) : new Vector3(0.54f, 0.16f, leafW * 0.94f);
                        iron.AddBox(bPos, bSz, Quaternion.identity, Shade(0.70f, rng));
                    }
                }
            }
            else
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    var deb = AxisPoint3(s.Position, alongX, side * width * 0.42f, footing + 0.22f);
                    timber.AddBox(deb, new Vector3(1.5f, 0.22f, 0.48f), AxisAngle(Vector3.up, 32f * side), Shade(0.72f, rng));
                }
            }
        }

        // Fence: posts and two terrain-following rails along the long axis of the rect.
        private void AddFence(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float len = (alongX ? half.x : half.y) * 2f;
            float h = Mathf.Max(0.7f, s.Height);

            var timber = _builders[Timber];
            int posts = Mathf.Max(2, Mathf.RoundToInt(len / 1.6f));
            var postPts = new Vector3[posts];
            for (int i = 0; i < posts; i++)
            {
                float t = posts == 1 ? 0.5f : i / (float)(posts - 1);
                float along = -len * 0.5f + t * len;
                var xz = alongX ? new Vector2(s.Position.x + along, s.Position.y) : new Vector2(s.Position.x, s.Position.y + along);
                float py = terrain.SampleHeight(xz) - 0.14f;
                postPts[i] = new Vector3(xz.x, py, xz.y);
                float ph = h * (0.92f + 0.12f * (float)rng.NextDouble()) + 0.14f;
                timber.AddBox(new Vector3(xz.x, py + ph * 0.5f, xz.y),
                    new Vector3(0.14f, ph, 0.14f), Quaternion.identity, Shade(0.85f, rng));
            }
            for (int r = 0; r < 2; r++)
            {
                float dy = 0.14f + h * (0.38f + 0.42f * r);
                for (int i = 0; i < posts - 1; i++)
                {
                    timber.AddBeam(postPts[i] + Vector3.up * dy, postPts[i + 1] + Vector3.up * dy,
                        0.09f, Shade(0.8f, rng));
                }
            }
        }

        // Palisade: field palisades (h < 3.4m) stay light sharpened stake fences hugging slopes;
        // tall fortified city wooden walls (h >= 3.4m, e.g. Small City / Hillfort) render as full
        // Rome II timber rampart walls matching stone-wall mass, height, walkway, battlements, and buttresses.
        private void AddPalisade(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float len = (alongX ? half.x : half.y) * 2f;
            float thick = Mathf.Max(1.6f, (alongX ? half.y : half.x) * 2f);
            float h = Mathf.Max(1.4f, s.Height);
            float footing = Footing(terrain, s, 0.20f);
            var timber = _builders[Timber];

            if (h >= 3.4f)
            {
                AddFortifiedWoodenWall(s, footing, alongX, len, thick, h, rng);
                return;
            }

            int stakes = Mathf.Max(4, Mathf.RoundToInt(len / 0.42f));
            for (int i = 0; i < stakes; i++)
            {
                float along = -len * 0.5f + (i + 0.5f) * (len / stakes);
                float sh = h * (0.9f + 0.16f * (float)rng.NextDouble()) + 0.16f;
                float lean = ((float)rng.NextDouble() - 0.5f) * 0.06f;
                var xz = alongX
                    ? new Vector2(s.Position.x + along, s.Position.y + lean)
                    : new Vector2(s.Position.x + lean, s.Position.y + along);
                float sy = terrain.SampleHeight(xz) - 0.16f;
                timber.AddTaperedCylinder(new Vector3(xz.x, sy, xz.y), 0.13f, 0.035f, sh, 5, Shade(0.82f, rng));
            }
            int railSegs = Mathf.Max(2, Mathf.RoundToInt(len / 2.2f));
            for (int r = 0; r < 2; r++)
            {
                float dy = h * (0.30f + 0.36f * r);
                for (int k = 0; k < railSegs; k++)
                {
                    float a0 = -len * 0.5f + (k / (float)railSegs) * len;
                    float a1 = -len * 0.5f + ((k + 1) / (float)railSegs) * len;
                    var p0 = alongX ? new Vector2(s.Position.x + a0, s.Position.y) : new Vector2(s.Position.x, s.Position.y + a0);
                    var p1 = alongX ? new Vector2(s.Position.x + a1, s.Position.y) : new Vector2(s.Position.x, s.Position.y + a1);
                    timber.AddBeam(
                        new Vector3(p0.x, terrain.SampleHeight(p0) + dy, p0.y),
                        new Vector3(p1.x, terrain.SampleHeight(p1) + dy, p1.y),
                        0.10f, Shade(0.72f, rng));
                }
            }
        }

        // Rome II fortified wooden city wall (murus gallicus / timber-and-earth rampart):
        // wide battered earth plinth, solid log-revetted curtain body, heavy horizontal tie beams,
        // elevated timber rampart walkway deck, outer crenellated wooden battlements, inner guard rail,
        // and rear timber buttresses.
        private void AddFortifiedWoodenWall(BattlefieldDefinition.Structure s, float footing,
            bool alongX, float len, float thick, float h, System.Random rng)
        {
            var timber = _builders[Timber];
            var thatch = _builders[Thatch];
            var iron = _builders[Iron];

            float bodyH = h * 0.80f;
            float walkwayY = footing + bodyH;
            float outerSign = alongX
                ? (s.Position.y >= 0f ? 1f : -1f)
                : (s.Position.x >= 0f ? 1f : -1f);

            // 1) Wide battered earth-and-timber rampart embankment base.
            float plinthH = Mathf.Min(1.05f, bodyH * 0.28f);
            var plinthSz = alongX
                ? new Vector3(len + 0.18f, plinthH, thick + 0.56f)
                : new Vector3(thick + 0.56f, plinthH, len + 0.18f);
            thatch.AddBox(new Vector3(s.Position.x, footing + plinthH * 0.5f, s.Position.y),
                plinthSz, Quaternion.identity, Shade(0.74f, rng));

            // 2) Continuous solid heavy-timber rampart core (zero see-through gaps) + segmented log relief.
            int segs = Mathf.Max(1, Mathf.RoundToInt(len / 4.0f));
            float segLen = len / segs;
            for (int i = 0; i < segs; i++)
            {
                float along = -len * 0.5f + (i + 0.5f) * segLen;
                var center = alongX
                    ? new Vector3(s.Position.x + along, footing + bodyH * 0.5f, s.Position.y)
                    : new Vector3(s.Position.x, footing + bodyH * 0.5f, s.Position.y + along);
                var size = alongX
                    ? new Vector3(segLen + 0.05f, bodyH, thick * 0.92f)
                    : new Vector3(thick * 0.92f, bodyH, segLen + 0.05f);
                timber.AddBox(center, size, Quaternion.identity, Shade(0.84f + 0.05f * (i % 2), rng));
            }

            // Heavy vertical facing logs embedded along the outer face so it unmistakably reads as timber logs.
            int faceLogs = Mathf.Max(4, Mathf.RoundToInt(len / 0.95f));
            float logStep = len / faceLogs;
            float outerFaceOff = outerSign * (thick * 0.46f);
            for (int i = 0; i < faceLogs; i++)
            {
                float along = -len * 0.5f + (i + 0.5f) * logStep;
                var basePos = alongX
                    ? new Vector3(s.Position.x + along, footing, s.Position.y + outerFaceOff)
                    : new Vector3(s.Position.x + outerFaceOff, footing, s.Position.y + along);
                timber.AddTaperedCylinder(basePos, 0.24f, 0.20f, bodyH + 0.16f, 6, Shade(0.78f + 0.08f * (i % 2), rng));
            }

            // Heavy horizontal binding cross-beams on both faces for wall cohesion & Roman/Celtic framing.
            for (int band = 0; band < 3; band++)
            {
                float by = footing + bodyH * (0.26f + band * 0.30f);
                var beamSz = alongX
                    ? new Vector3(len + 0.10f, 0.24f, thick + 0.24f)
                    : new Vector3(thick + 0.24f, 0.24f, len + 0.10f);
                timber.AddBox(new Vector3(s.Position.x, by, s.Position.y), beamSz, Quaternion.identity, Shade(0.70f, rng));
            }

            // 3) Projecting planked timber rampart walkway deck on top (archers stand here!).
            var deckSz = alongX
                ? new Vector3(len + 0.16f, 0.28f, thick + 0.38f)
                : new Vector3(thick + 0.38f, 0.28f, len + 0.16f);
            timber.AddBox(new Vector3(s.Position.x, walkwayY + 0.06f, s.Position.y),
                deckSz, Quaternion.identity, Shade(0.92f, rng));

            // 4) Outer-facing solid timber breastwork + crenellated wooden battlements (merlons) + low inner rail.
            float parapetThick = Mathf.Clamp(thick * 0.22f, 0.32f, 0.50f);
            float outerOff = outerSign * (thick * 0.5f - parapetThick * 0.42f);
            float innerOff = -outerSign * (thick * 0.5f - 0.16f);

            float breastH = h * 0.11f;
            var breastPos = alongX
                ? new Vector3(s.Position.x, walkwayY + 0.18f + breastH * 0.5f, s.Position.y + outerOff)
                : new Vector3(s.Position.x + outerOff, walkwayY + 0.18f + breastH * 0.5f, s.Position.y);
            var breastSz = alongX
                ? new Vector3(len, breastH, parapetThick)
                : new Vector3(parapetThick, breastH, len);
            timber.AddBox(breastPos, breastSz, Quaternion.identity, Shade(0.88f, rng));

            var innerRailPos = alongX
                ? new Vector3(s.Position.x, walkwayY + 0.18f + 0.26f, s.Position.y + innerOff)
                : new Vector3(s.Position.x + innerOff, walkwayY + 0.18f + 0.26f, s.Position.y);
            var innerRailSz = alongX
                ? new Vector3(len, 0.52f, 0.24f)
                : new Vector3(0.24f, 0.52f, len);
            timber.AddBox(innerRailPos, innerRailSz, Quaternion.identity, Shade(0.80f, rng));

            float merlonH = Mathf.Clamp(h * 0.17f, 0.65f, 1.05f);
            int merlons = Mathf.Max(2, Mathf.RoundToInt(len / 1.55f));
            float mStep = len / merlons;
            for (int i = 0; i < merlons; i += 2)
            {
                float along = -len * 0.5f + (i + 0.5f) * mStep;
                float my = walkwayY + 0.18f + breastH + merlonH * 0.5f;
                var mc = alongX
                    ? new Vector3(s.Position.x + along, my, s.Position.y + outerOff)
                    : new Vector3(s.Position.x + outerOff, my, s.Position.y + along);
                var ms = alongX
                    ? new Vector3(mStep * 0.86f, merlonH, parapetThick)
                    : new Vector3(parapetThick, merlonH, mStep * 0.86f);
                timber.AddBox(mc, ms, Quaternion.identity, Shade(0.92f, rng));
                // Heavy wooden cap beam on each merlon
                var capSz = alongX
                    ? new Vector3(mStep * 0.92f, 0.14f, parapetThick + 0.08f)
                    : new Vector3(parapetThick + 0.08f, 0.14f, mStep * 0.92f);
                timber.AddBox(mc + Vector3.up * (merlonH * 0.5f + 0.05f), capSz, Quaternion.identity, Shade(0.76f, rng));
            }

            // 5) Periodic heavy timber buttresses & iron tie brackets on the inner wall face.
            if (len >= 5f)
            {
                int buttresses = Mathf.Max(2, Mathf.RoundToInt(len / 5.5f));
                for (int i = 0; i < buttresses; i++)
                {
                    float along = -len * 0.42f + (i / (float)Mathf.Max(1, buttresses - 1)) * (len * 0.84f);
                    float bOff = -outerSign * (thick * 0.5f + 0.28f);
                    var bc = alongX
                        ? new Vector3(s.Position.x + along, footing + bodyH * 0.48f, s.Position.y + bOff)
                        : new Vector3(s.Position.x + bOff, footing + bodyH * 0.48f, s.Position.y + along);
                    var bs = alongX ? new Vector3(0.54f, bodyH * 0.96f, 0.62f) : new Vector3(0.62f, bodyH * 0.96f, 0.54f);
                    timber.AddBox(bc, bs, Quaternion.identity, Shade(0.74f, rng));
                    // Iron bracing band on outer face
                    var ib = alongX
                        ? new Vector3(s.Position.x + along, footing + bodyH * 0.56f, s.Position.y + outerSign * (thick * 0.5f + 0.12f))
                        : new Vector3(s.Position.x + outerSign * (thick * 0.5f + 0.12f), footing + bodyH * 0.56f, s.Position.y + along);
                    var ibSz = alongX ? new Vector3(0.22f, 0.42f, 0.12f) : new Vector3(0.12f, 0.42f, 0.22f);
                    iron.AddBox(ib, ibSz, Quaternion.identity, Shade(0.72f, rng));
                }
            }
        }

        // Tent: canvas cone grounded below its lowest perimeter rim so slopes never expose an air gap.
        private void AddTent(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            float r = Mathf.Max(0.9f, s.Radius);
            float h = Mathf.Max(1.5f, s.Height);
            float centerY = terrain.SampleHeight(s.Position);
            float minY = centerY;
            minY = Mathf.Min(minY, terrain.SampleHeight(s.Position + new Vector2(r, 0f)));
            minY = Mathf.Min(minY, terrain.SampleHeight(s.Position - new Vector2(r, 0f)));
            minY = Mathf.Min(minY, terrain.SampleHeight(s.Position + new Vector2(0f, r)));
            minY = Mathf.Min(minY, terrain.SampleHeight(s.Position - new Vector2(0f, r)));
            float baseY = minY - 0.22f;
            float totalH = (centerY + h) - baseY;

            var canvas = _builders[Canvas];
            var timber = _builders[Timber];
            var basePos = new Vector3(s.Position.x, baseY, s.Position.y);
            canvas.AddTaperedCylinder(basePos, r, 0.07f, totalH, 8, Shade(0.92f, rng));
            timber.AddBeam(basePos, new Vector3(s.Position.x, centerY + h + 0.35f, s.Position.y), 0.07f, Shade(0.75f, rng));

            float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            var dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            float doorGround = terrain.SampleHeight(s.Position + new Vector2(dir.x, dir.z) * (r * 0.93f));
            var door = new Vector3(s.Position.x + dir.x * (r * 0.93f), doorGround + h * 0.20f, s.Position.y + dir.z * (r * 0.93f));
            timber.AddBox(door, new Vector3(0.34f, h * 0.48f, 0.06f),
                Quaternion.LookRotation(dir, Vector3.up), Shade(0.45f, rng));
        }

        // Fortified camp: stake ring with a gate gap, three tents, a fire and two standards —
        // every stake, rail, hearth stone, and pole samples exact local ground so nothing floats on hills.
        private void AddCamp(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            float r = Mathf.Max(3f, s.Radius);
            var timber = _builders[Timber];

            int stakes = Mathf.Max(18, Mathf.RoundToInt(2f * Mathf.PI * r / 0.55f));
            float gate = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            for (int i = 0; i < stakes; i++)
            {
                float a = i / (float)stakes * Mathf.PI * 2f;
                if (Mathf.Abs(Mathf.DeltaAngle(a * Mathf.Rad2Deg, gate * Mathf.Rad2Deg)) < 22f) continue;
                float sh = 2.05f + 0.35f * (float)rng.NextDouble();
                var p = new Vector2(s.Position.x + Mathf.Cos(a) * r, s.Position.y + Mathf.Sin(a) * r);
                float py = terrain.SampleHeight(p) - 0.16f;
                timber.AddTaperedCylinder(new Vector3(p.x, py, p.y),
                    0.13f, 0.035f, sh, 5, Shade(0.8f, rng));
            }
            const int rails = 24;
            for (int i = 0; i < rails; i++)
            {
                float a0 = i / (float)rails * Mathf.PI * 2f;
                float a1 = (i + 1) / (float)rails * Mathf.PI * 2f;
                float mid = (a0 + a1) * 0.5f * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(mid, gate * Mathf.Rad2Deg)) < 24f) continue;
                var p0 = new Vector2(s.Position.x + Mathf.Cos(a0) * r, s.Position.y + Mathf.Sin(a0) * r);
                var p1 = new Vector2(s.Position.x + Mathf.Cos(a1) * r, s.Position.y + Mathf.Sin(a1) * r);
                timber.AddBeam(
                    new Vector3(p0.x, terrain.SampleHeight(p0) + 1.25f, p0.y),
                    new Vector3(p1.x, terrain.SampleHeight(p1) + 1.25f, p1.y),
                    0.09f, Shade(0.7f, rng));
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
                var rp = new Vector2(s.Position.x + Mathf.Cos(a) * 0.42f, s.Position.y + Mathf.Sin(a) * 0.42f);
                _builders[Rock].AddBoulder(new Vector3(rp.x, terrain.SampleHeight(rp) - 0.04f, rp.y),
                    0.13f, 0.13f, 5, 0.35f, rng, Shade(0.8f, rng));
            }
            float centerY = terrain.SampleHeight(s.Position);
            var center = new Vector3(s.Position.x, centerY, s.Position.y);
            for (int i = 0; i < 3; i++)
            {
                float a = i / 3f * Mathf.PI;
                var off = new Vector3(Mathf.Cos(a) * 0.34f, 0f, Mathf.Sin(a) * 0.34f);
                timber.AddBeam(center + off + new Vector3(0f, 0.04f, 0f),
                    center - off + new Vector3(0f, 0.14f, 0f), 0.07f, Shade(0.45f, rng));
            }

            var banner = _builders[Banner];
            for (int i = 0; i < 2; i++)
            {
                float a = gate + 0.5f + i * 0.45f;
                var bp = new Vector2(s.Position.x + Mathf.Cos(a) * (r * 0.82f), s.Position.y + Mathf.Sin(a) * (r * 0.82f));
                float by = terrain.SampleHeight(bp);
                var basePos = new Vector3(bp.x, by - 0.18f, bp.y);
                var top = new Vector3(bp.x, by + 3.4f, bp.y);
                timber.AddBeam(basePos, top, 0.07f, Shade(0.7f, rng));
                var side = new Vector3(Mathf.Cos(a + 1.57f), 0f, Mathf.Sin(a + 1.57f)) * 0.42f;
                var hi = top - new Vector3(0f, 0.1f, 0f);
                var lo = top - new Vector3(0f, 0.95f, 0f);
                banner.AddQuad(hi, lo, lo + side, hi + side, Shade(0.95f, rng));
                banner.AddQuad(lo, hi, hi + side, lo + side, Shade(0.85f, rng));
            }
        }

        // Biome-aware Rome II urban buildings:
        //  - Mediterranean Roman Cities: warm Plaster walls + Terracotta roofs (Domus, 2-3 story Insula, Taberna).
        //  - Desert / Eastern maps: flat-roofed sun-baked adobe houses with parapet walls, roof beams & shade cloths.
        //  - Hillfort / Celtic towns: timber-framed wattle & thatched longhouses.
        private void AddHouse(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float footing = Footing(terrain, s, 0.12f);
            var center = new Vector3(s.Position.x, footing, s.Position.y);
            var stone = _builders[Stone];
            var timber = _builders[Timber];

            if (_isDesertBiome)
            {
                float dh = Mathf.Max(3.2f, s.Height) * (0.95f + 0.45f * (float)rng.NextDouble());
                var plaster = _builders[Plaster];
                plaster.AddBox(center + Vector3.up * (dh * 0.5f),
                    new Vector3(half.x * 2f, dh, half.y * 2f), Quaternion.identity, Shade(0.90f, rng));
                // Rooftop adobe parapet wall (4 edges)
                float py = footing + dh + 0.28f;
                plaster.AddBox(new Vector3(center.x, py, center.z + half.y - 0.14f), new Vector3(half.x * 2f, 0.56f, 0.28f), Quaternion.identity, Shade(0.94f, rng));
                plaster.AddBox(new Vector3(center.x, py, center.z - half.y + 0.14f), new Vector3(half.x * 2f, 0.56f, 0.28f), Quaternion.identity, Shade(0.94f, rng));
                plaster.AddBox(new Vector3(center.x + half.x - 0.14f, py, center.z), new Vector3(0.28f, 0.56f, half.y * 2f), Quaternion.identity, Shade(0.92f, rng));
                plaster.AddBox(new Vector3(center.x - half.x + 0.14f, py, center.z), new Vector3(0.28f, 0.56f, half.y * 2f), Quaternion.identity, Shade(0.92f, rng));
                // Projecting cedar roof joists + shade awning
                for (int b = -1; b <= 1; b++)
                    timber.AddBox(new Vector3(center.x + b * half.x * 0.55f, footing + dh - 0.22f, center.z),
                        new Vector3(0.16f, 0.16f, half.y * 2.26f), Quaternion.identity, Shade(0.65f, rng));
                _builders[Canvas].AddBox(new Vector3(center.x, footing + dh + 1.05f, center.z),
                    new Vector3(half.x * 1.45f, 0.08f, half.y * 1.35f), Quaternion.identity, Shade(0.92f, rng));
                timber.AddBox(new Vector3(center.x, footing + 0.72f, center.z + half.y + 0.03f),
                    new Vector3(0.72f, 1.44f, 0.10f), Quaternion.identity, Shade(0.42f, rng));
                return;
            }

            int variant = rng.Next(3); // 0 = Domus, 1 = tall Roman Insula, 2 = Merchant Taberna
            float h = Mathf.Max(3.0f, s.Height) * (variant == 1 ? 1.62f : variant == 2 ? 1.18f : 1.08f);
            var wallBuilder = _builders[_isTimberTown ? Timber : Plaster];
            var roof = _builders[_isTimberTown ? Thatch : Terracotta];

            float wallH = h * (variant == 1 ? 0.75f : 0.63f);
            // Deep grounded stone foundation plinth extending below footing so sloped hills never expose gaps
            stone.AddBox(center + new Vector3(0f, -0.14f, 0f),
                new Vector3(half.x * 2f + 0.24f, 1.24f, half.y * 2f + 0.24f), Quaternion.identity, Shade(0.78f, rng));
            // Warm Roman plaster (or Celtic timber) main walls
            wallBuilder.AddBox(center + new Vector3(0f, wallH * 0.5f, 0f),
                new Vector3(half.x * 2f, wallH, half.y * 2f), Quaternion.identity, Shade(0.92f, rng));

            if (variant == 1)
            {
                // Multi-story Roman Insula: stringcourse timber floor belts & upper shuttered windows
                timber.AddBox(center + new Vector3(0f, wallH * 0.50f, 0f),
                    new Vector3(half.x * 2.08f, 0.18f, half.y * 2.08f), Quaternion.identity, Shade(0.62f, rng));
                for (int side = -1; side <= 1; side += 2)
                {
                    var uWin = alongX
                        ? new Vector3(center.x + side * half.x * 0.48f, footing + wallH * 0.76f, center.z + half.y + 0.04f)
                        : new Vector3(center.x + half.x + 0.04f, footing + wallH * 0.76f, center.z + side * half.y * 0.48f);
                    var uSz = alongX ? new Vector3(0.48f, 0.54f, 0.08f) : new Vector3(0.08f, 0.54f, 0.48f);
                    timber.AddBox(uWin, uSz, Quaternion.identity, Shade(0.36f, rng));
                }
            }
            else if (variant == 2)
            {
                // Roman taberna market awning projecting over the street
                var awningPos = alongX
                    ? new Vector3(center.x, footing + wallH * 0.56f, center.z + half.y + 0.50f)
                    : new Vector3(center.x + half.x + 0.50f, footing + wallH * 0.56f, center.z);
                var awningSz = alongX ? new Vector3(half.x * 1.65f, 0.10f, 0.98f) : new Vector3(0.98f, 0.10f, half.y * 1.65f);
                _builders[Canvas].AddBox(awningPos, awningSz, Quaternion.identity, Shade(0.94f, rng));
            }

            float y0 = footing + wallH;
            float y1 = footing + h;
            float over = 0.34f;
            float rx = half.x + over, rz = half.y + over;
            if (alongX)
            {
                var a = new Vector3(center.x - rx, y0, center.z - rz);
                var b = new Vector3(center.x + rx, y0, center.z - rz);
                var c = new Vector3(center.x + rx, y1, center.z);
                var d = new Vector3(center.x - rx, y1, center.z);
                var e = new Vector3(center.x - rx, y0, center.z + rz);
                var f = new Vector3(center.x + rx, y0, center.z + rz);
                roof.AddQuad(a, b, c, d, Shade(0.94f, rng));
                roof.AddQuad(b, a, d, c, Shade(0.80f, rng));
                roof.AddQuad(f, e, d, c, Shade(0.90f, rng));
                roof.AddQuad(e, f, c, d, Shade(0.76f, rng));
                wallBuilder.AddTriFlat(new Vector3(center.x - half.x, y0, center.z - half.y),
                    new Vector3(center.x - half.x, y0, center.z + half.y),
                    new Vector3(center.x - half.x, y1, center.z), Shade(0.90f, rng));
                wallBuilder.AddTriFlat(new Vector3(center.x - half.x, y0, center.z + half.y),
                    new Vector3(center.x - half.x, y0, center.z - half.y),
                    new Vector3(center.x - half.x, y1, center.z), Shade(0.90f, rng));
                wallBuilder.AddTriFlat(new Vector3(center.x + half.x, y0, center.z + half.y),
                    new Vector3(center.x + half.x, y0, center.z - half.y),
                    new Vector3(center.x + half.x, y1, center.z), Shade(0.90f, rng));
                wallBuilder.AddTriFlat(new Vector3(center.x + half.x, y0, center.z - half.y),
                    new Vector3(center.x + half.x, y0, center.z + half.y),
                    new Vector3(center.x + half.x, y1, center.z), Shade(0.90f, rng));
            }
            else
            {
                var a = new Vector3(center.x - rx, y0, center.z - rz);
                var b = new Vector3(center.x - rx, y0, center.z + rz);
                var c = new Vector3(center.x, y1, center.z + rz);
                var d = new Vector3(center.x, y1, center.z - rz);
                var e = new Vector3(center.x + rx, y0, center.z - rz);
                var f = new Vector3(center.x + rx, y0, center.z + rz);
                roof.AddQuad(b, a, d, c, Shade(0.94f, rng));
                roof.AddQuad(a, b, c, d, Shade(0.80f, rng));
                roof.AddQuad(e, f, c, d, Shade(0.90f, rng));
                roof.AddQuad(f, e, d, c, Shade(0.76f, rng));
                wallBuilder.AddTriFlat(new Vector3(center.x - half.x, y0, center.z - half.y),
                    new Vector3(center.x + half.x, y0, center.z - half.y),
                    new Vector3(center.x, y1, center.z - half.y), Shade(0.90f, rng));
                wallBuilder.AddTriFlat(new Vector3(center.x + half.x, y0, center.z - half.y),
                    new Vector3(center.x - half.x, y0, center.z - half.y),
                    new Vector3(center.x, y1, center.z - half.y), Shade(0.90f, rng));
                wallBuilder.AddTriFlat(new Vector3(center.x + half.x, y0, center.z + half.y),
                    new Vector3(center.x - half.x, y0, center.z + half.y),
                    new Vector3(center.x, y1, center.z + half.y), Shade(0.90f, rng));
                wallBuilder.AddTriFlat(new Vector3(center.x - half.x, y0, center.z + half.y),
                    new Vector3(center.x + half.x, y0, center.z + half.y),
                    new Vector3(center.x, y1, center.z + half.y), Shade(0.90f, rng));
            }

            // Doorway, shuttered windows, timber corner posts, crates, ridge beam & chimney.
            var doorPos = alongX
                ? new Vector3(center.x, footing + 0.72f, center.z + half.y + 0.04f)
                : new Vector3(center.x + half.x + 0.04f, footing + 0.72f, center.z);
            var doorSize = alongX ? new Vector3(0.70f, 1.44f, 0.10f) : new Vector3(0.10f, 1.44f, 0.70f);
            timber.AddBox(doorPos, doorSize, Quaternion.identity, Shade(0.45f, rng));
            for (int side = -1; side <= 1; side += 2)
            {
                var winPos = alongX
                    ? new Vector3(center.x + side * half.x * 0.52f, footing + wallH * 0.62f, center.z + half.y + 0.04f)
                    : new Vector3(center.x + half.x + 0.04f, footing + wallH * 0.62f, center.z + side * half.y * 0.52f);
                var winSize = alongX ? new Vector3(0.46f, 0.50f, 0.08f) : new Vector3(0.08f, 0.50f, 0.46f);
                timber.AddBox(winPos, winSize, Quaternion.identity, Shade(0.38f, rng));
            }
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sz = -1; sz <= 1; sz += 2)
                timber.AddBox(new Vector3(center.x + sx * half.x, footing + wallH * 0.5f, center.z + sz * half.y),
                    new Vector3(0.16f, wallH, 0.16f), Quaternion.identity, Shade(0.58f, rng));
            var r0 = alongX ? new Vector3(center.x - rx, y1, center.z) : new Vector3(center.x, y1, center.z - rz);
            var r1 = alongX ? new Vector3(center.x + rx, y1, center.z) : new Vector3(center.x, y1, center.z + rz);
            timber.AddBeam(r0, r1, 0.12f, Shade(0.65f, rng));
            stone.AddBox(new Vector3(center.x + (alongX ? half.x * 0.48f : 0f), y1 + 0.16f,
                center.z + (alongX ? 0f : half.y * 0.48f)),
                new Vector3(0.42f, 0.85f, 0.42f), Quaternion.identity, Shade(0.84f, rng));
        }

        // Tall multi-tiered Roman watchtower with battered plinth, dark iron arrow-slits,
        // corbelled parapet cornice, crenellated timber fighting deck and crimson standard.
        private void AddTower(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            float h = Mathf.Max(4.5f, s.Height);
            float footing = Footing(terrain, s, 0.16f);
            var stone = _builders[Stone];
            var timber = _builders[Timber];
            var iron = _builders[Iron];
            var banner = _builders[Banner];

            float shaftH = h * 0.84f;
            int courses = 5;
            for (int c = 0; c < courses; c++)
            {
                float t = c / (float)courses;
                float scale = Mathf.Lerp(1.04f, 0.88f, t);
                float courseH = shaftH / courses;
                float y = footing + c * courseH + courseH * 0.5f;
                stone.AddBox(new Vector3(s.Position.x, y, s.Position.y),
                    new Vector3(half.x * 2f * scale, courseH + 0.04f, half.y * 2f * scale),
                    Quaternion.identity, Shade(0.86f + 0.05f * (c % 2), rng));
            }
            // Deep battered base plinth extending 0.7m down + mid-height stone belt course.
            stone.AddBox(new Vector3(s.Position.x, footing + 0.08f, s.Position.y),
                new Vector3(half.x * 2.28f, 1.56f, half.y * 2.28f), Quaternion.identity, Shade(0.74f, rng));
            stone.AddBox(new Vector3(s.Position.x, footing + shaftH * 0.50f, s.Position.y),
                new Vector3(half.x * 2.02f, 0.22f, half.y * 2.02f), Quaternion.identity, Shade(0.92f, rng));
            // Dark arrow-slit embrasures on all 4 faces (2 tiers).
            for (int tier = 0; tier < 2; tier++)
            {
                float slitY = footing + shaftH * (0.36f + tier * 0.34f);
                float sxSlit = half.x * 0.94f;
                float szSlit = half.y * 0.94f;
                iron.AddBox(new Vector3(s.Position.x, slitY, s.Position.y + szSlit), new Vector3(0.20f, 0.92f, 0.10f), Quaternion.identity, Shade(0.55f, rng));
                iron.AddBox(new Vector3(s.Position.x, slitY, s.Position.y - szSlit), new Vector3(0.20f, 0.92f, 0.10f), Quaternion.identity, Shade(0.55f, rng));
                iron.AddBox(new Vector3(s.Position.x + sxSlit, slitY, s.Position.y), new Vector3(0.10f, 0.92f, 0.20f), Quaternion.identity, Shade(0.55f, rng));
                iron.AddBox(new Vector3(s.Position.x - sxSlit, slitY, s.Position.y), new Vector3(0.10f, 0.92f, 0.20f), Quaternion.identity, Shade(0.55f, rng));
            }
            // Corbelled parapet cornice + timber deck + 8 battlement merlons.
            float topY = footing + shaftH;
            float px = half.x * 1.08f, pz = half.y * 1.08f;
            stone.AddBox(new Vector3(s.Position.x, topY + 0.18f, s.Position.y),
                new Vector3(px * 2f, 0.36f, pz * 2f), Quaternion.identity, Shade(0.96f, rng));
            timber.AddBox(new Vector3(s.Position.x, topY + 0.38f, s.Position.y),
                new Vector3(px * 1.76f, 0.10f, pz * 1.76f), Quaternion.identity, Shade(0.76f, rng));
            float merlonH = Mathf.Clamp(h * 0.16f, 0.75f, 1.35f);
            for (int sx = -1; sx <= 1; sx++)
            for (int sz = -1; sz <= 1; sz++)
            {
                if (sx == 0 && sz == 0) continue;
                stone.AddBox(new Vector3(s.Position.x + sx * (px - 0.26f), topY + 0.36f + merlonH * 0.5f,
                        s.Position.y + sz * (pz - 0.26f)),
                    new Vector3(0.56f, merlonH, 0.56f), Quaternion.identity, Shade(0.94f, rng));
            }
            // Tall garrison standard flying from the tower top.
            var poleBase = new Vector3(s.Position.x + px * 0.55f, topY + 0.38f, s.Position.y);
            var poleTop = poleBase + Vector3.up * 2.9f;
            timber.AddBeam(poleBase, poleTop, 0.065f, Shade(0.72f, rng));
            var hi = poleTop - Vector3.up * 0.10f;
            var lo = poleTop - Vector3.up * 1.05f;
            var sideV = Vector3.right * 0.60f;
            banner.AddQuad(hi, lo, lo + sideV, hi + sideV, Shade(0.95f, rng));
            banner.AddQuad(lo, hi, hi + sideV, lo + sideV, Shade(0.85f, rng));
        }

        // Monumental Roman stone bridge: raised stone side parapets, triangular cutwater piers,
        // visible side arch moldings and heavy corner bollards.
        private void AddStoneBridge(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            var half = s.RectHalfExtent;
            var stone = _builders[Stone];
            int courses = Mathf.CeilToInt(half.y * 2.4f);
            float run = 2f * half.y / courses;
            for (int row = 0; row < courses; row++)
            {
                float z = s.Position.y - half.y + run * (row + 0.5f);
                float level = terrain.SampleHeight(new Vector2(s.Position.x, z));
                // Flagstone bridge roadway deck
                stone.AddBox(new Vector3(s.Position.x, level - 0.04f, z),
                    new Vector3(half.x * 2f - 0.4f, 0.16f, run + 0.02f), Quaternion.identity, Shade(0.92f, rng));

                // Tall Roman stone side parapets (1.05m high) with projecting coping rail
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = s.Position.x + side * (half.x - 0.24f);
                    stone.AddBox(new Vector3(x, level + 0.46f, z), new Vector3(0.46f, 0.96f, run + 0.02f),
                        Quaternion.identity, Shade(0.88f, rng));
                    stone.AddBox(new Vector3(x, level + 1.00f, z), new Vector3(0.58f, 0.18f, run + 0.03f),
                        Quaternion.identity, Shade(0.96f, rng));
                    // Side spandrel masonry down into the river bed
                    float relative = z - (s.Position.y - half.y);
                    float arch = Mathf.Clamp01(1f - Mathf.Abs(Mathf.Repeat(relative, 8f) - 4f) / 4f);
                    float depth = Mathf.Lerp(2.1f, 0.35f, Mathf.Sqrt(arch));
                    stone.AddBox(new Vector3(x, level - depth * 0.5f, z),
                        new Vector3(0.54f, depth, run + 0.03f), Quaternion.identity, Shade(0.75f, rng));
                }
            }
            // Projecting stone cutwater piers along upstream/downstream bridge sides
            int pierCount = Mathf.Max(2, Mathf.FloorToInt((half.y * 2f) / 8f));
            for (int p = 1; p < pierCount; p++)
            {
                float pz = Mathf.Lerp(s.Position.y - half.y, s.Position.y + half.y, p / (float)pierCount);
                float level = terrain.SampleHeight(new Vector2(s.Position.x, pz));
                for (int side = -1; side <= 1; side += 2)
                {
                    float px = s.Position.x + side * (half.x + 0.45f);
                    stone.AddBox(new Vector3(px, level - 0.25f, pz), new Vector3(1.1f, 2.2f, 1.35f),
                        AxisAngle(Vector3.up, 45f), Shade(0.80f, rng));
                }
            }
            // Heavy corner entry bollards
            for (int side = -1; side <= 1; side += 2)
            for (int end = -1; end <= 1; end += 2)
            {
                var post = s.Position + new Vector2(side * (half.x - 0.32f), end * (half.y - 0.42f));
                float ground = terrain.SampleHeight(post);
                stone.AddBox(new Vector3(post.x, ground + 0.72f, post.y),
                    new Vector3(0.88f, 1.48f, 0.88f), Quaternion.identity, Shade(0.96f, rng));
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

        // Barricade: sharpened stakes leaning over two terrain-following beams, with grounded rubble.
        private void AddBarricade(BattlefieldDefinition.Structure s, BattleTerrain terrain, System.Random rng)
        {
            Vector2 half = s.RectHalfExtent;
            bool alongX = half.x >= half.y;
            float len = (alongX ? half.x : half.y) * 2f;
            float h = Mathf.Max(0.9f, s.Height);

            var timber = _builders[Timber];
            int stakes = Mathf.Max(4, Mathf.RoundToInt(len / 0.5f));
            for (int i = 0; i < stakes; i++)
            {
                float along = -len * 0.5f + (i + 0.5f) * len / stakes;
                float lean = (i % 2 == 0 ? 1f : -1f) * (18f + 12f * (float)rng.NextDouble());
                var rot = alongX ? AxisAngle(Vector3.forward, lean) : AxisAngle(Vector3.right, lean);
                var xz = alongX ? new Vector2(s.Position.x + along, s.Position.y) : new Vector2(s.Position.x, s.Position.y + along);
                float sy = terrain.SampleHeight(xz) - 0.14f;
                timber.AddBox(new Vector3(xz.x, sy + (h + 0.14f) * 0.5f, xz.y),
                    new Vector3(0.13f, (h + 0.14f) * 1.05f, 0.13f), rot, Shade(0.8f, rng));
            }
            var endA = alongX ? new Vector2(s.Position.x - len * 0.5f, s.Position.y) : new Vector2(s.Position.x, s.Position.y - len * 0.5f);
            var endB = alongX ? new Vector2(s.Position.x + len * 0.5f, s.Position.y) : new Vector2(s.Position.x, s.Position.y + len * 0.5f);
            float yA = terrain.SampleHeight(endA);
            float yB = terrain.SampleHeight(endB);
            for (int b = 0; b < 2; b++)
            {
                float dy = h * (0.36f + 0.34f * b);
                timber.AddBeam(new Vector3(endA.x, yA + dy, endA.y), new Vector3(endB.x, yB + dy, endB.y),
                    0.13f, Shade(0.75f, rng));
            }
            AddRubble(s, terrain, 0.22f, 3, rng);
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
            // Deep stone sub-foundation under standing ruin segments so slopes never show air gaps.
            var foundSz = alongX ? new Vector3(standing, 0.72f, thick + 0.14f) : new Vector3(thick + 0.14f, 0.72f, standing);
            var foundCenter = alongX
                ? new Vector3(s.Position.x - len * 0.5f + standing * 0.5f, footing - 0.30f, s.Position.y)
                : new Vector3(s.Position.x, footing - 0.30f, s.Position.y - len * 0.5f + standing * 0.5f);
            stone.AddBox(foundCenter, foundSz, Quaternion.identity, Shade(0.76f, rng));
            AddRubble(s, terrain, 0.4f, 6, rng);
        }

        // Loose stones at the foot of a structure. Each stone samples local ground so rubble never floats.
        private void AddRubble(BattlefieldDefinition.Structure s, BattleTerrain terrain, float maxHeight, int count, System.Random rng)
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
                var xz = alongX
                    ? new Vector2(s.Position.x + along, s.Position.y + across)
                    : new Vector2(s.Position.x + across, s.Position.y + along);
                float gy = terrain.SampleHeight(xz) - 0.08f;
                stone.AddBox(new Vector3(xz.x, gy + hh * 0.5f, xz.y), new Vector3(size, hh + 0.08f, size),
                    AxisAngle(Vector3.up, (float)rng.NextDouble() * 60f), Shade(0.82f, rng));
            }
        }

        // Lowest ground under a 9-point footprint (center + 4 corners + 4 edge midpoints), sunk
        // cleanly so no structure corner or midpoint floats on a hillside.
        private static float Footing(BattleTerrain terrain, BattlefieldDefinition.Structure s, float sink)
        {
            Vector2 half = s.RectHalfExtent;
            float min = terrain.SampleHeight(s.Position);
            min = Mathf.Min(min, terrain.SampleHeight(s.Position + new Vector2(half.x, half.y)));
            min = Mathf.Min(min, terrain.SampleHeight(s.Position - new Vector2(half.x, half.y)));
            min = Mathf.Min(min, terrain.SampleHeight(s.Position + new Vector2(half.x, -half.y)));
            min = Mathf.Min(min, terrain.SampleHeight(s.Position - new Vector2(half.x, -half.y)));
            min = Mathf.Min(min, terrain.SampleHeight(s.Position + new Vector2(half.x, 0f)));
            min = Mathf.Min(min, terrain.SampleHeight(s.Position - new Vector2(half.x, 0f)));
            min = Mathf.Min(min, terrain.SampleHeight(s.Position + new Vector2(0f, half.y)));
            min = Mathf.Min(min, terrain.SampleHeight(s.Position - new Vector2(0f, half.y)));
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
            private readonly Vector3[] _boxCorners = new Vector3[8];
            private int[] _cylRing = new int[16];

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
                var c = _boxCorners;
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
                if (_cylRing.Length < segments) _cylRing = new int[segments];
                var ring = _cylRing;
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
