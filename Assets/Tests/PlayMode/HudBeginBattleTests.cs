using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using AncientWarfare.Presentation;
using AncientWarfare.Sim;

namespace AncientWarfare.Tests
{
    // U5 HUD acceptance coverage: BEGIN BATTLE is anchored top-center during deployment and
    // clicking it starts the simulation clock running (not paused). The PlayMode test assembly
    // intentionally does not reference AncientWarfare.UI, so the HUD types are resolved by name
    // and their pure geometry functions invoked by reflection (same approach as
    // TacticalGuiLayoutTests); behaviour is asserted through the flow/bootstrap API only.
    public class HudBeginBattleTests
    {
        private static readonly Vector2[] TargetSizes =
        {
            new Vector2(1024f, 768f), new Vector2(1280f, 720f), new Vector2(1920f, 1080f)
        };

        // ---- reflection plumbing (mirrors TacticalGuiLayoutTests) -----------------------

        private static Type UiType(string name)
        {
            Type type = Type.GetType(name + ", AncientWarfare.UI", false);
            if (type != null) return type;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                type = assembly.GetType(name, false);
                if (type != null) return type;
            }
            try
            {
                type = Assembly.Load("AncientWarfare.UI").GetType(name, false);
                if (type != null) return type;
            }
            catch (Exception)
            {
                // fall through to the explicit failure below
            }
            Assert.Fail("UI type not found: " + name + " (AncientWarfare.UI not loaded)");
            return null;
        }

        private static MethodInfo Method(Type type, string name, bool isStatic)
        {
            var flags = (isStatic ? BindingFlags.Static : BindingFlags.Instance)
                        | BindingFlags.Public | BindingFlags.NonPublic;
            var method = type.GetMethod(name, flags);
            Assert.IsNotNull(method, "Missing method " + type.Name + "." + name);
            return method;
        }

        private static Rect RectOf(Type type, string name, params object[] args)
            => (Rect)Method(type, name, true).Invoke(null, args);

        private static object StaticOf(Type type, string name, params object[] args)
            => Method(type, name, true).Invoke(null, args);

        private static float BarHeight()
            => (float)UiType("AncientWarfare.UI.BattleHudView").GetField("BarH").GetValue(null);

        // Rect.Overlaps treats edge contact as no overlap; be explicit and epsilon-tolerant.
        private static bool Disjoint(Rect a, Rect b)
            => a.xMax <= b.x + 0.01f || b.xMax <= a.x + 0.01f
               || a.yMax <= b.y + 0.01f || b.yMax <= a.y + 0.01f;

        private static void AssertInside(Rect inner, Rect outer, string what)
        {
            Assert.GreaterOrEqual(inner.x, outer.x - 0.01f, what + " left edge");
            Assert.GreaterOrEqual(inner.y, outer.y - 0.01f, what + " top edge");
            Assert.LessOrEqual(inner.xMax, outer.xMax + 0.01f, what + " right edge");
            Assert.LessOrEqual(inner.yMax, outer.yMax + 0.01f, what + " bottom edge");
        }

        private static MonoBehaviour FindHud(BattleBootstrap boot)
        {
            foreach (var view in boot.GetComponentsInChildren<MonoBehaviour>(true))
                if (view.GetType().Name == "BattleHudView") return view;
            return null;
        }

        private static void ClickBeginBattle(BattleBootstrap boot)
        {
            var hud = FindHud(boot);
            Assert.IsNotNull(hud, "BattleHudView must be attached to the battle root");
            // The real click handler for the deployment BEGIN BATTLE button (index 0).
            Method(hud.GetType(), "Activate", false).Invoke(hud, new object[] { 0, true, false });
        }

        // ---- geometry: top-center BEGIN BATTLE -------------------------------------------

        [Test]
        public void BeginBattleButtonIsAnchoredTopCenterAndClearOfInfoBlockDockAndBar()
        {
            var hud = UiType("AncientWarfare.UI.BattleHudView");
            var dock = UiType("AncientWarfare.UI.TacticalDockLayout");
            float bar = BarHeight();

            foreach (var size in TargetSizes)
            {
                int w = (int)size.x, h = (int)size.y;
                string at = w + "x" + h;

                Rect begin = RectOf(hud, "HudBeginBattleRect", w);
                Assert.AreEqual(begin, RectOf(hud, "HudButtonRect", 0, w, true, false),
                    "BEGIN BATTLE is deploy button 0 " + at);
                AssertInside(begin, new Rect(0f, 0f, w, bar), "begin button stays in the top bar " + at);
                Assert.AreEqual(w * 0.5f, begin.center.x, 0.01f,
                    "begin button is horizontally centered (top-center) " + at);
                Assert.GreaterOrEqual(begin.height, 28f, "begin target height " + at);

                // No overlap with the top-left info block, the FPS slot, the other deploy
                // buttons, or the bottom command dock.
                Assert.IsTrue(Disjoint(begin, RectOf(hud, "HudLeftBlockRect", w)),
                    "begin clears the info block " + at);
                Assert.IsTrue(Disjoint(begin, RectOf(hud, "HudFpsRect", w)),
                    "begin clears the FPS slot " + at);
                int count = (int)StaticOf(hud, "HudButtonCount", true, false);
                Assert.GreaterOrEqual(count, 5, "every deploy control is still present " + at);
                for (int i = 1; i < count; i++)
                    Assert.IsTrue(Disjoint(begin, RectOf(hud, "HudButtonRect", i, w, true, false)),
                        "begin clears deploy button " + i + " " + at);
                foreach (int cards in new[] { 1, 8, 12, 30 })
                {
                    Rect panel = RectOf(dock, "Compute", w, h, cards, bar);
                    Assert.IsTrue(Disjoint(begin, panel),
                        "begin clears the command dock (" + cards + " cards) " + at);
                }

                // The deployment instruction line stays on screen, below the bar, readable and
                // not covering the begin button.
                Rect hint = RectOf(hud, "HudDeployHintRect", w);
                AssertInside(hint, new Rect(0f, 0f, w, h), "deploy hint " + at);
                Assert.GreaterOrEqual(hint.y, bar - 0.01f, "deploy hint sits below the top bar " + at);
                Assert.IsTrue(Disjoint(hint, begin), "deploy hint does not cover BEGIN BATTLE " + at);
                Assert.IsTrue(Disjoint(hint, RectOf(hud, "HudLeftBlockRect", w)),
                    "deploy hint clears the info block " + at);

                // Battle phase keeps its in-bar Pause/Slower/Faster cluster unchanged.
                int battleCount = (int)StaticOf(hud, "HudButtonCount", false, true);
                Assert.GreaterOrEqual(battleCount, 5, "battle controls present " + at);
                for (int i = 0; i < battleCount; i++)
                    AssertInside(RectOf(hud, "HudButtonRect", i, w, false, true),
                        new Rect(0f, 0f, w, bar), "battle button " + i + " " + at);
            }
        }

