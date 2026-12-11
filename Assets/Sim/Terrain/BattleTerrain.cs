using UnityEngine;

namespace AncientWarfare.Sim
{
    // Heightfield terrain: height / slope / passability sampling. Pure data + math (no
    // scene nodes), so it runs headless and stays deterministic.
    // Ported from battle_terrain.gd.
    public class BattleTerrain
    {
        // Movement clearance (world units): dilates blocked cells so soldier bodies stay
        // outside the visual obstacle edge. Used by steering + slot projection.
        public const float AgentClearance = 1.2f;

        public float HalfExtent = 200f; // world spans [-200, +200] on X and Z
        public int GridSize = 401; // vertices per side (400 cells, 1 m each)
        public float MaxPassableSlope = 40f * Mathf.Deg2Rad;
        public float[] Heights; // row-major: index = gz * grid_size + gx
        public byte[] Blocked;

        private float _cellSize = 1f;
        private float _invCellSize = 1f;
        private bool _hasSlopes = false;

        // Cached agent-clearance passability, rebuilt only when the heightfield or blockers
        // change. A* used to run a 3x3 clearance test plus a slope sample per node, which made
        // a 600-node path cost 10-15 ms; one array lookup makes the same path sub-millisecond.
        private byte[] _passable;
        private int _passableVersion = -1;
        public int PassabilityVersion { get; private set; }

        public void MarkPassabilityChanged() => PassabilityVersion++;

        public BattleTerrain()
        {
            Heights = new float[GridSize * GridSize];
            Blocked = new byte[GridSize * GridSize];
            UpdateMetrics();
        }

        private void UpdateMetrics()
        {
            _cellSize = (2f * HalfExtent) / Mathf.Max(1f, GridSize - 1);
            _invCellSize = _cellSize > 0f ? 1f / _cellSize : 1f;
        }

        // Initialize heightfield: flat ground at y=0.
        public void SetFlat()
        {
            System.Array.Clear(Heights, 0, Heights.Length);
            _hasSlopes = false;
            MarkPassabilityChanged();
        }

        public float CellSize() => _cellSize;

        public Vector2 GridToWorldXZ(int gx, int gz)
            => new Vector2(-HalfExtent + gx * _cellSize, -HalfExtent + gz * _cellSize);

        public Vector2 WorldToGrid(Vector2 world)
            => new Vector2((world.x + HalfExtent) * _invCellSize, (world.y + HalfExtent) * _invCellSize);

        public void SetHeight(int gx, int gz, float h)
        {
            Heights[gz * GridSize + gx] = h;
            if (Mathf.Abs(h) > 0.0001f)
                _hasSlopes = true;
            MarkPassabilityChanged();
        }

        public void GenerateHills(int seed, float amplitude = 2f)
        {
            _hasSlopes = true;
            var rng = new System.Random(seed);
            var fx = new float[4];
            var fz = new float[4];
            var px = new float[4];
            var pz = new float[4];
            var amp = new float[4];
            for (int i = 0; i < 4; i++)
            {
                fx[i] = (float)(0.06 + rng.NextDouble() * 0.10);
                fz[i] = (float)(0.06 + rng.NextDouble() * 0.10);
                px[i] = (float)(rng.NextDouble() * System.Math.PI * 2);
                pz[i] = (float)(rng.NextDouble() * System.Math.PI * 2);
                amp[i] = (float)(0.4 + rng.NextDouble() * 0.6);
            }
            var cs = CellSize();
            for (int gz = 0; gz < GridSize; gz++)
            {
                var wz = -HalfExtent + gz * cs;
                for (int gx = 0; gx < GridSize; gx++)
                {
                    var wx = -HalfExtent + gx * cs;
                    var h = 0f;
                    for (int i = 0; i < 4; i++)
                    {
                        h += amp[i] * (float)(System.Math.Sin(wx * fx[i] + px[i]) * System.Math.Cos(wz * fz[i] + pz[i]));
                    }
                    Heights[gz * GridSize + gx] = h * amplitude * 0.5f;
                }
            }
            MarkPassabilityChanged();
        }

