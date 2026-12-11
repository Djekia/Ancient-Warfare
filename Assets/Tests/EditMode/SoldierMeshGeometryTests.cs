using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Tests
{
    // Headless geometry + HUD acceptance coverage for U3/U5. The EditMode test assembly only
    // references Sim/Data, so the Presentation and UI assemblies are resolved by name and their
    // pure (no native object) helpers are invoked by reflection. This is real geometry, not a
    // source-string check: every assertion reads the generated vertex/UV/triangle arrays or a
    // computed rectangle. These methods run under the offline NUnit runner as well as Unity.
    public class SoldierMeshGeometryTests
    {
        private static readonly string[] Factions =
            { "rome", "carthage", "gauls", "greeks", "epirote", "seleucid", "parthia", "egypt" };
        private static readonly Vector2[] TargetSizes =
        {
            new Vector2(1024f, 768f), new Vector2(1280f, 720f), new Vector2(1920f, 1080f)
        };

        private const int Infantry = 0, Cavalry = 1, Archer = 2;
        private const int MaxTriangles = 480; // modest low-poly budget per instanced soldier

        // ---- reflection plumbing ---------------------------------------------------------

        private static Type FindType(string assemblyName, string typeName)
        {
            Type type = Type.GetType(typeName + ", " + assemblyName, false);
            if (type != null) return type;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                type = asm.GetType(typeName, false);
                if (type != null) return type;
            }
            try
            {
                type = Assembly.Load(assemblyName).GetType(typeName, false);
                if (type != null) return type;
            }
            catch (Exception)
            {
                // fall through to an explicit failure
            }
            Assert.Fail("Type not found: " + typeName + " (" + assemblyName + " not loaded)");
            return null;
        }

        private static Type Factory()
            => FindType("AncientWarfare.Presentation", "AncientWarfare.Presentation.SoldierMeshFactory");

        private static MethodInfo StaticMethod(Type type, string name)
        {
            var m = type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(m, "Missing static method " + type.Name + "." + name);
            return m;
        }

        private sealed class Draft
        {
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public Vector2[] Uvs;
            public int[] Triangles;
        }

        private static Draft Read(object draft)
        {
            Type t = draft.GetType();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            return new Draft
            {
                Vertices = (Vector3[])t.GetField("Vertices", flags).GetValue(draft),
                Normals = (Vector3[])t.GetField("Normals", flags).GetValue(draft),
                Uvs = (Vector2[])t.GetField("Uvs", flags).GetValue(draft),
                Triangles = (int[])t.GetField("Triangles", flags).GetValue(draft),
            };
        }

        // Unwrap reflection failures so a geometry bug reports its real cause, not just
        // "Exception has been thrown by the target of an invocation".
        private static object Invoke(MethodInfo method, params object[] args)
        {
            try { return method.Invoke(null, args); }
            catch (TargetInvocationException e)
            {
                if (e.InnerException != null)
                    Assert.Fail(method.Name + ": " + e.InnerException);
                throw;
            }
        }

        private static Draft BuildDraft(string factionId, int unitClass)
        {
            object draft = Invoke(StaticMethod(Factory(), "BuildDraft"), factionId, unitClass);
            Assert.IsNotNull(draft, "BuildDraft returned null");
            return Read(draft);
        }

        private static Draft BuildShadowDraft()
        {
            object draft = Invoke(StaticMethod(Factory(), "BuildShadowDraft"));
            Assert.IsNotNull(draft, "BuildShadowDraft returned null");
            return Read(draft);
        }

        private static Rect RectOf(Type type, string name, params object[] args)
            => (Rect)Invoke(StaticMethod(type, name), args);

        private static object StaticOf(Type type, string name, params object[] args)
            => Invoke(StaticMethod(type, name), args);

        private static bool Disjoint(Rect a, Rect b)
            => a.xMax <= b.x + 0.01f || b.xMax <= a.x + 0.01f
               || a.yMax <= b.y + 0.01f || b.yMax <= a.y + 0.01f;

        private static void AssertInside(Rect inner, Rect outer, string what)
        {
            Assert.GreaterOrEqual(inner.x, outer.x - 0.01f, what + " left");
            Assert.GreaterOrEqual(inner.y, outer.y - 0.01f, what + " top");
            Assert.LessOrEqual(inner.xMax, outer.xMax + 0.01f, what + " right");
            Assert.LessOrEqual(inner.yMax, outer.yMax + 0.01f, what + " bottom");
        }

        private static string Signature(Draft d)
        {
            float minX = float.MaxValue, maxY = float.MinValue, maxZ = float.MinValue;
            for (int i = 0; i < d.Vertices.Length; i++)
            {
                if (d.Vertices[i].x < minX) minX = d.Vertices[i].x;
                if (d.Vertices[i].y > maxY) maxY = d.Vertices[i].y;
                if (d.Vertices[i].z > maxZ) maxZ = d.Vertices[i].z;
            }
            return d.Vertices.Length + ":" + d.Triangles.Length + ":"
                   + Mathf.Round(minX * 100f) + ":" + Mathf.Round(maxY * 100f) + ":"
                   + Mathf.Round(maxZ * 100f);
        }

        // ---- U3: every faction/class mesh keeps the instancing frame ----------------------

        [Test]
        public void EveryFactionAndClassKeepsFeetPivotUvRangeAndAModestTriangleBudget()
        {
            foreach (string faction in Factions)
            {
                for (int cls = 0; cls < 3; cls++)
                {
                    Draft d = BuildDraft(faction, cls);
                    string at = faction + "/" + cls;

                    Assert.Greater(d.Vertices.Length, 80, "detailed silhouette " + at);
                    Assert.AreEqual(d.Vertices.Length, d.Normals.Length, "normal count " + at);
                    Assert.AreEqual(d.Vertices.Length, d.Uvs.Length, "uv count " + at);
                    Assert.Greater(d.Triangles.Length, 0, "triangles " + at);
                    Assert.AreEqual(0, d.Triangles.Length % 3, "whole triangles " + at);
                    Assert.LessOrEqual(d.Triangles.Length / 3, MaxTriangles,
                        "triangle budget " + at + " got " + d.Triangles.Length / 3);

                    for (int i = 0; i < d.Triangles.Length; i++)
                        Assert.IsTrue(d.Triangles[i] >= 0 && d.Triangles[i] < d.Vertices.Length,
                            "vertex index in range " + at);

                    for (int i = 0; i < d.Uvs.Length; i++)
                    {
                        Assert.IsTrue(d.Uvs[i].x >= 0f && d.Uvs[i].x <= 1f,
                            "atlas uv.u stays in the cell " + at);
                        Assert.IsTrue(d.Uvs[i].y >= 0f && d.Uvs[i].y <= 1f,
                            "atlas uv.v stays in the cell " + at);
                    }

                    float minY = float.MaxValue, maxY = float.MinValue;
                    for (int i = 0; i < d.Vertices.Length; i++)
                    {
                        if (d.Vertices[i].y < minY) minY = d.Vertices[i].y;
                        if (d.Vertices[i].y > maxY) maxY = d.Vertices[i].y;
                    }
                    Assert.AreEqual(0f, minY, 0.001f,
                        "feet pivot at y=0 keeps HeightOffset 0 " + at);
                    Assert.Greater(maxY, 1.6f, "full-height soldier " + at);
                    Assert.Less(maxY, 2.8f, "no scale runaway " + at);
                }
            }
        }

        [Test]
        public void FactionKitsAndUnitClassesProduceDistinctSilhouettes()
        {
            // Six faction kits (scutum/pilum/gladius/crest, round shield + spike helm,
            // oval shield + horns, hoplon + horsehair crest, octagon + sarissa, tiara +
            // gold-rimmed shield + royal sarissa) must not collapse into one mesh.
            for (int cls = 0; cls < 3; cls++)
            {
                var signatures = new HashSet<string>();
                foreach (string faction in Factions)
                    signatures.Add(Signature(BuildDraft(faction, cls)));
                Assert.AreEqual(Factions.Length, signatures.Count,
                    "each faction has its own equipment silhouette for class " + cls);
            }

            // Class silhouettes differ too: the cavalry horse is far longer in Z than a
            // standing infantryman or archer.
            float ZExtent(Draft d)
            {
                float min = float.MaxValue, max = float.MinValue;
                for (int i = 0; i < d.Vertices.Length; i++)
                {
                    if (d.Vertices[i].z < min) min = d.Vertices[i].z;
                    if (d.Vertices[i].z > max) max = d.Vertices[i].z;
                }
                return max - min;
            }

            float horse = ZExtent(BuildDraft("rome", Cavalry));
            Assert.Greater(horse, ZExtent(BuildDraft("rome", Infantry)) + 0.9f,
                "cavalry has the long horse silhouette");
            Assert.AreNotEqual(Signature(BuildDraft("rome", Infantry)),
                Signature(BuildDraft("rome", Archer)), "bow/quiver archer differs from infantry");
        }

        [Test]
        public void BlobShadowDiscKeepsItsTwelveUpFacingTriangles()
        {
            Draft d = BuildShadowDraft();
            Assert.AreEqual(36, d.Triangles.Length, "12-triangle fan");
            Assert.AreEqual(13, d.Vertices.Length, "centre plus 12 rim vertices");
            for (int i = 0; i < d.Vertices.Length; i++)
            {
                Assert.AreEqual(0f, d.Vertices[i].y, 0.0001f, "flat on the ground plane");
                Assert.AreEqual(Vector3.up, d.Normals[i], "up-facing normal");
                Assert.IsTrue(d.Uvs[i].x >= 0f && d.Uvs[i].x <= 1f &&
                              d.Uvs[i].y >= 0f && d.Uvs[i].y <= 1f, "centred soft-rim uv");
            }
        }

        // ---- U5: BEGIN BATTLE runs, deployment stays frozen ------------------------------

        [Test]
        public void BeginBattleLeavesDeploymentFrozenAndStartsTheClockAtNormalSpeed()
        {
            var sim = new BattleSimulation();
            sim.SetupDefault();
            var clock = new GameClock();
            var flow = new BattleFlow();
            flow.Setup(sim, clock);
            flow.Start();

            Assert.IsTrue(flow.IsDeploy(), "fresh battle is in deployment");
            Assert.AreEqual(0f, clock.GameSpeed, "deployment clock is frozen");
            Assert.AreEqual(0, clock.TickCount, "no ticks during deployment");
            Assert.IsFalse(flow.CanAcceptOrder(1, "move"), "enemy orders stay gated");

            flow.BeginBattle();

            Assert.IsTrue(flow.IsBattle(), "begin advances the phase");
            Assert.AreEqual(GameClock.SPEEDS[1], clock.GameSpeed, 0.0001f,
                "clock runs at normal game speed, not zero");
            Assert.IsFalse(clock.IsPaused(), "begin does not start paused");
            Assert.IsTrue(flow.CanAcceptOrder(0, "move"), "battle orders are unlocked");

            // Pause (button / Space) and resume still work afterwards.
            clock.TogglePause();
            Assert.AreEqual(0f, clock.GameSpeed, "pause still works after begin");
            Assert.IsTrue(clock.IsPaused());
            clock.TogglePause();
            Assert.Greater(clock.GameSpeed, 0f, "resume still works after begin");
        }

        [Test]
        public void BeginBattleIsIdempotentAndNeverUnpausesAnEndedBattle()
        {
            var sim = new BattleSimulation();
            sim.SetupDefault();
            var clock = new GameClock();
            var flow = new BattleFlow();
            flow.Setup(sim, clock);
            flow.Start();
            flow.BeginBattle();
            float running = clock.GameSpeed;
            flow.BeginBattle(); // a second click must not toggle pause
            Assert.AreEqual(running, clock.GameSpeed, 0.0001f, "second begin is a no-op");

            clock.GameSpeed = 0f;
            flow.Tick(0f); // a frozen clock drives no flow tick
            Assert.IsTrue(flow.IsBattle(), "no result while frozen");
        }

        // ---- U5: HUD geometry (pure rect math, no GUI/native state) ---------------------

        [Test]
        public void BeginBattleIsTopCenterAndEveryHudControlFitsTheBar()
        {
            Type hud = FindType("AncientWarfare.UI", "AncientWarfare.UI.BattleHudView");
            Type dock = FindType("AncientWarfare.UI", "AncientWarfare.UI.TacticalDockLayout");
            float bar = (float)hud.GetField("BarH").GetValue(null);
            Assert.GreaterOrEqual(bar, 34f, "bar tall enough for 28px targets");

            foreach (Vector2 size in TargetSizes)
            {
                int w = (int)size.x, h = (int)size.y;
                string at = w + "x" + h;
                Rect begin = RectOf(hud, "HudBeginBattleRect", w);
                Rect left = RectOf(hud, "HudLeftBlockRect", w);
                Rect fps = RectOf(hud, "HudFpsRect", w);

                Assert.AreEqual(begin, RectOf(hud, "HudButtonRect", 0, w, true, false),
                    "BEGIN BATTLE is deploy button 0 " + at);
                Assert.AreEqual(w * 0.5f, begin.center.x, 0.01f, "high, middle anchor " + at);
                AssertInside(begin, new Rect(0f, 0f, w, bar), "begin " + at);
                Assert.GreaterOrEqual(begin.height, 28f, "begin target " + at);
                Assert.IsTrue(Disjoint(begin, left), "begin clears the info block " + at);
                Assert.IsTrue(Disjoint(begin, fps), "begin clears the FPS slot " + at);

                int count = (int)StaticOf(hud, "HudButtonCount", true, false);
                Assert.GreaterOrEqual(count, 5, "all deployment controls kept " + at);
                for (int i = 1; i < count; i++)
                    Assert.IsTrue(Disjoint(begin, RectOf(hud, "HudButtonRect", i, w, true, false)),
                        "begin clears deploy button " + i + " " + at);

                Rect hint = RectOf(hud, "HudDeployHintRect", w);
                AssertInside(hint, new Rect(0f, 0f, w, h), "deployment instruction " + at);
                Assert.GreaterOrEqual(hint.y, bar - 0.01f, "instruction below the bar " + at);
                Assert.IsTrue(Disjoint(hint, begin), "instruction stays readable " + at);
                Assert.IsTrue(Disjoint(hint, left), "instruction clears the info block " + at);

                foreach (int cards in new[] { 1, 8, 12, 30 })
                {
                    Rect panel = RectOf(dock, "Compute", w, h, cards, bar);
                    Assert.IsTrue(Disjoint(begin, panel),
                        "begin clears the dock (" + cards + " cards) " + at);
                    Assert.IsTrue(Disjoint(hint, panel),
                        "deployment instruction clears the dock (" + cards + " cards) " + at);
                }

                int battleCount = (int)StaticOf(hud, "HudButtonCount", false, true);
                for (int i = 0; i < battleCount; i++)
                {
                    Rect b = RectOf(hud, "HudButtonRect", i, w, false, true);
                    AssertInside(b, new Rect(0f, 0f, w, bar), "battle button " + i + " " + at);
                    Assert.GreaterOrEqual(b.height, 28f, "battle target " + at);
                    Assert.GreaterOrEqual(b.x, left.xMax - 0.01f,
                        "battle button clears the info plaque " + at);
                }
            }
        }
    }
}
