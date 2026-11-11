using System.Collections.Generic;
using UnityEngine;
using AncientWarfare.Data;

namespace AncientWarfare.Sim
{
    // Battlefield structures (trees, rocks, walls, towers, bridges, fords, ruins) stored as a
    // flat SoA for cheap iteration. At setup, blocking structures stamp BattleTerrain's blocked
    // mask; cover structures register cover regions; fords/bridges stamp a passable FORD surface.
    // The sim never sees a structure node — only blocked cells, CoverFactorAt(world) and KindCount.
    // Ported from structure_store.gd.
    public class StructureStore
    {
        public List<Vector2> Positions = new List<Vector2>();
        public List<float> Radii = new List<float>();
        public List<Vector2> RectHalfExtents = new List<Vector2>();
        public List<float> Heights = new List<float>();
        public List<float> CoverFactors = new List<float>();
        public List<float> CoverRadii = new List<float>();
        public List<int> Kinds = new List<int>();
        public List<int> Shapes = new List<int>();
        public List<bool> BlocksPassability = new List<bool>();
        public int Count = 0;

        public BattleTerrain Terrain = null;
        public TerrainEffects Effects = null;

        public void Bind(BattleTerrain t, TerrainEffects e)
        {
            Terrain = t;
            Effects = e;
        }

        public void Add(BattlefieldDefinition.Structure def)
        {
            if (def == null) return;
            bool circle = def.Shape == BattlefieldDefinition.Structure.StructureShape.Circle;
            Positions.Add(def.Position);
            Radii.Add(circle ? def.Radius : 0f);
            RectHalfExtents.Add(circle ? Vector2.zero : def.RectHalfExtent);
            Heights.Add(def.Height);
            CoverFactors.Add(def.CoverFactor);
            CoverRadii.Add(def.CoverRadius);
            Kinds.Add((int)def.Kind);
            Shapes.Add((int)def.Shape);
            BlocksPassability.Add(def.BlocksPassability);
            Count++;

            if (Terrain != null && def.BlocksPassability)
            {
                if (circle)
                    Terrain.BlockCircle(def.Position, def.Radius);
                else
                    Terrain.BlockRect(def.Position - def.RectHalfExtent, def.Position + def.RectHalfExtent);
            }

            bool isFord = def.Kind == BattlefieldDefinition.Structure.StructureKind.FordMarker
                || def.Kind == BattlefieldDefinition.Structure.StructureKind.Bridge;
            if (Effects != null && isFord)
                StampFord(def, true);
        }

        // Fords/bridges clear the blocked mask under their footprint and stamp a FORD surface so
        // soldiers can cross water there. The only structure that un-blocks terrain.
        private void StampFord(BattlefieldDefinition.Structure def, bool clearBlocked)
        {
            if (Terrain == null || Effects == null) return;
            float cs = Terrain.CellSize();
            int n = Terrain.GridSize;
            Vector2 gc = Terrain.WorldToGrid(def.Position);
            int cxMin, cxMax, czMin, czMax;
            if (def.Shape == BattlefieldDefinition.Structure.StructureShape.Circle)
            {
                int rCells = Mathf.Max(1, Mathf.CeilToInt(def.Radius / cs));
                cxMin = Mathf.Clamp((int)gc.x - rCells, 0, n - 1);
                cxMax = Mathf.Clamp((int)gc.x + rCells, 0, n - 1);
                czMin = Mathf.Clamp((int)gc.y - rCells, 0, n - 1);
                czMax = Mathf.Clamp((int)gc.y + rCells, 0, n - 1);
            }
            else
            {
                int hxCells = Mathf.Max(1, Mathf.CeilToInt(def.RectHalfExtent.x / cs));
                int hzCells = Mathf.Max(1, Mathf.CeilToInt(def.RectHalfExtent.y / cs));
                cxMin = Mathf.Clamp((int)gc.x - hxCells, 0, n - 1);
                cxMax = Mathf.Clamp((int)gc.x + hxCells, 0, n - 1);
                czMin = Mathf.Clamp((int)gc.y - hzCells, 0, n - 1);
                czMax = Mathf.Clamp((int)gc.y + hzCells, 0, n - 1);
            }
            int ford = (int)BattlefieldDefinition.SurfaceType.Ford;
            for (int gz = czMin; gz <= czMax; gz++)
            {
                for (int gx = cxMin; gx <= cxMax; gx++)
                {
                    int idx = gz * n + gx;
                    if (clearBlocked) Terrain.Blocked[idx] = 0;
                    Effects.Surfaces[idx] = (byte)ford;
                }
            }
        }

        // Aggregated minimum cover factor over all structures whose cover radius contains world.
        // 1 = no cover, <1 = protected.
        public float CoverFactorAt(Vector2 world)
        {
            float best = 1f;
            for (int i = 0; i < Count; i++)
            {
                float coverR = CoverRadii[i];
                if (coverR <= 0f) continue;
                float d;
                if (Shapes[i] == (int)BattlefieldDefinition.Structure.StructureShape.Circle)
                {
                    d = Vector2.Distance(world, Positions[i]) - Radii[i];
                }
                else
                {
                    Vector2 p = Positions[i];
                    Vector2 he = RectHalfExtents[i];
                    float dx = Mathf.Max(Mathf.Abs(world.x - p.x) - he.x, 0f);
                    float dy = Mathf.Max(Mathf.Abs(world.y - p.y) - he.y, 0f);
                    d = Mathf.Sqrt(dx * dx + dy * dy);
                }
                if (d <= coverR && CoverFactors[i] < best)
                    best = CoverFactors[i];
            }
            return best;
        }

        public int KindCount(int kind)
        {
            int n = 0;
            for (int i = 0; i < Count; i++)
                if (Kinds[i] == kind) n++;
            return n;
        }
    }
}