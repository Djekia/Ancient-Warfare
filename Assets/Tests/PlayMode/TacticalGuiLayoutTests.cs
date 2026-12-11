using System;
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
    // Layout and ownership coverage for the redesigned tactical GUI. The PlayMode test assembly
    // intentionally does not reference AncientWarfare.UI, so the view types are resolved by name
    // and their pure geometry functions are invoked by reflection (same approach as the existing
    // menu/pause tests). Nothing here inspects source text: every assertion is either a computed
    // rectangle or an observable selection/control-group result.
    public class TacticalGuiLayoutTests
    {
        private static readonly Vector2[] TargetSizes =
        {
            new Vector2(1024f, 768f), new Vector2(1280f, 720f), new Vector2(1920f, 1080f)
        };

        private BattleBootstrap _boot;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            foreach (var old in UnityEngine.Object.FindObjectsByType<BattleBootstrap>(FindObjectsSortMode.None))
                UnityEngine.Object.Destroy(old.gameObject);
            yield return null;
            _boot = new GameObject("Tactical GUI Test Battle").AddComponent<BattleBootstrap>();
            _boot.StartNewBattle();
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (_boot != null) UnityEngine.Object.Destroy(_boot.gameObject);
            yield return null;
        }

        // ---- reflection plumbing ---------------------------------------------------------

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

        private static object Call(object target, string name, params object[] args)
            => Method(target.GetType(), name, false).Invoke(target, args);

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

        private List<int> OwnIds()
        {
            var ids = new List<int>();
            foreach (var f in _boot.Sim.FormationSystem.Formations)
                if (f.Team == 0 && _boot.Sim.AliveCount(f.Id) > 0) ids.Add(f.Id);
            return ids;
        }

        private int LivingOwnCount()
        {
            int count = 0;
            foreach (var f in _boot.Sim.FormationSystem.Formations)
                if (f.Team == 0 && _boot.Sim.AliveCount(f.Id) > 0) count++;
            return count;
        }

        // ---- geometry: dock vs cards / detail / minimap / top bar -------------------------

        [Test]
        public void CommandDockSitsAboveTheRealCardGridAndClearsDetailAndMinimap()
        {
            var dock = UiType("AncientWarfare.UI.TacticalDockLayout");
            var cards = UiType("AncientWarfare.UI.UnitCardsView");
            var map = UiType("AncientWarfare.UI.MinimapView");
            float bar = BarHeight();

            foreach (var size in TargetSizes)
            {
                int w = (int)size.x, h = (int)size.y;
                foreach (int count in new[] { 1, 4, 8, 12, 20, 30 })
                {
                    var panel = RectOf(dock, "Compute", w, h, count, bar);
                    var grid = RectOf(cards, "ComputeCardGridRect", w, h, count);
                    var detail = RectOf(cards, "ComputeDetailRect", w, h);
                    var mapRect = RectOf(map, "ComputeMapRectFor", w, h);
                    string at = count + " cards at " + w + "x" + h;

                    AssertInside(panel, new Rect(0f, 0f, w, h), "dock " + at);
                    Assert.GreaterOrEqual(panel.height, 84f, "dock keeps its minimum height " + at);
                    Assert.GreaterOrEqual(panel.y, bar + 6f - 0.01f, "dock clears the top bar " + at);

                    Assert.LessOrEqual(panel.yMax, grid.y + 0.01f,
                        "dock must sit above the drawn card grid " + at);
                    Assert.IsTrue(Disjoint(panel, grid), "dock overlaps the card grid " + at);
                    Assert.IsTrue(Disjoint(panel, detail), "dock overlaps the unit detail panel " + at);
                    Assert.IsTrue(Disjoint(panel, mapRect), "dock overlaps the minimap " + at);
                }
            }
        }

        [Test]
        public void DockControlsStayInsideThePanelAndMeetTouchTargets()
        {
            var dock = UiType("AncientWarfare.UI.TacticalDockLayout");
            float bar = BarHeight();

            foreach (var size in TargetSizes)
            {
                int w = (int)size.x, h = (int)size.y;
                var panel = RectOf(dock, "Compute", w, h, 12, bar);
                string at = w + "x" + h;

                Assert.GreaterOrEqual(panel.width, 500f, "dock keeps a usable width " + at);
                Assert.IsTrue((bool)StaticOf(dock, "HasSummary", panel), "summary visible " + at);

                Rect halt = RectOf(dock, "HaltRect", panel);
                AssertInside(halt, panel, "halt " + at);
                Assert.GreaterOrEqual(halt.height, 24f, "halt target height " + at);
                Assert.GreaterOrEqual(halt.width, 24f, "halt target width " + at);

                Rect previousTab = default;
                for (int i = 0; i < 3; i++)
                {
                    Rect tab = RectOf(dock, "TabRect", panel, i);
                    AssertInside(tab, panel, "tab " + i + " " + at);
                    Assert.GreaterOrEqual(tab.height, 24f, "tab target height " + at);
                    if (i > 0) Assert.GreaterOrEqual(tab.x, previousTab.xMax, "tabs must not overlap " + at);
                    Assert.IsTrue(Disjoint(tab, halt), "tab " + i + " overlaps HALT " + at);
                    previousTab = tab;
                }

                // Tab 0: seven direct layout selectors plus files and facing controls.
                Rect previous = default;
                for (int i = 0; i < 7; i++)
                {
                    Rect button = RectOf(dock, "LayoutButtonRect", panel, i);
                    AssertInside(button, panel, "layout button " + i + " " + at);
                    Assert.GreaterOrEqual(button.height, 24f, "layout target height " + at);
                    Assert.GreaterOrEqual(button.width, 24f, "layout target width " + at);
                    if (i > 0) Assert.GreaterOrEqual(button.x, previous.xMax, "layout buttons must not overlap " + at);
                    previous = button;
                }

                foreach (string name in new[] { "FilesMinusRect", "FilesPlusRect",
                             "TurnUnitLeftRect", "TurnUnitRightRect",
                             "TurnGroupLeftRect", "TurnGroupRightRect" })
                {
                    Rect button = RectOf(dock, name, panel);
                    AssertInside(button, panel, name + " " + at);
                    Assert.GreaterOrEqual(button.height, 24f, name + " target height " + at);
                    Assert.GreaterOrEqual(button.width, 24f, name + " target width " + at);
                }
                AssertInside(RectOf(dock, "FilesValueRect", panel), panel, "files value " + at);
                AssertInside(RectOf(dock, "FilesReadoutRect", panel), panel, "files readout " + at);
                AssertInside(RectOf(dock, "TurnDegreesRect", panel), panel, "facing degrees " + at);
                Assert.IsTrue(Disjoint(RectOf(dock, "FilesPlusRect", panel),
                    RectOf(dock, "TurnUnitLabelRect", panel)), "files and facing must not collide " + at);

                // Tab 1: six labelled army shapes.
                previous = default;
                for (int i = 0; i < 6; i++)
                {
                    Rect button = RectOf(dock, "ArmyButtonRect", panel, i);
                    AssertInside(button, panel, "army button " + i + " " + at);
                    Assert.GreaterOrEqual(button.height, 24f, "army target height " + at);
                    Assert.GreaterOrEqual(button.width, 24f, "army target width " + at);
                    if (i > 0) Assert.GreaterOrEqual(button.x, previous.xMax, "army buttons must not overlap " + at);
                    previous = button;
                }

                // Tab 2: nine control-group buttons.
                previous = default;
                for (int i = 0; i < 9; i++)
                {
                    Rect button = RectOf(dock, "GroupButtonRect", panel, i);
                    AssertInside(button, panel, "group button " + (i + 1) + " " + at);
                    Assert.GreaterOrEqual(button.height, 24f, "group target height " + at);
                    Assert.GreaterOrEqual(button.width, 24f, "group target width " + at);
                    if (i > 0) Assert.GreaterOrEqual(button.x, previous.xMax, "group buttons must not overlap " + at);
                    previous = button;
                }
            }
        }

        [Test]
        public void CardGridReservesTheMinimapColumnAndTheDetailPanelStacksAboveIt()
        {
            var cards = UiType("AncientWarfare.UI.UnitCardsView");
            var map = UiType("AncientWarfare.UI.MinimapView");

            foreach (var size in TargetSizes)
            {
                int w = (int)size.x, h = (int)size.y;
                var mapRect = RectOf(map, "ComputeMapRectFor", w, h);
                var detail = RectOf(cards, "ComputeDetailRect", w, h);
                string at = w + "x" + h;

                AssertInside(mapRect, new Rect(0f, 0f, w, h), "minimap " + at);
                Assert.AreEqual(mapRect.x, detail.x, 0.01f, "detail panel aligns with the map " + at);
                Assert.LessOrEqual(detail.yMax, mapRect.y + 0.01f, "detail panel sits above the map " + at);

                foreach (int count in new[] { 1, 8, 12, 30 })
                {
                    var grid = RectOf(cards, "ComputeCardGridRect", w, h, count);
                    Assert.GreaterOrEqual(grid.x, 0f, "grid left " + at);
                    Assert.LessOrEqual(grid.xMax, mapRect.x - 6f + 0.01f,
                        "cards must never run under the minimap (" + count + " cards at " + at + ")");
                    Assert.AreEqual(h - 8f, grid.yMax, 0.01f, "grid sits on the bottom margin " + at);
                    Assert.IsTrue(Disjoint(grid, detail), "cards overlap the detail panel " + at);
                    Assert.Greater((int)StaticOf(cards, "CardsPerRow", w), 0, "cards per row " + at);
                }
            }
        }

        [Test]
        public void SettingsSliderAndValueHaveSeparateSpace()
        {
            var settings = UiType("AncientWarfare.UI.SettingsView");
            var bounds = new Rect(50f, 90f, 324f, 38f);
            var args = new object[] { bounds, default(Rect), default(Rect) };
            settings.GetMethod("SliderParts").Invoke(null, args);
            var slider = (Rect)args[1];
            var value = (Rect)args[2];
            Assert.GreaterOrEqual(value.xMin - slider.xMax, 16f);
            Assert.LessOrEqual(value.xMax, bounds.xMax);
            Assert.Greater(slider.width, value.width);
        }

        // ---- geometry: HUD bar ------------------------------------------------------------

        [Test]
        public void HudButtonsFitTheBarWithoutOverlapAtTargetResolutions()
        {
            var hud = UiType("AncientWarfare.UI.BattleHudView");
            float bar = BarHeight();
            Assert.GreaterOrEqual(bar, 34f, "the bar must be tall enough for 28px targets");

            foreach (var size in TargetSizes)
            {
                int w = (int)size.x;
                string at = w + "x" + (int)size.y;
                Rect left = RectOf(hud, "HudLeftBlockRect", w);
                Rect fps = RectOf(hud, "HudFpsRect", w);
                AssertInside(fps, new Rect(0f, 0f, w, bar), "fps slot " + at);

                foreach (var phase in new[]
                {
                    new[] { true, false },  // deployment
                    new[] { false, true }   // battle
                })
                {
                    bool deploy = phase[0], battle = phase[1];
                    int count = (int)StaticOf(hud, "HudButtonCount", deploy, battle);
                    Assert.GreaterOrEqual(count, 5, "contextual controls present " + at);

                    Rect previous = default;
                    for (int i = 0; i < count; i++)
                    {
                        Rect button = RectOf(hud, "HudButtonRect", i, w, deploy, battle);
                        string what = "HUD button " + i + (battle ? " (battle)" : " (deployment)") + " at " + at;
                        AssertInside(button, new Rect(0f, 0f, w, bar), what);
                        Assert.GreaterOrEqual(button.height, 28f, what + " height");
                        Assert.GreaterOrEqual(button.width, 28f, what + " width");
                        Assert.GreaterOrEqual(button.x, left.xMax - 0.01f, what + " must clear the left readout");
                        if (i > 0) Assert.GreaterOrEqual(button.x, previous.xMax, what + " overlaps its neighbour");
                        Assert.IsTrue(Disjoint(button, fps), what + " overlaps the FPS readout");
                        previous = button;
                    }

                    if (battle)
                    {
                        Rect speed = RectOf(hud, "HudSpeedRect", w, deploy, battle);
                        AssertInside(speed, new Rect(0f, 0f, w, bar), "speed readout " + at);
                        for (int i = 0; i < count; i++)
                            Assert.IsTrue(Disjoint(speed, RectOf(hud, "HudButtonRect", i, w, deploy, battle)),
                                "speed readout overlaps HUD button " + i + " at " + at);
                    }
                }
            }
        }

        // ---- behaviour: card clicks, group buttons, army gating, blocker --------------------

        [UnityTest]
        public IEnumerator CardClicksAreLeftButtonOnlyAndShiftToggles()
        {
            var own = OwnIds();
            Assert.GreaterOrEqual(own.Count, 3, "the default battle needs at least three own formations");
            var cards = _boot.gameObject.AddComponent(UiType("AncientWarfare.UI.UnitCardsView"));
            yield return null;

            Assert.IsFalse((bool)Call(cards, "HandleCardPointer", own[0], 1, false),
                "right-clicking a card must not change the selection");
            Assert.AreEqual(-1, _boot.SelectedFormation);

            Assert.IsTrue((bool)Call(cards, "HandleCardPointer", own[0], 0, false));
            Assert.IsTrue(_boot.IsSelected(own[0]), "left click selects the card's formation");
            Assert.AreEqual(own[0], _boot.SelectedFormation);

            Assert.IsTrue((bool)Call(cards, "HandleCardPointer", own[1], 0, true));
            Assert.IsTrue(_boot.IsSelected(own[0]) && _boot.IsSelected(own[1]),
                "shift-click adds to the selection");

            Assert.IsTrue((bool)Call(cards, "HandleCardPointer", own[1], 0, true));
            Assert.IsFalse(_boot.IsSelected(own[1]), "shift-click again removes it");

            Assert.IsFalse((bool)Call(cards, "HandleCardPointer", own[1], 1, true),
                "shift + right click still changes nothing");
            Assert.IsFalse(_boot.IsSelected(own[1]));
            yield return null;
        }

        [UnityTest]
        public IEnumerator GroupButtonsRecallAddAndStoreThroughTheBootstrapApi()
        {
            var own = OwnIds();
            Assert.GreaterOrEqual(own.Count, 3);
            var dock = _boot.gameObject.AddComponent(UiType("AncientWarfare.UI.FormationCommandView"));
            yield return null;

            _boot.SelectFormations(new[] { own[0], own[1] }, false);
            Call(dock, "ApplyGroupAction", 1, false, true); // Ctrl: store the current selection
            Assert.IsNotNull(_boot.ControlGroup(1));
            Assert.AreEqual(2, _boot.ControlGroup(1).Count, "Ctrl stores the whole selection in group 1");

            _boot.SelectFormation(-1);
            Assert.AreEqual(-1, _boot.SelectedFormation);

            Call(dock, "ApplyGroupAction", 1, false, false); // click: recall
            Assert.IsTrue(_boot.IsSelected(own[0]) && _boot.IsSelected(own[1]),
                "a plain group click recalls the group");

            _boot.SelectFormation(own[2]);
            Call(dock, "ApplyGroupAction", 1, true, false); // Shift: add
            Assert.IsTrue(_boot.IsSelected(own[2]) && _boot.IsSelected(own[0]) && _boot.IsSelected(own[1]),
                "Shift adds the group to the existing selection");
            yield return null;
        }

        [UnityTest]
        public IEnumerator ArmyArrangementStaysDisabledForASingleSelection()
        {
            var own = OwnIds();
            Assert.GreaterOrEqual(own.Count, 2);
            var dockType = UiType("AncientWarfare.UI.FormationCommandView");
            yield return null;

            Assert.IsFalse((bool)StaticOf(dockType, "ArmyArrangementEnabled", 0));
            Assert.IsFalse((bool)StaticOf(dockType, "ArmyArrangementEnabled", 1),
                "one selected unit must disable every army shape button");
            Assert.IsTrue((bool)StaticOf(dockType, "ArmyArrangementEnabled", 2));

            _boot.SelectFormation(own[0]);
            Assert.AreEqual(1, _boot.SelectedFormations.Count);
            Assert.IsFalse(_boot.ApplyArmyFormation(ArmyFormation.Line),
                "the simulation refuses an army shape for one formation");
            yield return null;
        }

        [UnityTest]
        public IEnumerator CommandDockBlockerMatchesItsRectAndModalsBlockEverywhere()
        {
            var own = OwnIds();
            var dockType = UiType("AncientWarfare.UI.FormationCommandView");
            var layoutType = UiType("AncientWarfare.UI.TacticalDockLayout");
            var dock = _boot.gameObject.AddComponent(dockType);
            yield return null;

            Rect panel = RectOf(layoutType, "Compute", Screen.width, Screen.height, LivingOwnCount(),
                BarHeight());
            var inside = new Vector2(panel.center.x, Screen.height - panel.center.y);
            var above = new Vector2(panel.center.x, Screen.height - (panel.y - 10f));

            _boot.SelectFormation(-1);
            Assert.IsFalse((bool)Call(dock, "BlocksPointer", inside),
                "no selection means no dock, so nothing is blocked");

            _boot.SelectFormation(own[0]);
            Assert.IsTrue((bool)Call(dock, "BlocksPointer", inside),
                "the blocked rectangle must cover the drawn dock");
            Assert.IsFalse((bool)Call(dock, "BlocksPointer", above),
                "the blocker must not extend above the drawn dock");

            var modal = new object();
            _boot.RegisterModal(modal);
            Assert.IsTrue((bool)Call(dock, "BlocksPointer", new Vector2(2f, 2f)),
                "an open modal keeps the world blocked everywhere, not just inside its box");
            Assert.IsTrue(_boot.UiModalOpen);
            _boot.UnregisterModal(modal);
            Assert.IsFalse((bool)Call(dock, "BlocksPointer", new Vector2(2f, 2f)));
            yield return null;
        }
    }
}