        // ---- behaviour: BEGIN BATTLE starts the clock running ----------------------------

        [Test]
        public void FlowBeginBattleLeavesTheClockRunning()
        {
            var sim = new BattleSimulation();
            sim.SetupDefault();
            var clock = new GameClock();
            var flow = new BattleFlow();
            flow.Setup(sim, clock);
            flow.Start();
            Assert.IsTrue(flow.IsDeploy());
            Assert.AreEqual(0f, clock.GameSpeed, "deployment clock is frozen");

            flow.BeginBattle();

            Assert.IsTrue(flow.IsBattle());
            Assert.Greater(clock.GameSpeed, 0f, "BeginBattle starts the clock running");
            Assert.IsFalse(clock.IsPaused());
        }

        [UnityTest]
        public IEnumerator ClickingBeginBattleStartsTheClockRunningAtTheUserSpeed()
        {
            foreach (var old in UnityEngine.Object.FindObjectsByType<BattleBootstrap>(FindObjectsSortMode.None))
                UnityEngine.Object.Destroy(old.gameObject);
            yield return null;
            var boot = new GameObject("U5 Hud Battle").AddComponent<BattleBootstrap>();
            yield return null;

            GameSettings.EnsureLoaded(); // freeze the loaded flag so the values below stick
            GameSettings.StartPaused = false;
            GameSettings.GameSpeed = 2f; // the user's normal battle speed

            boot.StartNewBattle();
            Assert.IsTrue(boot.Flow.IsDeploy());
            Assert.AreEqual(0f, boot.Clock.GameSpeed, "deployment itself stays frozen");
            int frozen = boot.Clock.TickCount;
            yield return new WaitForSecondsRealtime(0.15f);
            Assert.AreEqual(frozen, boot.Clock.TickCount, "deployment clock must not advance");

            ClickBeginBattle(boot); // the HUD's BEGIN BATTLE click path

            Assert.IsTrue(boot.Flow.IsBattle(), "clicking BEGIN BATTLE advances deployment to battle");
            Assert.Greater(boot.Clock.GameSpeed, 0f, "clock runs after BEGIN BATTLE (not paused/zero)");
            Assert.AreEqual(2f, boot.Clock.GameSpeed, 0.0001f, "clock runs at the user's configured speed");
            yield return new WaitForSecondsRealtime(0.25f);
            Assert.Greater(boot.Clock.TickCount, frozen, "ticks advance after BEGIN BATTLE");

            // Pause (the button / Space path) still works afterwards.
            boot.TogglePause();
            Assert.AreEqual(0f, boot.Clock.GameSpeed, "pause still works after begin");
            int paused = boot.Clock.TickCount;
            yield return new WaitForSecondsRealtime(0.15f);
            Assert.AreEqual(paused, boot.Clock.TickCount, "a paused battle does not tick");
            boot.TogglePause();
            Assert.Greater(boot.Clock.GameSpeed, 0f, "resume still works after begin");

            GameSettings.GameSpeed = GameSettings.DefaultSpeed;
            UnityEngine.Object.Destroy(boot.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator BeginBattleRunsEvenWhenTheStartPausedPreferenceIsSet()
        {
            foreach (var old in UnityEngine.Object.FindObjectsByType<BattleBootstrap>(FindObjectsSortMode.None))
                UnityEngine.Object.Destroy(old.gameObject);
            yield return null;
            var boot = new GameObject("U5 Hud Battle Paused Pref").AddComponent<BattleBootstrap>();
            yield return null;

            GameSettings.EnsureLoaded();
            GameSettings.StartPaused = true; // persisted "start battle paused" preference
            GameSettings.GameSpeed = GameSettings.DefaultSpeed;

            boot.StartNewBattle();
            Assert.IsTrue(boot.Flow.IsDeploy());
            Assert.AreEqual(0f, boot.Clock.GameSpeed);

            ClickBeginBattle(boot);

            Assert.IsTrue(boot.Flow.IsBattle());
            Assert.Greater(boot.Clock.GameSpeed, 0f,
                "clicking BEGIN BATTLE starts the battle RUNNING, not paused");
            yield return new WaitForSecondsRealtime(0.25f);
            Assert.Greater(boot.Clock.TickCount, 0, "ticks advance after BEGIN BATTLE");

            GameSettings.StartPaused = false; // restore the default for other tests
            UnityEngine.Object.Destroy(boot.gameObject);
            yield return null;
        }
    }
}
