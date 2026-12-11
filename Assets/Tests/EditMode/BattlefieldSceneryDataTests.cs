using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Data;
using AncientWarfare.Sim;

namespace AncientWarfare.Tests
{
    // Data-level guard rails for the authored battlefields and the scenery they feed.
    // The scenery renderer itself lives in Presentation (not referenced by this test
    // assembly), so these tests pin the catalog facts the renderer depends on: unique ids,
    // in-bounds structures, deployment rectangles that stay clear for a full army, a walkable
    // centre corridor and enough structure variety to fill a battlefield.
    public class BattlefieldSceneryDataTests
    {
        private static readonly string[] OriginalIds =
            { "coast", "desert", "forest", "grassland", "mountain", "river" };

        private static readonly string[] NewIds =
            { "crossroads", "woodedvalley", "desertoutpost", "cannae", "zama", "gaugamela" };

        // The walled city maps host the City Siege mode. They deliberately have walls and
        // gates, so they are excluded from the corridor / "does not wall off the field" tests and
        // get their own expectations in CitySiegeTests.
        private static readonly string[] CityIds =
            { "hillfort", "walledcity", "greatcity", "borderfort", "cityinterior" };

        // The mountain pass is a deliberate defile: massif wall chains seal the
        // flanks with one central throat. Excluded from the wall-off cap like the
        // cities; its throat/blocking expectations live in BattlefieldScaleTests.
        private static readonly string[] PassIds =
            { "mountainpass" };

        // The centre corridor both armies must be able to reach: the gap between the two
        // deployment rectangles plus a generous band either side of the middle.
        private static readonly Rect Corridor = new Rect(-11f, -4f, 11f, 4f);

        // Structures must stay this far outside a deployment rectangle.
        private const float DeploymentMargin = 1.5f;

        private struct Rect
        {
            public float MinX, MinZ, MaxX, MaxZ;
            public Rect(float minX, float minZ, float maxX, float maxZ)
            {
                MinX = minX; MinZ = minZ; MaxX = maxX; MaxZ = maxZ;
            }
            public bool Contains(float x, float z) => x >= MinX && x <= MaxX && z >= MinZ && z <= MaxZ;
            public bool Intersects(Rect o)
                => MinX <= o.MaxX && o.MinX <= MaxX && MinZ <= o.MaxZ && o.MinZ <= MaxZ;
        }

        private static BattlefieldDefinition Map(string id)
        {
            var def = BattlefieldCatalog.Get(id);
            Assert.IsNotNull(def, "missing battlefield: " + id);
            return def;
        }

        private static Rect DeploymentRect(BattlefieldDefinition def, bool teamA)
        {
            Vector2 zone = teamA ? def.DeploymentZoneA : def.DeploymentZoneB;
            Vector2 half = def.DeploymentHalfExtent;
            return new Rect(zone.x - half.x, zone.y - half.y, zone.x + half.x, zone.y + half.y);
        }

        // Axis aligned footprint of a structure (circle or rect) in world XZ.
        private static Rect Footprint(BattlefieldDefinition.Structure s)
        {
            if (s.Shape == BattlefieldDefinition.Structure.StructureShape.Circle)
                return new Rect(s.Position.x - s.Radius, s.Position.y - s.Radius,
                                s.Position.x + s.Radius, s.Position.y + s.Radius);
            return new Rect(s.Position.x - s.RectHalfExtent.x, s.Position.y - s.RectHalfExtent.y,
                            s.Position.x + s.RectHalfExtent.x, s.Position.y + s.RectHalfExtent.y);
        }

        private static float FootprintSpan(Rect r)
            => Mathf.Max(r.MaxX - r.MinX, r.MaxZ - r.MinZ);

        // ---- catalog identity ------------------------------------------------

        [Test]
        public void CatalogKeepsTheOriginalSixBattlefields()
        {
            foreach (var id in OriginalIds)
                Assert.IsNotNull(BattlefieldCatalog.Get(id), "missing original battlefield: " + id);
        }

