using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using AncientWarfare.Presentation;
using AncientWarfare.Sim;
using AncientWarfare.Data;

namespace AncientWarfare.Tests
{
    public class MainMenuTests
    {
        private BattleBootstrap _boot;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            foreach (var old in Object.FindObjectsByType<BattleBootstrap>(FindObjectsSortMode.None))
                Object.Destroy(old.gameObject);
            yield return null;
            _boot = new GameObject("Menu Test Battle").AddComponent<BattleBootstrap>();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_boot != null) Object.Destroy(_boot.gameObject);
            yield return null;
        }

        private bool ReadBool(string name)
        {
            PropertyInfo property = typeof(BattleBootstrap).GetProperty(name);
            Assert.IsNotNull(property, "Missing menu state: " + name);
            return (bool)property.GetValue(_boot);
        }

        private void Invoke(string name)
        {
            MethodInfo method = typeof(BattleBootstrap).GetMethod(name);
            Assert.IsNotNull(method, "Missing menu transition: " + name);
            method.Invoke(_boot, null);
        }

        [UnityTest]
        public IEnumerator ResumableMenuKeepsQuitInTheVisibleRows()
        {
            _boot.StartNewBattle();
            _boot.ReturnToMenu();
            Assert.IsTrue(_boot.CanResumeBattle);
            MonoBehaviour menu = null;
            foreach (var view in _boot.GetComponentsInChildren<MonoBehaviour>(true))
                if (view.GetType().Name == "MainMenuView") menu = view;
            Assert.IsNotNull(menu);
            var visible = menu.GetType().GetField("ChipVisible", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(visible);
            Assert.GreaterOrEqual((int)visible.GetRawConstantValue(), 5,
                "Resume, Play, Controls, Settings and Quit must fit without scrolling");
            yield return null;
        }

        [UnityTest]
        public IEnumerator StartupShowsMenuAndBlocksGameplay()
        {
            Assert.IsTrue(ReadBool("MenuVisible"));
            Assert.IsFalse(ReadBool("CanResumeBattle"));
            Assert.IsFalse(_boot.Camera.gameObject.activeSelf);
            _boot.BeginBattle();
            _boot.SpeedUp();
            _boot.SelectFormation(0);
            Assert.IsTrue(_boot.Flow.IsDeploy());
            Assert.AreEqual(-1, _boot.SelectedFormation);
            Assert.IsFalse(_boot.CanOrder(0, "move"));
            Assert.AreEqual(0f, _boot.Clock.GameSpeed);
            var startupSim = _boot.Sim;
            yield return new WaitForSecondsRealtime(2f);
            Assert.IsTrue(_boot.MenuVisible, "Startup must not automatically launch a verification battle");
            Assert.AreSame(startupSim, _boot.Sim, "Startup must not replace the battlefield without user input");
            Assert.AreEqual(0, _boot.Clock.TickCount);
        }

        [UnityTest]
        public IEnumerator PlayStartsDeploymentBeforeCombat()
        {
            Invoke("StartNewBattle");
            Assert.IsFalse(ReadBool("MenuVisible"));
            Assert.IsTrue(_boot.Flow.IsDeploy());
            Assert.AreEqual(0f, _boot.Clock.GameSpeed);
            Assert.IsTrue(_boot.Camera.gameObject.activeSelf);
            _boot.BeginBattle();
            yield return new WaitForSecondsRealtime(0.2f);
            Assert.Greater(_boot.Clock.TickCount, 0);
        }

        [UnityTest]
        public IEnumerator ReturningToMenuFreezesAndResumesAtPreviousSpeed()
        {
            Invoke("StartNewBattle");
            _boot.BeginBattle();
            _boot.SpeedUp();
            Assert.AreEqual(2f, _boot.Clock.GameSpeed);
            var sim = _boot.Sim;
            Invoke("ReturnToMenu");
            Invoke("ReturnToMenu");
            Assert.IsTrue(ReadBool("MenuVisible"));
            Assert.IsTrue(ReadBool("CanResumeBattle"));
            Assert.AreEqual(0f, _boot.Clock.GameSpeed);
            Assert.IsFalse(_boot.Camera.gameObject.activeSelf);
            _boot.SpeedDown();
            _boot.TogglePause();
            int ticks = _boot.Clock.TickCount;
            yield return new WaitForSecondsRealtime(0.15f);
            Assert.AreEqual(ticks, _boot.Clock.TickCount);
            Invoke("ResumeBattle");
            Assert.IsFalse(ReadBool("MenuVisible"));
            Assert.AreSame(sim, _boot.Sim);
            Assert.AreEqual(2f, _boot.Clock.GameSpeed);
            Assert.IsTrue(_boot.Camera.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator ResumePreservesAnAlreadyPausedBattle()
        {
            Invoke("StartNewBattle");
            _boot.BeginBattle();
            _boot.TogglePause();
            Invoke("ReturnToMenu");
            Invoke("ResumeBattle");
            Assert.IsFalse(ReadBool("MenuVisible"));
            Assert.AreEqual(0f, _boot.Clock.GameSpeed);
            yield return null;
        }

        [UnityTest]
        public IEnumerator DeploymentCanReturnAndResumeWithoutStartingCombat()
        {
            Invoke("StartNewBattle");
            Invoke("ReturnToMenu");
            Assert.IsTrue(ReadBool("CanResumeBattle"));
            Invoke("ResumeBattle");
            Assert.IsFalse(ReadBool("MenuVisible"));
            Assert.IsTrue(_boot.Flow.IsDeploy());
            Assert.AreEqual(0f, _boot.Clock.GameSpeed);
            yield return null;
        }

        [UnityTest]
        public IEnumerator EndedBattleCannotResumeButPlayCreatesAFreshBattle()
        {
            Invoke("StartNewBattle");
            _boot.BeginBattle();
            var old = _boot.Sim;
            for (int i = 0; i < old.Soldiers.Count; i++)
                if (old.FormationSystem.Formations[old.Soldiers.FormationIds[i]].Team == 1)
                    old.Soldiers.Kill(i);
            _boot.Flow.Tick(GameClock.FIXED_DT);
            Assert.IsTrue(_boot.Flow.IsEnd());
            Invoke("ReturnToMenu");
            Assert.IsFalse(ReadBool("CanResumeBattle"));
            Invoke("ResumeBattle");
            Assert.IsTrue(ReadBool("MenuVisible"));
            Invoke("StartNewBattle");
            Assert.AreNotSame(old, _boot.Sim);
            Assert.IsTrue(_boot.Flow.IsDeploy());
            Assert.AreEqual(0, _boot.Clock.TickCount);
            // A fresh battle spawns both default armies in full; the exact size follows the
            // catalog, so it is computed rather than pinned to one roster revision.
            int expected = 0;
            foreach (string factionId in new[] { "rome", "carthage" })
            {
                var faction = ArmyPresets.GetFaction(factionId);
                foreach (var entry in faction.Presets[0].Composition)
                    expected += entry.Count * faction.FindUnit(entry.UnitName).UnitSize;
            }
            Assert.AreEqual(expected, _boot.Sim.Soldiers.Count);
            Assert.GreaterOrEqual(expected, 436, "the default armies shrank");
            yield return null;
        }

        [UnityTest]
        public IEnumerator StartupAttachesTheMainMenuView()
        {
            bool attached = false;
            foreach (var view in _boot.GetComponentsInChildren<MonoBehaviour>())
                if (view.GetType().Name == "MainMenuView") attached = true;
            Assert.IsTrue(attached, "the game must attach its real menu at startup");
            yield return null;
        }
    }
}
