using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    // Deployment facing and narrow-ground formation fitting. Both are presentation-visible
    // behaviours that a frozen deployment clock or a bridge would otherwise hide, so they are
    // pinned here rather than left to a play session.
    public class DeploymentFacingTests
    {
        private static UnitDefinition Unit(int size)
        {
            var d = TestUnits.Infantry();
            d.UnitSize = size;
            return d;
        }

        private static BattleSimulation OneSide(int size, Vector3 anchor, float yaw)
        {
            var sim = new BattleSimulation();
            sim.Setup(Unit(size), new[]
            {
                new FormationSpec { Anchor = anchor, Yaw = yaw, Team = 0, Color = Color.red, Def = Unit(size) },
            });
            sim.Services.Terrain.SetFlat();
            return sim;
        }

        [Test]
        public void SpawnedSoldiersFaceTheirFormationYaw()
        {
            const float yaw = 1.1f;
            var sim = OneSide(6, Vector3.zero, yaw);
            for (int i = 0; i < sim.Soldiers.Count; i++)
            {
                Assert.AreEqual(yaw, sim.Soldiers.Facings[i], 1e-4f, "soldier " + i + " facing");
                Assert.AreEqual(yaw, sim.Soldiers.PrevFacings[i], 1e-4f,
                    "soldier " + i + " previous facing must match, the renderer interpolates from it");
            }
        }

        [Test]
        public void PlacementUpdatesThePreviousFacingWhileTheClockIsFrozen()
        {
            var sim = OneSide(6, Vector3.zero, 0f);
            var form = sim.FormationSystem.Formations[0];
            form.Yaw = -Mathf.PI / 2f;
            form.PrevYaw = form.Yaw;
            sim.PlaceFormation(0, new Vector3(4f, 0f, 2f));
            for (int i = 0; i < sim.Soldiers.Count; i++)
            {
                Assert.AreEqual(form.Yaw, sim.Soldiers.Facings[i], 1e-4f, "soldier " + i + " facing");
                Assert.AreEqual(form.Yaw, sim.Soldiers.PrevFacings[i], 1e-4f,
                    "soldier " + i + " would still render the old heading without a tick");
            }
        }

        [Test]
        public void CorridorNarrowsAMovingLineAndOpenGroundRestoresIt()
        {
            var sim = OneSide(24, new Vector3(0f, 0f, -1f), 0f);
            var terrain = sim.Services.Terrain;
            // A wall across the field with a 4 m gap on the lane the formation is marching along.
            terrain.BlockRect(new Vector2(-terrain.HalfExtent, -3f), new Vector2(-2f, 3f));
            terrain.BlockRect(new Vector2(2f, -3f), new Vector2(terrain.HalfExtent, 3f));

            var form = sim.FormationSystem.Formations[0];
            int ordered = form.Files;
            sim.EnqueueMove(0, new Vector3(0f, 0f, 12f));
            for (int tick = 0; tick < 5; tick++) sim.Tick(GameClock.FIXED_DT);

            Assert.Less(form.Files, ordered, "a 24-man line must narrow to pass a 4 m gap");
            Assert.GreaterOrEqual(form.Files, 1, "the line can never collapse to nothing");

            terrain.ClearBlocked();
            for (int tick = 0; tick < 5; tick++) sim.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(ordered, form.Files, "open ground restores the ordered width");
        }
    }
}