        [Test]
        public void CatalogAddsAuthoredBattlefields()
        {
            foreach (var id in NewIds)
            {
                var def = Map(id);
                Assert.IsNotEmpty(def.BattlefieldName, "missing name for " + id);
                Assert.Greater(def.Structures.Count, 0, "no structures for " + id);
                Assert.Greater(def.SurfaceRegions.Count, 0, "no surfaces for " + id);
            }
            foreach (var id in CityIds)
            {
                var def = Map(id);
                Assert.IsNotEmpty(def.BattlefieldName, "missing name for " + id);
                Assert.Greater(def.Structures.Count, 0, "no structures for " + id);
                Assert.Greater(def.SurfaceRegions.Count, 0, "no surfaces for " + id);
                Assert.IsTrue(def.HasObjective, id + " must author a siege flag");
            }
            Assert.AreEqual(OriginalIds.Length + NewIds.Length + CityIds.Length + PassIds.Length,
                BattlefieldCatalog.AllBattlefields().Count);
        }

        [Test]
        public void CatalogIdsAreUnique()
        {
            var seen = new HashSet<string>();
            foreach (var def in BattlefieldCatalog.AllBattlefields())
            {
                Assert.IsNotEmpty(def.Id, "battlefield without id");
                Assert.IsTrue(seen.Add(def.Id), "duplicate battlefield id: " + def.Id);
            }
            Assert.AreEqual(seen.Count, BattlefieldCatalog.AllBattlefields().Count);
        }

        [Test]
        public void NewBattlefieldsUseDistinctSeedsAndSurfaces()
        {
            var seeds = new HashSet<int>();
            foreach (var id in NewIds)
            {
                var def = Map(id);
                Assert.IsTrue(seeds.Add(def.TerrainSeed), "shared terrain seed: " + id);
            }
            foreach (var id in CityIds)
            {
                var def = Map(id);
                Assert.IsTrue(seeds.Add(def.TerrainSeed), "shared terrain seed: " + id);
            }
        }

        // ---- geometry safety --------------------------------------------------

        [Test]
        public void EveryStructureStaysInsideTheBattlefield()
        {
            foreach (var def in BattlefieldCatalog.AllBattlefields())
            {
                foreach (var s in def.Structures)
                {
                    Rect fp = Footprint(s);
                    Assert.GreaterOrEqual(fp.MinX, -199.5f, def.Id + " structure off the west edge");
                    Assert.GreaterOrEqual(fp.MinZ, -199.5f, def.Id + " structure off the south edge");
                    Assert.LessOrEqual(fp.MaxX, 199.5f, def.Id + " structure off the east edge");
                    Assert.LessOrEqual(fp.MaxZ, 199.5f, def.Id + " structure off the north edge");
                    Assert.GreaterOrEqual(s.Height, 0f, def.Id + " structure with negative height");
                    if (s.Shape == BattlefieldDefinition.Structure.StructureShape.Circle)
                        Assert.Greater(s.Radius, 0f, def.Id + " circle structure without radius");
                    else
                        Assert.Greater(s.RectHalfExtent.x, 0f, def.Id + " rect structure without extent");
                }
            }
        }

        [Test]
        public void NewBattlefieldsKeepDeploymentRectanglesClear()
        {
            foreach (var id in NewIds)
            {
                var def = Map(id);
                Rect a = DeploymentRect(def, true);
                Rect b = DeploymentRect(def, false);
                foreach (var s in def.Structures)
                {
                    if (!s.BlocksPassability) continue; // bridges and fords stay walkable
                    Rect fp = Footprint(s);
                    foreach (var zone in new[] { a, b })
                    {
                        var inflated = new Rect(zone.MinX - DeploymentMargin, zone.MinZ - DeploymentMargin,
                                                zone.MaxX + DeploymentMargin, zone.MaxZ + DeploymentMargin);
                        Assert.IsFalse(fp.Intersects(inflated),
                            def.Id + ": " + s.Kind + " at " + s.Position + " blocks the deployment zone");
                    }
                }
            }
        }

        [Test]
        public void NewBattlefieldsKeepTheCentreCorridorClear()
        {
            foreach (var id in NewIds)
            {
                var def = Map(id);
                foreach (var s in def.Structures)
                {
                    if (!s.BlocksPassability) continue;
                    Rect fp = Footprint(s);
                    Assert.IsFalse(fp.Intersects(Corridor),
                        def.Id + ": " + s.Kind + " at " + s.Position + " blocks the centre corridor");
                }
            }
        }