        public float SampleHeight(Vector2 world)
        {
            var g = WorldToGrid(world);
            var gx = Mathf.Clamp(g.x, 0f, GridSize - 1);
            var gz = Mathf.Clamp(g.y, 0f, GridSize - 1);
            var x0 = Mathf.FloorToInt(gx);
            var z0 = Mathf.FloorToInt(gz);
            var x1 = Mathf.Min(x0 + 1, GridSize - 1);
            var z1 = Mathf.Min(z0 + 1, GridSize - 1);
            var fx = gx - x0;
            var fz = gz - z0;
            var h00 = Heights[z0 * GridSize + x0];
            var h10 = Heights[z0 * GridSize + x1];
            var h01 = Heights[z1 * GridSize + x0];
            var h11 = Heights[z1 * GridSize + x1];
            return Mathf.Lerp(Mathf.Lerp(h00, h10, fx), Mathf.Lerp(h01, h11, fx), fz);
        }

        public Vector3 SampleNormal(Vector2 world)
        {
            var e = CellSize();
            var hl = SampleHeight(world + new Vector2(-e, 0f));
            var hr = SampleHeight(world + new Vector2(e, 0f));
            var hd = SampleHeight(world + new Vector2(0f, -e));
            var hu = SampleHeight(world + new Vector2(0f, e));
            return new Vector3(hl - hr, 2f * e, hd - hu).normalized;
        }

        public float SampleSlope(Vector2 world)
        {
            var n = SampleNormal(world);
            return Mathf.Acos(Mathf.Clamp(n.y, -1f, 1f));
        }

        public bool BlockedAt(Vector2 world)
        {
            var g = WorldToGrid(world);
            var gx = Mathf.Clamp(Mathf.RoundToInt(g.x), 0, GridSize - 1);
            var gz = Mathf.Clamp(Mathf.RoundToInt(g.y), 0, GridSize - 1);
            return Blocked[gz * GridSize + gx] != 0;
        }

        public bool IsPassable(Vector2 world, float clearance = 0f)
        {
            if (_hasSlopes && SampleSlope(world) > MaxPassableSlope)
                return false;
            if (clearance <= 0f)
                return !BlockedAt(world);
            var g = WorldToGrid(world);
            var gx = Mathf.RoundToInt(g.x);
            var gz = Mathf.RoundToInt(g.y);
            var cs = _cellSize;
            var cells = Mathf.Max(1, Mathf.CeilToInt(clearance * _invCellSize));
            var clearanceSq = clearance * clearance;
            for (var dz = -cells; dz <= cells; dz++)
            {
                for (var dx = -cells; dx <= cells; dx++)
                {
                    var cx = Mathf.Clamp(gx + dx, 0, GridSize - 1);
                    var cz = Mathf.Clamp(gz + dz, 0, GridSize - 1);
                    if (Blocked[cz * GridSize + cx] != 0)
                    {
                        var vwx = -HalfExtent + (float)cx * cs - world.x;
                        var vwz = -HalfExtent + (float)cz * cs - world.y;
                        if (vwx * vwx + vwz * vwz <= clearanceSq)
                            return false;
                    }
                }
            }
            return true;
        }

        public void BlockRect(Vector2 minWorld, Vector2 maxWorld)
        {
            var cs = CellSize();
            for (int gz = 0; gz < GridSize; gz++)
            {
                var wz = -HalfExtent + gz * cs;
                if (wz < minWorld.y || wz > maxWorld.y)
                    continue;
                for (int gx = 0; gx < GridSize; gx++)
                {
                    var wx = -HalfExtent + gx * cs;
                    if (wx >= minWorld.x && wx <= maxWorld.x)
                        Blocked[gz * GridSize + gx] = 1;
                }
            }
            MarkPassabilityChanged();
        }

        public void BlockCircle(Vector2 center, float radius)
        {
            var cs = CellSize();
            for (int gz = 0; gz < GridSize; gz++)
            {
                var wz = -HalfExtent + gz * cs;
                for (int gx = 0; gx < GridSize; gx++)
                {
                    var wx = -HalfExtent + gx * cs;
                    if (Vector2.Distance(new Vector2(wx, wz), center) <= radius)
                        Blocked[gz * GridSize + gx] = 1;
                }
            }
            MarkPassabilityChanged();
        }

