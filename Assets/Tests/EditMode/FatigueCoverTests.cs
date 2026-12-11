using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    // Fatigue update loop + structure-cover consumption (M11 gap closures).
    // Reuses the TestUnits/TestWorld arena helpers from CombatTests (same assembly).
    // Covers: drain/recovery rates by activity, terrain/weather modifiers, clamping,
    // the melee damage effect, missile cover reduction, RNG-stream preservation
    // (identical hit/block sequences), and BattleSimulation wiring/determinism.
    [TestFixture]
    public class FatigueSystemTests
    {
        FatigueSystem SetupFatigue(int count = 2)
        {
            TestWorld.Setup(count, 0, 1);
            var fs = new FatigueSystem();
            fs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Defs);
            return fs;
        }

        [Test]
        public void Fighting_DrainsFatigue()
        {
            var fat = SetupFatigue();
            var s = TestWorld.Store;
            s.States[0] = (int)SoldierState.Fighting;
            fat.Tick(1f);
            Assert.AreEqual(100f - 4.5f, s.Fatigue[0], 1e-3f);
        }

        [Test]
        public void Idle_Recovers_AndClampsAtMax()
        {
            var fat = SetupFatigue();
            var s = TestWorld.Store;
            s.States[0] = (int)SoldierState.Forming;
            s.Fatigue[0] = 40f;
            fat.Tick(1f);
            Assert.AreEqual(43f, s.Fatigue[0], 1e-3f);
            s.Fatigue[0] = 99f;
            fat.Tick(10f);
            Assert.AreEqual(100f, s.Fatigue[0], 1e-4f);
        }

        [Test]
        public void Moving_DrainsBySpeedFraction()
        {
            var fat = SetupFatigue();
            var s = TestWorld.Store;
            s.States[0] = (int)SoldierState.Moving;
            s.Velocities[0] = new Vector3(3f, 0f, 0f); // full unit speed
            fat.Tick(1f);
            Assert.AreEqual(97f, s.Fatigue[0], 1e-3f);

            s.Fatigue[0] = 100f;
            s.Velocities[0] = new Vector3(1.5f, 0f, 0f); // half speed -> half drain
            fat.Tick(1f);
            Assert.AreEqual(98.5f, s.Fatigue[0], 1e-3f);
        }

        [Test]
        public void Routing_DrainsEvenWithoutVelocity()
        {
            var fat = SetupFatigue();
            var s = TestWorld.Store;
            s.States[0] = (int)SoldierState.Routing;
            s.Velocities[0] = Vector3.zero;
            fat.Tick(1f);
            Assert.AreEqual(97f, s.Fatigue[0], 1e-3f);
        }

        [Test]
        public void Dead_SoldiersAreIgnored()
        {
            var fat = SetupFatigue();
            var s = TestWorld.Store;
            s.States[0] = (int)SoldierState.Fighting;
            s.Fatigue[0] = 50f;
            s.Kill(0);
            fat.Tick(1f);
            Assert.AreEqual(50f, s.Fatigue[0], 1e-4f);
        }

        [Test]
        public void ChargeSwing_DrainsExtraForChargers()
        {
            TestWorld.Setup(2, 0, 1);
            TestWorld.Defs = new[] { TestUnits.Cavalry(), TestUnits.Infantry() };
            var fat = new FatigueSystem();
            fat.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Defs);
            var s = TestWorld.Store;
            s.States[0] = (int)SoldierState.Fighting;
            s.Velocities[0] = new Vector3(6f, 0f, 0f); // cavalry at commitment speed
            fat.Tick(1f);
            Assert.AreEqual(100f - 4.5f - 6f, s.Fatigue[0], 1e-3f);

            // Infantry swinging at the same speed pays only the fight drain.
            s.Fatigue[1] = 100f;
            s.States[1] = (int)SoldierState.Fighting;
            s.Velocities[1] = new Vector3(6f, 0f, 0f);
            fat.Tick(1f);
            Assert.AreEqual(100f - 4.5f, s.Fatigue[1], 1e-3f);
        }

        [Test]
        public void StormWeather_AmplifiesDrain()
        {
            var fat = SetupFatigue();
            var weather = new WeatherSystem();
            weather.Setup(WeatherState.Preset.Storm); // FatigueDrainMult 1.4
            fat.servicesWeather = weather;
            var s = TestWorld.Store;
            s.States[0] = (int)SoldierState.Fighting;
            fat.Tick(1f);
            Assert.AreEqual(100f - 4.5f * 1.4f, s.Fatigue[0], 1e-3f);
        }

        [Test]
        public void SandSurface_AddsDrainWhileActive()
        {
            var fat = SetupFatigue();
            var fx = new TerrainEffects();
            fx.FillSurface((int)BattlefieldDefinition.SurfaceType.Sand); // 0.08 * 100 = 8/s
            fat.servicesEffects = fx;
            var s = TestWorld.Store;
            s.States[0] = (int)SoldierState.Moving;
            s.Velocities[0] = new Vector3(3f, 0f, 0f);
            fat.Tick(1f);
            Assert.AreEqual(100f - 3f - 8f, s.Fatigue[0], 1e-3f);

            // Idle soldiers do not pay the terrain drain.
            s.Fatigue[1] = 50f;
            s.States[1] = (int)SoldierState.Forming;
            fat.Tick(1f);
            Assert.AreEqual(53f, s.Fatigue[1], 1e-3f);
        }

        [Test]
        public void HeldFormation_RecoversFaster()
        {
            var fat = SetupFatigue();
            var s = TestWorld.Store;
            s.States[0] = (int)SoldierState.Forming;
            s.Fatigue[0] = 40f;
            TestWorld.FS.Formations[0].HoldFormation = true;
            fat.Tick(1f);
            Assert.AreEqual(40f + 3f * 1.5f, s.Fatigue[0], 1e-3f);
        }

        [Test]
        public void Drain_ClampsAtZero()
        {
            var fat = SetupFatigue();
            var s = TestWorld.Store;
            s.States[0] = (int)SoldierState.Fighting;
            s.Fatigue[0] = 1f;
            fat.Tick(10f);
            Assert.AreEqual(0f, s.Fatigue[0], 1e-4f);
        }

        [Test]
        public void ZeroDt_IsNoOp()
        {
            var fat = SetupFatigue();
            var s = TestWorld.Store;
            s.States[0] = (int)SoldierState.Fighting;
            fat.Tick(0f);
            Assert.AreEqual(100f, s.Fatigue[0], 1e-4f);
        }

        [Test]
        public void MeleeDamageMult_HandComputed()
        {
            Assert.AreEqual(1f, FatigueSystem.MeleeDamageMult(100f), 1e-5f);
            Assert.AreEqual(1f, FatigueSystem.MeleeDamageMult(50f), 1e-5f);
            Assert.AreEqual(0.85f, FatigueSystem.MeleeDamageMult(25f), 1e-5f);
            Assert.AreEqual(0.76f, FatigueSystem.MeleeDamageMult(10f), 1e-5f);
            Assert.AreEqual(0.7f, FatigueSystem.MeleeDamageMult(0f), 1e-5f);
        }
    }

    // ---- combat integration: fatigue scales melee damage without touching the RNG ----

    [TestFixture]
    public class FatigueCombatIntegrationTests
    {
        // One forced melee duel; returns the first impact damage and the roll event sequence.
        float RunMeleeDuel(float attackerFatigue, out List<string> rollSequence)
        {
            TestWorld.Setup(4, 0, 1);
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            var s = TestWorld.Store;
            s.Positions[0] = Vector3.zero;
            s.Positions[1] = new Vector3(0f, 0f, -5f);
            s.Positions[2] = new Vector3(1.2f, 0f, 0f);
            s.Positions[3] = new Vector3(0f, 0f, 5f);
            s.Facings[0] = Mathf.Atan2(1.2f, 0f);
            s.Fatigue[0] = attackerFatigue;
            TestWorld.RebuildGrid();

            rollSequence = new List<string>();
            for (int i = 0; i < 300; i++)
            {
                cs.targets[0] = 2;
                cs.cooldowns[0] = 0f;
                cs.Tick(0.05f);
                foreach (var e in cs.DrainEvents())
                {
                    string type = e["type"].ToString();
                    if (type == "swing" || type == "block") rollSequence.Add(type);
                    if (type == "impact" && (int)e["from"] == 0) return (float)e["damage"];
                }
            }
            Assert.Fail("expected a landed melee impact");
            return 0f;
        }

        [Test]
        public void FatiguedAttacker_DealsScaledDamage_WithIdenticalRolls()
        {
            float fresh = RunMeleeDuel(100f, out var freshRolls);
            float tired = RunMeleeDuel(10f, out var tiredRolls);
            Assert.Greater(fresh, 0f);
            Assert.AreEqual(fresh * 0.76f, tired, 1e-4f, "fatigue 10 -> x0.76 melee damage");
            CollectionAssert.AreEqual(freshRolls, tiredRolls,
                "hit/block roll sequence must be unchanged by fatigue (RNG stream preserved)");
        }

        [Test]
        public void FreshAttacker_AtThreshold_DealsFullDamage()
        {
            float full = RunMeleeDuel(100f, out _);
            float atThreshold = RunMeleeDuel(50f, out _);
            Assert.AreEqual(full, atThreshold, 1e-5f);
        }
    }

    // ---- structure cover: missile damage reduction through the existing query ----

    [TestFixture]
    public class StructureCoverTests
    {
        static StructureStore RuinCoverAt(Vector2 pos)
        {
            var st = new StructureStore();
            st.Add(new BattlefieldDefinition.Structure
            {
                Kind = BattlefieldDefinition.Structure.StructureKind.Ruin,
                Shape = BattlefieldDefinition.Structure.StructureShape.Rect,
                Position = pos,
                RectHalfExtent = new Vector2(1.5f, 0.7f),
                Height = 2.4f,
                CoverFactor = 0.4f,
                CoverRadius = 2f,
            });
            return st;
        }

        [Test]
        public void CoverFactorAt_QuerySanity()
        {
            var st = RuinCoverAt(new Vector2(5f, 0f));
            Assert.AreEqual(0.4f, st.CoverFactorAt(new Vector2(5f, 0f)), 1e-5f);
            Assert.AreEqual(1f, st.CoverFactorAt(new Vector2(50f, 50f)), 1e-5f);
        }

        // One forced archery duel; returns first landed damage + the roll event sequence.
        float RunMissileDuel(StructureStore cover, out List<string> rollSequence)
        {
            TestWorld.Setup(4, 0, 1);
            TestWorld.Defs = new[] { TestUnits.Archer(), TestUnits.Infantry() };
            var cs = new CombatSystem();
            cs.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, TestWorld.Terrain);
            var ms = new MoraleSystem();
            ms.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, cs);
            var ps = new ProjectileSystem();
            ps.Setup(TestWorld.Store, TestWorld.FS, TestWorld.Grid, TestWorld.Defs, cs, ms, TestWorld.Terrain);
            ps.servicesStructures = cover;
            var s = TestWorld.Store;
            s.Positions[0] = Vector3.zero; s.Facings[0] = Mathf.PI * 0.5f;
            s.Positions[1] = new Vector3(0f, 0f, -5f);
            s.Positions[2] = new Vector3(5f, 0f, 0f);
            s.Positions[3] = new Vector3(0f, 0f, 5f);
            TestWorld.RebuildGrid();

            rollSequence = new List<string>();
            for (int i = 0; i < 600; i++)
            {
                ps.targets[0] = 2;
                ps.cooldowns[0] = 0f;
                ps.Tick(0.05f);
                foreach (var e in ps.DrainEvents())
                {
                    string type = e["type"].ToString();
                    if (type == "projectile_miss" || type == "projectile_block") rollSequence.Add(type);
                    if (type == "projectile_landed") return (float)e["damage"];
                }
            }
            Assert.Fail("expected a landed projectile hit");
            return 0f;
        }

        [Test]
        public void Missile_TargetInRuinCover_TakesReducedDamage_WithIdenticalRolls()
        {
            float open = RunMissileDuel(null, out var openRolls);
            float covered = RunMissileDuel(RuinCoverAt(new Vector2(5f, 0f)), out var coveredRolls);
            Assert.Greater(open, 0f);
            Assert.AreEqual(open * 0.4f, covered, 1e-4f, "ruin cover factor 0.4 must scale missile damage");
            CollectionAssert.AreEqual(openRolls, coveredRolls,
                "hit/block roll sequence must be unchanged by cover (RNG stream preserved)");
        }

        [Test]
        public void Missile_CoverNearShooter_DoesNotProtectTarget()
        {
            float open = RunMissileDuel(null, out _);
            float misplaced = RunMissileDuel(RuinCoverAt(Vector2.zero), out _);
            Assert.AreEqual(open, misplaced, 1e-5f, "cover is sampled at the TARGET, not the shooter");
        }
    }

    // ---- BattleSimulation wiring + determinism ----

    [TestFixture]
    public class FatigueWiringTests
    {
        static BattleSimulation TwoSidesOnGrassland()
        {
            var def = BattlefieldCatalog.Get("grassland");
            var sim = new BattleSimulation();
            sim.SetupBattlefield(def);
            var d = new UnitDefinition { UnitSize = 6, Files = 3, Spacing = 1.2f };
            sim.Setup(d, new[]
            {
                new FormationSpec { Anchor = new Vector3(def.DeploymentZoneA.x, 0f, def.DeploymentZoneA.y),
                    Team = 0, Color = Color.red, Def = d },
                new FormationSpec { Anchor = new Vector3(def.DeploymentZoneB.x, 0f, def.DeploymentZoneB.y),
                    Team = 1, Color = Color.blue, Def = d },
            });
            return sim;
        }

        [Test]
        public void Setup_CreatesFatigue_AndBattleTicksDrainIt()
        {
            var sim = new BattleSimulation();
            sim.SetupDefault();
            Assert.IsNotNull(sim.Fatigue, "BattleSimulation must own a FatigueSystem");
            sim.EnqueueMove(0, new Vector3(8f, 0f, 0f));
            sim.EnqueueMove(1, new Vector3(-8f, 0f, 0f));
            for (int i = 0; i < 200; i++) sim.Tick(GameClock.FIXED_DT);
            bool anyDrained = false;
            for (int i = 0; i < sim.Soldiers.Count; i++)
            {
                Assert.GreaterOrEqual(sim.Soldiers.Fatigue[i], 0f);
                Assert.LessOrEqual(sim.Soldiers.Fatigue[i], 100f);
                if (sim.Soldiers.Fatigue[i] < 100f) anyDrained = true;
            }
            Assert.IsTrue(anyDrained, "marching/fighting soldiers must lose fatigue over 10 s");
        }

        [Test]
        public void SetupBattlefield_ReinjectsFatigueAndCoverServices()
        {
            var sim = TwoSidesOnGrassland();
            Assert.AreSame(sim.Services.Effects, sim.Fatigue.servicesEffects);
            Assert.AreSame(sim.Services.Weather, sim.Fatigue.servicesWeather);
            Assert.AreSame(sim.Services.Structures, sim.Projectiles.servicesStructures);
            // Re-binding a battlefield must re-inject into the fatigue system too.
            sim.SetupBattlefieldPreset("river");
            Assert.AreSame(sim.Services.Effects, sim.Fatigue.servicesEffects);
            Assert.AreSame(sim.Services.Weather, sim.Fatigue.servicesWeather);
            Assert.AreSame(sim.Services.Structures, sim.Projectiles.servicesStructures);
        }

        [Test]
        public void TwoIdenticalBattles_ProduceIdenticalFatigueAndHp()
        {
            var a = TwoSidesOnGrassland();
            var b = TwoSidesOnGrassland();
            a.EnqueueMove(0, Vector3.zero); a.EnqueueMove(1, Vector3.zero);
            b.EnqueueMove(0, Vector3.zero); b.EnqueueMove(1, Vector3.zero);
            for (int i = 0; i < 60; i++)
            {
                a.Tick(GameClock.FIXED_DT);
                b.Tick(GameClock.FIXED_DT);
            }
            Assert.AreEqual(a.Soldiers.Count, b.Soldiers.Count);
            for (int i = 0; i < a.Soldiers.Count; i++)
            {
                Assert.AreEqual(a.Soldiers.Fatigue[i], b.Soldiers.Fatigue[i], 0f, "fatigue " + i);
                Assert.AreEqual(a.Soldiers.Hp[i], b.Soldiers.Hp[i], 0f, "hp " + i);
            }
        }
    }
}