using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    // Guard rails for the three walled city battlefields and the City Siege battle mode:
    // every city authors a flag on a clear plaza, leaves real gates, keeps a walkable route
    // from both deployment rectangles (and from outside the walls) to that flag, and an
    // uncontested holder wins the siege with BattleEndReason.Capture. Pure Sim/Data, headless.
    public class CitySiegeTests
    {
        private static readonly string[] CityIds = { "hillfort", "walledcity", "greatcity", "borderfort" };

        // Derive the outer wall ring from the catalog: city interiors are deliberately grown
        // before the whole layout is scaled to the 400 m field, so fixed ring numbers would rot.
        private static float RingHalf(BattlefieldDefinition def)
        {
            float half = 0f;
            foreach (var s in def.Structures)
            {
                if (s.Kind != BattlefieldDefinition.Structure.StructureKind.Wall
                    && s.Kind != BattlefieldDefinition.Structure.StructureKind.Palisade
                    && s.Kind != BattlefieldDefinition.Structure.StructureKind.Gate
                    && s.Kind != BattlefieldDefinition.Structure.StructureKind.Tower) continue;
                Vector2 extent = s.Shape == BattlefieldDefinition.Structure.StructureShape.Circle
                    ? Vector2.one * s.Radius : s.RectHalfExtent;
                half = Mathf.Max(half,
                    Mathf.Abs(s.Position.x - def.ObjectivePosition.x) + extent.x,
                    Mathf.Abs(s.Position.y - def.ObjectivePosition.y) + extent.y);
            }
            return half;
        }

        private static readonly Dictionary<string, int> ExpectedGates = new Dictionary<string, int>
        {
            { "hillfort", 2 },     // Small City: west, east
            { "walledcity", 3 },   // Medium City: west, east, south
            { "greatcity", 3 },    // Big City: west, east, south
            { "borderfort", 2 },   // west, south
        };

        [Test]
        public void HoldGroundFort_HasWallsAndFourPassableEntrances()
        {
            var map = Map("grassland");
            BattlefieldCatalog.ApplyHoldGroundFort(map);
            Assert.IsTrue(map.HasObjective);
            Assert.AreEqual(Vector2.zero, map.ObjectivePosition);

            var sim = new BattleSimulation();
            sim.SetupBattlefield(map);
            // Central courtyard and all 4 cardinal entrances (N/S/E/W at +-34 m) must be passable.
            Assert.IsFalse(sim.Services.Terrain.BlockedAt(Vector2.zero), "fort centre must be passable");
            Assert.IsFalse(sim.Services.Terrain.BlockedAt(new Vector2(-34f, 0f)), "west entrance must be open");
            Assert.IsFalse(sim.Services.Terrain.BlockedAt(new Vector2(34f, 0f)), "east entrance must be open");
            Assert.IsFalse(sim.Services.Terrain.BlockedAt(new Vector2(0f, 34f)), "north entrance must be open");
            Assert.IsFalse(sim.Services.Terrain.BlockedAt(new Vector2(0f, -34f)), "south entrance must be open");
            // Wall spans off the entrances must actually block movement.
            Assert.IsTrue(sim.Services.Terrain.BlockedAt(new Vector2(-34f, 18f)), "west wall must block");
            Assert.IsTrue(sim.Services.Terrain.BlockedAt(new Vector2(34f, -18f)), "east wall must block");
            Assert.IsTrue(sim.Services.Terrain.BlockedAt(new Vector2(18f, 34f)), "north wall must block");
            Assert.IsTrue(sim.Services.Terrain.BlockedAt(new Vector2(-18f, -34f)), "south wall must block");
        }

        private const float PlazaRadius = 12f;
        private const float MinGateWidth = 7f;

        private static BattlefieldDefinition Map(string id)
        {
            var def = BattlefieldCatalog.Get(id);
            Assert.IsNotNull(def, "missing battlefield: " + id);
            return def;
        }

        private static UnitDefinition Small(int size)
        {
            var d = TestUnits.Infantry();
            d.UnitSize = size;
            return d;
        }

        // ---- flag / plaza --------------------------------------------------

        [Test]
        public void CityMaps_AuthorAFlagOnAClearPlaza()
        {
            foreach (var id in CityIds)
            {
                var def = Map(id);
                Assert.IsTrue(def.HasObjective, id + " must author a siege flag");
                Assert.AreEqual(new Vector2(0f, 0f), def.ObjectivePosition, id + " flag must sit on the city centre");

                var bundle = BattlefieldBuilder.Build(def);
                var terrain = bundle.Terrain;
                Assert.IsTrue(terrain.IsPassable(def.ObjectivePosition, BattleTerrain.AgentClearance),
                    id + " flag must stand on passable ground");

                for (float x = -PlazaRadius; x <= PlazaRadius; x += 1f)
                {
                    for (float z = -PlazaRadius; z <= PlazaRadius; z += 1f)
                    {
                        var p = new Vector2(x, z);
                        if (p.sqrMagnitude > PlazaRadius * PlazaRadius) continue;
                        Assert.IsFalse(terrain.BlockedAt(p), id + " flag plaza blocked at " + p);
                    }
                }

                foreach (var s in def.Structures)
                {
                    if (!s.BlocksPassability) continue;
                    float dx, dz;
                    if (s.Shape == BattlefieldDefinition.Structure.StructureShape.Circle)
                    {
                        dx = Mathf.Max(Mathf.Abs(s.Position.x - def.ObjectivePosition.x) - s.Radius, 0f);
                        dz = Mathf.Max(Mathf.Abs(s.Position.y - def.ObjectivePosition.y) - s.Radius, 0f);
                    }
                    else
                    {
                        dx = Mathf.Max(Mathf.Abs(s.Position.x - def.ObjectivePosition.x) - s.RectHalfExtent.x, 0f);
                        dz = Mathf.Max(Mathf.Abs(s.Position.y - def.ObjectivePosition.y) - s.RectHalfExtent.y, 0f);
                    }
                    Assert.GreaterOrEqual(Mathf.Sqrt(dx * dx + dz * dz), PlazaRadius,
                        id + ": " + s.Kind + " at " + s.Position + " crowds the flag plaza");
                }
            }
        }

        // ---- gates ---------------------------------------------------------

        [Test]
        public void CityMaps_AuthorTwoDestructibleGatesOfSevenMetres()
        {
            foreach (var id in CityIds)
            {
                var bundle = BattlefieldBuilder.Build(Map(id));
                int gates = 0;
                for (int i = 0; i < bundle.Structures.Count; i++)
                {
                    if (bundle.Structures.Kinds[i] != (int)BattlefieldDefinition.Structure.StructureKind.Gate) continue;
                    gates++;
                    var half = bundle.Structures.RectHalfExtents[i];
                    Assert.GreaterOrEqual(Mathf.Max(half.x, half.y) * 2f, MinGateWidth,
                        id + " gate narrower than " + MinGateWidth + " m");
                    Assert.Greater(bundle.Structures.GateMaxHealth[i], 0f, id + " gate has no integrity");
                    Assert.IsTrue(bundle.Terrain.BlockedAt(bundle.Structures.Positions[i]),
                        id + " intact gate must block its footprint");
                }
                Assert.GreaterOrEqual(gates, 2, id + " needs at least two gates");
                Assert.AreEqual(ExpectedGates[id], gates, id + " gate count");
            }
        }

        // Open every authored gate the way a successful assault would, so route tests exercise
        // the siege state after a breach rather than the intact wall ring.
        private static void BreachAllGates(BattlefieldBundle bundle)
        {
            for (int i = 0; i < bundle.Structures.Count; i++)
                if (bundle.Structures.IsGate(i))
                    bundle.Structures.DamageGate(i, 9999f, 0);
        }

        // ---- reachability --------------------------------------------------

        [Test]
        public void CityMaps_DeploymentZonesReachTheFlag()
        {
            foreach (var id in CityIds)
            {
                var def = Map(id);
                var bundle = BattlefieldBuilder.Build(def);
                BreachAllGates(bundle);
                var terrain = bundle.Terrain;
                var nav = new NavQuery(terrain);
                var to = new Vector3(def.ObjectivePosition.x, 0f, def.ObjectivePosition.y);
                foreach (var zone in new[] { def.DeploymentZoneA, def.DeploymentZoneB })
                {
                    Assert.IsTrue(terrain.IsPassable(zone, BattleTerrain.AgentClearance),
                        id + " deployment zone " + zone + " must be walkable");
                    var path = nav.GetPath(new Vector3(zone.x, 0f, zone.y), to);
                    Assert.Greater(path.Length, 0,
                        id + " has no walkable route from deployment zone " + zone + " to the flag");
                }
            }
        }

        [Test]
        public void CityMaps_AreNotFullyEnclosed()
        {
            foreach (var id in CityIds)
            {
                var def = Map(id);
                var bundle = BattlefieldBuilder.Build(def);
                BreachAllGates(bundle);
                var terrain = bundle.Terrain;
                var nav = new NavQuery(terrain);
                float half = RingHalf(def);
                var to = new Vector3(def.ObjectivePosition.x, 0f, def.ObjectivePosition.y);
                var outside = new[]
                {
                    new Vector2(-(half + 8f), 0f),
                    new Vector2(half + 8f, 0f),
                    new Vector2(0f, -(half + 8f)),
                    new Vector2(0f, half + 8f),
                };
                foreach (var point in outside)
                {
                    Vector2 snapped = terrain.NearestPassable(point, 20f, BattleTerrain.AgentClearance);
                    var path = nav.GetPath(new Vector3(snapped.x, 0f, snapped.y), to);
                    Assert.Greater(path.Length, 0,
                        id + " walls fully enclose the flag: no route from outside at " + point);
                }
            }
        }

        [Test]
        public void CityMaps_KeepTheDeploymentZonesClearAndInBounds()
        {
            foreach (var id in CityIds)
            {
                var def = Map(id);
                var bundle = BattlefieldBuilder.Build(def);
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
                            Assert.IsFalse(bundle.Terrain.BlockedAt(p), id + " zone blocked at " + p);
                        }
                    }
                    // The walls must never touch a deployment rectangle.
                    foreach (var s in def.Structures)
                    {
                        if (!s.BlocksPassability) continue;
                        Vector2 half = s.Shape == BattlefieldDefinition.Structure.StructureShape.Circle
                            ? new Vector2(s.Radius, s.Radius) : s.RectHalfExtent;
                        bool overlaps = s.Position.x - half.x <= max.x + 1.5f && s.Position.x + half.x >= min.x - 1.5f
                            && s.Position.y - half.y <= max.y + 1.5f && s.Position.y + half.y >= min.y - 1.5f;
                        Assert.IsFalse(overlaps, id + ": " + s.Kind + " at " + s.Position + " intrudes the zone");
                    }
                }
            }
        }

        [Test]
        public void CityMaps_CarryTheLandmarksThePreviewRequires()
        {
            foreach (var id in CityIds)
            {
                var def = Map(id);
                int camps = 0, palisades = 0, houses = 0, tents = 0, walls = 0, towers = 0, gates = 0;
                foreach (var s in def.Structures)
                {
                    switch (s.Kind)
                    {
                        case BattlefieldDefinition.Structure.StructureKind.Gate: gates++; break;
                        case BattlefieldDefinition.Structure.StructureKind.Camp: camps++; break;
                        case BattlefieldDefinition.Structure.StructureKind.Palisade: palisades++; break;
                        case BattlefieldDefinition.Structure.StructureKind.House: houses++; break;
                        case BattlefieldDefinition.Structure.StructureKind.Tent: tents++; break;
                        case BattlefieldDefinition.Structure.StructureKind.Wall: walls++; break;
                        case BattlefieldDefinition.Structure.StructureKind.Tower: towers++; break;
                    }
                }
                Assert.GreaterOrEqual(camps, 1, id + " has no camp");
                Assert.GreaterOrEqual(palisades, 1, id + " has no palisade");
                Assert.GreaterOrEqual(houses, 1, id + " has no house");
                Assert.GreaterOrEqual(tents, 1, id + " has no tent");
                Assert.GreaterOrEqual(towers, 1, id + " has no tower");
                Assert.GreaterOrEqual(gates, 2, id + " has no destructible gates");
                Assert.IsTrue(walls > 0 || palisades > 3, id + " has no curtain wall");
            }
        }

        // ---- battle mode ---------------------------------------------------

        [Test]
        public void CitySiegeRules_ReportTheirModeName()
        {
            var rules = new BattleRules { Mode = BattleMode.CitySiege };
            Assert.AreEqual("City Siege", rules.ModeName);
            Assert.IsTrue(rules.IsValid);
            // Ordinal must stay last: the setup UI casts it.
            Assert.AreEqual(3, (int)BattleMode.CitySiege);
            Assert.AreEqual(5, (int)BattleEndReason.Capture);
        }

        [Test]
        public void CitySiegeFlow_UsesTheMapFlagAndReportsHasObjective()
        {
            var sim = new BattleSimulation();
            sim.Setup(Small(4), new[]
            {
                new FormationSpec { Anchor = new Vector3(-8f, 0f, 0f), Team = 0, Color = Color.red, Def = Small(4) },
                new FormationSpec { Anchor = new Vector3(8f, 0f, 0f), Team = 1, Color = Color.blue, Def = Small(4) },
            });
            sim.Services.Terrain.SetFlat();

            var flow = new BattleFlow();
            flow.Setup(sim, new GameClock(), new BattleRules { Mode = BattleMode.CitySiege },
                new Vector2(12f, -6f), true);
            Assert.IsTrue(flow.HasObjective);
            Assert.IsTrue(flow.IsSiege);
            Assert.AreEqual(new Vector2(12f, -6f), flow.Objective);
            Assert.AreEqual(BattleFlow.CaptureRadius, flow.ActiveObjectiveRadius);
            Assert.AreEqual(BattleFlow.CaptureSeconds, flow.ActiveObjectiveSeconds);
        }

        [Test]
        public void CitySiegeFlow_FallsBackToTheFieldCentreWithoutAMapFlag()
        {
            var sim = new BattleSimulation();
            sim.Setup(Small(4), new[]
            {
                new FormationSpec { Anchor = new Vector3(-8f, 0f, 0f), Team = 0, Color = Color.red, Def = Small(4) },
                new FormationSpec { Anchor = new Vector3(8f, 0f, 0f), Team = 1, Color = Color.blue, Def = Small(4) },
            });
            sim.Services.Terrain.SetFlat();
            sim.Services.Terrain.BlockCircle(new Vector2(0f, 0f), 4f);

            var flow = new BattleFlow();
            flow.Setup(sim, new GameClock(), new BattleRules { Mode = BattleMode.CitySiege },
                Vector2.zero, false);
            Assert.IsTrue(flow.IsSiege);
            Assert.IsTrue(sim.Services.Terrain.IsPassable(flow.Objective, 3f),
                "the siege fallback flag must land on passable ground");
        }

        [Test]
        public void CitySiegeFlow_EndsWithCapture_ForAnUncontestedHolder()
        {
            var sim = new BattleSimulation();
            sim.Setup(Small(4), new[]
            {
                new FormationSpec { Anchor = new Vector3(-8f, 0f, 0f), Team = 0, Color = Color.red, Def = Small(4) },
                new FormationSpec { Anchor = new Vector3(8f, 0f, 0f), Team = 1, Color = Color.blue, Def = Small(4) },
            });
            sim.Services.Terrain.SetFlat();

            var flow = new BattleFlow();
            flow.Setup(sim, new GameClock(), new BattleRules { Mode = BattleMode.CitySiege },
                Vector2.zero, true);
            sim.PlaceFormation(0, new Vector3(0f, 0f, 0f));
            sim.PlaceFormation(1, new Vector3(60f, 0f, 0f));
            flow.BeginBattle();

            for (int i = 0; i < 4000 && !flow.IsEnd(); i++) flow.Tick(GameClock.FIXED_DT);

            Assert.IsTrue(flow.IsEnd(), "an uncontested holder must finish the siege");
            Assert.AreEqual(BattleEndReason.Capture, flow.EndReason);
            Assert.AreEqual(0, flow.Winner);
            Assert.AreEqual(BattleFlow.CaptureSeconds, flow.ControlSeconds(0), 0.1f);
            Assert.AreEqual(0f, flow.ControlSeconds(1), 0.001f);
        }

        [Test]
        public void CitySiegeFlow_ContestedFlagScoresNobody()
        {
            var sim = new BattleSimulation();
            sim.Setup(Small(4), new[]
            {
                new FormationSpec { Anchor = new Vector3(-8f, 0f, 0f), Team = 0, Color = Color.red, Def = Small(4) },
                new FormationSpec { Anchor = new Vector3(8f, 0f, 0f), Team = 1, Color = Color.blue, Def = Small(4) },
            });
            sim.Services.Terrain.SetFlat();

            var flow = new BattleFlow();
            flow.Setup(sim, new GameClock(), new BattleRules { Mode = BattleMode.CitySiege },
                Vector2.zero, true);
            sim.PlaceFormation(0, new Vector3(0f, 0f, 0f));
            sim.PlaceFormation(1, new Vector3(2f, 0f, 0f));
            flow.BeginBattle();

            for (int i = 0; i < 400; i++) flow.Tick(GameClock.FIXED_DT);
            Assert.IsFalse(flow.IsEnd());
            Assert.AreEqual(0f, flow.ControlSeconds(0));
            Assert.AreEqual(0f, flow.ControlSeconds(1));
        }

        [Test]
        public void CitySiegeFlow_TimeLimitBreaksTheTieOnCaptureTime()
        {
            var sim = new BattleSimulation();
            sim.Setup(Small(4), new[]
            {
                new FormationSpec { Anchor = new Vector3(-8f, 0f, 0f), Team = 0, Color = Color.red, Def = Small(4) },
                new FormationSpec { Anchor = new Vector3(8f, 0f, 0f), Team = 1, Color = Color.blue, Def = Small(4) },
            });
            sim.Services.Terrain.SetFlat();

            var flow = new BattleFlow();
            flow.Setup(sim, new GameClock(),
                new BattleRules { Mode = BattleMode.CitySiege, TimeLimitSeconds = 4 },
                Vector2.zero, true);
            sim.PlaceFormation(1, new Vector3(0f, 0f, 0f));
            sim.PlaceFormation(0, new Vector3(60f, 0f, 0f));
            flow.BeginBattle();

            for (int i = 0; i < 200 && !flow.IsEnd(); i++) flow.Tick(GameClock.FIXED_DT);
            Assert.IsTrue(flow.IsEnd());
            Assert.AreEqual(BattleEndReason.TimeLimit, flow.EndReason);
            Assert.AreEqual(1, flow.Winner, "the side that held the flag longer must win the deadline");
        }

        // ---- breach mechanics ---------------------------------------------

        private static int FirstGate(StructureStore structures)
        {
            for (int i = 0; i < structures.Count; i++)
                if (structures.IsGate(i)) return i;
            return -1;
        }

        [Test]
        public void CitySiegeFlow_WaitsForAGateBreachBeforeScoringTheFlag()
        {
            var map = Map("walledcity");
            var sim = new BattleSimulation();
            sim.Setup(Small(4), new[]
            {
                new FormationSpec { Anchor = new Vector3(0f, 0f, 0f), Team = 0, Color = Color.red, Def = Small(4) },
                new FormationSpec { Anchor = new Vector3(70f, 0f, 0f), Team = 1, Color = Color.blue, Def = Small(4) },
            });
            sim.SetupBattlefield(map);
            var flow = new BattleFlow();
            flow.Setup(sim, new GameClock(), new BattleRules { Mode = BattleMode.CitySiege },
                map.ObjectivePosition, true);
            sim.PlaceFormation(0, new Vector3(0f, 0f, 0f));
            sim.PlaceFormation(1, new Vector3(70f, 0f, 0f));
            flow.BeginBattle();

            for (int i = 0; i < 1200 && !flow.IsEnd(); i++) flow.Tick(GameClock.FIXED_DT);
            Assert.IsFalse(flow.IsEnd(), "a sealed city must not be capturable");
            Assert.AreEqual(0f, flow.ControlSeconds(0), 0.001f);

            int gate = FirstGate(sim.Services.Structures);
            Assert.GreaterOrEqual(gate, 0, "walledcity must author a gate");
            Assert.IsTrue(sim.Services.Structures.DamageGate(gate, 9999f, 0));
            Assert.IsTrue(flow.SiegeBreachOpen);

            for (int i = 0; i < 4000 && !flow.IsEnd(); i++) flow.Tick(GameClock.FIXED_DT);
            Assert.IsTrue(flow.IsEnd(), "an uncontested holder must capture after the breach");
            Assert.AreEqual(BattleEndReason.Capture, flow.EndReason);
            Assert.AreEqual(0, flow.Winner);
        }

        [Test]
        public void CitySiegeFlow_OnlyAttackerScoresCaptureProgress()
        {
            var sim = new BattleSimulation();
            sim.Setup(Small(4), new[]
            {
                new FormationSpec { Anchor = new Vector3(-60f, 0f, 0f), Team = 0, Color = Color.red, Def = Small(4) },
                new FormationSpec { Anchor = new Vector3(0f, 0f, 0f), Team = 1, Color = Color.blue, Def = Small(4) },
            });
            sim.Services.Terrain.SetFlat();

            var flow = new BattleFlow();
            flow.Setup(sim, new GameClock(),
                new BattleRules { Mode = BattleMode.CitySiege, SiegeAttackerTeam = 0 },
                Vector2.zero, true);
            sim.PlaceFormation(0, new Vector3(-60f, 0f, 0f));
            sim.PlaceFormation(1, new Vector3(0f, 0f, 0f));
            flow.BeginBattle();

            for (int i = 0; i < 400; i++) flow.Tick(GameClock.FIXED_DT);
            Assert.IsFalse(flow.IsEnd());
            Assert.AreEqual(0f, flow.ControlSeconds(1), 0.001f, "defender must not score capture progress");
            Assert.AreEqual(0f, flow.ControlSeconds(0), 0.001f);
        }

        [Test]
        public void BatteringRams_ClampedToMaxTwoAndBreachGate()
        {
            var map = Map("walledcity");
            var sim = new BattleSimulation();
            sim.Setup(Small(4), new[]
            {
                new FormationSpec { Anchor = new Vector3(-50f, 0f, 0f), Team = 0, Color = Color.red, Def = Small(4) },
                new FormationSpec { Anchor = new Vector3(0f, 0f, 0f), Team = 1, Color = Color.blue, Def = Small(4) },
            });
            sim.SetupBattlefield(map);
            sim.Siege.SetupRams(0, 5, new Vector2(-42f, 0f));

            Assert.AreEqual(BattleRules.MaxSiegeRams, sim.Siege.Rams.Count, "ram count must clamp to MaxSiegeRams");
            // Uncrewed rams must not move or smash gates on their own.
            Vector3 initialPos = sim.Siege.Rams[0].Position;
            for (int i = 0; i < 40; i++) sim.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(initialPos, sim.Siege.Rams[0].Position, "uncrewed ram must stay stationary");
            Assert.AreEqual(0, sim.Siege.RamImpactCount);

            // Infantry unit equips the ram, pushes it to the entrance, breaches the door, and auto-releases.
            Assert.IsTrue(sim.Siege.AttachCrew(0, 0));
            Assert.AreEqual(0, sim.FormationSystem.Formations[0].RamId);
            Assert.AreEqual(0, sim.Siege.Rams[0].CrewFormationId);

            for (int i = 0; i < 2000 && !sim.Services.Structures.GateBreached.Contains(true); i++)
                sim.Tick(GameClock.FIXED_DT);

            Assert.IsTrue(sim.Services.Structures.GateBreached.Contains(true), "crewed battering ram must breach the closed city gate");
            Assert.Greater(sim.Siege.RamImpactCount, 0);
            Assert.AreEqual(-1, sim.FormationSystem.Formations[0].RamId, "crew must release ram after gate breaks");
        }

        [Test]
        public void WallGarrison_MountsRangedUnitAndDismountsCleanly()
        {
            var map = Map("walledcity");
            var rangedDef = Small(4);
            rangedDef.MissileAmmo = 20;
            rangedDef.WeaponRange = 26f;
            rangedDef.WeaponType = WeaponType.Missile;
            rangedDef.UnitClass = UnitClass.Archer;
            var sim = new BattleSimulation();
            sim.Setup(rangedDef, new[]
            {
                new FormationSpec { Anchor = new Vector3(0f, 0f, 0f), Team = 1, Color = Color.blue, Def = rangedDef },
                new FormationSpec { Anchor = new Vector3(-70f, 0f, 0f), Team = 0, Color = Color.red, Def = Small(4) },
            });
            sim.SetupBattlefield(map);

            int wallId = -1;
            for (int i = 0; i < sim.Services.Structures.Count; i++)
                if (sim.Services.Structures.IsMountable(i)) { wallId = i; break; }
            Assert.GreaterOrEqual(wallId, 0, "walledcity must have mountable walls or towers");

            Assert.IsTrue(sim.Siege.MountFormationNow(0, wallId));
            Assert.AreEqual(wallId, sim.FormationSystem.Formations[0].GarrisonStructureId);
            Assert.AreEqual(0, sim.Services.Structures.GarrisonOwner[wallId]);
            float groundY = sim.Services.Terrain.SampleHeight(sim.Services.Structures.Positions[wallId]);
            Assert.Greater(sim.Soldiers.Positions[0].y, groundY + 1f, "mounted ranged soldiers must stand elevated on wall/tower");

            sim.Siege.DismountFormation(0, Vector2.zero);
            Assert.AreEqual(-1, sim.FormationSystem.Formations[0].GarrisonStructureId);
            Assert.AreEqual(-1, sim.Services.Structures.GarrisonOwner[wallId]);
        }

        [Test]
        public void SiegeAssaultOrder_BreachesGateAndClearsItsBlockerCells()
        {
            var map = Map("walledcity");
            var sim = new BattleSimulation();
            sim.Setup(Small(8), new[]
            {
                new FormationSpec { Anchor = new Vector3(-31f, 0f, 0f), Team = 0, Color = Color.red, Def = Small(8) },
                new FormationSpec { Anchor = new Vector3(70f, 0f, 0f), Team = 1, Color = Color.blue, Def = Small(8) },
            });
            sim.SetupBattlefield(map);
            sim.EnableNavigation();
            int gate = FirstGate(sim.Services.Structures);
            Assert.GreaterOrEqual(gate, 0);
            Vector2 gatePos = sim.Services.Structures.GatePosition(gate);
            Assert.IsTrue(sim.Services.Terrain.BlockedAt(gatePos), "gate starts closed");

            sim.EnqueueAttackGate(0, gate);
            for (int i = 0; i < 1200 && !sim.Services.Structures.IsBreached(gate); i++)
                sim.Tick(GameClock.FIXED_DT);

            Assert.IsTrue(sim.Services.Structures.IsBreached(gate), "assaulting soldiers must breach the gate");
            Assert.IsFalse(sim.Services.Terrain.BlockedAt(gatePos), "breach must reopen the blocker cells");
            Assert.AreEqual(0, sim.Siege.BreachedBy(gate));
        }

        [Test]
        public void SealedCityWalls_UnreachableCrossWallPathRejectsInZeroExpansions()
        {
            var map = Map("walledcity");
            var bundle = BattlefieldBuilder.Build(map);
            var nav = new NavQuery(bundle.Terrain);
            var outside = new Vector3(map.DeploymentZoneA.x, 0f, map.DeploymentZoneA.y);
            var inside = new Vector3(map.ObjectivePosition.x, 0f, map.ObjectivePosition.y);

            var blockedPath = nav.GetPath(outside, inside);
            Assert.AreEqual(0, blockedPath.Length, "sealed city walls must block cross-wall path");
            Assert.AreEqual(0, nav.LastExpandedCells,
                "disconnected region check must reject sealed cross-wall path in O(1) with 0 A* expansions");

            // Once a gate is breached, regions merge and pathfinding succeeds immediately.
            int gate = FirstGate(bundle.Structures);
            Assert.GreaterOrEqual(gate, 0);
            Assert.IsTrue(bundle.Structures.DamageGate(gate, 9999f, 0));
            var openPath = nav.GetPath(outside, inside);
            Assert.Greater(openPath.Length, 0, "breaching a gate must reconnect outside and inside regions");
        }

        [Test]
        public void Hillfort_HasTallFortifiedWoodenPerimeterWalls_AndCityInteriorIsRemoved()
        {
            Assert.IsNull(BattlefieldCatalog.Get("cityinterior"), "cityinterior map must be removed");
            var hillfort = Map("hillfort");
            int tallWoodenWalls = 0;
            foreach (var s in hillfort.Structures)
            {
                if (s.Kind == BattlefieldDefinition.Structure.StructureKind.Palisade && s.Height >= 5.0f)
                    tallWoodenWalls++;
            }
            Assert.GreaterOrEqual(tallWoodenWalls, 8, "hillfort perimeter must use tall (>= 5.0 m) fortified wooden walls");
        }

        [Test]
        public void SetupBattlefieldBeforeSetup_AnyUnitEquipsSteersToChosenGateDropsAndBreaches()
        {
            // Mirrors BattleBootstrap.BuildBattle's exact call order: SetupBattlefield BEFORE Setup.
            var map = Map("walledcity");
            var sim = new BattleSimulation();
            sim.SetupBattlefield(map);

            var archer = Small(4);
            archer.UnitClass = UnitClass.Archer;
            archer.WeaponType = WeaponType.Missile;
            archer.MissileAmmo = 15;
            var cav = Small(4);
            cav.UnitClass = UnitClass.Cavalry;
            var gen = Small(4);
            gen.IsGeneral = true;

            sim.Setup(Small(4), new[]
            {
                new FormationSpec { Anchor = new Vector3(-115f, 0f, 0f), Team = 0, Color = Color.blue, Def = archer },
                new FormationSpec { Anchor = new Vector3(-115f, 0f, 12f), Team = 0, Color = Color.blue, Def = cav },
                new FormationSpec { Anchor = new Vector3(-115f, 0f, -12f), Team = 0, Color = Color.blue, Def = gen },
                new FormationSpec { Anchor = new Vector3(0f, 0f, 0f), Team = 1, Color = Color.red, Def = Small(4) },
            });
            sim.EnableNavigation();
            sim.Siege.SetupRams(0, 2, new Vector2(-110f, 0f));

            Assert.IsNotNull(sim.Siege.Soldiers, "Siege.Soldiers must stay bound when Setup runs after SetupBattlefield");
            Assert.IsTrue(sim.Siege.CanCrewRam(0), "archer unit must be allowed to crew a ram");
            Assert.IsTrue(sim.Siege.CanCrewRam(1), "cavalry unit must be allowed to crew a ram");
            Assert.IsTrue(sim.Siege.CanCrewRam(2), "general unit must be allowed to crew a ram");

            // Find the south gate (z < -20) to verify routing around the outside of sealed walls.
            int southGate = -1;
            for (int i = 0; i < sim.Services.Structures.Count; i++)
            {
                if (sim.Services.Structures.IsGate(i) && sim.Services.Structures.GatePosition(i).y < -20f)
                { southGate = i; break; }
            }
            Assert.GreaterOrEqual(southGate, 0, "walledcity must have a south gate");

            // Equip ram 0 with archers (fid 0) and steer it specifically to the south gate.
            sim.EnqueueEquipRam(0, 0);
            sim.EnqueueAttackGate(0, southGate);
            for (int t = 0; t < 260; t++) sim.Tick(GameClock.FIXED_DT);

            Assert.AreEqual(0, sim.FormationSystem.Formations[0].RamId, "archers must pick up and crew ram 0");
            Assert.AreEqual(southGate, sim.Siege.Rams[0].TargetGateId, "ram must target the chosen south gate");
            Vector3 posBeforeDrop = sim.Siege.Rams[0].Position;
            Assert.Greater(Vector3.Distance(posBeforeDrop, new Vector3(-110f, 0f, 0f)), 5f,
                "crewed ram must actually roll toward the chosen gate");

            // Unequip at any time mid-march and verify the unit detaches and can move away.
            sim.EnqueueDropRam(0);
            sim.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(-1, sim.FormationSystem.Formations[0].RamId, "Drop Ram must unequip crew immediately");
            Assert.IsFalse(sim.Siege.Rams[0].IsCrewed, "ram must become uncrewed after drop");

            // Re-equip with cavalry (fid 1), target west gate, and crush the door.
            int westGate = FirstGate(sim.Services.Structures);
            sim.EnqueueEquipRam(1, 0);
            sim.EnqueueAttackGate(1, westGate);
            for (int t = 0; t < 2600 && !sim.Services.Structures.IsBreached(westGate); t++)
                sim.Tick(GameClock.FIXED_DT);

            Assert.IsTrue(sim.Services.Structures.IsBreached(westGate), "re-crewed ram must breach the targeted gate");
            Assert.AreEqual(-1, sim.FormationSystem.Formations[1].RamId, "crew must auto-unequip after crushing the door");
        }
    }
}
