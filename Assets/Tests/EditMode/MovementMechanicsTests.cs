using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    // Movement-mechanics tests for the 2026-12-05 pass: march state on orders, critically damped
    // slot correction, anchor sliding/stalling around obstacles, fatigue-scaled marching, finite
    // soldier turn rate and navigation path smoothing. Headless, deterministic, no scene objects.
    public class MovementMechanicsTests
    {
        private static UnitDefinition Small(int size)
        {
            var d = TestUnits.Infantry();
            d.UnitSize = size;
            return d;
        }

        private static BattleSimulation OneSide(int size = 4, Vector3 anchor = default)
        {
            var sim = new BattleSimulation();
            sim.Setup(Small(size), new[]
            {
                new FormationSpec { Anchor = anchor, Team = 0, Color = Color.red, Def = Small(size) },
            });
            sim.Services.Terrain.SetFlat();
            return sim;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        [Test]
        public void OrderedFormation_EntersMovingState()
        {
            var sim = OneSide(4);
            for (int i = 0; i < sim.Soldiers.Count; i++)
                Assert.AreEqual((int)SoldierState.Forming, sim.Soldiers.States[i], "spawn state");

            sim.EnqueueMove(0, new Vector3(12f, 0f, 0f));
            sim.Tick(GameClock.FIXED_DT);

            for (int i = 0; i < sim.Soldiers.Count; i++)
                Assert.AreEqual((int)SoldierState.Moving, sim.Soldiers.States[i],
                    "an ordered formation marches instead of idling in Forming");
        }

        [Test]
        public void DiagonalMoveStartsSmoothlyAndFinishesInFormingState()
        {
            var sim = OneSide(1);
            sim.EnableNavigation();
            var f = sim.FormationSystem.Formations[0];
            var destination = new Vector3(8.4f, 0f, 6.7f);
            sim.EnqueueMove(0, destination);
            sim.Tick(GameClock.FIXED_DT);
            Assert.Greater(f.Anchor.x, 0f);
            Assert.Greater(f.Anchor.z, 0f);
            Assert.AreEqual(destination.x / destination.z, f.Anchor.x / f.Anchor.z, 1e-3f);
            Assert.Less(f.Velocity.magnitude, f.Speed);
            Assert.That(f.Yaw, Is.GreaterThan(0f).And.LessThan(Mathf.Atan2(destination.x, destination.z)));

            for (int tick = 0; tick < 200; tick++) sim.Tick(GameClock.FIXED_DT);
            Assert.IsFalse(f.HasOrder);
            Assert.LessOrEqual(Vector3.Distance(destination, f.Anchor), FormationSystem.ArriveDist + 0.01f);
            Assert.AreEqual((int)SoldierState.Forming, sim.Soldiers.States[0]);
        }

        [Test]
        public void NearbyMeleePrefersTheOrderedFormation()
        {
            var sim = new BattleSimulation();
            var unit = Small(1);
            sim.Setup(unit, new[]
            {
                new FormationSpec { Anchor = Vector3.zero, Team = 0, Def = unit },
                new FormationSpec { Anchor = new Vector3(-0.28f, 0f, 0.75f), Team = 1, Def = unit },
                new FormationSpec { Anchor = new Vector3(0.28f, 0f, 0.90f), Team = 1, Def = unit },
            });
            sim.Services.Terrain.SetFlat();
            sim.FormationSystem.Formations[0].AttackTargetId = 2;
            sim.Spatial.Rebuild(sim.Soldiers.Positions, sim.Soldiers.Count);
            sim.Combat.EmitEvents = false;
            sim.Combat.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(2, sim.Combat.targets[0]);
            Assert.IsEmpty(sim.Combat.events);
        }

        [Test]
        public void HaltedFormation_ReturnsToForming()
        {
            var sim = OneSide(4);
            sim.EnqueueMove(0, new Vector3(12f, 0f, 0f));
            sim.Tick(GameClock.FIXED_DT);
            sim.EnqueueHalt(0);
            sim.Tick(GameClock.FIXED_DT);
            Assert.AreEqual((int)SoldierState.Forming, sim.Soldiers.States[0]);
        }

        [Test]
        public void SlotCorrection_SettlesWithoutOvershoot()
        {
            var sim = OneSide(1);
            var f = sim.FormationSystem.Formations[0];
            int id = f.MemberStart;
            // Displace the soldier 2 m from its slot; the formation itself is not moving.
            sim.Soldiers.Positions[id] += new Vector3(2f, 0f, 0f);
            sim.Soldiers.PrevPositions[id] = sim.Soldiers.Positions[id];

            float prev = 2f;
            for (int t = 0; t < 200; t++)
            {
                sim.Tick(GameClock.FIXED_DT);
                float d = Vector3.Distance(Flat(sim.Soldiers.Positions[id]), Flat(sim.FormationSystem.WorldSlots[id]));
                Assert.LessOrEqual(d, prev + 1e-3f, $"slot error grew at tick {t} (overshoot)");
                prev = d;
            }
            Assert.Less(prev, 0.05f, "soldier should settle on its slot");
        }

        [Test]
        public void BlockedAnchor_SlidesAlongObstacleInsteadOfFreezing()
        {
            var sim = OneSide(4, new Vector3(-10f, 0f, 0f));
            // A wall across the direct line of march, leaving the z axis open.
            sim.Services.Terrain.BlockRect(new Vector2(-1f, -20f), new Vector2(1f, 20f));
            sim.EnqueueMove(0, new Vector3(10f, 0f, 15f));
            for (int t = 0; t < 400; t++) sim.Tick(GameClock.FIXED_DT);

            var anchor = sim.FormationSystem.Formations[0].Anchor;
            Assert.Greater(anchor.z, 10f, "anchor should slide along the wall in +z");
            Assert.Greater(anchor.x, -9f, "anchor should have advanced before the wall");
        }

        [Test]
        public void StalledAnchor_DropsPlainMoveOrder()
        {
            var sim = OneSide(4, new Vector3(0f, 0f, 0f));
            // Head-on wall: no axis has a usable component, so nothing can advance.
            sim.Services.Terrain.BlockRect(new Vector2(1f, -90f), new Vector2(5f, 90f));
            sim.EnqueueMove(0, new Vector3(10f, 0f, 0f));
            for (int t = 0; t < 40; t++) sim.Tick(GameClock.FIXED_DT);

            var f = sim.FormationSystem.Formations[0];
            Assert.IsFalse(f.HasOrder, "a formation that cannot advance should drop its move order");
            Assert.AreEqual(0f, f.StallTimer, 1e-5f);
            Assert.AreEqual((int)SoldierState.Forming, sim.Soldiers.States[0]);
        }

        [Test]
        public void FatigueSpeedCurve_MatchesHandComputedValues()
        {
            Assert.AreEqual(1f, FatigueSystem.MoveSpeedMult(100f), 1e-5f);
            Assert.AreEqual(1f, FatigueSystem.MoveSpeedMult(FatigueSystem.EffectThreshold), 1e-5f);
            Assert.AreEqual(0.75f, FatigueSystem.MoveSpeedMult(0f), 1e-5f);
            Assert.AreEqual(0.875f, FatigueSystem.MoveSpeedMult(25f), 1e-5f);
        }

        [Test]
        public void ExhaustedFormation_MarchesSlowerThanFreshOne()
        {
            var fresh = OneSide(4, new Vector3(-20f, 0f, 0f));
            var tired = OneSide(4, new Vector3(-20f, 0f, 0f));
            for (int i = 0; i < tired.Soldiers.Count; i++) tired.Soldiers.Fatigue[i] = 0f;

            fresh.EnqueueMove(0, new Vector3(20f, 0f, 0f));
            tired.EnqueueMove(0, new Vector3(20f, 0f, 0f));
            for (int t = 0; t < 100; t++)
            {
                fresh.Tick(GameClock.FIXED_DT);
                tired.Tick(GameClock.FIXED_DT);
            }

            float freshX = fresh.FormationSystem.Formations[0].Anchor.x;
            float tiredX = tired.FormationSystem.Formations[0].Anchor.x;
            Assert.Greater(freshX, -20f, "fresh formation must advance");
            Assert.Less(tiredX, freshX - 1f, "exhausted formation must cover less ground");
        }

        [Test]
        public void SoldierFacing_TurnsAtFiniteRate()
        {
            var sim = OneSide(1);
            var f = sim.FormationSystem.Formations[0];
            int id = f.MemberStart;
            sim.Soldiers.Facings[id] = 0f;
            // Pull the soldier off its slot along +x so its velocity points away from its facing.
            sim.Soldiers.Positions[id] = new Vector3(-3f, 0f, 0f);
            sim.Soldiers.PrevPositions[id] = sim.Soldiers.Positions[id];

            sim.Tick(GameClock.FIXED_DT);

            float turned = Mathf.Abs(Mathf.DeltaAngle(0f, sim.Soldiers.Facings[id] * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
            Assert.Greater(turned, 0.01f, "soldier should start turning toward its motion");
            Assert.LessOrEqual(turned, Steering.TurnRate * GameClock.FIXED_DT + 1e-4f,
                "facing must be rate limited, not snapped");
        }

        [Test]
        public void SnapshotPrevious_CopiesFacings()
        {
            var sim = OneSide(2);
            sim.Soldiers.Facings[0] = 1.23f;
            sim.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(1.23f, sim.Soldiers.PrevFacings[0], 1e-5f);
        }

        [Test]
        public void NavQuery_OpenGround_CollapsesToStraightLeg()
        {
            var terrain = new BattleTerrain();
            terrain.SetFlat();
            var nav = new NavQuery(terrain);
            var path = nav.GetPath(new Vector3(-10f, 0f, 0f), new Vector3(10f, 0f, 10f));
            Assert.AreEqual(2, path.Length, "an unobstructed route should smooth down to its endpoints");
            Assert.AreEqual(-10f, path[0].x, 1e-3f);
            Assert.AreEqual(10f, path[path.Length - 1].x, 1e-3f);
        }

        [Test]
        public void NavQuery_UnreachableTarget_ReturnsEmptyPath()
        {
            var terrain = new BattleTerrain();
            terrain.SetFlat();
            terrain.BlockRect(new Vector2(-1f, -terrain.HalfExtent), new Vector2(1f, terrain.HalfExtent));
            var nav = new NavQuery(terrain);
            var path = nav.GetPath(new Vector3(-10f, 0f, 0f), new Vector3(10f, 0f, 0f));
            Assert.AreEqual(0, path.Length, "a walled-off target must report no path so callers can retry");
        }

        [Test]
        public void NavQuery_AStarRepeatedCallsStayDeterministic()
        {
            var terrain = new BattleTerrain();
            terrain.SetFlat();
            terrain.BlockRect(new Vector2(-1f, -90f), new Vector2(1f, 20f));
            var nav = new NavQuery(terrain);
            Vector3 from = new Vector3(-10f, 0f, 0f);
            Vector3 to = new Vector3(10f, 0f, 0f);

            var first = nav.GetPath(from, to);
            Assert.Greater(first.Length, 1, "a route through the gap must exist");
            Assert.Less(nav.LastExpandedCells, 20000,
                "A* must not flood the whole 301x301 grid on an ordinary detour");
            // Interleave other requests so the generation-stamped search buffers are reused.
            nav.GetPath(new Vector3(-40f, 0f, 40f), new Vector3(40f, 0f, 40f));
            nav.GetPath(new Vector3(40f, 0f, -40f), new Vector3(-40f, 0f, -40f));
            var repeat = nav.GetPath(from, to);
            Assert.AreEqual(first.Length, repeat.Length, "repeated A* searches must agree");
            for (int i = 0; i < first.Length; i++)
                Assert.IsTrue((first[i] - repeat[i]).sqrMagnitude < 1e-8f,
                    "waypoint " + i + " must be deterministic");
        }

        [Test]
        public void NavQuery_RoutesAroundWall()
        {
            var terrain = new BattleTerrain();
            terrain.SetFlat();
            // Wall across the field with a gap at the far +z end.
            terrain.BlockRect(new Vector2(-1f, -90f), new Vector2(1f, 20f));
            var nav = new NavQuery(terrain);
            var path = nav.GetPath(new Vector3(-10f, 0f, 0f), new Vector3(10f, 0f, 0f));
            Assert.Greater(path.Length, 1, "a route through the gap must exist");
            float maxZ = 0f;
            for (int i = 0; i < path.Length; i++) maxZ = Mathf.Max(maxZ, path[i].z);
            Assert.Greater(maxZ, 19f, "the route must swing past the end of the wall");
        }
    }
}
