using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using AncientWarfare.Presentation;

namespace AncientWarfare.Tests
{
    // Regression coverage for the Escape/pause/modal boundary:
    // - modal ownership is registered synchronously (no one-frame camera/hotkey leak),
    // - a panel closing on top of another one must not release the gate owned below it,
    // - Escape is resolved once per frame by the bootstrap, topmodal-first,
    // - the pause menu remembers the exact speed (including an already-paused 0),
    // - a new battle/restart drops every modal registration and the views' stale state,
    // - the pause panel's five buttons always fit inside the panel at 1280x720 / 1024x768.
    // The PlayMode test assembly intentionally does not reference AncientWarfare.UI, so the
    // UI views are found and driven by name/reflection like the existing menu tests.
    public class ModalInputRegressionTests
    {
        private BattleBootstrap _boot;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            foreach (var old in Object.FindObjectsByType<BattleBootstrap>(FindObjectsSortMode.None))
                Object.Destroy(old.gameObject);
            yield return null;
            _boot = new GameObject("Modal Input Test Battle").AddComponent<BattleBootstrap>();
            _boot.StartNewBattle();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_boot != null) Object.Destroy(_boot.gameObject);
            yield return null;
        }

        private MonoBehaviour View(string typeName)
        {
            foreach (var view in _boot.GetComponentsInChildren<MonoBehaviour>(true))
                if (view != null && view.GetType().Name == typeName) return view;
            Assert.Fail("Missing UI view: " + typeName);
            return null;
        }

        private static object Call(MonoBehaviour view, string method)
        {
            var info = view.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert.IsNotNull(info, "Missing method " + view.GetType().Name + "." + method);
            return info.Invoke(view, null);
        }

        private static bool IsOpen(MonoBehaviour view)
            => (bool)view.GetType().GetProperty("IsOpen", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .GetValue(view);

        [UnityTest]
        public IEnumerator PauseRegistrationBlocksImmediatelyAndNestedSettingsKeepsItBlocked()
        {
            var pause = View("PauseMenuView");
            var settings = View("SettingsView");
            Assert.IsFalse(_boot.UiModalOpen, "battle starts with no modal");

            Call(pause, "Open");
            Assert.IsTrue(_boot.UiModalOpen, "pause must gate camera/mouse/hotkeys synchronously");
            Assert.AreEqual(1, _boot.ModalDepth);
            Assert.AreSame(pause, _boot.TopModal);
            if (_boot.BlocksWorldInput != null)
                Assert.IsTrue(_boot.BlocksWorldInput(new Vector2(10f, 10f)), "pause blocks world clicks immediately");

            Call(settings, "Open");
            Assert.AreEqual(2, _boot.ModalDepth);
            Assert.AreSame(settings, _boot.TopModal);

            Call(settings, "Close");
            Assert.IsTrue(_boot.UiModalOpen, "closing settings must not release the pause gate underneath");
            Assert.AreEqual(1, _boot.ModalDepth);
            Assert.AreSame(pause, _boot.TopModal);

            Call(pause, "Close");
            Assert.IsFalse(_boot.UiModalOpen);
            Assert.AreEqual(0, _boot.ModalDepth);
            yield return null;
        }

        [UnityTest]
        public IEnumerator EscapeClosesOnlyTheTopmostModal()
        {
            var pause = View("PauseMenuView");
            var settings = View("SettingsView");

            Call(pause, "Open");
            Call(settings, "Open");
            Assert.IsTrue((bool)_boot.GetType().GetMethod("TryResolveEscape").Invoke(_boot, null));
            Assert.IsFalse(IsOpen(settings), "Escape closes settings first");
            Assert.IsTrue(IsOpen(pause), "the pause menu underneath stays open");
            Assert.IsTrue(_boot.UiModalOpen);

            yield return null; // new frame => a new Escape can be resolved
            Assert.IsTrue((bool)_boot.GetType().GetMethod("TryResolveEscape").Invoke(_boot, null));
            Assert.IsFalse(IsOpen(pause), "the next Escape closes the pause menu");
            Assert.IsFalse(_boot.UiModalOpen);
            yield return null;
        }

        [UnityTest]
        public IEnumerator EscapeCancelsGestureBeforeOpeningPause()
        {
            var pause = View("PauseMenuView");
            var input = _boot.GetComponent<SimpleBattleInput>();
            Assert.IsNotNull(input);
            var flags = typeof(SimpleBattleInput).GetField("_lmbDown", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(flags);
            flags.SetValue(input, true);
            _boot.FormationGestureActive = true;

            Assert.IsTrue((bool)_boot.GetType().GetMethod("TryResolveEscape").Invoke(_boot, null));
            Assert.IsFalse(IsOpen(pause), "an active gesture consumes Escape before the menu opens");
            Assert.IsFalse(_boot.FormationGestureActive);

            yield return null;
            _boot.FormationGestureActive = false;
            Assert.IsTrue((bool)_boot.GetType().GetMethod("TryResolveEscape").Invoke(_boot, null));
            Assert.IsTrue(IsOpen(pause), "with no gesture Escape toggles the pause menu immediately");
            yield return null;
        }

        [UnityTest]
        public IEnumerator PauseRemembersExactPreMenuSpeedIncludingZero()
        {
            var pause = View("PauseMenuView");
            _boot.BeginBattle();
            _boot.Clock.GameSpeed = 2f;
            Call(pause, "Open");
            Assert.AreEqual(0f, _boot.Clock.GameSpeed, "opening pause freezes the clock");
            Call(pause, "Close");
            Assert.AreEqual(2f, _boot.Clock.GameSpeed, "resume restores the exact pre-menu speed");

            _boot.Clock.GameSpeed = 0f; // already paused when the menu opens
            Call(pause, "Open");
            Assert.AreEqual(0f, _boot.Clock.GameSpeed);
            Call(pause, "Close");
            Assert.AreEqual(0f, _boot.Clock.GameSpeed, "an already-paused battle stays paused");
            yield return null;
        }

        [UnityTest]
        public IEnumerator NewBattleClearsModalRegistrationsAndStaleViewState()
        {
            var pause = View("PauseMenuView");
            var settings = View("SettingsView");
            _boot.BeginBattle();
            Call(pause, "Open");
            Call(settings, "Open");
            Assert.AreEqual(2, _boot.ModalDepth);

            _boot.StartNewBattle();
            Assert.AreEqual(0, _boot.ModalDepth, "a new battle drops every modal registration");
            Assert.IsFalse(_boot.UiModalOpen);

            yield return null;
            Assert.IsFalse(IsOpen(pause), "the pause view reconciles with the cleared registry");
            Assert.IsFalse(IsOpen(settings), "the settings view reconciles with the cleared registry");
            Assert.IsFalse(_boot.UiModalOpen);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RestartClearsModalsAndDoesNotRestoreTheOldSpeed()
        {
            var pause = View("PauseMenuView");
            _boot.BeginBattle();
            _boot.Clock.GameSpeed = 2f;
            Call(pause, "Open");
            _boot.Restart();
            Assert.AreEqual(0, _boot.ModalDepth);
            Assert.IsFalse(_boot.UiModalOpen);
            yield return null;
            Assert.IsFalse(IsOpen(pause));
            Assert.AreEqual(0f, _boot.Clock.GameSpeed,
                "a restarted battle is back in frozen deployment, not the old pre-pause speed");
            yield return null;
        }

        [UnityTest]
        public IEnumerator PauseButtonRegionsFitInsideThePanelAtBothTargetResolutions()
        {
            var pause = View("PauseMenuView");
            var type = pause.GetType();
            var panelMethod = type.GetMethod("PanelRect", BindingFlags.Public | BindingFlags.Static);
            var buttonMethod = type.GetMethod("ButtonRect", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(panelMethod, "pause layout must expose PanelRect for geometry checks");
            Assert.IsNotNull(buttonMethod, "pause layout must expose ButtonRect for geometry checks");
            int count = (int)type.GetField("ButtonCount", BindingFlags.Public | BindingFlags.Static).GetValue(null);
            Assert.AreEqual(5, count, "Resume, Restart, Settings, Main Menu and Quit must all be reachable");

            foreach (var size in new[] { new Vector2(1280f, 720f), new Vector2(1024f, 768f) })
            {
                var panel = (Rect)panelMethod.Invoke(null, new object[] { size.x, size.y });
                Assert.GreaterOrEqual(panel.x, 0f);
                Assert.GreaterOrEqual(panel.y, 0f);
                Assert.LessOrEqual(panel.xMax, size.x);
                Assert.LessOrEqual(panel.yMax, size.y);

                Rect previous = new Rect();
                for (int i = 0; i < count; i++)
                {
                    var button = (Rect)buttonMethod.Invoke(null, new object[] { i, size.x, size.y });
                    Assert.GreaterOrEqual(button.x, panel.x, "button " + i + " left at " + size);
                    Assert.GreaterOrEqual(button.y, panel.y, "button " + i + " top at " + size);
                    Assert.LessOrEqual(button.xMax, panel.xMax, "button " + i + " right at " + size);
                    Assert.LessOrEqual(button.yMax, panel.yMax, "button " + i + " bottom at " + size);
                    if (i > 0) Assert.GreaterOrEqual(button.y, previous.yMax, "buttons must not overlap");
                    previous = button;
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator BannerDoesNotProcessOrDrawWhileAModalIsOpen()
        {
            var banner = View("FormationBannerView");
            var type = typeof(FormationBannerView);
            var snapField = type.GetField("_snaps", BindingFlags.Instance | BindingFlags.NonPublic);
            var snapFrameField = type.GetField("_snapFrame", BindingFlags.Instance | BindingFlags.NonPublic);
            var onGui = type.GetMethod("OnGUI", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(snapField, "banner must expose its snapshot list for testing");
            Assert.IsNotNull(snapFrameField, "banner must expose its snapshot frame for testing");
            Assert.IsNotNull(onGui, "banner must expose OnGUI for testing");

            _boot.BeginBattle();

            // Control: living formations must exist for the snapshot rebuild to find any,
            // otherwise the gate assertion below would be vacuous.
            int living = 0;
            var forms = _boot.Sim.FormationSystem.Formations;
            for (int fid = 0; fid < forms.Count; fid++)
            {
                var bounds = _boot.Sim.FormationLiveBounds(fid);
                if (_boot.Sim.AliveCount(fid) > 0 && bounds.Alive > 0) living++;
            }
            Assert.Greater(living, 0, "precondition: battle must have at least one living formation");

            // Open pause + nested settings: a real modal that must gate the banner.
            var pause = View("PauseMenuView");
            var settings = View("SettingsView");
            Call(pause, "Open");
            Call(settings, "Open");
            Assert.IsTrue(_boot.UiModalOpen, "pause + nested settings must register modals");

            // Wipe the banner's per-frame snapshot. Running the real OnGUI path now must
            // return early (UiModalOpen gate) before it rebuilds or draws; without the gate,
            // that same run repopulates the list and the assertion below fails.
            ((System.Collections.IList)snapField.GetValue(banner)).Clear();
            snapFrameField.SetValue(banner, -1);
            onGui.Invoke(banner, null);

            var snaps = (System.Collections.IList)snapField.GetValue(banner);
            Assert.AreEqual(0, snaps.Count, "banner must not process/draw world labels while a modal is open");

            Call(settings, "Close");
            Call(pause, "Close");
            yield return null;
        }

    }
}