using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Sim;
using AncientWarfare.Data;
using AncientWarfare.Presentation;

namespace AncientWarfare.Tests
{
    // Regression tests for the SoldierRenderer per-class instancing fix. The bug: one shared set
    // of matrix/color/atlas buffers with independent per-class cursors. Because each class began
    // writing at index 0, later classes overwrote earlier classes' entries; the trailing
    // per-class Flush then submitted mixed-class matrices with wrong colors, hiding whole classes.
    // These tests drive the real renderer and assert the CPU-side per-class buffers preserve the
    // submitted matrices / classes / colors for: interleaved classes, partial + full 1023
    // batches, tombstone deaths, and same-count simulation replacement. Reflection is used to read
    // the renderer's private preallocated buffers; no production test-only hooks were added.
    public class SoldierRenderingRegressionTests
    {
        private const int Infantry = 0, Cavalry = 1, Archer = 2;
        private const int Batch = 1023;

        private sealed class Slot
        {
            public int Formation;
            public Vector3 Pos, Prev;
            public float Facing;
            public int State;
        }

        // ---- building a minimal simulation (no scene, no terrain, no bootstrap) --------------

        private static BattleSimulation BuildSim(UnitClass[] formationClasses, Color[] formationColors,
            Slot[] slots)
        {
            var sim = new BattleSimulation();
            sim.Soldiers = new SoldierStore();
            sim.FormationSystem = new FormationSystem();
            sim.FormationDefs = new List<UnitDefinition>();
            for (int f = 0; f < formationClasses.Length; f++)
            {
                sim.FormationSystem.Formations.Add(new FormationData { Id = f, Color = formationColors[f] });
                sim.FormationDefs.Add(new UnitDefinition { UnitClass = formationClasses[f] });
            }
            foreach (var s in slots)
            {
                int id = sim.Soldiers.Spawn(s.Formation, 0, s.Pos, 100f, 50f);
                sim.Soldiers.PrevPositions[id] = s.Prev;
                sim.Soldiers.Facings[id] = s.Facing;
                sim.Soldiers.States[id] = s.State;
            }
            return sim;
        }

        private static UnitClass ClassOf(BattleSimulation sim, int soldierId)
        {
            return sim.FormationDefs[sim.Soldiers.FormationIds[soldierId]].UnitClass;
        }

        private static List<int>[] AliveByClass(BattleSimulation sim)
        {
            var result = new List<int>[3] { new List<int>(), new List<int>(), new List<int>() };
            for (int i = 0; i < sim.Soldiers.Count; i++)
            {
                if (sim.Soldiers.States[i] == (int)SoldierState.Dead) continue;
                result[(int)ClassOf(sim, i)].Add(i);
            }
            return result;
        }

        private static Color FormationColor(BattleSimulation sim, int soldierId)
        {
            int fid = sim.Soldiers.FormationIds[soldierId];
            return sim.FormationSystem.Formations[fid].Color;
        }

        private static Matrix4x4 ExpectedMatrix(SoldierRenderer rend, BattleSimulation sim, int id, float alpha)
        {
            var s = sim.Soldiers;
            Vector3 pos = Vector3.Lerp(s.PrevPositions[id], s.Positions[id], alpha);
            // The renderer applies a procedural locomotion/combat pose and interpolates facing
            // prev->current; use the same shared helpers (and the same frame's Time.time) so the
            // expected matrix matches the submitted one.
            return SoldierRenderer.AnimatedMatrix(pos, SoldierRenderer.RenderYaw(s, id, alpha),
                s.States[id], id, Time.time, rend.HeightOffset, rend.SoldierScale);
        }

        private static Color ExpectedColor(SoldierRenderer rend, BattleSimulation sim, int id)
        {
            Color fc = FormationColor(sim, id);
            bool routing = sim.Soldiers.States[id] == (int)SoldierState.Routing;
            return routing ? Color.Lerp(fc, rend.RoutingTint, rend.RoutingBlend) : fc;
        }

        // ---- assertion helpers --------------------------------------------------------------

        private static void AssertMatrixClose(Matrix4x4 expected, Matrix4x4 actual)
        {
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 4; c++)
                    Assert.AreEqual(expected[r, c], actual[r, c], 1e-4f, $"matrix[{r},{c}]");
        }

        private static void AssertColorClose(Color expected, Vector4 actual)
        {
            Assert.AreEqual(expected.r, actual.x, 1e-4f, "r");
            Assert.AreEqual(expected.g, actual.y, 1e-4f, "g");
            Assert.AreEqual(expected.b, actual.z, 1e-4f, "b");
            Assert.AreEqual(expected.a, actual.w, 1e-4f, "a");
        }

