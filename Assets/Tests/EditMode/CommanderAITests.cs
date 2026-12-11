using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    public class CommanderAITests
    {
        private static UnitDefinition Archer(int size, int ammo = 10, float range = 20f)
        {
            var d = TestUnits.Infantry();
            d.UnitSize = size;
            d.WeaponType = WeaponType.Missile;
            d.MissileAmmo = ammo;
            d.WeaponRange = range;
            d.UnitClass = UnitClass.Archer;
            return d;
        }

        private static BattleSimulation TwoSides(int sizeA = 6, int sizeB = 6, float gap = 20f)
        {
            var sim = new BattleSimulation();
            sim.Setup(TestUnits.Infantry(), new[]
            {
                new FormationSpec { Anchor = new Vector3(-gap * 0.5f, 0f, 0f), Team = 0, Color = Color.red, Def = SmallMelee(sizeA) },
                new FormationSpec { Anchor = new Vector3(gap * 0.5f, 0f, 0f), Team = 1, Color = Color.blue, Def = SmallMelee(sizeB) },
            });
            sim.Services.Terrain.SetFlat();
            return sim;
        }

        private static UnitDefinition SmallMelee(int size)
        {
            var d = TestUnits.Infantry();
            d.UnitSize = size;
            d.WeaponType = WeaponType.Sword;
            return d;
        }

        private static UnitDefinition SmallRanged(int size, float range = 20f)
        {
            var d = TestUnits.Infantry();
            d.UnitSize = size;
            d.WeaponType = WeaponType.Missile;
            d.MissileAmmo = 10;
            d.WeaponRange = range;
            d.UnitClass = UnitClass.Archer;
            return d;
        }

        [Test]
        public void AI_IssuesAttackOrdersDuringBattle()
        {
            var sim = TwoSides(6, 6, 30f);
            var ai = new CommanderAI();
            ai.Setup(sim, 1, 12345ul);

            // Tick ~2s of sim time.
            for (int i = 0; i < 40; i++)
            {
                ai.Tick(GameClock.FIXED_DT);
                sim.Tick(GameClock.FIXED_DT);
            }

            // At least one team-1 formation should have received an attack order.
            bool foundAttack = false;
            for (int i = 0; i < sim.FormationSystem.Formations.Count; i++)
            {
                if (sim.FormationSystem.Formations[i].Team == 1 && sim.FormationSystem.Formations[i].AttackTargetId >= 0)
                {
                    foundAttack = true;
                    break;
                }
            }
            Assert.IsTrue(foundAttack, "Expected at least one team-1 formation to have AttackTargetId >= 0");
        }

        [Test]
        public void AI_DoesNotOrderEnemyFormations()
        {
            var sim = TwoSides(6, 6, 30f);
            var ai = new CommanderAI();
            ai.Setup(sim, 1, 12345ul);

            // Tick ~2s of sim time.
            for (int i = 0; i < 40; i++)
            {
                ai.Tick(GameClock.FIXED_DT);
                sim.Tick(GameClock.FIXED_DT);
            }

            // Team 0 formations should not have had AttackTargetId set by this AI.
            // (Team 0 has no AI, its AttackTargetId stays -1 unless combat set it;
            // we just verify the AI only touched team 1.)
            for (int i = 0; i < sim.FormationSystem.Formations.Count; i++)
            {
                if (sim.FormationSystem.Formations[i].Team == 0)
                {
                    // AttackTargetId might be set by combat; the important thing is AI.Team==1
                    // and ordering only actively touched team 1. We check AttackTargetId is still -1
                    // or was not set by this AI. Since team 0 has no AI, any AttackTargetId change
                    // would come from combat, not this AI.
                    Assert.AreEqual(-1, sim.FormationSystem.Formations[i].AttackTargetId);
                    Assert.IsFalse(sim.FormationSystem.Formations[i].HasOrder);
                }
            }

            // Verify at least one team-1 formation has an attack order.
            bool team1HasOrder = false;
            for (int i = 0; i < sim.FormationSystem.Formations.Count; i++)
            {
                if (sim.FormationSystem.Formations[i].Team == 1 && sim.FormationSystem.Formations[i].AttackTargetId >= 0)
                {
                    team1HasOrder = true;
                    break;
                }
            }
            Assert.IsTrue(team1HasOrder, "Expected at least one team-1 formation to have an attack order");
        }

        [Test]
        public void AI_MissileHoldsAtRange()
        {
            var sim = new BattleSimulation();
            sim.Setup(TestUnits.Infantry(), new[]
            {
                new FormationSpec { Anchor = new Vector3(-5f, 0f, 0f), Team = 1, Color = Color.blue, Def = Archer(6) },
                new FormationSpec { Anchor = new Vector3(5f, 0f, 0f), Team = 0, Color = Color.red, Def = SmallMelee(6) },
            });
            sim.Services.Terrain.SetFlat();

            var ai = new CommanderAI();
            ai.Setup(sim, 1, 999ul);

            sim.EnqueueMove(0, new Vector3(10f, 0f, 0f));
            sim.Tick(GameClock.FIXED_DT);
            Assert.IsTrue(sim.FormationSystem.Formations[0].HasOrder);
            ai.Tick(GameClock.FIXED_DT);
            sim.Tick(GameClock.FIXED_DT);

            var archerFormation = sim.FormationSystem.Formations[0]; // team 1 archer
            // Formation should have halted (HasOrder == false) rather than moved/charged.
            Assert.IsFalse(archerFormation.HasOrder, "Missile formation should halt (HasOrder == false) when within range, not move/attack charge");
        }

        [Test]
        public void AI_RoutingRallies()
        {
            var sim = TwoSides(6, 6, 30f);
            var ai = new CommanderAI();
            ai.Setup(sim, 1, 12345ul);

            // Force a team-1 formation into routing.
            int team1FormationIndex = -1;
            for (int i = 0; i < sim.FormationSystem.Formations.Count; i++)
            {
                if (sim.FormationSystem.Formations[i].Team == 1)
                {
                    team1FormationIndex = i;
                    break;
                }
            }
            Assert.IsTrue(team1FormationIndex >= 0, "Expected a team-1 formation");

            sim.Morale.routed[team1FormationIndex] = true;

            ai.Tick(GameClock.FIXED_DT);
            sim.Tick(GameClock.FIXED_DT);

            // The rally flag should have been set (SetRally was called via EnqueueRally applied at tick boundary).
            Assert.IsTrue(sim.Morale.hasRally[team1FormationIndex],
                "Expected hasRally[team1FormationIndex] to be true after AI tick when routing was forced");
        }

        [Test]
        public void AI_ArchersAdvanceFromOutsideWeaponRange()
        {
            var sim = new BattleSimulation();
            var archer = Archer(1);
            archer.Files = 1;
            var melee = SmallMelee(1);
            melee.Files = 1;
            sim.Setup(melee, new[]
            {
                new FormationSpec { Anchor = new Vector3(-12.5f, 0f, 0f), Team = 1, Def = archer },
                new FormationSpec { Anchor = new Vector3(12.5f, 0f, 0f), Team = 0, Def = melee },
            });
            var ai = new CommanderAI();
            ai.Setup(sim, 1, 1UL);
            ai.Tick(GameClock.FIXED_DT);
            sim.Tick(GameClock.FIXED_DT);
            Assert.IsTrue(sim.FormationSystem.Formations[0].HasOrder,
                "an archer 25m away with 20m range must advance, not halt");
            for (int i = 0; i < 120; i++)
            {
                ai.Tick(GameClock.FIXED_DT);
                sim.Tick(GameClock.FIXED_DT);
            }
            Assert.Greater(sim.Projectiles.totalFired, 0, "advancing archers must reach firing range");
        }

        [Test]
        public void AI_RoutingEventuallyRallies()
        {
            var sim = new BattleSimulation();
            var def = SmallMelee(1);
            def.Files = 1;
            sim.Setup(def, new[]
            {
                // Anchors sit 3 m inside the back edge (HalfExtent - 3) so the AI rally point
                // stays reachable within the 80-tick window at the current field size.
                new FormationSpec { Anchor = new Vector3(87f, 0f, -20f), Team = 0, Def = def },
                new FormationSpec { Anchor = new Vector3(87f, 0f, 0f), Team = 1, Def = def },
            });
            sim.Morale.routed[1] = true;
            sim.Soldiers.States[1] = (int)SoldierState.Routing;
            sim.Soldiers.Morale[1] = 0.6f;
            var ai = new CommanderAI();
            ai.Setup(sim, 1, 1UL);
            for (int i = 0; i < 80; i++)
            {
                ai.Tick(GameClock.FIXED_DT);
                sim.Tick(GameClock.FIXED_DT);
            }
            Assert.IsFalse(sim.Morale.IsRouting(1), "the rally destination must remain reachable");
        }

        [Test]
        public void PlacedOverlappingSoldiersSeparateAfterBattleStarts()
        {
            var sim = new BattleSimulation();
            var def = SmallMelee(1);
            def.Files = 1;
            sim.Setup(def, new[]
            {
                new FormationSpec { Team = 0, Def = def },
                new FormationSpec { Team = 0, Def = def },
            });
            sim.PlaceFormation(0, Vector3.zero);
            sim.PlaceFormation(1, Vector3.zero);
            for (int i = 0; i < 40; i++) sim.Tick(GameClock.FIXED_DT);
            Assert.Greater(Vector3.Distance(sim.Soldiers.Positions[0], sim.Soldiers.Positions[1]), 0.1f,
                "exactly coincident friendly soldiers must not remain stacked");
        }

        [Test]
        public void AI_EmptyMissileFormationClosesForMelee()
        {
            var sim = new BattleSimulation();
            var archer = Archer(1);
            var melee = SmallMelee(1);
            archer.Files = melee.Files = 1;
            sim.Setup(melee, new[]
            {
                new FormationSpec { Anchor = new Vector3(-7f, 0f, 0f), Team = 0, Def = melee },
                new FormationSpec { Anchor = new Vector3(7f, 0f, 0f), Team = 1, Def = archer },
            });
            sim.Projectiles.ammo[1] = 0;
            var ai = new CommanderAI();
            ai.Setup(sim, 1, 1UL);
            ai.Tick(GameClock.FIXED_DT);
            sim.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(0, sim.FormationSystem.Formations[1].AttackTargetId);
            for (int i = 0; i < 300 && sim.Soldiers.Hp[0] >= melee.Health; i++)
            {
                ai.Tick(GameClock.FIXED_DT);
                sim.Tick(GameClock.FIXED_DT);
            }
            Assert.Less(sim.Soldiers.Hp[0], melee.Health);
            Assert.AreEqual(0, sim.Projectiles.totalFired);
        }

        [Test]
        public void AI_Deterministic()
        {
            var sim1 = new BattleSimulation();
            sim1.Setup(TestUnits.Infantry(), new[]
            {
                new FormationSpec { Anchor = new Vector3(-15f, 0f, 0f), Team = 0, Color = Color.red, Def = SmallMelee(6) },
                new FormationSpec { Anchor = new Vector3(15f, 0f, 0f), Team = 1, Color = Color.blue, Def = SmallMelee(6) },
            });
            sim1.Services.Terrain.SetFlat();

            var sim2 = new BattleSimulation();
            sim2.Setup(TestUnits.Infantry(), new[]
            {
                new FormationSpec { Anchor = new Vector3(-15f, 0f, 0f), Team = 0, Color = Color.red, Def = SmallMelee(6) },
                new FormationSpec { Anchor = new Vector3(15f, 0f, 0f), Team = 1, Color = Color.blue, Def = SmallMelee(6) },
            });
            sim2.Services.Terrain.SetFlat();

            var ai1 = new CommanderAI();
            ai1.Setup(sim1, 1, 42ul);

            var ai2 = new CommanderAI();
            ai2.Setup(sim2, 1, 42ul);

            // Run same number of ticks.
            int tickCount = 30;
            for (int i = 0; i < tickCount; i++)
            {
                sim1.Tick(GameClock.FIXED_DT);
                ai1.Tick(GameClock.FIXED_DT);
                sim2.Tick(GameClock.FIXED_DT);
                ai2.Tick(GameClock.FIXED_DT);
            }

            // Compare AttackTargetId sequences across both ticks.
            bool deterministic = true;
            for (int i = 0; i < sim1.FormationSystem.Formations.Count; i++)
            {
                if (sim1.FormationSystem.Formations[i].Team == 1)
                {
                    int atk1 = sim1.FormationSystem.Formations[i].AttackTargetId;
                    int atk2 = sim2.FormationSystem.Formations[i].AttackTargetId;
                    if (atk1 != atk2)
                    {
                        deterministic = false;
                        break;
                    }
                }
            }
            Assert.IsTrue(deterministic, "Two AIs with same seed on identical sims should produce the same AttackTargetId sequence");
        }

        [Test]
        public void AI_SpearsPrioritizeCavalryThreateningAlliedArchers()
        {
            var spearDef = SmallMelee(6);
            spearDef.WeaponType = WeaponType.Spear;

            var cavDef = TestUnits.Cavalry();
            cavDef.UnitSize = 4;

            var sim = new BattleSimulation();
            sim.Setup(TestUnits.Infantry(), new[]
            {
                // 0: Enemy infantry, slightly closer to team-1 spears than enemy cavalry is.
                new FormationSpec { Anchor = new Vector3(-2f, 0f, 0f), Team = 0, Color = Color.red, Def = SmallMelee(6) },
                // 1: Enemy cavalry threatening team-1 archers (within 24m).
                new FormationSpec { Anchor = new Vector3(4f, 0f, 10f), Team = 0, Color = Color.red, Def = cavDef },
                // 2: Team-1 spears (distance 12m to enemy infantry, ~14.4m to enemy cavalry).
                new FormationSpec { Anchor = new Vector3(10f, 0f, 0f), Team = 1, Color = Color.blue, Def = spearDef },
                // 3: Team-1 archers behind spears, within 14m of enemy cavalry.
                new FormationSpec { Anchor = new Vector3(16f, 0f, 10f), Team = 1, Color = Color.blue, Def = SmallRanged(6) },
            });
            sim.Services.Terrain.SetFlat();

            var ai = new CommanderAI();
            ai.Setup(sim, 1, 77ul);
            ai.Tick(GameClock.FIXED_DT);
            sim.Tick(GameClock.FIXED_DT);

            Assert.AreEqual(1, sim.FormationSystem.Formations[2].AttackTargetId,
                "Spears should screen enemy cavalry threatening allied archers over slightly closer infantry");
        }

        [Test]
        public void RoutingFormation_IgnoresAttackAndMove_AcceptsRally()
        {
            var sim = TwoSides(4, 4, 24f);
            sim.Morale.routed[0] = true;
            sim.Soldiers.States[0] = (int)SoldierState.Routing;

            sim.EnqueueAttack(0, 1, new Vector3(12f, 0f, 0f), 0f);
            sim.EnqueueMove(0, new Vector3(5f, 0f, 5f));
            sim.Tick(GameClock.FIXED_DT);

            Assert.AreEqual(-1, sim.FormationSystem.Formations[0].AttackTargetId,
                "Routing formation must ignore attack orders");
            Assert.IsFalse(sim.FormationSystem.Formations[0].HasOrder,
                "Routing formation must ignore move orders");

            sim.EnqueueRally(0, new Vector3(-20f, 0f, 0f));
            sim.Tick(GameClock.FIXED_DT);
            Assert.IsTrue(sim.Morale.hasRally[0], "Routing formation must still accept rally orders");
        }

        [Test]
        public void RoutingFormation_AutoRalliesWhenSafeAndRecovered_ThenAcceptsAttack()
        {
            var sim = TwoSides(4, 4, 40f);
            var f0 = sim.FormationSystem.Formations[0];
            sim.Morale.routed[0] = true;
            for (int s = 0; s < f0.MemberCount; s++)
            {
                int i = f0.MemberStart + s;
                sim.Soldiers.States[i] = (int)SoldierState.Routing;
                sim.Soldiers.Morale[i] = 0.85f;
            }

            sim.Tick(GameClock.FIXED_DT);
            Assert.IsFalse(sim.Morale.IsRouting(0), "Recovered routing unit with no nearby enemies should auto-rally");

            sim.EnqueueAttack(0, 1, new Vector3(20f, 0f, 0f), 0f);
            sim.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(1, sim.FormationSystem.Formations[0].AttackTargetId,
                "After rallying, formation must accept attack orders");
        }

        [Test]
        public void AI_MultiUnitArmy_AdoptsTacticalLayoutsAndAdvancesInLine()
        {
            var spear = SmallMelee(12);
            spear.WeaponType = WeaponType.Spear;
            var cav = TestUnits.Cavalry();
            cav.UnitSize = 6;
            var inf = SmallMelee(12);

            var sim = new BattleSimulation();
            sim.Setup(inf, new[]
            {
                new FormationSpec { Anchor = new Vector3(-40f, 0f, 0f), Team = 0, Color = Color.red, Def = inf },
                new FormationSpec { Anchor = new Vector3(40f, 0f, -15f), Team = 1, Color = Color.blue, Def = inf },
                new FormationSpec { Anchor = new Vector3(40f, 0f, 0f), Team = 1, Color = Color.blue, Def = spear },
                new FormationSpec { Anchor = new Vector3(40f, 0f, 15f), Team = 1, Color = Color.blue, Def = cav },
            });
            sim.Services.Terrain.SetFlat();

            var ai = new CommanderAI();
            ai.Setup(sim, 1, 101ul);
            ai.Tick(GameClock.FIXED_DT);
            sim.Tick(GameClock.FIXED_DT);

            Assert.AreEqual(Layout.Phalanx, sim.FormationSystem.Formations[2].Layout, "Spears should form Phalanx");
            Assert.AreEqual(Layout.Wedge, sim.FormationSystem.Formations[3].Layout, "Cavalry should form Wedge");
            Assert.IsTrue(sim.FormationSystem.Formations[1].HasOrder, "Infantry line should receive advance order");
            Assert.AreEqual(-1, sim.FormationSystem.Formations[1].AttackTargetId,
                "Before contact (>20m), infantry should advance in battle line rather than charging individually");
        }

        [Test]
        public void AttackingFormation_WithinCloseRange_DoesNotFlipYaw180()
        {
            var sim = TwoSides(4, 4, 4f);
            var f0 = sim.FormationSystem.Formations[0];
            f0.Yaw = Mathf.PI * 0.5f; // facing +X toward enemy
            sim.EnqueueAttack(0, 1, new Vector3(2f, 0f, 0f), f0.Yaw);
            sim.Tick(GameClock.FIXED_DT);

            // Move enemy centroid slightly behind f0.Anchor (within 3m)
            var f1 = sim.FormationSystem.Formations[1];
            for (int s = 0; s < f1.MemberCount; s++)
            {
                int idx = f1.MemberStart + s;
                sim.Soldiers.Positions[idx] = f0.Anchor + new Vector3(-1.5f, 0f, 0f);
            }
            for (int t = 0; t < 10; t++) sim.Tick(GameClock.FIXED_DT);

            float delta = Mathf.Abs(Mathf.DeltaAngle(f0.Yaw * Mathf.Rad2Deg, 90f));
            Assert.Less(delta, 45f, "Formation yaw must not flip 180 degrees from close-range centroid jitter");
        }

        [Test]
        public void PlanCadence_ScalesWithDifficulty()
        {
            Assert.AreEqual(8f, CommanderAI.PlanCadenceFor(BattleDifficulty.Easy));
            Assert.AreEqual(4f, CommanderAI.PlanCadenceFor(BattleDifficulty.Standard));
            Assert.AreEqual(2.5f, CommanderAI.PlanCadenceFor(BattleDifficulty.Hard));

            // Configure() must actually adopt the per-difficulty cadence/interval.
            var sim = TwoSides(4, 4, 20f);
            var flow = new BattleFlow();
            flow.Setup(sim, sim.Services.Clock, new BattleRules
            {
                Mode = BattleMode.Field, Difficulty = BattleDifficulty.Hard, PlayerTeam = 0
            }, Vector2.zero, false);
            var ai = new CommanderAI();
            ai.Setup(sim, 1, 7ul);
            ai.Configure(flow, new Vector2(-50f, 0f));
            Assert.AreEqual(2.5f, ai.PlanCadenceSeconds);
            Assert.AreEqual(0.45f, ai.ThinkInterval);
        }

        // A/B: identical cavalry flank geometry, enemy is archers vs melee.
        // Standard AI must push the flank destination out of the archer's range
        // disc; against melee there is nothing to dodge and the destination stands.
        [Test]
        public void CavalryFlank_AvoidsMissileZone_OnStandard()
        {
            Vector3 pushed = RunFlankScenario(enemyIsArcher: true);
            Vector3 plain = RunFlankScenario(enemyIsArcher: false);
            var archerCenter = new Vector3(15f, 0f, 0f);
            float pushedDist = Vector3.Distance(pushed, archerCenter);
            float plainDist = Vector3.Distance(plain, archerCenter);
            Assert.GreaterOrEqual(pushedDist, 20f,
                $"flank destination must exit the 20m archer disc (got {pushedDist:F1}m at {pushed})");
            Assert.Less(plainDist, 20f,
                $"control flank destination should sit inside the disc when nothing shoots back (got {plainDist:F1}m)");
        }

        private static Vector3 RunFlankScenario(bool enemyIsArcher)
        {
            var sim = new BattleSimulation();
            var cav = TestUnits.Cavalry();
            cav.UnitSize = 6;
            cav.Files = 3;
            var enemy = enemyIsArcher ? Archer(6, 10, 20f) : SmallMelee(6);
            sim.Setup(cav, new[]
            {
                new FormationSpec { Anchor = new Vector3(-15f, 0f, 0f), Team = 1, Color = Color.blue, Def = cav },
                new FormationSpec { Anchor = new Vector3(15f, 0f, 0f), Team = 0, Color = Color.red, Def = enemy },
            });
            sim.Services.Terrain.SetFlat();

            var flow = new BattleFlow();
            flow.Setup(sim, sim.Services.Clock, new BattleRules
            {
                Mode = BattleMode.Field, Difficulty = BattleDifficulty.Standard, PlayerTeam = 0
            }, Vector2.zero, false);
            flow.BeginBattle();

            var ai = new CommanderAI();
            ai.Setup(sim, 1, 4242ul);
            ai.Configure(flow, new Vector2(-60f, 0f));

            for (int i = 0; i < 30; i++)
            {
                ai.Tick(GameClock.FIXED_DT);
                sim.Tick(GameClock.FIXED_DT);
            }
            var form = sim.FormationSystem.Formations[0];
            Assert.IsTrue(form.HasOrder, "cavalry must have received its flank order");
            return form.OrderTarget;
        }
    }
}