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
                new FormationSpec { Anchor = new Vector3(27f, 0f, -20f), Team = 0, Def = def },
                new FormationSpec { Anchor = new Vector3(27f, 0f, 0f), Team = 1, Def = def },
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
    }
}