        // The atlas path and the flat-colour fallback write different team-tint strengths, which
        // depends on runtime environment (shader/atlas availability). Derive the expected uv and
        // tint from the renderer's own fields so the assertion is valid on either path.
        private static void AssertClassBufferMatches(SoldierRenderer rend, BattleSimulation sim,
            int cls, List<int> aliveIds, float alpha)
        {
            var matrices = Get<Matrix4x4[][]>(rend, "_matrices");
            var colors = Get<Vector4[][]>(rend, "_colors");
            var uvst = Get<Vector4[][]>(rend, "_uvst");
            var tint = Get<Vector4[][]>(rend, "_teamTint");
            bool atlasReady = Get<bool>(rend, "_atlasReady");
            Vector4 expectedUvst = Get<Vector4>(rend, "_uvstAll");
            Vector4 expectedTint = atlasReady
                ? Get<Vector4>(rend, "_teamTintAtlas")
                : Get<Vector4>(rend, "_teamTintFull");

            int total = aliveIds.Count;
            int full = total / Batch;
            int rem = total % Batch;

            for (int j = 0; j < rem; j++)
            {
                int soldier = aliveIds[full * Batch + j];
                AssertMatrixClose(ExpectedMatrix(rend, sim, soldier, alpha), matrices[cls][j]);
                AssertColorClose(ExpectedColor(rend, sim, soldier), colors[cls][j]);
                AssertVector4Close(expectedUvst, uvst[cls][j]);
                AssertVector4Close(expectedTint, tint[cls][j]);
            }
        }

        private static void AssertVector4Close(Vector4 expected, Vector4 actual)
        {
            Assert.AreEqual(expected.x, actual.x, 1e-4f, "x");
            Assert.AreEqual(expected.y, actual.y, 1e-4f, "y");
            Assert.AreEqual(expected.z, actual.z, 1e-4f, "z");
            Assert.AreEqual(expected.w, actual.w, 1e-4f, "w");
        }

        private static T Get<T>(object o, string field)
        {
            var f = typeof(SoldierRenderer).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(f, "field " + field);
            return (T)f.GetValue(o);
        }

        // ---- renderer lifecycle --------------------------------------------------------------

        private readonly List<GameObject> _owned = new List<GameObject>();

        [TearDown]
        public void Cleanup()
        {
            for (int i = 0; i < _owned.Count; i++)
                if (_owned[i] != null) UnityEngine.Object.Destroy(_owned[i]);
            _owned.Clear();
        }