        public void ClearBlocked()
        {
            Blocked = new byte[Blocked.Length];
            MarkPassabilityChanged();
        }

        // One array lookup per A* node. The grid dilates blockers by AgentClearance and rejects
        // slopes over MaxPassableSlope, matching IsPassable(world, AgentClearance).
        public bool IsPassableCell(int gx, int gz)
        {
            EnsurePassableGrid();
            return _passable[gz * GridSize + gx] != 0;
        }

        // Build the grid during battle setup instead of on the first order, so the one-time
        // ~15 ms bake does not land as a hitch when the armies first move.
        public void WarmPassabilityGrid() => EnsurePassableGrid();

        private void EnsurePassableGrid()
        {
            if (_passable != null && _passableVersion == PassabilityVersion) return;
            int n = GridSize;
            if (_passable == null || _passable.Length != n * n) _passable = new byte[n * n];
            else System.Array.Clear(_passable, 0, _passable.Length);
            int r = Mathf.Max(1, Mathf.CeilToInt(AgentClearance / Mathf.Max(0.0001f, _cellSize)));
            float clearanceSq = AgentClearance * AgentClearance;
            float inv2Cell = 1f / (2f * _cellSize);
            for (int gz = 0; gz < n; gz++)
            {
                for (int gx = 0; gx < n; gx++)
                {
                    bool blockedNear = false;
                    for (int dz = -r; dz <= r && !blockedNear; dz++)
                    {
                        int cz = Mathf.Clamp(gz + dz, 0, n - 1);
                        for (int dx = -r; dx <= r; dx++)
                        {
                            int cx = Mathf.Clamp(gx + dx, 0, n - 1);
                            if (Blocked[cz * n + cx] == 0) continue;
                            float wx = (cx - gx) * _cellSize;
                            float wz = (cz - gz) * _cellSize;
                            if (wx * wx + wz * wz <= clearanceSq) { blockedNear = true; break; }
                        }
                    }
                    if (blockedNear) continue;
                    if (_hasSlopes)
                    {
                        int xm = Mathf.Max(0, gx - 1), xp = Mathf.Min(n - 1, gx + 1);
                        int zm = Mathf.Max(0, gz - 1), zp = Mathf.Min(n - 1, gz + 1);
                        float dhx = (Heights[gz * n + xp] - Heights[gz * n + xm]) * inv2Cell;
                        float dhz = (Heights[zp * n + gx] - Heights[zm * n + gx]) * inv2Cell;
                        if (Mathf.Atan(Mathf.Sqrt(dhx * dhx + dhz * dhz)) > MaxPassableSlope) continue;
                    }
                    _passable[gz * n + gx] = 1;
                }
            }
            _passableVersion = PassabilityVersion;
        }

        public Vector2 ClampToBounds(Vector2 world, float margin = 0f)
        {
            var lim = Mathf.Max(0f, HalfExtent - margin);
            return new Vector2(Mathf.Clamp(world.x, -lim, lim), Mathf.Clamp(world.y, -lim, lim));
        }

        public Vector2 NearestPassable(Vector2 world, float maxRadius = 12f, float clearance = 0f)
        {
            var w = ClampToBounds(world);
            if (IsPassable(w, clearance))
                return w;
            var step = CellSize();
            var rings = Mathf.CeilToInt(maxRadius / step);
            for (int r = 1; r <= rings; r++)
            {
                var rad = (float)r * step;
                var best = w;
                var bestD = float.PositiveInfinity;
                for (int k = 0; k < 16; k++)
                {
                    var ang = System.Math.PI * 2 * (float)k / 16f;
                    var p = ClampToBounds(world + new Vector2((float)(System.Math.Cos(ang)), (float)(System.Math.Sin(ang))) * rad);
                    if (IsPassable(p, clearance))
                    {
                        var d = Vector2.Distance(p, world);
                        if (d < bestD)
                        {
                            bestD = d;
                            best = p;
                        }
                    }
                }
                if (bestD < float.PositiveInfinity)
                    return best;
            }
            return w;
        }
    }
}
