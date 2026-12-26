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

        // Cached agent-clearance passability + 4-connected region ids, rebuilt only when the
        // heightfield or blockers change. Region ids let NavQuery reject unreachable targets
        // (e.g. across intact city walls or unbridged rivers) in O(1) with 0 A* expansions.
        private byte[] _passable;
        private int[] _regions;
        private int[] _bfsQueue;
        private int _passableVersion = -1;
        public int PassabilityVersion { get; private set; }

        private static readonly Vector2[] RingDirs16 = BuildRingDirs16();

        private static Vector2[] BuildRingDirs16()
        {
            var dirs = new Vector2[16];
            for (int k = 0; k < 16; k++)
            {
                double ang = System.Math.PI * 2.0 * k / 16.0;
                dirs[k] = new Vector2((float)System.Math.Cos(ang), (float)System.Math.Sin(ang));
            }
            return dirs;
        }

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

        private bool ExceedsMaxSlope(Vector2 world)
        {
            float e = _cellSize;
            float inv2e = 0.5f * _invCellSize;
            float dhx = (SampleHeight(new Vector2(world.x - e, world.y)) - SampleHeight(new Vector2(world.x + e, world.y))) * inv2e;
            float dhz = (SampleHeight(new Vector2(world.x, world.y - e)) - SampleHeight(new Vector2(world.x, world.y + e))) * inv2e;
            float tanMax = Mathf.Tan(MaxPassableSlope);
            return dhx * dhx + dhz * dhz > tanMax * tanMax;
        }

        public bool IsPassable(Vector2 world, float clearance = 0f)
        {
            if (clearance <= 0f)
            {
                if (BlockedAt(world)) return false;
                return !_hasSlopes || !ExceedsMaxSlope(world);
            }
            var g = WorldToGrid(world);
            var gx = Mathf.RoundToInt(g.x);
            var gz = Mathf.RoundToInt(g.y);
            var cs = _cellSize;
            var cells = Mathf.Max(1, Mathf.CeilToInt(clearance * _invCellSize));
            var clearanceSq = clearance * clearance;
            for (var dz = -cells; dz <= cells; dz++)
            {
                var cz = Mathf.Clamp(gz + dz, 0, GridSize - 1);
                var row = cz * GridSize;
                for (var dx = -cells; dx <= cells; dx++)
                {
                    var cx = Mathf.Clamp(gx + dx, 0, GridSize - 1);
                    if (Blocked[row + cx] != 0)
                    {
                        var vwx = -HalfExtent + (float)cx * cs - world.x;
                        var vwz = -HalfExtent + (float)cz * cs - world.y;
                        if (vwx * vwx + vwz * vwz <= clearanceSq)
                            return false;
                    }
                }
            }
            if (_hasSlopes && ExceedsMaxSlope(world))
                return false;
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

        // Connected-component id for a grid cell (0 = impassable, >= 1 = passable region).
        // Uses 4-connected components matching NavQuery's corner-guarded movement rules.
        public int RegionOfCell(int gx, int gz)
        {
            EnsurePassableGrid();
            return _regions[gz * GridSize + gx];
        }

        // Build the grid during battle setup instead of on the first order, so the one-time
        // ~15 ms bake does not land as a hitch when the armies first move.
        public void WarmPassabilityGrid() => EnsurePassableGrid();

        private void EnsurePassableGrid()
        {
            if (_passable != null && _passableVersion == PassabilityVersion) return;
            int n = GridSize;
            int total = n * n;
            if (_passable == null || _passable.Length != total) _passable = new byte[total];
            else System.Array.Clear(_passable, 0, total);
            int r = Mathf.Max(1, Mathf.CeilToInt(AgentClearance / Mathf.Max(0.0001f, _cellSize)));
            float clearanceSq = AgentClearance * AgentClearance;
            float inv2Cell = 1f / (2f * _cellSize);
            float tanMax = Mathf.Tan(MaxPassableSlope);
            float tanMaxSq = tanMax * tanMax;
            for (int gz = 0; gz < n; gz++)
            {
                int row = gz * n;
                for (int gx = 0; gx < n; gx++)
                {
                    bool blockedNear = false;
                    for (int dz = -r; dz <= r && !blockedNear; dz++)
                    {
                        int cz = Mathf.Clamp(gz + dz, 0, n - 1);
                        int crow = cz * n;
                        for (int dx = -r; dx <= r; dx++)
                        {
                            int cx = Mathf.Clamp(gx + dx, 0, n - 1);
                            if (Blocked[crow + cx] == 0) continue;
                            float wx = (cx - gx) * _cellSize;
                            float wz = (cz - gz) * _cellSize;
                            if (wx * wx + wz * wz <= clearanceSq) { blockedNear = true; break; }
                        }
                    }
                    if (blockedNear) continue;
                    if (_hasSlopes)
                    {
                        int xm = gx > 0 ? gx - 1 : 0, xp = gx + 1 < n ? gx + 1 : n - 1;
                        int zm = gz > 0 ? gz - 1 : 0, zp = gz + 1 < n ? gz + 1 : n - 1;
                        float dhx = (Heights[row + xp] - Heights[row + xm]) * inv2Cell;
                        float dhz = (Heights[zp * n + gx] - Heights[zm * n + gx]) * inv2Cell;
                        if (dhx * dhx + dhz * dhz > tanMaxSq) continue;
                    }
                    _passable[row + gx] = 1;
                }
            }
            BuildRegions(n, total);
            _passableVersion = PassabilityVersion;
        }

        private void BuildRegions(int n, int total)
        {
            if (_regions == null || _regions.Length != total) _regions = new int[total];
            else System.Array.Clear(_regions, 0, total);
            if (_bfsQueue == null || _bfsQueue.Length != total) _bfsQueue = new int[total];

            int nextRegion = 0;
            for (int start = 0; start < total; start++)
            {
                if (_passable[start] == 0 || _regions[start] != 0) continue;
                int reg = ++nextRegion;
                _regions[start] = reg;
                int head = 0, tail = 0;
                _bfsQueue[tail++] = start;
                while (head < tail)
                {
                    int cur = _bfsQueue[head++];
                    int cx = cur % n;
                    int cz = cur / n;
                    if (cx > 0)
                    {
                        int ni = cur - 1;
                        if (_passable[ni] != 0 && _regions[ni] == 0) { _regions[ni] = reg; _bfsQueue[tail++] = ni; }
                    }
                    if (cx + 1 < n)
                    {
                        int ni = cur + 1;
                        if (_passable[ni] != 0 && _regions[ni] == 0) { _regions[ni] = reg; _bfsQueue[tail++] = ni; }
                    }
                    if (cz > 0)
                    {
                        int ni = cur - n;
                        if (_passable[ni] != 0 && _regions[ni] == 0) { _regions[ni] = reg; _bfsQueue[tail++] = ni; }
                    }
                    if (cz + 1 < n)
                    {
                        int ni = cur + n;
                        if (_passable[ni] != 0 && _regions[ni] == 0) { _regions[ni] = reg; _bfsQueue[tail++] = ni; }
                    }
                }
            }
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
                var bestD2 = float.PositiveInfinity;
                for (int k = 0; k < 16; k++)
                {
                    var dir = RingDirs16[k];
                    var p = ClampToBounds(new Vector2(world.x + dir.x * rad, world.y + dir.y * rad));
                    if (IsPassable(p, clearance))
                    {
                        float dx = p.x - world.x;
                        float dy = p.y - world.y;
                        float d2 = dx * dx + dy * dy;
                        if (d2 < bestD2)
                        {
                            bestD2 = d2;
                            best = p;
                        }
                    }
                }
                if (bestD2 < float.PositiveInfinity)
                    return best;
            }
            return w;
        }
    }
}