        private SoldierRenderer CreateRenderer()
        {
            var rendGo = new GameObject("RendererUnderTest");
            var camGo = new GameObject("TestCamera");
            camGo.tag = "MainCamera";
            camGo.AddComponent<Camera>();
            _owned.Add(rendGo);
            _owned.Add(camGo);
            var rend = rendGo.AddComponent<SoldierRenderer>();
            rend.Initialize();
            // Force the flat-colour fallback so expected uv/tint constants are deterministic.
            typeof(SoldierRenderer).GetField("_bootstrap", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(rend, null);
            return rend;
        }

        // ---- tests --------------------------------------------------------------------------

        [Test]
        public void InterleavedClasses_KeepOwnMatricesAndColors()
        {
            // 30 single-soldier formations cycling Infantry/Cavalry/Archer: the global soldier
            // order interleaves classes. Each class must fill its own buffer from its own 0 and
            // never overwrite another class's entries.
            const int n = 30;
            var classes = new UnitClass[n];
            var colors = new Color[n];
            for (int f = 0; f < n; f++)
            {
                classes[f] = (UnitClass)(f % 3);
                colors[f] = Color.HSVToRGB((f * 0.17f) % 1f, 0.6f, 0.9f);
            }
            var slots = new Slot[n];
            for (int i = 0; i < n; i++)
            {
                slots[i] = new Slot
                {
                    Formation = i,
                    Pos = new Vector3((i % 20) * 1.5f, 0f, (i / 20) * 1.5f),
                    Prev = new Vector3((i % 20) * 1.5f + 0.5f, 0f, (i / 20) * 1.5f),
                    Facing = (i * 13 % 360) * Mathf.Deg2Rad,
                    State = (int)SoldierState.Forming,
                };
            }
            var sim = BuildSim(classes, colors, slots);
            var rend = CreateRenderer();

            float alpha = 1f;
            rend.RenderSim(sim, alpha);

            var alive = AliveByClass(sim);
            for (int cls = 0; cls < 3; cls++)
                AssertClassBufferMatches(rend, sim, cls, alive[cls], alpha);

            // Buffers are reused, not reallocated, across frames (no per-frame allocations).
            var matricesRef = Get<Matrix4x4[][]>(rend, "_matrices");
            var colorsRef = Get<Vector4[][]>(rend, "_colors");
            rend.RenderSim(sim, alpha);
            Assert.AreSame(matricesRef, Get<Matrix4x4[][]>(rend, "_matrices"));
            Assert.AreSame(colorsRef, Get<Vector4[][]>(rend, "_colors"));
        }

        [Test]
        public void PartialAndFullBatches_Over1023_PreservePerClassData()
        {
            // 36 formations (12 per class) of 100 = 3600 soldiers -> 1200 per class, exceeding the
            // 1023 batch ceiling so each class performs one full-batch flush mid-loop plus a 177
            // remainder. Distinct positions make any cross-class contamination detectable.
            const int perBlock = 100, blocks = 36;
            const int n = perBlock * blocks;
            var classes = new UnitClass[blocks];
            var colors = new Color[blocks];
            for (int f = 0; f < blocks; f++)
            {
                classes[f] = (UnitClass)(f % 3);
                colors[f] = Color.HSVToRGB((f * 0.13f) % 1f, 0.7f, 0.85f);
            }
            var slots = new Slot[n];
            for (int i = 0; i < n; i++)
            {
                slots[i] = new Slot
                {
                    Formation = i / perBlock,
                    Pos = new Vector3((i % 300) * 0.5f, 0f, (i / 300) * 0.5f),
                    Prev = new Vector3((i % 300) * 0.5f + 0.25f, 0f, (i / 300) * 0.5f),
                    Facing = (i * 7 % 360) * Mathf.Deg2Rad,
                    State = (int)SoldierState.Forming,
                };
            }
            var sim = BuildSim(classes, colors, slots);
            var rend = CreateRenderer();

            float alpha = 0.35f;
            rend.RenderSim(sim, alpha);

            var alive = AliveByClass(sim);
            for (int cls = 0; cls < 3; cls++)
            {
                Assert.AreEqual(1200, alive[cls].Count, "per-class alive count");
                // 1200 = 1 full batch (1023) + remainder 177. The buffer's live region must be the
                // tail (class ranks 1023..1199), proving the mid-loop flush reset did not let other
                // classes overwrite this class's data.
                AssertClassBufferMatches(rend, sim, cls, alive[cls], alpha);
            }
        }

        [Test]
        public void DeathsAndSameCountReplacement_RefreshClassBuffers()
        {
            // Sim 1: alternating classes with some dead + routing soldiers sprinkled in. Dead
            // soldiers must be excluded and survivors must pack contiguously in their class buffer.
            const int n = 30;
            var classes = new UnitClass[n];
            var colors = new Color[n];
            for (int f = 0; f < n; f++)
            {
                classes[f] = (UnitClass)(f % 3);
                colors[f] = Color.HSVToRGB((f * 0.17f) % 1f, 0.6f, 0.9f);
            }
            var slots = new Slot[n];
            for (int i = 0; i < n; i++)
            {
                int state = (i % 7 == 0) ? (int)SoldierState.Dead
                    : (i % 11 == 0) ? (int)SoldierState.Routing
                    : (int)SoldierState.Forming;
                slots[i] = new Slot
                {
                    Formation = i,
                    Pos = new Vector3((i % 20) * 1.5f, 0f, (i / 20) * 1.5f),
                    Prev = new Vector3((i % 20) * 1.5f, 0f, (i / 20) * 1.5f),
                    Facing = (i * 13 % 360) * Mathf.Deg2Rad,
                    State = state,
                };
            }
            var sim1 = BuildSim(classes, colors, slots);
            var rend = CreateRenderer();

            rend.RenderSim(sim1, 1f);
            var alive1 = AliveByClass(sim1);
            int living1 = 0;
            for (int cls = 0; cls < 3; cls++)
            {
                AssertClassBufferMatches(rend, sim1, cls, alive1[cls], 1f);
                living1 += alive1[cls].Count;
            }
            Assert.Less(living1, n, "deaths should reduce the submitted count");

            // Sim 2 replaces sim 1 with the same total soldier count but every formation is now
            // Archer. The renderer must detect the new simulation instance and rebuild its class
            // cache so the same soldiers land in the archer buffer.
            var allArcher = new UnitClass[n];
            for (int f = 0; f < n; f++) allArcher[f] = UnitClass.Archer;
            var colors2 = new Color[n];
            for (int f = 0; f < n; f++) colors2[f] = Color.HSVToRGB((f * 0.17f) % 1f, 0.5f, 0.95f);
            var slots2 = new Slot[n];
            for (int i = 0; i < n; i++)
            {
                slots2[i] = new Slot
                {
                    Formation = i,
                    Pos = new Vector3((i % 20) * 1.5f, 0f, (i / 20) * 1.5f),
                    Prev = new Vector3((i % 20) * 1.5f, 0f, (i / 20) * 1.5f),
                    Facing = (i * 13 % 360) * Mathf.Deg2Rad,
                    State = (int)SoldierState.Forming,
                };
            }
            var sim2 = BuildSim(allArcher, colors2, slots2);

            rend.RenderSim(sim2, 1f);
            var alive2 = AliveByClass(sim2);
            Assert.AreEqual(n, alive2[Archer].Count, "all soldiers should now be archers");
            Assert.AreEqual(0, alive2[Infantry].Count);
            Assert.AreEqual(0, alive2[Cavalry].Count);
            AssertClassBufferMatches(rend, sim2, Archer, alive2[Archer], 1f);
        }
    }
}
