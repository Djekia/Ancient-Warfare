using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace AncientWarfare.Tests
{
    // Guards the horse-gait re-bake (P5): gaited cavalry assets must carry 16 walk
    // poses whose geometry actually cycles (leg swing), while non-cavalry bakes
    // keep the standard 8-pose walk sampling.
    public class HorseGaitBakeTests
    {
        private static readonly string[] GaitedCavalry =
        {
            "numidian_cavalry", "carthaginian_cavalry", "gallic_cavalry", "gallic_noble_cavalry",
            "companion_cavalry", "thessalian_cavalry", "greek_heavy_cavalry", "parthian_horse_archer",
            "parthian_noble_cavalry", "tarentine_cavalry", "molossian_cavalry", "equites",
            "ptolemaic_companion_cavalry", "companion_lancer", "camel_archer", "scythed_chariot",
        };

        private static byte[] ReadUnitBytes(string unit)
        {
            string path = Path.Combine(Application.dataPath, "Resources", "Units", unit + ".bytes");
            Assert.IsTrue(File.Exists(path), $"missing baked asset {path}");
            return File.ReadAllBytes(path);
        }

        // Returns (idle, walk, attack) pose counts from the AWM1 header.
        private static (int idle, int walk, int attack) HeaderCounts(byte[] data)
        {
            Assert.GreaterOrEqual(data.Length, 7);
            string magic = System.Text.Encoding.ASCII.GetString(data, 0, 4);
            Assert.AreEqual("AWM1", magic);
            return (data[4], data[5], data[6]);
        }

        // Offset of the n-th pose block (0-based across idle+walk+attack in file order).
        private static int PoseBlockOffset(byte[] data, int poseOrdinal)
        {
            int off = 7;
            for (int i = 0; i < poseOrdinal; i++)
            {
                int vertCount = data[off] | (data[off + 1] << 8);
                int indexCount = data[off + 2] | (data[off + 3] << 8) | (data[off + 4] << 16) | (data[off + 5] << 24);
                off += 6 + vertCount * 28 + indexCount * 2;
            }
            return off;
        }

        private static int PoseVertCount(byte[] data, int off) => data[off] | (data[off + 1] << 8);

        [Test]
        public void GaitedCavalry_HasSixteenWalkPoses()
        {
            foreach (string unit in GaitedCavalry)
            {
                var counts = HeaderCounts(ReadUnitBytes(unit));
                Assert.AreEqual(16, counts.walk, $"{unit} must bake 16 walk poses for the gait cycle");
                Assert.AreEqual(4, counts.idle, $"{unit} idle count must stay 4");
                Assert.AreEqual(6, counts.attack, $"{unit} attack count must stay 6");
            }
        }

        [Test]
        public void GaitedCavalry_WalkPosesActuallyCycle()
        {
            byte[] data = ReadUnitBytes("companion_cavalry");
            var counts = HeaderCounts(data);
            int firstWalk = counts.idle;                  // ordinal of walk pose 0
            int midWalk = counts.idle + counts.walk / 2;  // half a stride later: legs swapped
            var a = PosePositions(data, PoseBlockOffset(data, firstWalk));
            var b = PosePositions(data, PoseBlockOffset(data, midWalk));

            // Vertices near the ground are the hooves; a real gait puts them in
            // different places at opposite stride phases while the body matches.
            int moved = 0;
            foreach (var p in a)
            {
                if (p.Item2 < 0.35f && !b.Contains(p)) moved++;
            }
            Assert.Greater(moved, 20,
                $"walk poses 0 and {counts.walk / 2} share ground-level vertices — legs are not cycling");
        }

        // Rounded (x, z, y) position set of one pose block. Vertex counts vary per
        // pose (bake deduplicates by rounded normal), so compare position sets.
        private static HashSet<(int, float, int)> PosePositions(byte[] data, int off)
        {
            int verts = PoseVertCount(data, off);
            var set = new HashSet<(int, float, int)>(verts);
            for (int v = 0; v < verts; v++)
            {
                int p = off + 6 + v * 28;
                float x = BitConverter.ToSingle(data, p);
                float y = BitConverter.ToSingle(data, p + 4);
                float z = BitConverter.ToSingle(data, p + 8);
                set.Add(((int)Math.Round(x * 50f), y, (int)Math.Round(z * 50f)));
            }
            return set;
        }

        [Test]
        public void NonCavalryBake_KeepsStandardWalkDensity()
        {
            var counts = HeaderCounts(ReadUnitBytes("legionary"));
            Assert.AreEqual(8, counts.walk, "infantry bake must keep the standard 8 walk poses");
        }
    }
}
