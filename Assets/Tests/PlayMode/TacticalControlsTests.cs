using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using AncientWarfare.Presentation;
using AncientWarfare.Data;
using AncientWarfare.Sim;

namespace AncientWarfare.Tests
{
    // PlayMode: additive selection, control groups, group move offsets, deployment drag and custom setup.
    public class TacticalControlsTests
    {
        private BattleBootstrap _boot;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            foreach (var old in Object.FindObjectsByType<BattleBootstrap>(FindObjectsSortMode.None))
                Object.Destroy(old.gameObject);
            yield return null;
            _boot = new GameObject("Tactical Test Battle").AddComponent<BattleBootstrap>();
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
        public IEnumerator AdditiveSelectionAndEnemyFiltering()
        {
            var own = OwnIds();
            int enemy = _boot.Sim.FormationSystem.Formations.FindIndex(f => f.Team == 1);
            Call("SelectFormations", new int[] { own[0] }, false);
            Call("SelectFormations", new int[] { own[1], enemy, -1, 999 }, true);
            Assert.IsTrue(Selected(own[0]));
            Assert.IsTrue(Selected(own[1]));
            Assert.IsFalse(Selected(enemy));
            yield return null;
        }

        [UnityTest]
        public IEnumerator GroupsRecallLivingMembersAndResetForNewBattle()
        {
            var own = OwnIds();
            Call("SelectFormations", new int[] { own[0], own[1] }, false);
            Call("AssignControlGroup", 1);
            _boot.SelectFormation(-1);
            Call("RecallControlGroup", 1, false);
            Assert.IsTrue(Selected(own[0]));
            Assert.IsTrue(Selected(own[1]));
            var dead = _boot.Sim.FormationSystem.Formations[own[1]];
            for (int i = 0; i < dead.MemberCount; i++) _boot.Sim.Soldiers.Kill(dead.MemberStart + i);
            _boot.SelectFormation(-1);
            Call("RecallControlGroup", 1, false);
            Assert.IsTrue(Selected(own[0]));
            Assert.IsFalse(Selected(own[1]));
            _boot.StartNewBattle();
            Call("RecallControlGroup", 1, false);
            Assert.AreEqual(-1, _boot.SelectedFormation);
            yield return null;
        }

        [UnityTest]
        public IEnumerator HiddenMenuCannotChangeSelectionOrIssueOrders()
        {
            var own = OwnIds();
            Call("SelectFormations", new int[] { own[0] }, false);
            _boot.ReturnToMenu();
            Call("SelectFormations", new int[] { own[1] }, false);
            Assert.IsTrue(Selected(own[0]));
            Assert.IsFalse(Selected(own[1]));
            var pos = _boot.Sim.FormationSystem.Formations[own[0]].Anchor;
            Assert.IsFalse((bool)Call("CommitFormationOrder", Vector3.zero, Vector3.right * 10f, true));
            Assert.AreEqual(pos, _boot.Sim.FormationSystem.Formations[own[0]].Anchor);
            yield return null;
        }

        [UnityTest]
        public IEnumerator DeploymentDragPlacesAndFacesImmediately()
        {
            var own = OwnIds();
            _boot.SelectFormation(own[0]);
            var zone = _boot.MapDef.DeploymentZoneA;
            var a = new Vector3(zone.x - 4f, 0f, zone.y);
            var b = new Vector3(zone.x + 4f, 0f, zone.y);
            Assert.IsTrue((bool)Call("CommitFormationOrder", a, b, true));
            var f = _boot.Sim.FormationSystem.Formations[own[0]];
            Assert.AreEqual(0f, f.Yaw, 0.001f);
            Assert.AreEqual(Layout.Line, f.Layout);
            Assert.AreEqual(0f, _boot.Clock.GameSpeed);
            Assert.IsFalse(f.HasOrder);
            Assert.AreEqual(f.Yaw, _boot.Sim.Soldiers.Facings[f.MemberStart], 0.001f);
            Assert.AreEqual(_boot.Sim.Soldiers.Positions[f.MemberStart], _boot.Sim.Soldiers.PrevPositions[f.MemberStart]);
            yield return null;
        }

