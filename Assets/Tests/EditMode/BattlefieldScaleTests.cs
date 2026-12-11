using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    // Scale guard rails for the enlarged battlefield: world spans [-200,+200] on a 401x401 grid
    // (~1 m cells), every catalog map is authored for that extent, deployment zones stay fully
    // passable and structure-free, the river ford stays crossable, and soldiers never leave the
    // map or levitate at the new size. Pure Sim/Data (the EditMode asmdef references no
    // Presentation), headless and deterministic.
    public class BattlefieldScaleTests
    {
        private static readonly string[] AllMaps =
        {
            "coast", "desert", "forest", "grassland", "mountain", "river",
            "crossroads", "woodedvalley", "desertoutpost", "cannae", "zama", "gaugamela"
        };

        // Authored map layouts are written for the original 180 m field and scaled once by Get().
        private const float Scale = BattlefieldCatalog.FieldHalfExtent / 90f;

        private static UnitDefinition Small(int size)
        {
            var d = new UnitDefinition { UnitSize = size, Files = 5, Spacing = 1.2f };
            return d;
        }

        // ---- grid / extent ------------------------------------------------

        [Test]
        public void DefaultTerrain_Spans400m_With1mCells()
        {
            var t = new BattleTerrain();
            Assert.AreEqual(200f, t.HalfExtent);
            Assert.AreEqual(401, t.GridSize);
            Assert.AreEqual(1f, t.CellSize(), 1e-5f);
            Assert.AreEqual(401 * 401, t.Heights.Length);
            Assert.AreEqual(401 * 401, t.Blocked.Length);
            Assert.AreEqual(new Vector2(-200f, -200f), t.GridToWorldXZ(0, 0));
            Assert.AreEqual(new Vector2(200f, 200f), t.GridToWorldXZ(400, 400));
            var g = t.WorldToGrid(new Vector2(23f, -47f));
            Assert.AreEqual(223f, g.x, 1e-3f);
            Assert.AreEqual(153f, g.y, 1e-3f);
        }

        [Test]
        public void TerrainEffects_GridMatchesTerrain()
        {
            var fx = new TerrainEffects();
            Assert.AreEqual(401, TerrainEffects.GridSize);
            Assert.AreEqual(200f, TerrainEffects.HalfExtent);
            Assert.AreEqual(401 * 401, fx.Surfaces.Length);
            Assert.AreEqual(1f, fx.CellSize(), 1e-5f);
            fx.StampRect((int)BattlefieldDefinition.SurfaceType.Road,
                new Vector2(50f, -59f), new Vector2(58f, -50f));
            Assert.AreEqual((int)BattlefieldDefinition.SurfaceType.Road, fx.SurfaceAt(new Vector2(55f, -55f)));
            Assert.AreEqual((int)BattlefieldDefinition.SurfaceType.Grass, fx.SurfaceAt(new Vector2(-55f, 55f)));
        }

        [Test]
        public void ClampToBounds_UsesNewExtent()
        {
            var t = new BattleTerrain();
            Assert.AreEqual(new Vector2(100f, -100f), t.ClampToBounds(new Vector2(100f, -100f)));
            Assert.AreEqual(new Vector2(198f, -198f), t.ClampToBounds(new Vector2(200f, -200f), 2f));
            Assert.AreEqual(new Vector2(45f, 45f), t.ClampToBounds(new Vector2(45f, 45f)));
        }

        [Test]
        public void NearestPassable_WorksBeyondOldExtent()
        {
            var t = new BattleTerrain();
            t.SetFlat();
            t.BlockCircle(new Vector2(75f, 75f), 3f);
            Assert.IsFalse(t.IsPassable(new Vector2(75f, 75f)));
            Vector2 np = t.NearestPassable(new Vector2(75f, 75f));
            Assert.IsTrue(t.IsPassable(np), "nearest passable must resolve outside the old 30 m field");
            Assert.LessOrEqual(Vector2.Distance(np, new Vector2(75f, 75f)), 12f);
            Assert.IsTrue(t.IsPassable(new Vector2(85f, -85f), BattleTerrain.AgentClearance));
        }

        [Test]
        public void SpatialGrid_CoversTheDoubledField()
        {
            Assert.AreEqual(400f, SpatialHashGrid.GridExtent);
            var grid = new SpatialHashGrid(2f);
            var positions = new[]
            {
                new Vector3(148f, 0f, 148f),
                new Vector3(149f, 0f, 149f),
                new Vector3(-148f, 0f, -148f),
            };
            grid.Rebuild(positions, positions.Length);
            var buf = new List<int>();
            var near = grid.QueryNeighbors(new Vector3(148.5f, 0f, 148.5f), 2f, buf);
            Assert.IsTrue(near.Contains(0), "corner soldiers must hash into distinct queryable cells");
            Assert.IsTrue(near.Contains(1));
            Assert.IsFalse(near.Contains(2), "far corner must not be a neighbor candidate");
        }

        // ---- catalog at the new extent -------------------------------------

        [Test]
        public void AllMaps_BuildTerrainAtTheNewExtent()
        {
            foreach (var id in AllMaps)
            {
                var b = BattlefieldBuilder.Build(BattlefieldCatalog.Get(id));
                Assert.AreEqual(200f, b.Terrain.HalfExtent, id);
                Assert.AreEqual(401, b.Terrain.GridSize, id);
                Assert.AreEqual(401 * 401, b.Effects.Surfaces.Length, id);
            }
        }

        [Test]
        public void AllMaps_StructuresStayInsideTheNewBounds()
        {
            foreach (var id in AllMaps)
            {
                var def = BattlefieldCatalog.Get(id);
                foreach (var s in def.Structures)
                {
                    Vector2 half = s.Shape == BattlefieldDefinition.Structure.StructureShape.Circle
                        ? new Vector2(s.Radius, s.Radius) : s.RectHalfExtent;
                    Assert.GreaterOrEqual(s.Position.x - half.x, -199.5f, id + " west");
                    Assert.LessOrEqual(s.Position.x + half.x, 199.5f, id + " east");
                    Assert.GreaterOrEqual(s.Position.y - half.y, -199.5f, id + " south");
                    Assert.LessOrEqual(s.Position.y + half.y, 199.5f, id + " north");
                }
            }
        }

        [Test]
        public void AllMaps_DeploymentZonesArePassableAndStructureFree()
        {
            foreach (var id in AllMaps)
            {
                var def = BattlefieldCatalog.Get(id);
                var b = BattlefieldBuilder.Build(def);
                Assert.GreaterOrEqual(def.DeploymentHalfExtent.x * def.DeploymentHalfExtent.y * 4f, 3000f,
                    id + " needs room to lay out an army");
                Vector2 separation = def.DeploymentZoneA - def.DeploymentZoneB;
                Assert.IsTrue(Mathf.Abs(separation.x) >= def.DeploymentHalfExtent.x * 2f
                    || Mathf.Abs(separation.y) >= def.DeploymentHalfExtent.y * 2f, id + " zones overlap");
                foreach (var zone in new[] { def.DeploymentZoneA, def.DeploymentZoneB })
                {
                    Vector2 min = zone - def.DeploymentHalfExtent;
                    Vector2 max = zone + def.DeploymentHalfExtent;
                    Assert.GreaterOrEqual(min.x, -200f, id + " zone outside field");
                    Assert.LessOrEqual(max.x, 200f, id + " zone outside field");
                    Assert.GreaterOrEqual(min.y, -200f, id + " zone outside field");
                    Assert.LessOrEqual(max.y, 200f, id + " zone outside field");
                    for (float x = min.x; x <= max.x; x += 1f)
                    {
                        for (float z = min.y; z <= max.y; z += 1f)
                        {
                            var p = new Vector2(x, z);
                            Assert.IsFalse(b.Terrain.BlockedAt(p), id + " zone blocked at " + p);
                            Assert.IsTrue(b.Terrain.IsPassable(p), id + " zone impassable at " + p);
                        }
                    }
                    foreach (var s in def.Structures)
                    {
                        if (!s.BlocksPassability) continue;
                        Vector2 half = s.Shape == BattlefieldDefinition.Structure.StructureShape.Circle
                            ? new Vector2(s.Radius, s.Radius) : s.RectHalfExtent;
                        bool overlaps =
                            s.Position.x - half.x <= max.x + 1.5f && s.Position.x + half.x >= min.x - 1.5f &&
                            s.Position.y - half.y <= max.y + 1.5f && s.Position.y + half.y >= min.y - 1.5f;
                        Assert.IsFalse(overlaps, id + ": " + s.Kind + " at " + s.Position + " intrudes the zone");
                    }
                }
            }
        }

        [Test]
        public void EveryPresetStartsWithItsRanksInsideTheDeploymentOutline()
        {
            foreach (var map in BattlefieldCatalog.AllBattlefields())
            foreach (var faction in ArmyPresets.AllFactions())
            foreach (var preset in faction.Presets)
            {
                var heading = (map.DeploymentZoneB - map.DeploymentZoneA).normalized;
                var specs = BattleFlow.PresetSpecs(faction.FactionId, preset.PresetName, 0,
                    map.DeploymentZoneA, heading, map.DeploymentHalfExtent);
                foreach (var spec in specs)
                {
                    var right = new Vector2(Mathf.Cos(spec.Yaw), -Mathf.Sin(spec.Yaw));
                    var forward = new Vector2(Mathf.Sin(spec.Yaw), Mathf.Cos(spec.Yaw));
                    var anchor = new Vector2(spec.Anchor.x, spec.Anchor.z);
                    foreach (var offset in FormationLayout.Line(spec.Def.UnitSize, spec.Files, spec.Def.Spacing))
                    {
                        var relative = anchor + offset.x * right + offset.y * forward - map.DeploymentZoneA;
                        string context = map.Id + " / " + preset.PresetName + " / " + spec.UnitName;
                        Assert.LessOrEqual(Mathf.Abs(relative.x), map.DeploymentHalfExtent.x - 0.15f, context);
                        Assert.LessOrEqual(Mathf.Abs(relative.y), map.DeploymentHalfExtent.y - 0.15f, context);
                    }
                }
            }
        }

        [Test]
        public void EveryMultiUnitPresetDeploysInTwoDimensions_NotASingleLine()
        {
            foreach (var map in BattlefieldCatalog.AllBattlefields())
            foreach (var faction in ArmyPresets.AllFactions())
            foreach (var preset in faction.Presets)
            {
                var heading = (map.DeploymentZoneB - map.DeploymentZoneA).normalized;
                var specs = BattleFlow.PresetSpecs(faction.FactionId, preset.PresetName, 0,
                    map.DeploymentZoneA, heading, map.DeploymentHalfExtent);
                if (specs.Count < 4) continue;

                float minX = float.MaxValue, maxX = float.MinValue;
                float minZ = float.MaxValue, maxZ = float.MinValue;
                foreach (var spec in specs)
                {
                    if (spec.Anchor.x < minX) minX = spec.Anchor.x;
                    if (spec.Anchor.x > maxX) maxX = spec.Anchor.x;
                    if (spec.Anchor.z < minZ) minZ = spec.Anchor.z;
                    if (spec.Anchor.z > maxZ) maxZ = spec.Anchor.z;
                }
                string context = map.Id + " / " + faction.FactionId + " / " + preset.PresetName;
                Assert.Greater(maxX - minX, 4f, context + " collapsed along X");
                Assert.Greater(maxZ - minZ, 4f, context + " collapsed along Z");
            }
        }

        [Test]
        public void AllMaps_AreRicherThanASingleLandmark()
        {
            foreach (var id in AllMaps)
            {
                var def = BattlefieldCatalog.Get(id);
                Assert.GreaterOrEqual(def.Structures.Count, 40, id + " too sparse for a 400 m field");
                var kinds = new HashSet<int>();
                foreach (var s in def.Structures) kinds.Add((int)s.Kind);
                Assert.GreaterOrEqual(kinds.Count, 3, id + " too few structure kinds");
            }
        }

        // ---- river / stream crossings --------------------------------------

        [Test]
        public void River_FordPassable_OpenWaterBlocked()
        {
            var b = BattlefieldBuilder.Build(BattlefieldCatalog.Get("river"));
            float bridgeX = -32f * Scale;
            Assert.IsTrue(b.Terrain.IsPassable(Vector2.zero), "central ford must stay passable");
            Assert.IsFalse(b.Terrain.IsPassable(new Vector2(8f * Scale, 0f)), "open water between fords must block");
            Assert.IsFalse(b.Terrain.IsPassable(new Vector2(12f * Scale, 0f)), "wider channel must block mid-stream");
            // The whole central ford lane crosses the scaled channel.
            for (float z = -9f * Scale; z <= 9f * Scale; z += 1f)
                Assert.IsTrue(b.Terrain.IsPassable(new Vector2(0f, z)), "ford lane blocked at z=" + z);
            for (float z = -9f * Scale; z <= 9f * Scale; z += 1f)
                Assert.IsTrue(b.Terrain.IsPassable(new Vector2(bridgeX, z)), "bridge lane blocked at z=" + z);
        }

        [Test]
        public void River_OnlyOneBridgeAndOneFordConnectTheBanks()
        {
            var b = BattlefieldBuilder.Build(BattlefieldCatalog.Get("river"));
            var nav = new NavQuery(b.Terrain);
            Assert.AreEqual(1, b.Structures.KindCount((int)BattlefieldDefinition.Structure.StructureKind.Bridge));
            Assert.AreEqual(1, b.Structures.KindCount((int)BattlefieldDefinition.Structure.StructureKind.FordMarker));
            foreach (float oldFord in new[] { -44f, 32f, 44f })
            {
                float x = oldFord * Scale;
                Assert.IsFalse(b.Terrain.IsPassable(new Vector2(x, 0f)), "removed ford at x=" + x);
            }
            for (int z = -5; z <= 5; z++)
            {
                int lanes = 0;
                bool inLane = false;
                for (int x = -200; x <= 200; x++)
                {
                    bool open = b.Terrain.IsPassable(new Vector2(x, z), BattleTerrain.AgentClearance);
                    if (open && !inLane) lanes++;
                    inLane = open;
                }
                Assert.AreEqual(2, lanes, "expected two separated openings across the channel at z=" + z);
            }
            foreach (float x in new[] { -32f * Scale, 0f })
            {
                var from = new Vector3(x, 0f, -16f * Scale);
                var to = new Vector3(x, 0f, 16f * Scale);
                Assert.AreEqual(2, nav.GetPath(from, to).Length, "crossing must remain usable end-to-end at x=" + x);
            }
        }

        [Test]
        public void River_BanksAreGentleAndChannelIsCarved()
        {
            var b = BattlefieldBuilder.Build(BattlefieldCatalog.Get("river"));
            // Average along the channel vs the bank so local hill phase cannot mask the carve.
            float bedSum = 0f, bankSum = 0f; int n = 0;
            for (float x = -80f * Scale; x <= 80f * Scale; x += 5f)
            {
                bedSum += b.Terrain.SampleHeight(new Vector2(x, 0f));
                bankSum += b.Terrain.SampleHeight(new Vector2(x, 20f * Scale));
                n++;
            }
            Assert.Less(bedSum / n, bankSum / n - 1.0f, "channel must sit below the surrounding ground");
            for (float z = 9f * Scale; z <= 17f * Scale; z += 1f)
            {
                float slope = b.Terrain.SampleSlope(new Vector2(20f * Scale, z));
                Assert.LessOrEqual(slope, b.Terrain.MaxPassableSlope, "bank too steep at z=" + z);
            }
        }

        [Test]
        public void WoodedValley_CrossingsPassable_StreamBlocked()
        {
            var b = BattlefieldBuilder.Build(BattlefieldCatalog.Get("woodedvalley"));
            Assert.IsTrue(b.Terrain.IsPassable(new Vector2(0f, 38f * Scale)), "north bridge must be passable");
            Assert.IsTrue(b.Terrain.IsPassable(new Vector2(0f, -38f * Scale)), "south ford must be passable");
            Assert.IsFalse(b.Terrain.IsPassable(new Vector2(0f, 25f * Scale)), "open stream reach must block");
            Assert.IsTrue(b.Terrain.IsPassable(Vector2.zero), "valley floor meeting ground stays open");
        }

        // ---- determinism ----------------------------------------------------

        [Test]
        public void AllMaps_BuildDeterministically()
        {
            foreach (var id in AllMaps)
            {
                var def = BattlefieldCatalog.Get(id);
                var a = BattlefieldBuilder.Build(def);
                var c = BattlefieldBuilder.Build(BattlefieldCatalog.Get(id));
                Assert.AreEqual(a.Terrain.Heights.Length, c.Terrain.Heights.Length, id);
                for (int i = 0; i < a.Terrain.Heights.Length; i++)
                {
                    Assert.AreEqual(a.Terrain.Heights[i], c.Terrain.Heights[i], 0f, id + " height " + i);
                    Assert.AreEqual(a.Terrain.Blocked[i], c.Terrain.Blocked[i], id + " blocked " + i);
                    Assert.AreEqual(a.Effects.Surfaces[i], c.Effects.Surfaces[i], id + " surface " + i);
                }
                Assert.AreEqual(def.Structures.Count, c.Structures.Count, id + " structure count");
            }
        }

        // ---- soldier invariants at the new size ------------------------------

        private static void AssertSoldiersGroundedAndInBounds(BattleSimulation sim, string label)
        {
            for (int i = 0; i < sim.Soldiers.Count; i++)
            {
                if (!sim.Soldiers.IsAlive(i)) continue;
                Vector3 p = sim.Soldiers.Positions[i];
                Assert.LessOrEqual(Mathf.Abs(p.x), 200f + 1e-3f, label + " soldier left the field (x)");
                Assert.LessOrEqual(Mathf.Abs(p.z), 200f + 1e-3f, label + " soldier left the field (z)");
                float h = sim.Services.Terrain.SampleHeight(new Vector2(p.x, p.z));
                Assert.AreEqual(h, p.y, 0.001f, label + " soldier levitates at index " + i);
            }
        }

        [Test]
        public void AllMaps_SoldiersStayInBoundsAndOnGround_WhileCrossingTheField()
        {
            foreach (var id in AllMaps)
            {
                var def = BattlefieldCatalog.Get(id);
                var sim = new BattleSimulation();
                sim.SetupBattlefield(def);
                sim.Setup(Small(10), new[]
                {
                    new FormationSpec { Anchor = new Vector3(def.DeploymentZoneA.x, 0f, def.DeploymentZoneA.y),
                        Team = 0, Color = Color.red, Def = Small(10) },
                    new FormationSpec { Anchor = new Vector3(def.DeploymentZoneB.x, 0f, def.DeploymentZoneB.y),
                        Team = 1, Color = Color.blue, Def = Small(10) },
                });
                sim.EnableNavigation();
                // Order both sides across the field so steering runs over the full new extent.
                sim.EnqueueMove(0, new Vector3(def.DeploymentZoneB.x, 0f, def.DeploymentZoneB.y));
                sim.EnqueueMove(1, new Vector3(def.DeploymentZoneA.x, 0f, def.DeploymentZoneA.y));
                for (int i = 0; i < 240; i++) sim.Tick(GameClock.FIXED_DT);
                AssertSoldiersGroundedAndInBounds(sim, id);
            }
        }

        [Test]
        public void FullPresetArmies_DeployAndFightOnTheDoubledGrassland()
        {
            var def = BattlefieldCatalog.Get("grassland");
            var specs = new List<FormationSpec>();
            specs.AddRange(BattleFlow.PresetSpecs("rome", "Consular Legion", 0,
                def.DeploymentZoneA, new Vector2(1f, 0f), def.DeploymentHalfExtent));
            specs.AddRange(BattleFlow.PresetSpecs("carthage", "Hannibal's Host", 1,
                def.DeploymentZoneB, new Vector2(-1f, 0f), def.DeploymentHalfExtent));
            Assert.GreaterOrEqual(specs.Count, 2, "presets must resolve");
            var sim = new BattleSimulation();
            sim.SetupBattlefield(def);
            sim.Setup(new UnitDefinition(), specs.ToArray());
            sim.EnableNavigation();
            Assert.GreaterOrEqual(sim.Soldiers.Count, 436, "full armies must keep the 436+ target");
            AssertSoldiersGroundedAndInBounds(sim, "grassland deploy");
            sim.EnqueueMove(0, Vector3.zero);
            sim.EnqueueMove(1, Vector3.zero);
            for (int i = 0; i < 200; i++) sim.Tick(GameClock.FIXED_DT);
            AssertSoldiersGroundedAndInBounds(sim, "grassland battle");
        }

        [Test]
        public void MountainPass_ThroatIsCrossableEndToEnd()
        {
            var def = BattlefieldCatalog.Get("mountainpass");
            Assert.IsNotNull(def);
            // Full sim setup: StructureStore stamps the massif walls into the
            // authoritative blocked mask (BattlefieldBuilder alone does not).
            var sim = new BattleSimulation();
            sim.SetupBattlefield(def);
            sim.EnableNavigation();
            var nav = sim.NavQuery;
            Assert.IsNotNull(nav);
            var terrain = sim.Services.Terrain;
            // Zone A centre -> throat centre -> Zone B centre must all route.
            var a = new Vector3(def.DeploymentZoneA.x, 0f, def.DeploymentZoneA.y);
            var mid = Vector3.zero;
            var z = new Vector3(def.DeploymentZoneB.x, 0f, def.DeploymentZoneB.y);
            Assert.IsTrue(nav.GetPath(a, mid).Length > 0, "west zone must route into the throat");
            Assert.IsTrue(nav.GetPath(mid, z).Length > 0, "throat must route to the east zone");
            // The massifs must actually block: the stub line at z=+-71 and the
            // outer line at z=+-116 are impassable outside the throat gap, and
            // the far north is only reachable by detouring through it.
            Assert.IsFalse(terrain.IsPassable(new Vector2(47f, 71f), BattleTerrain.AgentClearance),
                "north massif stub wall must block at x=47");
            Assert.IsFalse(terrain.IsPassable(new Vector2(-110f, -116f), BattleTerrain.AgentClearance),
                "south outer massif wall must block at x=-110");
            Assert.IsTrue(terrain.IsPassable(new Vector2(0f, 71f), BattleTerrain.AgentClearance),
                "throat gap at the centre must be open");
            var north = new Vector3(0f, 0f, 120f);
            var path = nav.GetPath(a, north);
            Assert.Greater(path.Length, 0, "far north must be reachable (around/through the massif)");
            bool throughGap = false;
            foreach (var wp in path)
                if (Mathf.Abs(wp.x) < 25f && wp.z > 60f) throughGap = true;
            Assert.IsTrue(throughGap,
                "route to the far north must pass through the throat gap (|x|<25 beyond the stub line), not over the massif");
        }

        [Test]
        public void CityInterior_ZonesSitInsideTheWalls()
        {
            var def = BattlefieldCatalog.Get("cityinterior");
            Assert.IsNotNull(def);
            Assert.IsTrue(def.HasObjective, "city interior is a siege-objective map");
            // Furthest authored wall face (scaled): ring half 24 x1.15 x2.222 ~= 61 m.
            float wallHalf = 24f * 1.15f * Scale;
            Assert.Less(Mathf.Abs(def.DeploymentZoneA.x) + def.DeploymentHalfExtent.x, wallHalf,
                "zone A must sit inside the walls");
            Assert.Less(Mathf.Abs(def.DeploymentZoneB.x) + def.DeploymentHalfExtent.x, wallHalf,
                "zone B must sit inside the walls");
            // Zones must be structure-free and passable on the built terrain.
            var sim = new BattleSimulation();
            sim.SetupBattlefield(def);
            sim.EnableNavigation();
            var terrain = sim.Services.Terrain;
            foreach (Vector2 center in new[] { def.DeploymentZoneA, def.DeploymentZoneB })
            {
                Vector2 half = def.DeploymentHalfExtent;
                for (float gx = center.x - half.x; gx <= center.x + half.x; gx += 4f)
                for (float gz = center.y - half.y; gz <= center.y + half.y; gz += 4f)
                    Assert.IsTrue(terrain.IsPassable(new Vector2(gx, gz), BattleTerrain.AgentClearance),
                        $"zone cell ({gx:F0},{gz:F0}) must be passable");
            }
            // And the plaza must be reachable from both muster zones on foot.
            var nav = sim.NavQuery;
            var pa = new Vector3(def.DeploymentZoneA.x, 0f, def.DeploymentZoneA.y);
            var pz = new Vector3(def.DeploymentZoneB.x, 0f, def.DeploymentZoneB.y);
            Assert.IsTrue(nav.GetPath(pa, Vector3.zero).Length > 0, "west quarter must reach the plaza");
            Assert.IsTrue(nav.GetPath(pz, Vector3.zero).Length > 0, "east quarter must reach the plaza");
        }
    }
}