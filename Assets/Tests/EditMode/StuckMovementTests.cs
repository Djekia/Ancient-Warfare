using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Data;
using AncientWarfare.Sim;

namespace AncientWarfare.Tests
{
    // Regression guard for the v2.1 freeze: soldiers that end up inside blocked ground used to
    // have every candidate step rejected, so they stopped dead and never recovered — an enemy
    // formation could sit frozen for the rest of the battle while still holding a move order.
    public class StuckMovementTests
    {
        private const float Dt = 0.05f;
        private const float StallStepSq = 0.02f * 0.02f;
        private const float MaxAllowedStall = 3f;

        private static UnitDefinition Line(int size) => new UnitDefinition
        {
            UnitSize = size,
            Speed = 1.35f,
            Spacing = 0.9f,
            Files = 20,
        };

        // March two formations straight through each other on the two maps with the most
        // blocking scenery and assert nobody stays motionless for long while ordered.
        [Test]
        public void OrderedSoldiersNeverFreezeOnBlockedGround()
        {
            foreach (var map in new[] { "forest", "river" })
            {
                var sim = new BattleSimulation();
                sim.SetupBattlefieldPreset(map);
                sim.Setup(Line(60), new[]
                {
                    new FormationSpec { Anchor = new Vector3(-40f, 0f, 0f), Yaw = Mathf.PI * 0.5f, Team = 0, Color = new Color(0.85f, 0.25f, 0.25f) },
                    new FormationSpec { Anchor = new Vector3(40f, 0f, 0f), Yaw = -Mathf.PI * 0.5f, Team = 1, Color = new Color(0.25f, 0.45f, 0.85f) },
                }, null);
                sim.EnableNavigation();
                // Deploy through the same path the game uses, so both sides start on legal
                // ground; a raw anchor inside a tree line is not a state the player can create.
                sim.PlaceFormation(0, new Vector3(-40f, 0f, 0f));
                sim.PlaceFormation(1, new Vector3(40f, 0f, 0f));
                sim.EnqueueMove(0, new Vector3(40f, 0f, 0f));
                sim.EnqueueMove(1, new Vector3(-40f, 0f, 0f));

                int n = sim.Soldiers.Count;
                var lastPos = new Vector3[n];
                for (int i = 0; i < n; i++) lastPos[i] = sim.Soldiers.Positions[i];
                float worstStall = 0f;
                int worstSoldier = -1;
                var stall = new float[n];

                int ticks = Mathf.RoundToInt(80f / Dt);
                for (int t = 0; t < ticks; t++)
                {
                    sim.Tick(Dt);
                    for (int i = 0; i < n; i++)
                    {
                        var p = sim.Soldiers.Positions[i];
                        if (sim.Soldiers.States[i] == (int)SoldierState.Dead)
                        {
                            stall[i] = 0f;
                            lastPos[i] = p;
                            continue;
                        }
                        float dSq = new Vector2(p.x - lastPos[i].x, p.z - lastPos[i].z).sqrMagnitude;
                        int fid = sim.Soldiers.FormationIds[i];
                        bool ordered = fid >= 0 && fid < sim.FormationSystem.Formations.Count
                            && sim.FormationSystem.Formations[fid].HasOrder;
                        bool fighting = sim.Soldiers.States[i] == (int)SoldierState.Fighting;
                        stall[i] = (dSq < StallStepSq && ordered && !fighting) ? stall[i] + Dt : 0f;
                        if (stall[i] > worstStall)
                        {
                            worstStall = stall[i];
                            worstSoldier = i;
                        }
                        lastPos[i] = p;
                    }
                }

                Assert.Less(worstStall, MaxAllowedStall,
                    map + ": soldier " + worstSoldier + " frozen for " + worstStall.ToString("F2") + "s");
            }
        }

        // A soldier standing inside a blocked cell must walk out toward legal ground instead of
        // standing still: this is the exact state the old steering code locked him into.
        [Test]
        public void SoldierEmbeddedInBlockedGroundWalksOut()
        {
            var sim = new BattleSimulation();
            sim.SetupDefault();
            var terrain = sim.Services.Terrain;
            var soldiers = sim.Soldiers;
            int i = 0;
            var start = new Vector2(soldiers.Positions[i].x, soldiers.Positions[i].z);

            // Drop a blocker on top of the soldier: he is now standing in an illegal cell, the
            // state that used to freeze him permanently.
            terrain.BlockCircle(start, 3f);
            Assert.IsFalse(terrain.IsPassable(start, BattleTerrain.AgentClearance),
                "test needs a blocked cell to embed the soldier in");
            soldiers.Velocities[i] = Vector3.zero;

            for (int t = 0; t < 40; t++) sim.Steering.Tick(Dt);

            var end = new Vector2(soldiers.Positions[i].x, soldiers.Positions[i].z);
            Assert.Greater((end - start).magnitude, 0.5f, "soldier never moved out of the blocked cell");
            Assert.IsTrue(terrain.IsPassable(end, BattleTerrain.AgentClearance),
                "soldier stopped on ground that is still blocked");
        }
    }
}
