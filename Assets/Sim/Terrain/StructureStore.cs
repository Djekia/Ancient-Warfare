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
        // Siege gate state, indexed by structure index. Non-gates keep zero health.
        public List<float> GateHealth = new List<float>();
        public List<float> GateMaxHealth = new List<float>();
        public List<bool> GateBreached = new List<bool>();
        public List<int> GateBreachedBy = new List<int>();
        // Wall / Tower garrison owner: formation id currently mounted on this structure (-1 = empty).
        public List<int> GarrisonOwner = new List<int>();
        public int GateCount = 0;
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
            bool isGate = def.Kind == BattlefieldDefinition.Structure.StructureKind.Gate;
            float health = isGate ? Mathf.Max(1f, def.GateHealth) : 0f;
            GateHealth.Add(health);
            GateMaxHealth.Add(health);
            GateBreached.Add(false);
            GateBreachedBy.Add(-1);
            GarrisonOwner.Add(-1);
            if (isGate) GateCount++;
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
                // One extra ring: BlockedAt/IsPassable resolve a world point to its NEAREST
                // cell center, so a point just inside the crossing edge can land in the
                // adjacent (still water-blocked) cell. The margin keeps the whole crossing
                // footprint walkable at any field scale, not just its interior cells.
                cxMin = Mathf.Clamp((int)gc.x - hxCells - 1, 0, n - 1);
                cxMax = Mathf.Clamp((int)gc.x + hxCells + 1, 0, n - 1);
                czMin = Mathf.Clamp((int)gc.y - hzCells - 1, 0, n - 1);
                czMax = Mathf.Clamp((int)gc.y + hzCells + 1, 0, n - 1);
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
            if (clearBlocked) Terrain.MarkPassabilityChanged();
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

        // ---- siege gates --------------------------------------------------

        public bool IsGate(int index) => index >= 0 && index < Count && GateMaxHealth[index] > 0f;
        public bool IsBreached(int index) => IsGate(index) && GateBreached[index];
        public int BreachedCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Count; i++) if (GateBreached[i]) n++;
                return n;
            }
        }
        public bool AnyBreach => BreachedCount > 0;

        // Nearest intact gate whose authored footprint is within `reach` of the point. Selected
        // formations use this to turn a right-click near a gate into an assault order.
        public int GateIndexAt(Vector2 world, float reach)
        {
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                if (!IsGate(i) || GateBreached[i]) continue;
                Vector2 p = Positions[i];
                Vector2 he = RectHalfExtents[i];
                float dx = Mathf.Max(Mathf.Abs(world.x - p.x) - he.x, 0f);
                float dz = Mathf.Max(Mathf.Abs(world.y - p.y) - he.y, 0f);
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d <= reach && d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public Vector2 GatePosition(int index) => index >= 0 && index < Count ? Positions[index] : Vector2.zero;

        // ---- wall & tower garrisons (ranged units) -------------------------

        public bool IsMountable(int index)
        {
            if (index < 0 || index >= Count) return false;
            var k = (BattlefieldDefinition.Structure.StructureKind)Kinds[index];
            return k == BattlefieldDefinition.Structure.StructureKind.Wall
                || k == BattlefieldDefinition.Structure.StructureKind.Palisade
                || k == BattlefieldDefinition.Structure.StructureKind.Tower;
        }

        public bool IsTower(int index)
            => index >= 0 && index < Count
               && Kinds[index] == (int)BattlefieldDefinition.Structure.StructureKind.Tower;

        public int MountableIndexAt(Vector2 world, float reach, int allowFormationId = -1)
        {
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < Count; i++)
            {
                if (!IsMountable(i)) continue;
                int owner = GarrisonOwner[i];
                if (owner >= 0 && owner != allowFormationId) continue;
                Vector2 p = Positions[i];
                Vector2 he = RectHalfExtents[i];
                float dx = Mathf.Max(Mathf.Abs(world.x - p.x) - he.x, 0f);
                float dz = Mathf.Max(Mathf.Abs(world.y - p.y) - he.y, 0f);
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d <= reach && d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        public Vector3 GarrisonTopCenter(int index)
        {
            if (index < 0 || index >= Count) return Vector3.zero;
            Vector2 p = Positions[index];
            float gy = Terrain != null ? Terrain.SampleHeight(p) : 0f;
            float h = Heights[index];
            float topOffset = IsTower(index) ? h * 0.86f : h * 0.83f;
            return new Vector3(p.x, gy + topOffset, p.y);
        }

        // Safe passable ground point beside a wall/tower (preferring the side toward `towards`).
        public Vector2 SafeDismountPoint(int index, Vector2 towards)
        {
            if (index < 0 || index >= Count) return towards;
            Vector2 p = Positions[index];
            Vector2 he = RectHalfExtents[index];
            Vector2 dir = towards - p;
            if (dir.sqrMagnitude < 0.01f) dir = Vector2.left;
            dir.Normalize();
            float clear = Mathf.Max(he.x, he.y) + 3.2f;
            Vector2 candidate = p + dir * clear;
            if (Terrain != null) return Terrain.NearestPassable(candidate, 18f, 1.5f);
            return candidate;
        }

        // Drain gate integrity. Reaching zero clears the blocker cells in the gate footprint and
        // records which team opened the breach. No RNG: assault damage is deterministic.
        public bool DamageGate(int index, float amount, int team)
        {
            if (!IsGate(index) || GateBreached[index] || amount <= 0f) return false;
            GateHealth[index] = Mathf.Max(0f, GateHealth[index] - amount);
            if (GateHealth[index] > 0f) return false;
            GateBreached[index] = true;
            GateBreachedBy[index] = team;
            ClearBlockedRect(Positions[index] - RectHalfExtents[index],
                Positions[index] + RectHalfExtents[index]);
            return true;
        }

        private void ClearBlockedRect(Vector2 minWorld, Vector2 maxWorld)
        {
            if (Terrain == null) return;
            float cs = Terrain.CellSize();
            int n = Terrain.GridSize;
            for (int gz = 0; gz < n; gz++)
            {
                float wz = -Terrain.HalfExtent + gz * cs;
                if (wz < minWorld.y || wz > maxWorld.y) continue;
                for (int gx = 0; gx < n; gx++)
                {
                    float wx = -Terrain.HalfExtent + gx * cs;
                    if (wx < minWorld.x || wx > maxWorld.x) continue;
                    Terrain.Blocked[gz * n + gx] = 0;
                }
            }
            Terrain.MarkPassabilityChanged();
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