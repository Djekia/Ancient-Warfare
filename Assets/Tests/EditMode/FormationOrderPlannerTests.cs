using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Data;
using AncientWarfare.Sim;

namespace AncientWarfare.Tests
{
    [TestFixture]
    public class FormationOrderPlannerTests
    {
        static void AssertVector(Vector3 a, Vector3 b, float tol = 1e-4f)
        {
            Assert.AreEqual(a.x, b.x, tol);
            Assert.AreEqual(a.y, b.y, tol);
            Assert.AreEqual(a.z, b.z, tol);
        }

        static UnitDefinition Def(int size, int files, float spacing) =>
            new UnitDefinition { UnitSize = size, Files = files, Spacing = spacing };

        static BattleTerrain FlatTerrain()
        {
            var t = new BattleTerrain();
            t.SetFlat();
            return t;
        }

        [Test]
        public void PlainGroupPreservesRelativeOffsetsAroundDestination_NoSourceMutation()
        {
            var t = FlatTerrain();
            var sim = new BattleSimulation();
            sim.Setup(Def(6, 3, 1), new[]
            {
                new FormationSpec { Anchor = new Vector3(4, 0, -2), Yaw = 0.5f, Team = 0 },
            }, t);

            var form = sim.FormationSystem.Formations[0];
            var before = form.Offsets;
            var beforeAnchor = form.Anchor;
            var beforeYaw = form.Yaw;

            var output = new List<FormationPlacement>();
            bool ok = FormationOrderPlanner.Build(sim, new[] { form.Id },
                new Vector3(10, 0, 10), new Vector3(10, 0, 10),
                false, false, Vector2.zero, Vector2.zero, output);

            Assert.IsTrue(ok);
            Assert.AreEqual(1, output.Count);
            AssertVector(output[0].Anchor, new Vector3(10, 0, 10));
            Assert.AreEqual(form.Id, output[0].FormationId);

            AssertVector(form.Anchor, beforeAnchor);
            Assert.AreEqual(beforeYaw, form.Yaw, 1e-4f);
            Assert.AreEqual(before.Length, form.Offsets.Length);
            Assert.AreEqual(before[0], form.Offsets[0]);
        }

