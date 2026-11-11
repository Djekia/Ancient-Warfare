using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using AncientWarfare.Sim;

namespace AncientWarfare.Tests
{
    public class FoundationTests
    {
        [Test]
        public void SimRandom_IsDeterministic()
        {
            var a = new SimRandom(12345);
            var b = new SimRandom(12345);
            for (int i = 0; i < 1000; i++)
                Assert.AreEqual(a.NextFloat(), b.NextFloat());
        }

        [Test]
        public void SimRandom_FloatInRange()
        {
            var r = new SimRandom(7);
            for (int i = 0; i < 10000; i++)
            {
                float f = r.NextFloat();
                Assert.GreaterOrEqual(f, 0f);
                Assert.Less(f, 1f);
            }
        }

        [Test]
        public void SoldierStore_SpawnAndTombstone()
        {
            var s = new SoldierStore();
            int id0 = s.Spawn(0, 0, new Vector3(1, 0, 2), 100f, 60f);
            int id1 = s.Spawn(0, 1, new Vector3(3, 0, 4), 110f, 70f);
            Assert.AreEqual(0, id0);
            Assert.AreEqual(1, id1);
            Assert.AreEqual(2, s.Count);
            Assert.AreEqual(100f, s.Hp[0]);
            Assert.AreEqual(70f, s.Morale[1]);
            Assert.AreEqual((int)SoldierState.Forming, s.States[0]);

            s.SnapshotPrevious();
            s.Positions[0] = new Vector3(9, 0, 9);
            Assert.AreEqual(new Vector3(1, 0, 2), s.PrevPositions[0]);

            s.Kill(0);
            Assert.IsFalse(s.IsAlive(0));
            Assert.IsTrue(s.IsAlive(1));
            Assert.AreEqual(2, s.Count); // tombstone: index stays
        }

        [Test]
        public void SoldierStore_GrowsBeyondInitialCapacity()
        {
            var s = new SoldierStore();
            for (int i = 0; i < 1000; i++) s.Spawn(0, i, Vector3.zero, 100f, 60f);
            Assert.AreEqual(1000, s.Count);
            Assert.AreEqual(999, s.SlotIndices[999]);
        }

        [Test]
        public void Grid_NeighborSetMatchesBruteForce()
        {
            var r = new SimRandom(42);
            var positions = new Vector3[200];
            for (int i = 0; i < positions.Length; i++)
                positions[i] = new Vector3(r.Range(-25f, 25f), 0f, r.Range(-25f, 25f));
            var grid = new SpatialHashGrid(2f);
            grid.Rebuild(positions, positions.Length);
            var buf = new List<int>();
            float radius = 1.5f;
            for (int q = 0; q < positions.Length; q++)
            {
                grid.QueryNeighbors(positions[q], radius, buf);
                var set = new HashSet<int>(buf);
                for (int j = 0; j < positions.Length; j++)
                {
                    float d = Vector3.Distance(positions[q], positions[j]);
                    if (d <= radius)
                        Assert.IsTrue(set.Contains(j), $"missing neighbor {j} for query {q}");
                }
            }
        }

        [Test]
        public void FormationLayout_LineCountAndCentering()
        {
            var off = FormationLayout.Line(20, 10, 1.2f);
            Assert.AreEqual(20, off.Length);
            float sumX = 0f;
            foreach (var o in off) sumX += o.x;
            Assert.AreEqual(0f, sumX, 1e-4f); // centered in X
        }

        [Test]
        public void FormationLayout_WedgeHasSingleTip()
        {
            var off = FormationLayout.Wedge(10, 1.0f);
            Assert.AreEqual(10, off.Length);
            // front-most row (max y) is a single tip slot at x=0
            float maxY = float.NegativeInfinity;
            foreach (var o in off) if (o.y > maxY) maxY = o.y;
            int tipCount = 0;
            foreach (var o in off) if (Mathf.Approximately(o.y, maxY)) tipCount++;
            Assert.AreEqual(1, tipCount);
        }

        [Test]
        public void FormationLayout_SquareAndLooseCounts()
        {
            Assert.AreEqual(16, FormationLayout.Square(16, 1f).Length);
            Assert.AreEqual(12, FormationLayout.Loose(12, 6, 1f).Length);
            Assert.AreEqual(8, FormationLayout.Column(8, 1f).Length);
        }
    }
}