        [UnityTest]
        public IEnumerator GroupMoveRetainsOffsetsAndHaltAppliesToAll()
        {
            var own = OwnIds();
            Call("SelectFormations", new int[] { own[0], own[1] }, false);
            _boot.BeginBattle();
            _boot.Clock.GameSpeed = 0f;
            var f0 = _boot.Sim.FormationSystem.Formations[own[0]];
            var f1 = _boot.Sim.FormationSystem.Formations[own[1]];
            var diff = f1.Anchor - f0.Anchor;
            Assert.IsTrue((bool)Call("CommitFormationOrder", Vector3.zero, Vector3.zero, false));
            _boot.Sim.Tick(GameClock.FIXED_DT);
            Assert.AreEqual(diff.x, f1.OrderTarget.x - f0.OrderTarget.x, 0.01f);
            Assert.AreEqual(diff.z, f1.OrderTarget.z - f0.OrderTarget.z, 0.01f);
            Assert.IsTrue(f0.HasOrder);
            Assert.IsTrue(f1.HasOrder);
            _boot.OrderHalt();
            _boot.Sim.Tick(GameClock.FIXED_DT);
            Assert.IsFalse(f0.HasOrder);
            Assert.IsFalse(f1.HasOrder);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CustomSetupBuildsChosenSidesMapAndWeather()
        {
            _boot.ReturnToMenu();
            Assert.IsTrue((bool)Call("StartConfiguredBattle", "greeks", "", "gauls", "", "desert", (int)WeatherState.Preset.Rain));
            Assert.AreEqual("desert", _boot.MapDef.Id);
            Assert.AreEqual(WeatherState.Preset.Rain, _boot.Sim.Services.Weather.State.WeatherPreset);
            Assert.IsTrue(_boot.Sim.FormationDefs.Exists(d => d.UnitName.Contains("Hoplite")));
            Assert.IsTrue(_boot.Flow.IsDeploy());
            Assert.AreEqual(0f, _boot.Clock.GameSpeed);
            Assert.IsFalse(_boot.MenuVisible);
            yield return null;
        }

        [UnityTest]
        public IEnumerator BoxSelectionAndShiftBoxUseLivingPlayerSoldiers()
        {
            var own = OwnIds();
            var input = _boot.GetComponent<SimpleBattleInput>();
            var camera = _boot.Camera.GetComponent<Camera>();
            var box = typeof(SimpleBattleInput).GetMethod("CommitBoxSelection", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(box);
            var first = _boot.Sim.FormationSystem.Formations[own[0]];
            Vector3 point = camera.WorldToScreenPoint(_boot.Sim.Soldiers.Positions[first.MemberStart]);
            Assert.Greater(point.z, 0f);
            box.Invoke(input, new object[] { point - new Vector3(2, 2, 0), point + new Vector3(2, 2, 0), false });
            Assert.IsTrue(Selected(own[0]));
            var second = _boot.Sim.FormationSystem.Formations[own[1]];
            point = camera.WorldToScreenPoint(_boot.Sim.Soldiers.Positions[second.MemberStart]);
            box.Invoke(input, new object[] { point - new Vector3(2, 2, 0), point + new Vector3(2, 2, 0), true });
            Assert.IsTrue(Selected(own[0]));
            Assert.IsTrue(Selected(own[1]));
            foreach (int fid in _boot.SelectedFormations)
            {
                Assert.AreEqual(0, _boot.Sim.FormationSystem.Formations[fid].Team);
                Assert.Greater(_boot.Sim.AliveCount(fid), 0);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator CustomRosterAndTeamBDeploymentCarryThroughRestart()
        {
            _boot.ReturnToMenu();
            var a = new List<FactionDefinition.CompositionEntry> { new FactionDefinition.CompositionEntry("Legionary", 1) };
            var b = new List<FactionDefinition.CompositionEntry> { new FactionDefinition.CompositionEntry("Gallic Warrior", 2) };
            var rules = new BattleRules { PlayerTeam = 1, Mode = BattleMode.Timed, TimeLimitSeconds = 120 };
            Assert.IsTrue(_boot.StartCustomBattle("rome", "", "gauls", "", "grassland", -1, rules, a, b));
            a.Clear();
            Assert.AreEqual(3, _boot.Sim.FormationSystem.Formations.Count);
            Assert.IsFalse(_boot.Flow.CanAcceptOrder(0, "move"));
            Assert.IsTrue(_boot.Flow.CanAcceptOrder(1, "move"));
            Assert.AreEqual(_boot.MapDef.DeploymentZoneB, _boot.PlayerDeploymentCenter);
            _boot.SelectFormation(1);
            Assert.IsTrue(_boot.IsSelected(1));

            _boot.Restart();
            Assert.AreEqual(3, _boot.Sim.FormationSystem.Formations.Count);
            Assert.AreEqual(BattleMode.Timed, _boot.Flow.Rules.Mode);
            Assert.AreEqual(1, _boot.PlayerTeam);

            _boot.ReturnToMenu();
            Assert.IsFalse(_boot.StartCustomBattle("rome", "", "gauls", "", "grassland", -1, rules, a, b));
            Assert.IsTrue(_boot.MenuVisible);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SpectatorCommandsNeitherArmyWhileBothCpuSidesAttack()
        {
            _boot.ReturnToMenu();
            var a = new[] { new FactionDefinition.CompositionEntry("Legionary", 1) };
            var b = new[] { new FactionDefinition.CompositionEntry("Gallic Warrior", 1) };
            var rules = new BattleRules { PlayerTeam = -1, Difficulty = BattleDifficulty.Hard };
            Assert.IsTrue(_boot.StartCustomBattle("rome", "", "gauls", "", "grassland", -1, rules, a, b));
            _boot.SelectFormation(0);
            _boot.SelectFormation(1);
            Assert.AreEqual(0, _boot.SelectedFormations.Count);
            Assert.IsFalse(_boot.Flow.CanAcceptOrder(0, "move"));
            Assert.IsFalse(_boot.Flow.CanAcceptOrder(1, "move"));
            _boot.BeginBattle();
            _boot.Clock.GameSpeed = 0f;
            _boot.Ticker.OnTick(GameClock.FIXED_DT);
            Assert.AreEqual(1, _boot.Sim.FormationSystem.Formations[0].AttackTargetId);
            Assert.AreEqual(0, _boot.Sim.FormationSystem.Formations[1].AttackTargetId);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CustomSetupBackPreservesPausedSession()
        {
            _boot.BeginBattle();
            _boot.Clock.GameSpeed = 2f;
            _boot.ReturnToMenu();
            var sim = _boot.Sim;
            MonoBehaviour setup = null;
            foreach (var view in _boot.GetComponentsInChildren<MonoBehaviour>())
                if (view.GetType().Name == "CustomBattleSetupView") setup = view;
            Assert.IsNotNull(setup);
            setup.GetType().GetMethod("Open").Invoke(setup, null);
            Assert.IsTrue((bool)setup.GetType().GetProperty("IsOpen").GetValue(setup));
            setup.GetType().GetMethod("Close").Invoke(setup, null);
            Assert.AreSame(sim, _boot.Sim);
            Assert.IsTrue(_boot.MenuVisible);
            Assert.AreEqual(0f, _boot.Clock.GameSpeed);
            _boot.ResumeBattle();
            Assert.AreSame(sim, _boot.Sim);
            Assert.AreEqual(2f, _boot.Clock.GameSpeed);
            yield return null;
        }

        [UnityTest]
        public IEnumerator PausedShapePlanningUsesLatestWidthAndMatchesCommittedTarget()
        {
            var own = OwnIds();
            _boot.SelectFormation(own[0]);
            _boot.BeginBattle();
            _boot.Clock.GameSpeed = 0f;
            var terrain = _boot.Sim.Services.Terrain;
            terrain.SetFlat();
            terrain.ClearBlocked();
            var form = _boot.Sim.FormationSystem.Formations[own[0]];
            var oldOffsets = form.Offsets;
            Call("SetSelectionLayout", Layout.Line, 4);
            var shape = (FormationData)Call("PlannedFormation", own[0]);
            Assert.AreEqual(4, shape.Files);
            Call("SetSelectionLayout", Layout.Line, shape.Files + 1);
            shape = (FormationData)Call("PlannedFormation", own[0]);
            Assert.AreEqual(5, shape.Files);
            Assert.AreSame(oldOffsets, form.Offsets);
            var destination = new Vector3(terrain.HalfExtent * 2f, 0f, 0f);
            typeof(BattleBootstrap).GetField("GestureStart", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_boot, destination);
            typeof(BattleBootstrap).GetField("GestureEnd", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_boot, destination);
            typeof(FormationPreviewView).GetMethod("Recompute", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_boot.Preview, null);
            Assert.IsTrue(_boot.Preview.PreviewValid);
            Assert.AreEqual(1, _boot.Preview.PreviewPlacements.Count);
            var preview = _boot.Preview.PreviewPlacements[0];
            int ranks = Mathf.CeilToInt(form.MemberCount / 5f);
            float radius = new Vector2(2f * form.Spacing, (ranks - 1) * form.Spacing * 0.5f).magnitude;
            Assert.AreEqual(terrain.HalfExtent - radius, preview.Anchor.x, 0.001f);
            Assert.IsTrue((bool)Call("CommitFormationOrder", destination, destination, false));
            _boot.Ticker.OnTick(GameClock.FIXED_DT);
            Assert.AreEqual(5, form.Files);
            Assert.AreEqual(preview.Anchor.x, form.OrderTarget.x, 0.001f);
            Assert.AreEqual(preview.Anchor.z, form.OrderTarget.z, 0.001f);
            Assert.AreSame(form, Call("PlannedFormation", own[0]));
            yield return null;
        }

        [UnityTest]
        public IEnumerator PausedDragFacingSurvivesMenuAndFollowingPlainMove()
        {
            var own = OwnIds();
            _boot.SelectFormation(own[0]);
            _boot.BeginBattle();
            _boot.Clock.GameSpeed = 0f;
            _boot.Sim.Services.Terrain.SetFlat();
            _boot.Sim.Services.Terrain.ClearBlocked();
            Assert.IsTrue((bool)Call("CommitFormationOrder", new Vector3(0, 0, -5), new Vector3(0, 0, 5), true));
            var shape = (FormationData)Call("PlannedFormation", own[0]);
            Assert.AreEqual(-Mathf.PI / 2f, shape.Yaw, 0.001f);
            var offsets = shape.Offsets;
            _boot.ReturnToMenu();
            _boot.ResumeBattle();
            Assert.AreEqual(0f, _boot.Clock.GameSpeed);
            Assert.AreSame(offsets, ((FormationData)Call("PlannedFormation", own[0])).Offsets);
            Assert.IsTrue((bool)Call("CommitFormationOrder", new Vector3(10, 0, 0), Vector3.zero, false));
            _boot.Ticker.OnTick(GameClock.FIXED_DT);
            var form = _boot.Sim.FormationSystem.Formations[own[0]];
            Assert.AreEqual(shape.Files, form.Files);
            Assert.AreEqual(-Mathf.PI / 2f, form.Yaw, 0.001f);
            Assert.AreSame(form, Call("PlannedFormation", own[0]));
            _boot.StartNewBattle();
            form = _boot.Sim.FormationSystem.Formations[own[0]];
            Assert.AreSame(form, Call("PlannedFormation", own[0]));
            yield return null;
        }

        [UnityTest]
        public IEnumerator DeploymentLayoutRejectsImpossibleFootprint()
        {
            var own = OwnIds();
            _boot.SelectFormation(own[0]);
            var form = _boot.Sim.FormationSystem.Formations[own[0]];
            var layout = form.Layout;
            var files = form.Files;
            var position = _boot.Sim.Soldiers.Positions[form.MemberStart];
            _boot.MapDef.DeploymentHalfExtent = new Vector2(0.1f, 0.1f);
            Call("SetSelectionLayout", Layout.Line, form.MemberCount);
            Assert.AreEqual(layout, form.Layout);
            Assert.AreEqual(files, form.Files);
            Assert.AreEqual(position, _boot.Sim.Soldiers.Positions[form.MemberStart]);
            yield return null;
        }

        [UnityTest]
        public IEnumerator InvalidSetupPreservesCurrentSession()
        {
            _boot.ReturnToMenu();
            var sim = _boot.Sim;
            Assert.IsFalse((bool)Call("StartConfiguredBattle", "invalid", "", "rome", "", "grassland", 0));
            Assert.AreSame(sim, _boot.Sim);
            Assert.IsTrue(_boot.MenuVisible);
            yield return null;
        }
    }
}