        [Test]
        public void PlusXFrontageFacesPlusZ()
        {
            var t = FlatTerrain();
            var sim = new BattleSimulation();
            sim.Setup(Def(6, 3, 1), new[] { new FormationSpec { Team = 0 } }, t);
            int fid = sim.FormationSystem.Formations[0].Id;

            var output = new List<FormationPlacement>();
            Assert.IsTrue(FormationOrderPlanner.Build(sim, new[] { fid },
                Vector3.zero, new Vector3(10, 0, 0),
                true, false, Vector2.zero, Vector2.zero, output));

            float yaw = output[0].Yaw;
            Assert.AreEqual(0f, yaw, 1e-4f);
            var fwd = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw));
            AssertVector(fwd, new Vector3(0, 0, 1), 1e-4f);
        }

        [Test]
        public void PlusZFrontageFacesMinusX()
        {
            var t = FlatTerrain();
            var sim = new BattleSimulation();
            sim.Setup(Def(6, 3, 1), new[] { new FormationSpec { Team = 0 } }, t);
            int fid = sim.FormationSystem.Formations[0].Id;

            var output = new List<FormationPlacement>();
            Assert.IsTrue(FormationOrderPlanner.Build(sim, new[] { fid },
                Vector3.zero, new Vector3(0, 0, 10),
                true, false, Vector2.zero, Vector2.zero, output));

            float yaw = output[0].Yaw;
            Assert.AreEqual(-Mathf.PI / 2f, yaw, 1e-4f);
            var fwd = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw));
            AssertVector(fwd, new Vector3(-1, 0, 0), 1e-4f);
        }

        [Test]
        public void DragKeepsFormationsInCurrentLeftRightOrder()
        {
            // Anchors at x = +8, 0, -8 for ids 0,1,2: id order opposes left-right order, so a
            // drag must not let formations cross to their id-ordered slots (RTW: keep positions).
            var t = FlatTerrain();
            var sim = new BattleSimulation();
            sim.Setup(Def(6, 3, 1), new[]
            {
                new FormationSpec { Anchor = new Vector3(8, 0, 0), Team = 0 },
                new FormationSpec { Anchor = new Vector3(0, 0, 0), Team = 0 },
                new FormationSpec { Anchor = new Vector3(-8, 0, 0), Team = 0 },
            }, t);

            var output = new List<FormationPlacement>();
            bool ok = FormationOrderPlanner.Build(sim, new[] { 0, 1, 2 },
                new Vector3(-12, 0, 0), new Vector3(12, 0, 0),
                true, false, Vector2.zero, Vector2.zero, output);

            Assert.IsTrue(ok);
            Assert.AreEqual(3, output.Count);
            Assert.AreEqual(2, output[0].FormationId); // leftmost anchor takes the leftmost slot
            Assert.AreEqual(1, output[1].FormationId);
            Assert.AreEqual(0, output[2].FormationId);
            Assert.Less(output[0].Anchor.x, output[1].Anchor.x);
            Assert.Less(output[1].Anchor.x, output[2].Anchor.x);
            for (int i = 0; i < output.Count; i++)
                Assert.AreEqual(0f, output[i].Yaw, 1e-4f);
        }

        [Test]
        public void DuplicateEnemyDeadInvalidIdsAreFiltered()
        {
            var t = FlatTerrain();
            var sim = new BattleSimulation();
            sim.Setup(Def(6, 3, 1), new[]
            {
                new FormationSpec { Team = 0 },   // 0: friendly alive
                new FormationSpec { Team = 1 },   // 1: enemy
                new FormationSpec { Team = 0 },   // 2: friendly dead
            }, t);

            var dead = sim.FormationSystem.Formations[2];
            for (int i = 0; i < dead.MemberCount; i++)
                sim.Soldiers.Kill(dead.MemberStart + i);

            var ids = new[] { 0, 0, 1, 2, 999 };
            var output = new List<FormationPlacement>();
            bool ok = FormationOrderPlanner.Build(sim, ids,
                Vector3.zero, Vector3.zero, false, false, Vector2.zero, Vector2.zero, output);

            Assert.IsTrue(ok);
            Assert.AreEqual(1, output.Count);
            Assert.AreEqual(0, output[0].FormationId);
        }

        [Test]
        public void ImpossibleDeploymentFootprintReturnsFalse_ButKeepsOutput()
        {
            var t = FlatTerrain();
            var sim = new BattleSimulation();
            sim.Setup(Def(6, 3, 1), new[] { new FormationSpec { Team = 0 } }, t);
            int fid = sim.FormationSystem.Formations[0].Id;

            var output = new List<FormationPlacement>();
            bool ok = FormationOrderPlanner.Build(sim, new[] { fid },
                Vector3.zero, Vector3.zero, false, true,
                new Vector2(0, 0), new Vector2(0.1f, 10f), output);

            Assert.IsFalse(ok);
            Assert.AreEqual(1, output.Count);
            Assert.AreEqual(0, output[0].FormationId);
        }

        [Test]
        public void BlockedLiveSlotReturnsFalse()
        {
            var t = FlatTerrain();
            t.Blocked[200 * 401 + 200] = 1; // blocks world (0,0)
            var sim = new BattleSimulation();
            sim.Setup(Def(6, 3, 1), new[] { new FormationSpec { Anchor = new Vector3(0, 0, 0.5f), Team = 0 } }, t);
            int fid = sim.FormationSystem.Formations[0].Id;

            var output = new List<FormationPlacement>();
            bool ok = FormationOrderPlanner.Build(sim, new[] { fid },
                Vector3.zero, Vector3.zero, false, false, Vector2.zero, Vector2.zero, output);

            Assert.IsFalse(ok);
        }

        [Test]
        public void ClampedEdgeAnchorStaysInRadialMargin_AndCommitMatchesPreview()
        {
            var t = FlatTerrain();
            var sim = new BattleSimulation();
            sim.Setup(Def(6, 3, 1), new[] { new FormationSpec { Anchor = new Vector3(28, 0, 0), Team = 0 } }, t);
            int fid = sim.FormationSystem.Formations[0].Id;

            var output = new List<FormationPlacement>();
            bool ok = FormationOrderPlanner.Build(sim, new[] { fid },
                new Vector3(200f, 0f, 0f), new Vector3(200f, 0f, 0f), false, false, Vector2.zero, Vector2.zero, output);
            Assert.IsTrue(ok);

            Vector3 preview = output[0].Anchor;
            Assert.AreEqual(198.881966f, preview.x, 1e-3f);
            Assert.AreEqual(0f, preview.z, 1e-3f);

            sim.EnqueueMoveFacing(fid, preview, 0.3f);
            sim.Tick(0.05f);

            var form = sim.FormationSystem.Formations[fid];
            Assert.IsTrue(form.HasOrder);
            Assert.AreEqual(preview.x, form.OrderTarget.x, 1e-3f);
            Assert.AreEqual(preview.z, form.OrderTarget.z, 1e-3f);
            Assert.AreEqual(0.3f, form.Yaw, 1e-4f);
        }

        [Test]
        public void SlotPositionMatchesHandDerivedLiterals()
        {
            var form = new FormationData
            {
                MemberCount = 6, Files = 3, Spacing = 1,
                Offsets = FormationLayout.Line(6, 3, 1),
            };
            var p = new FormationPlacement { Anchor = new Vector3(3, 0, 4), Yaw = Mathf.PI / 2f, Files = 3, UseLineLayout = false };

            AssertVector(FormationOrderPlanner.SlotPosition(form, p, 0), new Vector3(3.5f, 0, 5));
            AssertVector(FormationOrderPlanner.SlotPosition(form, p, 5), new Vector3(2.5f, 0, 3));

            // Incomplete last rank: 6 soldiers, 4 files -> last rank has 2.
            var rank = new FormationData
            {
                MemberCount = 6, Files = 4, Spacing = 1,
                Offsets = FormationLayout.Line(6, 4, 1),
            };
            var p2 = new FormationPlacement { Anchor = new Vector3(1, 0, 2), Yaw = 0f, Files = 4, UseLineLayout = false };
            AssertVector(FormationOrderPlanner.SlotPosition(rank, p2, 5), new Vector3(0.5f, 0, 1.5f));
        }

        [Test]
        public void BlockedNeighborWithinSoldierClearanceRejectsGhost()
        {
            var t = FlatTerrain();
            t.Blocked[200 * 401 + 201] = 1;
            var sim = new BattleSimulation();
            sim.Setup(Def(1, 1, 1), new[] { new FormationSpec { Team = 0 } }, t);
            Assert.IsTrue(t.IsPassable(Vector2.zero));
            Assert.IsFalse(t.IsPassable(Vector2.zero, BattleTerrain.AgentClearance));
            var output = new List<FormationPlacement>();
            Assert.IsFalse(FormationOrderPlanner.Build(sim, new[] { 0 }, Vector3.zero, Vector3.zero,
                false, false, Vector2.zero, Vector2.zero, output));
        }

        [Test]
        public void Regression_AnchorBlockedWhileAllLiveSlotsPassable_MustReject()
        {
            // 2 soldiers, 2 files, spacing 4 -> slots at x=±2; anchor at (0,0).
            // Block only cell (0,0); slots never touch it.
            var t = FlatTerrain();
            t.Blocked[200 * 401 + 200] = 1;
            var sim = new BattleSimulation();
            sim.Setup(Def(2, 2, 4), new[] { new FormationSpec { Team = 0 } }, t);
            int fid = sim.FormationSystem.Formations[0].Id;

            // Slots must stay passable so any rejection is anchor-driven.
            var form = sim.FormationSystem.Formations[fid];
            for (int i = 0; i < form.MemberCount; i++)
            {
                Vector3 w = FormationOrderPlanner.SlotPosition(form,
                    new FormationPlacement { Anchor = form.Anchor, Yaw = form.Yaw, Files = form.Files }, i);
                Assert.IsTrue(t.IsPassable(new Vector2(w.x, w.z)));
            }

            var output = new List<FormationPlacement>();
            bool ok = FormationOrderPlanner.Build(sim, new[] { fid },
                Vector3.zero, Vector3.zero, false, false, Vector2.zero, Vector2.zero, output);

            // Intended behavior: reject blocked anchor so NavQuery cannot snap away from the ghost.
            Assert.IsFalse(ok);
        }

        // ---- Drag anchor regression + Phalanx/Testudo geometry ----

        static void Extents(Vector2[] off, out float minX, out float maxX, out float minY, out float maxY)
        {
            minX = float.MaxValue; maxX = float.MinValue;
            minY = float.MaxValue; maxY = float.MinValue;
            for (int i = 0; i < off.Length; i++)
            {
                var o = off[i];
                if (o.x < minX) minX = o.x;
                if (o.x > maxX) maxX = o.x;
                if (o.y < minY) minY = o.y;
                if (o.y > maxY) maxY = o.y;
            }
        }

        [Test]
        public void Regression_AnchorBlockedWhileAllLiveSlotsPassable_DragMustReject()
        {
            // 8m drag centred on the blocked cell (0,0). Live slots land at x = +/-2
            // (2 files, spacing 4) and stay clear, so rejection must be anchor-driven.
            var t = FlatTerrain();
            t.Blocked[200 * 401 + 200] = 1;
            var sim = new BattleSimulation();
            sim.Setup(Def(2, 2, 4), new[] { new FormationSpec { Team = 0 } }, t);

            var output = new List<FormationPlacement>();
            bool ok = FormationOrderPlanner.Build(sim, new[] { 0 },
                new Vector3(-4, 0, 0), new Vector3(4, 0, 0),
                true, false, Vector2.zero, Vector2.zero, output);

            Assert.AreEqual(1, output.Count);
            Assert.AreEqual(0f, output[0].Anchor.x, 1e-4f);
            Assert.AreEqual(0f, output[0].Anchor.z, 1e-4f);
            Assert.IsFalse(ok);
        }

        [Test]
        public void PhalanxLayout_QuarterFrontageDeepRanksTightSpacing()
        {
            // 32 soldiers -> files = ceil(32/4) = 8, 4 ranks, 0.8x spacing.
            var off = FormationLayout.Phalanx(32, 1.0f);
            Assert.AreEqual(32, off.Length);
            Extents(off, out float minX, out float maxX, out float minY, out float maxY);
            Assert.AreEqual(5.6f, maxX - minX, 1e-4f); // (8-1) * 0.8
            Assert.AreEqual(2.4f, maxY - minY, 1e-4f); // (4-1) * 0.8
            Assert.AreEqual(0f, (minX + maxX) * 0.5f, 1e-4f); // frontage stays centred
        }

        [Test]
        public void PhalanxLayout_EdgeCountsProduceSaneOffsets()
        {
            var one = FormationLayout.Phalanx(1, 1.0f);
            Assert.AreEqual(1, one.Length);
            Assert.AreEqual(Vector2.zero, one[0]);

            // 5 soldiers -> 2 files, 3 ranks, last rank half-filled.
            var five = FormationLayout.Phalanx(5, 1.0f);
            Assert.AreEqual(5, five.Length);
            Extents(five, out float minX, out float maxX, out float minY, out float maxY);
            Assert.AreEqual(0.8f, maxX - minX, 1e-4f); // (2-1) * 0.8
            Assert.AreEqual(1.6f, maxY - minY, 1e-4f); // (3-1) * 0.8

            // Large count keeps the four-rank depth and grows the front line instead.
            var big = FormationLayout.Phalanx(436, 1.2f);
            Assert.AreEqual(436, big.Length);
            Extents(big, out _, out _, out float bMinY, out float bMaxY);
            Assert.AreEqual(3f * 1.2f * FormationLayout.PhalanxFactor, bMaxY - bMinY, 1e-3f);
        }

        [Test]
        public void TestudoLayout_CompactSixFileBlockTightSpacing()
        {
            // 24 soldiers -> 6 files, 4 ranks, 0.7x spacing.
            var off = FormationLayout.Testudo(24, 1.0f);
            Assert.AreEqual(24, off.Length);
            Extents(off, out float minX, out float maxX, out float minY, out float maxY);
            Assert.AreEqual(3.5f, maxX - minX, 1e-4f); // (6-1) * 0.7
            Assert.AreEqual(2.1f, maxY - minY, 1e-4f); // (4-1) * 0.7

            // Tighter frontage than an equivalent square at the same nominal spacing.
            var sq = FormationLayout.Square(24, 1.0f);
            Extents(sq, out float sMinX, out float sMaxX, out _, out _);
            Assert.Less(maxX - minX, sMaxX - sMinX);
        }

        [Test]
        public void TestudoLayout_EdgeCountsProduceSaneOffsets()
        {
            var one = FormationLayout.Testudo(1, 1.2f);
            Assert.AreEqual(1, one.Length);
            Assert.AreEqual(Vector2.zero, one[0]);

            // Fewer members than the six-file cap: no empty leading files.
            var four = FormationLayout.Testudo(4, 1.0f);
            Assert.AreEqual(4, four.Length);
            Extents(four, out float minX, out float maxX, out _, out _);
            Assert.AreEqual(2.1f, maxX - minX, 1e-4f); // (4-1) * 0.7

            // Last rank partially filled: 7 soldiers -> 6 files, 2 ranks.
            var seven = FormationLayout.Testudo(7, 1.0f);
            Assert.AreEqual(7, seven.Length);
            Extents(seven, out _, out _, out float minY, out float maxY);
            Assert.AreEqual(0.7f, maxY - minY, 1e-4f);
        }

        [Test]
        public void FormationDataRebuildOffsets_PhalanxAndTestudoMatchGenerators()
        {
            var phalanx = new FormationData { MemberCount = 12, Spacing = 1.1f, Layout = Layout.Phalanx };
            phalanx.RebuildOffsets();
            var wantP = FormationLayout.Phalanx(12, 1.1f);
            Assert.AreEqual(wantP.Length, phalanx.Offsets.Length);
            for (int i = 0; i < wantP.Length; i++) Assert.AreEqual(wantP[i], phalanx.Offsets[i]);

            var testudo = new FormationData { MemberCount = 12, Spacing = 1.1f, Layout = Layout.Testudo };
            testudo.RebuildOffsets();
            var wantT = FormationLayout.Testudo(12, 1.1f);
            Assert.AreEqual(wantT.Length, testudo.Offsets.Length);
            for (int i = 0; i < wantT.Length; i++) Assert.AreEqual(wantT[i], testudo.Offsets[i]);
        }

        // ---- Army-level formations (multi-formation group control) ----

        static BattleSimulation ThreeOwnFlat()
        {
            var t = FlatTerrain();
            var sim = new BattleSimulation();
            sim.Setup(Def(6, 3, 1), new[]
            {
                new FormationSpec { Anchor = new Vector3(-4, 0, 0), Team = 0 },
                new FormationSpec { Anchor = new Vector3(0, 0, 0), Team = 0 },
                new FormationSpec { Anchor = new Vector3(4, 0, 0), Team = 0 },
            }, t);
            return sim;
        }

        static float Lateral(Vector3 a, Vector3 center, Vector3 right) => Vector3.Dot(a - center, right);
        static float Forward(Vector3 a, Vector3 center, Vector3 fwd) => Vector3.Dot(a - center, fwd);

        [Test]
        public void ArmyLine_IsCenteredFrontage_WithDistinctLateralSlots()
        {
            var sim = ThreeOwnFlat();
            var outp = new List<ArmyPlacement>();
            Assert.IsTrue(ArmyFormationPlanner.Build(sim, new[] { 0, 1, 2 }, ArmyFormation.Line, outp));
            Assert.AreEqual(3, outp.Count);

            Vector3 center = new Vector3(0, 0, 0);
            Vector3 right = new Vector3(1, 0, 0);
            Vector3 fwd = new Vector3(0, 0, 1);
            for (int i = 0; i < outp.Count; i++)
            {
                Assert.AreEqual(0f, Forward(outp[i].Anchor, center, fwd), 1e-3f);
                Assert.AreEqual(0f, outp[i].Yaw, 1e-3f);
            }
            Assert.Less(Lateral(outp[0].Anchor, center, right), Lateral(outp[1].Anchor, center, right));
            Assert.Less(Lateral(outp[1].Anchor, center, right), Lateral(outp[2].Anchor, center, right));
            Assert.AreEqual(0f, Lateral(outp[0].Anchor, center, right) + Lateral(outp[2].Anchor, center, right), 1e-2f);
        }

        [Test]
        public void ArmyColumn_IsSingleFileBehindEachOther()
        {
            var sim = ThreeOwnFlat();
            var outp = new List<ArmyPlacement>();
            Assert.IsTrue(ArmyFormationPlanner.Build(sim, new[] { 0, 1, 2 }, ArmyFormation.Column, outp));
            Vector3 center = Vector3.zero;
            Vector3 right = new Vector3(1, 0, 0);
            Vector3 fwd = new Vector3(0, 0, 1);
            for (int i = 0; i < outp.Count; i++)
                Assert.AreEqual(0f, Lateral(outp[i].Anchor, center, right), 1e-3f);
            Assert.Less(Forward(outp[0].Anchor, center, fwd), Forward(outp[1].Anchor, center, fwd));
            Assert.Less(Forward(outp[1].Anchor, center, fwd), Forward(outp[2].Anchor, center, fwd));
        }

        [Test]
        public void ArmyWedge_CentreLeadsTheWings()
        {
            var sim = ThreeOwnFlat();
            var outp = new List<ArmyPlacement>();
            Assert.IsTrue(ArmyFormationPlanner.Build(sim, new[] { 0, 1, 2 }, ArmyFormation.Wedge, outp));
            Vector3 fwd = new Vector3(0, 0, 1);
            float centre = Forward(outp[1].Anchor, Vector3.zero, fwd);
            Assert.Greater(centre, Forward(outp[0].Anchor, Vector3.zero, fwd));
            Assert.Greater(centre, Forward(outp[2].Anchor, Vector3.zero, fwd));
        }

        [Test]
        public void ArmyDoubleLine_HasTwoRanks()
        {
            var sim = ThreeOwnFlat();
            var outp = new List<ArmyPlacement>();
            Assert.IsTrue(ArmyFormationPlanner.Build(sim, new[] { 0, 1, 2 }, ArmyFormation.DoubleLine, outp));
            Vector3 fwd = new Vector3(0, 0, 1);
            float f0 = Forward(outp[0].Anchor, Vector3.zero, fwd);
            float f1 = Forward(outp[1].Anchor, Vector3.zero, fwd);
            float f2 = Forward(outp[2].Anchor, Vector3.zero, fwd);
            // Two ranks: two equal front values and one distinct rear value.
            Assert.AreEqual(f0, f1, 1e-3f);
            Assert.Less(f2, f0 - 0.5f);
        }

        [Test]
        public void ArmyPlanner_FiltersEnemyDeadDuplicateAndInvalidIds()
        {
            var t = FlatTerrain();
            var sim = new BattleSimulation();
            sim.Setup(Def(6, 3, 1), new[]
            {
                new FormationSpec { Team = 0 },
                new FormationSpec { Team = 1 },
                new FormationSpec { Team = 0 },
            }, t);
            var dead = sim.FormationSystem.Formations[2];
            for (int i = 0; i < dead.MemberCount; i++) sim.Soldiers.Kill(dead.MemberStart + i);

            var outp = new List<ArmyPlacement>();
            Assert.IsTrue(ArmyFormationPlanner.Build(sim, new[] { 0, 0, 1, 2, 99 }, ArmyFormation.Line, outp));
            Assert.AreEqual(1, outp.Count);
            Assert.AreEqual(0, outp[0].FormationId);
        }

        [Test]
        public void PlannersAcceptTeamOnePlayer()
        {
            var t = FlatTerrain();
            var sim = new BattleSimulation();
            sim.Setup(Def(6, 3, 1), new[]
            {
                new FormationSpec { Anchor = new Vector3(0, 0, 0), Team = 0 },
                new FormationSpec { Anchor = new Vector3(-4, 0, 0), Team = 1 },
                new FormationSpec { Anchor = new Vector3(4, 0, 0), Team = 1 },
            }, t);

            var move = new List<FormationPlacement>();
            Assert.IsTrue(FormationOrderPlanner.Build(sim, new[] { 1, 2 },
                new Vector3(10, 0, 10), new Vector3(10, 0, 10), false, false,
                Vector2.zero, Vector2.zero, move, null, 1));
            Assert.AreEqual(2, move.Count);

            var army = new List<ArmyPlacement>();
            Assert.IsTrue(ArmyFormationPlanner.Build(sim, new[] { 1, 2 }, ArmyFormation.Line, army,
                ArmyFormationPlanner.DefaultGap, null, null, 1));
            Assert.AreEqual(2, army.Count);

            var rotated = new List<ArmyPlacement>();
            Assert.IsTrue(ArmyFormationPlanner.RotateGroup(sim, new[] { 1, 2 }, Mathf.PI * 0.5f,
                rotated, null, 1));
            Assert.AreEqual(2, rotated.Count);
        }

        [Test]
        public void RotateGroup_OrbitsAnchorsAndPreservesShape()
        {
            var sim = ThreeOwnFlat();
            var outp = new List<ArmyPlacement>();
            float before01 = Vector3.Distance(sim.FormationSystem.Formations[0].Anchor,
                sim.FormationSystem.Formations[1].Anchor);
            Assert.IsTrue(ArmyFormationPlanner.RotateGroup(sim, new[] { 0, 1, 2 }, Mathf.PI * 0.5f, outp));
            Assert.AreEqual(3, outp.Count);

            Vector3 center = Vector3.zero;
            // Centroid stays at the rotation centre.
            Vector3 centroid = (outp[0].Anchor + outp[1].Anchor + outp[2].Anchor) / 3f;
            Assert.Less(centroid.magnitude, 1e-3f);
            // Distances are preserved.
            float after01 = Vector3.Distance(outp[0].Anchor, outp[1].Anchor);
            Assert.AreEqual(before01, after01, 1e-3f);
            // Yaw advanced by exactly +90 degrees.
            Assert.AreEqual(Mathf.PI * 0.5f, outp[1].Yaw, 1e-3f);
            // +X anchor rotated to -Z for +90 yaw.
            Assert.Less(outp[2].Anchor.z, -3.9f);
        }
    }
}
