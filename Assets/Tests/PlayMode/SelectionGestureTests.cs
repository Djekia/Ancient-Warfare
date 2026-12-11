using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using AncientWarfare.Presentation;
using AncientWarfare.Sim;

namespace AncientWarfare.Tests
{
    // Behavioral coverage for tactical multi-selection, control groups and group-wide orders.
    // These tests exercise only the tactical APIs on BattleBootstrap (no planner dependency).
    public class SelectionGestureTests
    {
        private BattleBootstrap _boot;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            foreach (var old in Object.FindObjectsByType<BattleBootstrap>(FindObjectsSortMode.None))
                Object.Destroy(old.gameObject);
            yield return null;
            _boot = new GameObject("Selection Gesture Test Battle").AddComponent<BattleBootstrap>();
            _boot.StartNewBattle();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_boot != null) Object.Destroy(_boot.gameObject);
            yield return null;
        }

        private object Call(string name, params object[] args)
        {
            var method = typeof(BattleBootstrap).GetMethod(name);
            Assert.IsNotNull(method, "Missing tactical behavior: " + name);
            return method.Invoke(_boot, args);
        }

        private List<int> OwnIds()
        {
            var result = new List<int>();
            foreach (var f in _boot.Sim.FormationSystem.Formations)
                if (f.Team == 0) result.Add(f.Id);
            return result;
        }

        private bool Selected(int id) => (bool)Call("IsSelected", id);

        [UnityTest]
        public IEnumerator ShiftToggleStyleRemovalUpdatesPrimary()
        {
            var own = OwnIds();
            Call("SelectFormations", new int[] { own[0], own[1] }, false);
            Assert.IsTrue(Selected(own[0]));
            Assert.IsTrue(Selected(own[1]));

            var ids = new List<int> { own[0], own[1] };
            ids.Remove(own[0]);
            Call("SelectFormations", ids.ToArray(), false);
            Assert.IsFalse(Selected(own[0]));
            Assert.IsTrue(Selected(own[1]));
            Assert.AreEqual(own[1], _boot.SelectedFormation);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ControlGroupAdditiveRecallPreservesExistingSelection()
        {
            var own = OwnIds();
            Call("SelectFormations", new int[] { own[0] }, false);
            Call("AssignControlGroup", 1);
            Call("SelectFormations", new int[] { own[1] }, false);
            Call("RecallControlGroup", 1, true);
            Assert.IsTrue(Selected(own[0]));
            Assert.IsTrue(Selected(own[1]));
            yield return null;
        }

        [UnityTest]
        public IEnumerator DeadGroupsDoNotRestoreDeadMembers()
        {
            var own = OwnIds();
            Call("SelectFormations", new int[] { own[0], own[1] }, false);
            Call("AssignControlGroup", 2);
            var dead = _boot.Sim.FormationSystem.Formations[own[1]];
            for (int i = 0; i < dead.MemberCount; i++) _boot.Sim.Soldiers.Kill(dead.MemberStart + i);
            _boot.SelectFormation(-1);
            Call("RecallControlGroup", 2, false);
            Assert.IsTrue(Selected(own[0]));
            Assert.IsFalse(Selected(own[1]));
            yield return null;
        }

        [UnityTest]
        public IEnumerator GroundOrderRalliesRoutingAndMovesSteadySelection()
        {
            var own = OwnIds();
            int routing = own[0];
            int steady = own[1];
            var forms = _boot.Sim.FormationSystem.Formations;
            _boot.BeginBattle();
            _boot.Clock.GameSpeed = 0f;
            _boot.SelectFormations(new[] { routing, steady }, false);

            // Keep the broken formation well away from the rally point so the queued order cannot
            // complete in the same tick. Find a destination the same planner accepts for the steady
            // formation so this test isolates routing/mixed-selection behaviour, not terrain data.
            FormationData routingForm = forms[routing];
            var terrain = _boot.Sim.Services.Terrain;
            var placements = new List<FormationPlacement>();
            Vector3 target = Vector3.zero;
            bool found = false;
            for (int distance = 4; distance <= 24 && !found; distance += 4)
            {
                for (int turn = 0; turn < 8 && !found; turn++)
                {
                    float angle = turn * Mathf.PI * 0.25f;
                    Vector2 xz = terrain.NearestPassable(new Vector2(
                        forms[steady].Anchor.x + Mathf.Sin(angle) * distance,
                        forms[steady].Anchor.z + Mathf.Cos(angle) * distance), 12f, BattleTerrain.AgentClearance);
                    Vector3 candidate = new Vector3(xz.x, terrain.SampleHeight(xz), xz.y);
                    found = FormationOrderPlanner.Build(_boot.Sim, new[] { steady }, candidate, candidate,
                        false, false, _boot.PlayerDeploymentCenter, _boot.MapDef.DeploymentHalfExtent, placements);
                    if (found) target = candidate;
                }
            }
            Assert.IsTrue(found, "The generated battlefield must offer a valid steady-formation destination");

            Vector3 farPoint = target + new Vector3(30f, 0f, 0f);
            for (int i = 0; i < routingForm.MemberCount; i++)
            {
                int soldier = routingForm.MemberStart + i;
                _boot.Sim.Soldiers.Positions[soldier] = farPoint;
                _boot.Sim.Soldiers.PrevPositions[soldier] = farPoint;
            }
            _boot.Sim.Morale.routed[routing] = true;

            _boot.OrderGroundPoint(target);
            Assert.IsTrue(Selected(routing));
            Assert.IsTrue(Selected(steady), "A mixed order must not discard the routing formation");

            _boot.Sim.Tick(GameClock.FIXED_DT);
            Assert.IsTrue(_boot.Sim.Morale.hasRally[routing], "Routing selection must receive a rally order");
            Assert.IsFalse(forms[routing].HasOrder, "A routing formation must not also receive a move order");
            Assert.IsTrue(forms[steady].HasOrder, "The steady formation must still receive the move order");
            Assert.IsTrue(Selected(routing));
            Assert.IsTrue(Selected(steady), "The temporary mover-only selection must be restored");
            yield return null;
        }

        [UnityTest]
        public IEnumerator HaltAppliesToAllSelected()
        {
            var own = OwnIds();
            Call("SelectFormations", new int[] { own[0], own[1] }, false);
            _boot.BeginBattle();
            _boot.Clock.GameSpeed = 0f;
            foreach (var fid in own) _boot.Sim.EnqueueMove(fid, Vector3.zero);
            _boot.Sim.Tick(GameClock.FIXED_DT);
            Assert.IsTrue(_boot.Sim.FormationSystem.Formations[own[0]].HasOrder);
            Assert.IsTrue(_boot.Sim.FormationSystem.Formations[own[1]].HasOrder);

            _boot.OrderHalt();
            _boot.Sim.Tick(GameClock.FIXED_DT);
            Assert.IsFalse(_boot.Sim.FormationSystem.Formations[own[0]].HasOrder);
            Assert.IsFalse(_boot.Sim.FormationSystem.Formations[own[1]].HasOrder);
            yield return null;
        }
    }
}