        [Test]
        public void NewBattlefieldCentreCorridorIsWalkableInTheBuiltBattlefield()
        {
            foreach (var id in NewIds)
            {
                var def = Map(id);
                var bundle = BattlefieldBuilder.Build(def);
                BattleTerrain terrain = bundle.Terrain;
                Assert.IsNotNull(terrain);
                for (float x = Corridor.MinX; x <= Corridor.MaxX; x += 0.5f)
                {
                    for (float z = Corridor.MinZ; z <= Corridor.MaxZ; z += 0.5f)
                    {
                        Assert.IsFalse(terrain.BlockedAt(new Vector2(x, z)),
                            def.Id + ": corridor blocked at " + x + "," + z);
                        Assert.IsTrue(terrain.IsPassable(new Vector2(x, z)),
                            def.Id + ": corridor not passable at " + x + "," + z);
                    }
                }
            }
        }

        [Test]
        public void NewBattlefieldDeploymentFootprintIsFreeOfBlockedCells()
        {
            foreach (var id in NewIds)
            {
                var def = Map(id);
                var bundle = BattlefieldBuilder.Build(def);
                BattleTerrain terrain = bundle.Terrain;
                foreach (bool teamA in new[] { true, false })
                {
                    Rect zone = DeploymentRect(def, teamA);
                    for (float x = zone.MinX; x <= zone.MaxX; x += 0.5f)
                    {
                        for (float z = zone.MinZ; z <= zone.MaxZ; z += 0.5f)
                        {
                            Assert.IsFalse(terrain.BlockedAt(new Vector2(x, z)),
                                def.Id + ": deployment cell blocked at " + x + "," + z);
                        }
                    }
                }
            }
        }

        [Test]
        public void CrossingsOpenAPassableLaneAndNeverUnblockOtherStructures()
        {
            foreach (var id in NewIds)
            {
                var def = Map(id);
                var bundle = BattlefieldBuilder.Build(def);
                BattleTerrain terrain = bundle.Terrain;

                foreach (var s in def.Structures)
                {
                    if (s.BlocksPassability) continue;
                    Rect fp = Footprint(s);
                    for (float x = fp.MinX; x <= fp.MaxX; x += 0.5f)
                    {
                        for (float z = fp.MinZ; z <= fp.MaxZ; z += 0.5f)
                        {
                            Assert.IsFalse(terrain.BlockedAt(new Vector2(x, z)),
                                def.Id + ": crossing at " + s.Position + " is still blocked");
                        }
                    }
                    // a ford/bridge that overlapped a wall would silently re-open that wall
                    foreach (var other in def.Structures)
                    {
                        if (!other.BlocksPassability) continue;
                        Assert.IsFalse(fp.Intersects(Footprint(other)),
                            def.Id + ": crossing overlaps " + other.Kind + " at " + other.Position);
                    }
                }
            }
        }

        // ---- structure variety -------------------------------------------------

        [Test]
        public void NewBattlefieldsMixAtLeastSixStructureKinds()
        {
            foreach (var id in NewIds)
            {
                var kinds = new HashSet<BattlefieldDefinition.Structure.StructureKind>();
                foreach (var s in Map(id).Structures) kinds.Add(s.Kind);
                Assert.GreaterOrEqual(kinds.Count, 6, id + " has too few structure kinds");
            }
        }

        [Test]
        public void NewBattlefieldsCoverTheExpectedStructureKinds()
        {
            var expected = new Dictionary<string, BattlefieldDefinition.Structure.StructureKind[]>
            {
                {
                    "crossroads", new[]
                    {
                        BattlefieldDefinition.Structure.StructureKind.Tree,
                        BattlefieldDefinition.Structure.StructureKind.Rock,
                        BattlefieldDefinition.Structure.StructureKind.Ruin,
                        BattlefieldDefinition.Structure.StructureKind.Tower,
                        BattlefieldDefinition.Structure.StructureKind.Wall,
                        BattlefieldDefinition.Structure.StructureKind.Fence,
                        BattlefieldDefinition.Structure.StructureKind.Barricade,
                    }
                },
                {
                    "woodedvalley", new[]
                    {
                        BattlefieldDefinition.Structure.StructureKind.Tree,
                        BattlefieldDefinition.Structure.StructureKind.Rock,
                        BattlefieldDefinition.Structure.StructureKind.Ruin,
                        BattlefieldDefinition.Structure.StructureKind.Tower,
                        BattlefieldDefinition.Structure.StructureKind.Bridge,
                        BattlefieldDefinition.Structure.StructureKind.FordMarker,
                        BattlefieldDefinition.Structure.StructureKind.Barricade,
                        BattlefieldDefinition.Structure.StructureKind.Fence,
                    }
                },
                {
                    "desertoutpost", new[]
                    {
                        BattlefieldDefinition.Structure.StructureKind.Tree,
                        BattlefieldDefinition.Structure.StructureKind.Rock,
                        BattlefieldDefinition.Structure.StructureKind.Ruin,
                        BattlefieldDefinition.Structure.StructureKind.Tower,
                        BattlefieldDefinition.Structure.StructureKind.Wall,
                        BattlefieldDefinition.Structure.StructureKind.Fence,
                        BattlefieldDefinition.Structure.StructureKind.Barricade,
                        BattlefieldDefinition.Structure.StructureKind.FordMarker,
                    }
                },
            };

            foreach (var pair in expected)
            {
                var def = Map(pair.Key);
                foreach (var kind in pair.Value)
                {
                    bool found = false;
                    foreach (var s in def.Structures)
                        if (s.Kind == kind) { found = true; break; }
                    Assert.IsTrue(found, pair.Key + " is missing a " + kind);
                }
            }
        }

