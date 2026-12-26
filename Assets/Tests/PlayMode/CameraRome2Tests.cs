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
    // Rome II camera feel and the battle event feed: zoom-linked tilt, classic mode, tactical
    // view, focus glide, pan inertia, height offset, selection stepping, the new keybind
    // actions and breach/rout/general-death notifications. PlayMode because the camera and
    // the feed live in Presentation.
    public class CameraRome2Tests
    {
        private BattleBootstrap _boot;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            foreach (var old in Object.FindObjectsByType<BattleBootstrap>(FindObjectsSortMode.None))
                Object.Destroy(old.gameObject);
            yield return null;
            _boot = new GameObject("Camera Rome2 Test Battle").AddComponent<BattleBootstrap>();
            _boot.StartNewBattle();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_boot != null) Object.Destroy(_boot.gameObject);
            yield return null;
        }

        private int FirstLivingFriendly()
        {
            var forms = _boot.Sim.FormationSystem.Formations;
            for (int i = 0; i < forms.Count; i++)
                if (_boot.IsPlayerTeam(forms[i].Team) && _boot.Sim.AliveCount(i) > 0) return i;
            return -1;
        }

        // ---- pure camera math (no scene needed) ----

        [Test]
        public void PitchForDistanceTiltsFromCloseToFarMonotonically()
        {
            const float min = 8f, max = 480f, close = 30f, far = 78f;
            Assert.AreEqual(close, RtsCamera.PitchForDistance(min, min, max, close, far), 0.01f);
            Assert.AreEqual(far, RtsCamera.PitchForDistance(max, min, max, close, far), 0.01f);
            float prev = -1f;
            for (float d = min; d <= max * 1.001f; d *= 1.25f)
            {
                float pitch = RtsCamera.PitchForDistance(d, min, max, close, far);
                Assert.GreaterOrEqual(pitch, prev - 0.001f, "pitch must never decrease with distance");
                Assert.LessOrEqual(pitch, far + 0.001f);
                prev = pitch;
            }
            Assert.AreEqual(close, RtsCamera.PitchForDistance(0.5f, min, max, close, far), 0.01f);
            Assert.AreEqual(far, RtsCamera.PitchForDistance(99999f, min, max, close, far), 0.01f);
        }

        [Test]
        public void PanInertiaRampsUpAndGlidesOut()
        {
            var go = new GameObject("Pan inertia");
            try
            {
                var cam = go.AddComponent<RtsCamera>();
                var desired = new Vector3(30f, 0f, 0f);
                cam.PanStep(desired, 0.05f);
                Assert.Greater(cam.PanVelocity.x, 0f);
                Assert.Less(cam.PanVelocity.x, 30f, "velocity ramps up instead of snapping");
                for (int i = 0; i < 30; i++) cam.PanStep(desired, 0.05f);
                Assert.Greater(cam.PanVelocity.x, 28f, "velocity approaches the target speed");
                Vector3 before = cam.Focus;
                cam.PanStep(Vector3.zero, 0.05f);
                Assert.Greater(cam.PanVelocity.x, 0f, "release keeps gliding");
                Assert.Greater(cam.Focus.x, before.x, "the glide keeps moving the focus");
                for (int i = 0; i < 80; i++) cam.PanStep(Vector3.zero, 0.05f);
                Assert.AreEqual(0f, cam.PanVelocity.x, 0.001f, "the glide eventually stops");
            }
            finally
            {
                Object.Destroy(go);
            }
        }

        // ---- zoom-linked tilt ----

        [UnityTest]
        public IEnumerator StandardZoomTiltsTowardTheGroundAndBack()
        {
            var cam = _boot.Camera;
            cam.ClassicMode = false;
            cam.Distance = cam.MinDistance;
            cam.SyncPitchToZoom();
            float closePitch = cam.Pitch;
            Assert.Less(closePitch, 45f, "closest zoom drops toward a ground-level view");
            cam.Distance = 400f;
            cam.SyncPitchToZoom();
            Assert.Greater(cam.Pitch, closePitch + 20f, "far zoom tilts up toward the overview");
            yield return null;
        }

        [UnityTest]
        public IEnumerator ClassicModeKeepsThePitchManual()
        {
            var cam = _boot.Camera;
            cam.ClassicMode = true;
            cam.Pitch = 62f;
            cam.Distance = cam.MinDistance;
            cam.SyncPitchToZoom();
            Assert.AreEqual(62f, cam.Pitch, 0.001f, "classic mode must not retilt on zoom");
            cam.ClassicMode = false;
            yield return null;
        }

        [UnityTest]
        public IEnumerator TacticalViewLocksTopDownAndReleasesOnZoomIn()
        {
            var cam = _boot.Camera;
            cam.Distance = 120f;
            cam.Pitch = 55f;
            cam.ToggleTactical();
            Assert.IsTrue(cam.Tactical);
            Assert.GreaterOrEqual(cam.Distance, cam.TacticalDistance);
            Assert.AreEqual(cam.TacticalPitch, cam.Pitch, 0.001f);
            cam.Distance = cam.TacticalDistance * 0.5f;
            cam.NoteZoomStep();
            Assert.IsFalse(cam.Tactical, "zooming back in past the release fraction leaves the view");
            yield return null;
        }

        [UnityTest]
        public IEnumerator FocusOnGlidesInsteadOfSnapping()
        {
            var cam = _boot.Camera;
            Vector3 target = new Vector3(60f, 0f, -40f);
            Vector3 start = cam.Focus;
            cam.FocusOn(target);
            Assert.Greater(Vector3.Distance(target, cam.Focus), 1f, "focus must not teleport");
            cam.AdvanceFocusTween(cam.FocusTweenSeconds * 2f);
            Assert.AreEqual(target.x, cam.Focus.x, 0.01f);
            Assert.AreEqual(target.z, cam.Focus.z, 0.01f);
            Assert.Greater(Vector3.Distance(start, cam.Focus), 1f, "the camera actually moved");
            yield return null;
        }

        [Test]
        public void HeightOffsetRaisesTheCamera()
        {
            var go = new GameObject("Height offset");
            try
            {
                // No bootstrap parent => no terrain clamp: pure orbit math, exact expectation.
                var cam = go.AddComponent<RtsCamera>();
                cam.Smoothing = 0f; // instant smoothing so the test is frame-rate independent
                var apply = typeof(RtsCamera).GetMethod("ApplyTransform", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.IsNotNull(apply);
                cam.ResetView(); // Distance 40, Pitch 55, HeightOffset 0
                Vector3 posLow = cam.transform.position;
                cam.AdjustHeight(25f);
                apply.Invoke(cam, null);
                Assert.AreEqual(posLow.y + 25f, cam.transform.position.y, 0.01f);
            }
            finally
            {
                Object.Destroy(go);
            }
        }

        [UnityTest]
        public IEnumerator TacticalViewRestoresDistanceAndPitchInClassicMode()
        {
            var cam = _boot.Camera;
            cam.ClassicMode = true;
            cam.Distance = 85f;
            cam.Pitch = 48f;
            cam.ToggleTactical();
            Assert.IsTrue(cam.Tactical);
            Assert.AreEqual(cam.TacticalPitch, cam.Pitch, 0.001f);
            cam.ToggleTactical();
            Assert.IsFalse(cam.Tactical);
            Assert.AreEqual(85f, cam.Distance, 0.01f, "toggling tactical off restores prior distance");
            Assert.AreEqual(48f, cam.Pitch, 0.01f, "classic mode must not stay stuck at 86 deg");
            cam.ClassicMode = false;
            yield return null;
        }

        [UnityTest]
        public IEnumerator FreeCameraUnlocksLowZoomPitchAndHeight()
        {
            var cam = _boot.Camera;
            GameSettings.CameraStyleSetting = GameSettings.CameraStyle.Free;
            GameSettings.Apply(_boot);
            Assert.IsTrue(cam.FreeCameraMode);
            cam.AdjustPitch(-200f);
            Assert.AreEqual(RtsCamera.FreeMinPitchAngle, cam.Pitch, 0.01f, "free cam allows looking up past horizon");
            cam.AdjustHeight(-10f);
            Assert.Less(cam.HeightOffset, 0f, "free cam allows lowering below orbit pivot");
            cam.ToggleFreeCamera();
            Assert.IsFalse(cam.FreeCameraMode);
            Assert.GreaterOrEqual(cam.Pitch, RtsCamera.MinPitchAngle, "leaving free cam re-clamps pitch");
            GameSettings.CameraStyleSetting = GameSettings.CameraStyle.Standard;
            GameSettings.Apply(_boot);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SelectPreviousFromEmptyLandsOnLastFriendly()
        {
            var own = new List<int>();
            var forms = _boot.Sim.FormationSystem.Formations;
            for (int i = 0; i < forms.Count; i++)
                if (_boot.IsPlayerTeam(forms[i].Team) && _boot.Sim.AliveCount(i) > 0) own.Add(i);
            Assert.Greater(own.Count, 1);
            _boot.SelectFormation(-1);
            Assert.IsTrue(_boot.SelectNextFriendly(-1));
            Assert.AreEqual(own[own.Count - 1], _boot.SelectedFormations[0],
                "stepping backwards from empty selection lands on the last friendly");
            yield return null;
        }

        // ---- selection stepping and camera jumps ----

        [UnityTest]
        public IEnumerator SelectNextFriendlyStepsAndWraps()
        {
            var own = new List<int>();
            var forms = _boot.Sim.FormationSystem.Formations;
            for (int i = 0; i < forms.Count; i++)
                if (_boot.IsPlayerTeam(forms[i].Team) && _boot.Sim.AliveCount(i) > 0) own.Add(i);
            Assert.Greater(own.Count, 1, "the default battle fields several friendly formations");

            _boot.SelectFormation(-1);
            Assert.IsTrue(_boot.SelectNextFriendly(1));
            Assert.AreEqual(1, _boot.SelectedFormations.Count);
            int first = _boot.SelectedFormations[0];
            Assert.AreEqual(own[0], first, "stepping from empty selection lands on the first friendly");

            _boot.SelectNextFriendly(1);
            int second = _boot.SelectedFormations[0];
            Assert.AreNotEqual(first, second);

            // The step cycles the living friendly roster, so a full cycle of friendlies
            // returns to the same formation and one step back lands on the previous one.
            for (int i = 0; i < own.Count; i++) _boot.SelectNextFriendly(1);
            Assert.AreEqual(second, _boot.SelectedFormations[0], "selection wraps around the friendly roster");
            _boot.SelectNextFriendly(-1);
            Assert.AreEqual(first, _boot.SelectedFormations[0], "stepping back reaches the previous friendly");
            yield return null;
        }

        [UnityTest]
        public IEnumerator FocusHelpersAimTheCamera()
        {
            var cam = _boot.Camera;
            Assert.IsTrue(_boot.FocusGeneral(), "the default battle fields a general");
            cam.AdvanceFocusTween(cam.FocusTweenSeconds * 2f);
            int gfid = _boot.Sim.Morale.GeneralFormation(_boot.PlayerTeam);
            Assert.GreaterOrEqual(gfid, 0);
            Vector3 gc = _boot.Sim.FormationCenter(gfid);
            Assert.AreEqual(Mathf.Clamp(gc.x, -cam.HalfExtent, cam.HalfExtent), cam.Focus.x, 0.5f);
            Assert.AreEqual(Mathf.Clamp(gc.z, -cam.HalfExtent, cam.HalfExtent), cam.Focus.z, 0.5f);

            var forms = _boot.Sim.FormationSystem.Formations;
            var own = new List<int>();
            for (int i = 0; i < forms.Count; i++)
                if (_boot.IsPlayerTeam(forms[i].Team) && _boot.Sim.AliveCount(i) > 0) own.Add(i);
            Assert.GreaterOrEqual(own.Count, 2);
            _boot.SelectFormations(new[] { own[0], own[1] }, false);
            Assert.IsTrue(_boot.FocusSelection());
            cam.AdvanceFocusTween(cam.FocusTweenSeconds * 2f);
            Vector3 expected = (_boot.Sim.FormationCenter(own[0]) + _boot.Sim.FormationCenter(own[1])) * 0.5f;
            Assert.AreEqual(Mathf.Clamp(expected.x, -cam.HalfExtent, cam.HalfExtent), cam.Focus.x, 0.5f);
            Assert.AreEqual(Mathf.Clamp(expected.z, -cam.HalfExtent, cam.HalfExtent), cam.Focus.z, 0.5f);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AboutFaceTurnsSelectedFormations180()
        {
            int fid = FirstLivingFriendly();
            Assert.GreaterOrEqual(fid, 0);
            _boot.SelectFormation(fid);
            float yaw0 = _boot.Sim.FormationSystem.Formations[fid].Yaw;
            Assert.IsTrue(_boot.RotateSelection(Mathf.PI, false));
            // Simulation yaw is radians; compare the turn in degrees.
            float deltaDeg = Mathf.DeltaAngle(yaw0 * Mathf.Rad2Deg,
                _boot.Sim.FormationSystem.Formations[fid].Yaw * Mathf.Rad2Deg);
            Assert.AreEqual(180f, deltaDeg, 0.01f);
            yield return null;
        }

        // ---- battle event feed ----

        [UnityTest]
        public IEnumerator FeedReportsNewBreachOnce()
        {
            // City Siege is what fields the gates; StartConfiguredBattle's last argument is
            // the weather, not the siege side. Configured battles require the menu open.
            _boot.ReturnToMenu();
            var rules = new BattleRules
            {
                Mode = BattleMode.CitySiege,
                SiegeAttackerTeam = 0,
                SiegeRams = 2,
                Difficulty = BattleDifficulty.Standard,
            };
            Assert.IsTrue(_boot.StartCustomBattle("rome", "", "carthage", "", "hillfort", -1, rules, null, null));
            yield return null;
            var feed = _boot.GetComponent<BattleEventFeed>();
            Assert.IsNotNull(feed, "the bootstrap attaches the battle event feed");
            var sim = _boot.Sim;
            var structures = sim.Services.Structures;
            Assert.IsNotNull(structures, "a city map fields structures");
            int gate = -1;
            for (int i = 0; i < structures.Count; i++)
                if (structures.IsGate(i)) { gate = i; break; }
            Assert.GreaterOrEqual(gate, 0, "hillfort fields gates");

            sim.Siege.BreachEvents.Add(gate);
            feed.Tick(sim);
            Assert.AreEqual(1, feed.Events.Count);
            Assert.AreEqual("The gate has been breached!", feed.Events[0].TextKey);
            Vector2 gp = structures.GatePosition(gate);
            Assert.AreEqual(gp.x, feed.Events[0].Position.x, 0.01f);
            Assert.AreEqual(gp.y, feed.Events[0].Position.z, 0.01f);

            sim.Siege.BreachEvents.Add(gate); // the siege system may re-list; dedupe must hold
            feed.Tick(sim);
            Assert.AreEqual(1, feed.Events.Count, "a repeat breach event stays deduplicated");
            yield return null;
        }

        [UnityTest]
        public IEnumerator FeedReportsPlayerRoutOnceAndIgnoresEnemies()
        {
            var sim = _boot.Sim;
            var feed = _boot.GetComponent<BattleEventFeed>();
            var morale = sim.Morale;
            var forms = sim.FormationSystem.Formations;
            int fid = FirstLivingFriendly();
            Assert.GreaterOrEqual(fid, 0);
            Assert.Less(fid, morale.routed.Length);

            feed.Tick(sim); // prime the previous-state snapshot
            morale.routed[fid] = true;
            feed.Tick(sim);
            int hits = 0;
            foreach (var e in feed.Events) if (e.TextKey == "A formation has routed!") hits++;
            Assert.AreEqual(1, hits, "the player rout notifies exactly once");

            int enemy = -1;
            for (int i = 0; i < forms.Count; i++)
                if (!_boot.IsPlayerTeam(forms[i].Team) && sim.AliveCount(i) > 0 && i < morale.routed.Length)
                { enemy = i; break; }
            if (enemy >= 0)
            {
                morale.routed[enemy] = true;
                feed.Tick(sim);
                hits = 0;
                foreach (var e in feed.Events) if (e.TextKey == "A formation has routed!") hits++;
                Assert.AreEqual(1, hits, "enemy routs stay silent");
            }
            morale.routed[fid] = false;
            feed.Tick(sim);
            yield return null;
        }

        [UnityTest]
        public IEnumerator FeedReportsGeneralDeath()
        {
            var sim = _boot.Sim;
            var feed = _boot.GetComponent<BattleEventFeed>();
            var morale = sim.Morale;
            feed.Tick(sim); // prime: record the general as alive

            int general = -1;
            for (int g = 0; g < morale.generalIds.Length; g++)
            {
                int id = morale.generalIds[g];
                if (id < 0 || id >= sim.Soldiers.Count) continue;
                if (sim.Soldiers.States[id] == (int)SoldierState.Dead) continue;
                int fid = sim.Soldiers.FormationIds[id];
                if (fid >= 0 && fid < sim.FormationSystem.Formations.Count
                    && _boot.IsPlayerTeam(sim.FormationSystem.Formations[fid].Team))
                { general = id; break; }
            }
            Assert.GreaterOrEqual(general, 0, "the default battle fields a player general");

            sim.Soldiers.Kill(general);
            feed.Tick(sim);
            int hits = 0;
            foreach (var e in feed.Events) if (e.TextKey == "Your general has fallen!") hits++;
            Assert.AreEqual(1, hits, "the general's death notifies exactly once");
            yield return null;
        }

        // ---- settings and keybind table ----

        [UnityTest]
        public IEnumerator Rome2KeybindsDefaultSensibly()
        {
            GameSettings.EnsureLoaded();
            Assert.IsNotEmpty(GameSettings.ActionLabel(GameSettings.GameAction.SelectNext));
            Assert.IsNotEmpty(GameSettings.ActionLabel(GameSettings.GameAction.ToggleTacticalMap));
            Assert.DoesNotThrow(() => GameSettings.KeyFor(GameSettings.GameAction.IntelligentZoom));
            Assert.DoesNotThrow(() => GameSettings.KeyLabel(GameSettings.GameAction.AboutFace));
            // Pin defaults only while the player has not rebound them (PlayerPrefs persist
            // between editor test runs).
            if (string.IsNullOrEmpty(PlayerPrefs.GetString("aw.key.SelectNext")))
                Assert.AreEqual(KeyCode.Period, GameSettings.KeyFor(GameSettings.GameAction.SelectNext));
            if (string.IsNullOrEmpty(PlayerPrefs.GetString("aw.key.PanToGeneral")))
                Assert.AreEqual(KeyCode.Home, GameSettings.KeyFor(GameSettings.GameAction.PanToGeneral));
            if (string.IsNullOrEmpty(PlayerPrefs.GetString("aw.key.ToggleTacticalMap")))
                Assert.AreEqual(KeyCode.None, GameSettings.KeyFor(GameSettings.GameAction.ToggleTacticalMap));
            yield return null;
        }

        [UnityTest]
        public IEnumerator CameraStyleAppliesClassicModeToTheCamera()
        {
            GameSettings.EnsureLoaded();
            GameSettings.CameraStyleSetting = GameSettings.CameraStyle.Classic;
            GameSettings.Apply(_boot);
            Assert.IsTrue(_boot.Camera.ClassicMode);
            GameSettings.CameraStyleSetting = GameSettings.CameraStyle.Standard;
            GameSettings.Apply(_boot);
            Assert.IsFalse(_boot.Camera.ClassicMode);
            yield return null;
        }
    }
}