using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    // Orchestrator-layer tests: BattleSimulation (spawn/tick/orders/bounds), BattleFlow
    // (deploy gating + win/loss/draw/rout-end + preset specs), BattlefieldBuilder (6 maps),
    // GameClock and WeatherSystem. Pure data, headless, deterministic.
    public class OrchestratorTests
    {
        private static UnitDefinition Small(int size, WeaponType weapon = WeaponType.Sword, int ammo = 0)
        {
            var d = TestUnits.Infantry();
            d.UnitSize = size;
            d.WeaponType = weapon;
            d.MissileAmmo = ammo;
            if (weapon == WeaponType.Missile) { d.WeaponRange = 20f; d.UnitClass = UnitClass.Archer; }
            return d;
        }

        private static BattleSimulation TwoSides(int sizeA = 6, int sizeB = 6, float gap = 20f)
        {
            var sim = new BattleSimulation();
            sim.Setup(Small(sizeA), new[]
            {
                new FormationSpec { Anchor = new Vector3(-gap * 0.5f, 0f, 0f), Team = 0,
                    Color = Color.red, Def = Small(sizeA) },
                new FormationSpec { Anchor = new Vector3(gap * 0.5f, 0f, 0f), Team = 1,
                    Color = Color.blue, Def = Small(sizeB) },
            });
            sim.Services.Terrain.SetFlat();
            return sim;
        }

        // ---- BattleSimulation ------------------------------------------------

        [Test]
        public void SetupDefault_SpawnsTwoFormations()
        {
            var sim = new BattleSimulation();
            sim.SetupDefault();
            Assert.AreEqual(2, sim.FormationSystem.Formations.Count);
            Assert.AreEqual(40, sim.Soldiers.Count);
            Assert.AreEqual(20, sim.AliveCount(0));
            Assert.AreEqual(20, sim.AliveCount(1));
        }

        [Test]
        public void Setup_WithSpecs_UsesPerFormationDefs()
        {
            var sim = TwoSides(6, 8);
            Assert.AreEqual(14, sim.Soldiers.Count);
            Assert.AreEqual(6, sim.AliveCount(0));
            Assert.AreEqual(8, sim.AliveCount(1));
            Assert.AreEqual(0, sim.FormationSystem.Formations[0].Team);
            Assert.AreEqual(1, sim.FormationSystem.Formations[1].Team);
        }

        [Test]
        public void Tick_Repeated_DoesNotThrow_KeepsSoldiersAlive()
        {
            var sim = TwoSides();
            for (int i = 0; i < 20; i++) sim.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(6, sim.AliveCount(0));
            Assert.AreEqual(6, sim.AliveCount(1));
        }

        [Test]
        public void EnqueueMove_MovesFormationTowardTarget()
        {
            var sim = TwoSides(6, 6, 24f);
            Vector3 before = sim.FormationCenter(0);
            Vector3 target = new Vector3(0f, 0f, 0f);
            sim.EnqueueMove(0, target);
            for (int i = 0; i < 60; i++) sim.Tick(GameClock.FIXED_DT);
            Vector3 after = sim.FormationCenter(0);
            Assert.Less(Vector3.Distance(after, target), Vector3.Distance(before, target),
                "formation 0 should advance toward the move target");
        }

        [Test]
        public void EnqueueMove_SetsOrderAndPath()
        {
            var sim = TwoSides();
            sim.EnableNavigation();
            sim.EnqueueMove(0, new Vector3(2f, 0f, 0f));
            sim.Tick(GameClock.FIXED_DT);
            var f = sim.FormationSystem.Formations[0];
            Assert.IsTrue(f.HasOrder);
            Assert.AreEqual(-1, f.AttackTargetId);
        }

        [Test]
        public void EnqueueHalt_ClearsOrder()
        {
            var sim = TwoSides();
            sim.EnqueueMove(0, new Vector3(2f, 0f, 0f));
            sim.Tick(GameClock.FIXED_DT);
            sim.EnqueueHalt(0);
            sim.Tick(GameClock.FIXED_DT);
            Assert.IsFalse(sim.FormationSystem.Formations[0].HasOrder);
        }

        [Test]
        public void AliveCount_ReflectsKills()
        {
            var sim = TwoSides(6, 6);
            var f = sim.FormationSystem.Formations[0];
            sim.Soldiers.Kill(f.MemberStart);
            sim.Soldiers.Kill(f.MemberStart + 1);
            sim.Soldiers.Kill(f.MemberStart + 2);
            Assert.AreEqual(3, sim.AliveCount(0));
            Assert.AreEqual(6, sim.AliveCount(1));
        }

        [Test]
        public void FormationLiveBounds_CenterRadiusAlive()
        {
            var sim = TwoSides(8, 8);
            LiveBounds b = sim.FormationLiveBounds(0);
            Assert.AreEqual(8, b.Alive);
            Assert.Greater(b.Radius, 0f);
            Assert.Less(Vector3.Distance(b.Center, sim.FormationSystem.Formations[0].Anchor), 3f);
        }

        [Test]
        public void FormationLiveBounds_EmptyFormation_Zero()
        {
            var sim = TwoSides(4, 4);
            var f = sim.FormationSystem.Formations[0];
            for (int s = 0; s < f.MemberCount; s++) sim.Soldiers.Kill(f.MemberStart + s);
            LiveBounds b = sim.FormationLiveBounds(0);
            Assert.AreEqual(0, b.Alive);
            Assert.AreEqual(0f, b.Radius);
        }

        [Test]
        public void SetupBattlefieldPreset_AllSixMaps_BuildBundleAndResnap()
        {
            string[] maps = { "coast", "desert", "forest", "grassland", "mountain", "river" };
            foreach (var map in maps)
            {
                var sim = TwoSides(4, 4);
                sim.SetupBattlefieldPreset(map);
                Assert.IsTrue(sim.Services.HasBattlefield(), map + " should bind effects+structures+weather");
                Assert.Greater(sim.Services.Structures.Count, 0, map + " should have structures");
                Assert.IsNotNull(sim.Services.Weather.State, map + " weather preset");
                for (int i = 0; i < sim.Soldiers.Count; i++)
                {
                    Vector3 p = sim.Soldiers.Positions[i];
                    float h = sim.Services.Terrain.SampleHeight(new Vector2(p.x, p.z));
                    Assert.AreEqual(h, p.y, 0.001f, map + " soldier Y should re-snap to terrain");
                }
            }
        }

        [Test]
        public void SetupBattlefield_BeforeSetup_StillWires()
        {
            var sim = new BattleSimulation();
            sim.SetupBattlefieldPreset("mountain");
            sim.Setup(Small(4), new[]
            {
                new FormationSpec { Anchor = new Vector3(-6f, 0f, 0f), Team = 0, Def = Small(4) },
                new FormationSpec { Anchor = new Vector3(6f, 0f, 0f), Team = 1, Def = Small(4) },
            });
            Assert.IsTrue(sim.Services.HasBattlefield());
            for (int i = 0; i < 10; i++) sim.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(4, sim.AliveCount(0));
        }

        [Test]
        public void DrainEvents_ReturnsNonNullList()
        {
            var sim = TwoSides(6, 6, 2f);
            for (int i = 0; i < 40; i++) sim.Tick(GameClock.FIXED_DT);
            var events = sim.DrainEvents();
            Assert.IsNotNull(events);
        }

        [Test]
        public void FormationColorFor_MapsSoldierToFormationColor()
        {
            var sim = TwoSides(4, 4);
            int s0 = sim.FormationSystem.Formations[0].MemberStart;
            int s1 = sim.FormationSystem.Formations[1].MemberStart;
            Assert.AreEqual(Color.red, sim.FormationColorFor(s0));
            Assert.AreEqual(Color.blue, sim.FormationColorFor(s1));
        }

        // ---- BattleFlow ------------------------------------------------------

        private static BattleFlow Flow(BattleSimulation sim, out GameClock clock)
        {
            clock = new GameClock();
            var flow = new BattleFlow();
            flow.Setup(sim, clock);
            return flow;
        }

        [Test]
        public void Flow_Setup_StartsInDeploy()
        {
            var flow = Flow(TwoSides(), out _);
            Assert.IsTrue(flow.IsDeploy());
            Assert.AreEqual(-1, flow.Winner);
            Assert.IsFalse(flow.Ended);
        }

        [Test]
        public void Flow_DeployGating_TeamZeroMoveOnly()
        {
            var flow = Flow(TwoSides(), out _);
            Assert.IsTrue(flow.CanAcceptOrder(0, "move"));
            Assert.IsTrue(flow.CanAcceptOrder(0, "rotate"));
            Assert.IsFalse(flow.CanAcceptOrder(0, "attack"), "attack not allowed during deploy");
            Assert.IsFalse(flow.CanAcceptOrder(1, "move"), "enemy formation not orderable in deploy");
            Assert.IsFalse(flow.CanAcceptOrder(99, "move"), "bad formation id");
        }

        [Test]
        public void Flow_BeginBattle_AllowsAllOrders()
        {
            var flow = Flow(TwoSides(), out _);
            flow.BeginBattle();
            Assert.IsTrue(flow.IsBattle());
            Assert.IsTrue(flow.CanAcceptOrder(0, "attack"));
            Assert.IsTrue(flow.CanAcceptOrder(1, "move"));
        }

        [Test]
        public void Flow_AllTeamBDead_WinnerA()
        {
            var sim = TwoSides(4, 4);
            var flow = Flow(sim, out _);
            var f = sim.FormationSystem.Formations[1];
            for (int s = 0; s < f.MemberCount; s++) sim.Soldiers.Kill(f.MemberStart + s);
            flow.BeginBattle();
            flow.Tick(GameClock.FIXED_DT);
            Assert.IsTrue(flow.IsEnd());
            Assert.AreEqual(0, flow.Winner);
            Assert.IsFalse(flow.Draw);
        }

        [Test]
        public void Flow_AllTeamADead_WinnerB()
        {
            var sim = TwoSides(4, 4);
            var flow = Flow(sim, out _);
            var f = sim.FormationSystem.Formations[0];
            for (int s = 0; s < f.MemberCount; s++) sim.Soldiers.Kill(f.MemberStart + s);
            flow.BeginBattle();
            flow.Tick(GameClock.FIXED_DT);
            Assert.IsTrue(flow.IsEnd());
            Assert.AreEqual(1, flow.Winner);
        }

        [Test]
        public void Flow_BothDead_Draw()
        {
            var sim = TwoSides(4, 4);
            var flow = Flow(sim, out _);
            for (int i = 0; i < sim.Soldiers.Count; i++) sim.Soldiers.Kill(i);
            flow.BeginBattle();
            flow.Tick(GameClock.FIXED_DT);
            Assert.IsTrue(flow.IsEnd());
            Assert.IsTrue(flow.Draw);
            Assert.AreEqual(-1, flow.Winner);
        }

        [Test]
        public void Flow_RoutEnd_AfterFiveSeconds()
        {
            var sim = TwoSides(4, 4);
            var flow = Flow(sim, out _);
            flow.BeginBattle();
            sim.Morale.routed[1] = true; // every living B soldier is routing
            for (int i = 0; i < 101; i++) flow.Tick(GameClock.FIXED_DT); // 5.05s > 5s
            Assert.IsTrue(flow.IsEnd());
            Assert.AreEqual(0, flow.Winner);
        }

        [Test]
        public void Flow_RoutEnd_NotBeforeFiveSeconds()
        {
            var sim = TwoSides(4, 4);
            var flow = Flow(sim, out _);
            flow.BeginBattle();
            sim.Morale.routed[1] = true;
            for (int i = 0; i < 40; i++) flow.Tick(GameClock.FIXED_DT); // 2s < 5s
            Assert.IsFalse(flow.IsEnd());
        }

        [Test]
        public void Flow_Deploy_TickDoesNotEndBattle()
        {
            var sim = TwoSides(4, 4);
            var flow = Flow(sim, out _);
            for (int i = 0; i < sim.Soldiers.Count; i++) sim.Soldiers.Kill(i);
            flow.Tick(GameClock.FIXED_DT); // still DEPLOY: no win/loss evaluation
            Assert.IsTrue(flow.IsDeploy());
            Assert.IsFalse(flow.Ended);
        }

        [Test]
        public void Flow_ResultSummary_AggregatesSides()
        {
            var sim = TwoSides(6, 6);
            var flow = Flow(sim, out _);
            var f = sim.FormationSystem.Formations[1];
            sim.Soldiers.Kill(f.MemberStart);
            sim.Soldiers.Kill(f.MemberStart + 1);
            flow.BeginBattle();
            var summary = flow.ResultSummary();
            var b = (Dictionary<string, object>)summary["b"];
            Assert.AreEqual(6, (int)b["total"]);
            Assert.AreEqual(4, (int)b["alive"]);
            Assert.AreEqual(2, (int)b["casualties"]);
        }

        [Test]
        public void Flow_TimedBattleComparesSurvivingShares()
        {
            var sim = TwoSides(4, 8);
            var flow = new BattleFlow();
            var clock = new GameClock();
            flow.Setup(sim, clock, new BattleRules { Mode = BattleMode.Timed, TimeLimitSeconds = 2 });
            flow.BeginBattle();
            sim.Soldiers.Kill(sim.FormationSystem.Formations[0].MemberStart);
            var b = sim.FormationSystem.Formations[1];
            for (int i = 0; i < 3; i++) sim.Soldiers.Kill(b.MemberStart + i);
            for (int i = 0; i < 39; i++) flow.Tick(GameClock.FIXED_DT);
            Assert.IsTrue(flow.IsBattle());
            flow.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(BattleEndReason.TimeLimit, flow.EndReason);
            Assert.AreEqual(0, flow.Winner, "3/4 should defeat 5/8");
            Assert.AreEqual(0f, clock.GameSpeed);
        }

        [Test]
        public void Flow_HoldGroundOnlyScoresUncontestedPresence()
        {
            var sim = TwoSides(4, 4);
            sim.Services.Terrain.SetFlat();
            var flow = new BattleFlow();
            flow.Setup(sim, new GameClock(), new BattleRules { Mode = BattleMode.HoldGround });
            var point = new Vector3(flow.Objective.x, 0f, flow.Objective.y);
            sim.PlaceFormation(0, point);
            sim.PlaceFormation(1, point);
            flow.BeginBattle();
            for (int i = 0; i < 20; i++) flow.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(0f, flow.ControlSeconds(0));
            Assert.AreEqual(0f, flow.ControlSeconds(1));

            sim.PlaceFormation(1, point + Vector3.right * 28f);
            int ticks = Mathf.CeilToInt(BattleFlow.ObjectiveSeconds / GameClock.FIXED_DT);
            for (int i = 0; i < ticks; i++) flow.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(BattleEndReason.Objective, flow.EndReason);
            Assert.AreEqual(0, flow.Winner);
            Assert.AreEqual(BattleFlow.ObjectiveSeconds, flow.ControlSeconds(0), 0.01f);
        }

        [Test]
        public void Flow_PresetSpecs_ResolvesRealFaction()
        {
            FactionDefinition faction = ArmyPresets.GetFaction("rome");
            Assert.IsNotNull(faction);
            Assert.Greater(faction.Presets.Count, 0);
            string presetName = faction.Presets[0].PresetName;
            Vector2 zone = new Vector2(-18f, 0f);
            Vector2 half = new Vector2(8f, 14f);
            var specs = BattleFlow.PresetSpecs("rome", presetName, 0, zone, new Vector2(1f, 0f), half);
            Assert.Greater(specs.Count, 0);
            foreach (var s in specs)
            {
                Assert.AreEqual(0, s.Team);
                Assert.IsNotNull(s.Def);
                Assert.GreaterOrEqual(s.Anchor.x, zone.x - half.x - 0.01f);
                Assert.LessOrEqual(s.Anchor.x, zone.x + half.x + 0.01f);
            }
        }

        [Test]
        public void Flow_PresetSpecs_BadInput_ReturnsEmpty()
        {
            Assert.AreEqual(0, BattleFlow.PresetSpecs("rome", "no_such_preset", 0,
                Vector2.zero, new Vector2(1f, 0f), new Vector2(8f, 8f)).Count);
            Assert.AreEqual(0, BattleFlow.PresetSpecs("no_such_faction", "x", 0,
                Vector2.zero, new Vector2(1f, 0f), new Vector2(8f, 8f)).Count);
            Assert.AreEqual(0, BattleFlow.PresetSpecs("rome", "", 0,
                Vector2.zero, new Vector2(1f, 0f), new Vector2(8f, 8f)).Count);
        }

        [Test]
        public void Flow_PresetSpecs_BuildsPlayableBattle()
        {
            FactionDefinition fa = ArmyPresets.GetFaction("rome");
            FactionDefinition fb = ArmyPresets.GetFaction("carthage");
            var specsA = BattleFlow.PresetSpecs("rome", fa.Presets[0].PresetName, 0,
                new Vector2(-16f, 0f), new Vector2(1f, 0f), new Vector2(8f, 16f));
            var specsB = BattleFlow.PresetSpecs("carthage", fb.Presets[0].PresetName, 1,
                new Vector2(16f, 0f), new Vector2(-1f, 0f), new Vector2(8f, 16f));
            var all = new List<FormationSpec>();
            all.AddRange(specsA);
            all.AddRange(specsB);
            var sim = new BattleSimulation();
            sim.Setup(new UnitDefinition(), all.ToArray());
            sim.Services.Terrain.SetFlat();
            Assert.Greater(sim.FormationSystem.Formations.Count, 1);
            for (int i = 0; i < 20; i++) sim.Tick(GameClock.FIXED_DT);
            Assert.Greater(sim.Soldiers.Count, 0);
        }

        // ---- BattlefieldBuilder ---------------------------------------------

        [Test]
        public void Builder_Null_FallsBackToGrassland()
        {
            BattlefieldBundle b = BattlefieldBuilder.Build(null);
            Assert.IsNotNull(b.Terrain);
            Assert.IsNotNull(b.Effects);
            Assert.IsNotNull(b.Structures);
            Assert.IsNotNull(b.Weather);
            Assert.IsNotNull(b.Weather.State);
        }

        [Test]
        public void Builder_AllSix_HaveStructuresAndWeather()
        {
            foreach (var def in BattlefieldCatalog.AllBattlefields())
            {
                BattlefieldBundle b = BattlefieldBuilder.Build(def);
                Assert.Greater(b.Structures.Count, 0, def.Id + " structures");
                Assert.AreEqual(def.Structures.Count, b.Structures.Count, def.Id + " structure count");
                Assert.IsNotNull(b.Weather.State, def.Id + " weather");
            }
        }

        [Test]
        public void Builder_River_FordPassable_WaterBlocked()
        {
            BattlefieldBundle b = BattlefieldBuilder.Build(BattlefieldCatalog.Get("river"));
            Assert.IsTrue(b.Terrain.IsPassable(new Vector2(0f, 0f)), "central ford should be passable");
            Assert.IsFalse(b.Terrain.IsPassable(
                new Vector2(8f * BattlefieldCatalog.FieldHalfExtent / 90f, 0f)),
                "open water between fords should block");
            Assert.Greater(b.Structures.KindCount((int)BattlefieldDefinition.Structure.StructureKind.FordMarker), 0);
        }

        [Test]
        public void Builder_CoverFactorAt_TreeProvidesCover()
        {
            BattlefieldBundle b = BattlefieldBuilder.Build(BattlefieldCatalog.Get("forest"));
            // A forest tree sits at authored (0,32); its cover radius is human-scale.
            float z = 32f * BattlefieldCatalog.FieldHalfExtent / 90f;
            float cover = b.Structures.CoverFactorAt(new Vector2(0f, z));
            Assert.Less(cover, 1f, "standing in a tree's cover radius should reduce cover factor");
        }

        // ---- GameClock -------------------------------------------------------

        [Test]
        public void Clock_PauseToggle()
        {
            var c = new GameClock();
            Assert.IsFalse(c.IsPaused());
            c.TogglePause();
            Assert.IsTrue(c.IsPaused());
            Assert.AreEqual(0f, c.GameSpeed);
            c.TogglePause();
            Assert.IsFalse(c.IsPaused());
            Assert.AreEqual(1f, c.GameSpeed);
        }

        [Test]
        public void Clock_SpeedCycling_ClampsAtEnds()
        {
            var c = new GameClock();
            c.CycleSpeedUp(); Assert.AreEqual(2f, c.GameSpeed);
            c.CycleSpeedUp(); Assert.AreEqual(4f, c.GameSpeed);
            c.CycleSpeedUp(); Assert.AreEqual(4f, c.GameSpeed);
            c.CycleSpeedDown(); Assert.AreEqual(2f, c.GameSpeed);
            c.CycleSpeedDown(); Assert.AreEqual(1f, c.GameSpeed);
            c.CycleSpeedDown(); Assert.AreEqual(0.5f, c.GameSpeed);
            c.CycleSpeedDown(); Assert.AreEqual(0.5f, c.GameSpeed);
        }

        [Test]
        public void Clock_AdvanceTick_Increments()
        {
            var c = new GameClock();
            c.AdvanceTick(); c.AdvanceTick();
            Assert.AreEqual(2, c.TickCount);
        }

        // ---- WeatherSystem ---------------------------------------------------

        [Test]
        public void Weather_RainPreset_Values()
        {
            var w = new WeatherSystem();
            w.Setup(WeatherState.Preset.Rain);
            Assert.AreEqual(0.7f, w.MissileAccuracyMult(), 0.0001f);
            Assert.AreEqual(0.7f, w.Visibility(), 0.0001f);
            Assert.AreEqual(-0.01f, w.MoraleDrain(), 0.0001f);
        }

        [Test]
        public void Weather_StormPreset_Values()
        {
            var w = new WeatherSystem();
            w.Setup(WeatherState.Preset.Storm);
            Assert.AreEqual(0.5f, w.MissileAccuracyMult(), 0.0001f);
            Assert.AreEqual(0.55f, w.Visibility(), 0.0001f);
            Assert.AreEqual(1.4f, w.FatigueDrainMult(), 0.0001f);
        }

        [Test]
        public void Weather_NullState_SafeDefaults()
        {
            var w = new WeatherSystem();
            Assert.AreEqual(1f, w.Visibility());
            Assert.AreEqual(1f, w.MissileAccuracyMult());
            Assert.AreEqual(0f, w.MoraleDrain());
        }

        [Test]
        public void Weather_Drift_CyclesPresets()
        {
            var w = new WeatherSystem();
            w.Setup(WeatherState.Preset.Clear);
            w.DriftPeriod = 1f;
            w.EnableDrift();
            w.Tick(0f);
            Assert.AreEqual(WeatherState.Preset.Clear, w.State.WeatherPreset);
            w.Tick(1f); // elapsed 1 -> index 1 = Overcast
            Assert.AreEqual(WeatherState.Preset.Overcast, w.State.WeatherPreset);
            w.Tick(1f); // elapsed 2 -> index 2 = Rain
            Assert.AreEqual(WeatherState.Preset.Rain, w.State.WeatherPreset);
        }
    }
}