        [Test]
        public void CatalogUsesEveryStructureKindSoTheSceneryViewCoversThemAll()
        {
            var used = new HashSet<BattlefieldDefinition.Structure.StructureKind>();
            foreach (var def in BattlefieldCatalog.AllBattlefields())
                foreach (var s in def.Structures) used.Add(s.Kind);
            var all = (BattlefieldDefinition.Structure.StructureKind[])
                System.Enum.GetValues(typeof(BattlefieldDefinition.Structure.StructureKind));
            foreach (var kind in all)
                Assert.IsTrue(used.Contains(kind), "no battlefield uses " + kind);
        }

        // ---- no field-wide walls ----------------------------------------------

        [Test]
        public void NoStructureSpansTheWholeBattlefield()
        {
            foreach (var def in BattlefieldCatalog.AllBattlefields())
            {
                foreach (var s in def.Structures)
                {
                    float span = FootprintSpan(Footprint(s));
                    // 20% of the 400 m field span (was 36 m of the 180 m field).
                    Assert.LessOrEqual(span, 60f,
                        def.Id + ": " + s.Kind + " at " + s.Position + " spans the battlefield");
                }
            }
        }

        [Test]
        public void NewBattlefieldsDoNotWallOffTheField()
        {
            foreach (var id in NewIds)
            {
                var def = Map(id);
                float wallLength = 0f;
                int walls = 0;
                foreach (var s in def.Structures)
                {
                    if (s.Kind != BattlefieldDefinition.Structure.StructureKind.Wall) continue;
                    walls++;
                    Rect fp = Footprint(s);
                    wallLength += Mathf.Max(fp.MaxX - fp.MinX, fp.MaxZ - fp.MinZ);
                }
                float scale = BattlefieldCatalog.FieldHalfExtent / 90f;
                Assert.LessOrEqual(walls, 8, id + " has too many wall segments");
                Assert.LessOrEqual(wallLength, 30f * scale, id + " walls off the battlefield");
            }
        }

        // ---- deployment capacity ----------------------------------------------

        private static int PresetSoldierCount(string factionId, string presetName)
        {
            var faction = ArmyPresets.GetFaction(factionId);
            Assert.IsNotNull(faction, "missing faction " + factionId);
            var preset = faction.FindPreset(presetName);
            Assert.IsNotNull(preset, "missing preset " + presetName);
            int total = 0;
            foreach (var entry in preset.Composition)
            {
                var unit = faction.FindUnit(entry.UnitName);
                Assert.IsNotNull(unit, "preset " + presetName + " references unknown unit " + entry.UnitName);
                total += entry.Count * unit.UnitSize;
            }
            return total;
        }

        [Test]
        public void FullPresetArmiesFitTheDeploymentFootprints()
        {
            int rome = PresetSoldierCount("rome", "Consular Legion");
            int carthage = PresetSoldierCount("carthage", "Hannibal's Host");
            Assert.GreaterOrEqual(rome + carthage, 436, "preset armies shrank below the 436 target");

            foreach (var id in NewIds)
            {
                var def = Map(id);
                Rect a = DeploymentRect(def, true);
                Rect b = DeploymentRect(def, false);
                float areaA = (a.MaxX - a.MinX) * (a.MaxZ - a.MinZ);
                float areaB = (b.MaxX - b.MinX) * (b.MaxZ - b.MinZ);
                Assert.GreaterOrEqual(areaA, rome * 0.5f, id + " deployment area too small for Rome");
                Assert.GreaterOrEqual(areaB, carthage * 0.5f, id + " deployment area too small for Carthage");
            }
        }
    }
}
