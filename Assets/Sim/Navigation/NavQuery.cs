using System.Collections.Generic;
using UnityEngine;

namespace AncientWarfare.Sim
{
    // Anchor-only navigation: wraps pathfinding over the terrain heightfield.
    // Pure data + math (no NavigationServer), deterministic and headless-testable.
    // Contract: Vector3[] GetPath(Vector3 from, Vector3 to); nullable/optional.
    public class NavQuery
    {
        public BattleTerrain Terrain;

        // Reused across calls. A* replaces the old full-grid BFS: the AI can issue ~80 path
        // requests per second on the 301x301 field, and flooding the whole grid each time was
        // the main source of micro-hitches. Generation stamps avoid clearing n*n arrays per call.
        private int[] _prev;
        private int[] _stamp;
        private float[] _g;
        private float[] _f;
        private byte[] _closed;
        private int[] _heap;
        private int _heapCount;
        private int _generation;

        // Diagnostic for tests: cells expanded by the most recent search. A* should stay far
        // below the 90k-cell grid on ordinary detours; the old BFS flooded most of the field.
        public int LastExpandedCells { get; private set; }

        // Hard ceiling for a single search. Normal orders get enough room to route through city
        // streets; morale retreats use a much smaller budget because an unreachable flee point
        // used to flood the whole 301x301 grid and stall the tick.
        private const int DefaultMaxExpansions = 30000;
        private int _expansionLimit = DefaultMaxExpansions;
        private readonly List<Vector3> _path = new List<Vector3>();
        private readonly List<Vector3> _smoothed = new List<Vector3>();

        // Keep cardinal ties stable and allow diagonals on open ground.
        private static readonly int[] Dx = { 0, 0, -1, 1, -1, 1, -1, 1 };
        private static readonly int[] Dz = { -1, 1, 0, 0, -1, -1, 1, 1 };

        public NavQuery(BattleTerrain ground = null)
        {
            Terrain = ground;
        }

        public void SetTerrain(BattleTerrain ground) => Terrain = ground;

        // Nearest passable ground point to `world` (XZ), preserving the input Y.
        // Used to snap move/attack targets off blocked cells. No terrain => identity.
        public Vector3 ClosestPoint(Vector3 world)
        {
            if (Terrain == null) return world;
            Vector2 np = Terrain.NearestPassable(new Vector2(world.x, world.z));
            return new Vector3(np.x, world.y, np.y);
        }

        private bool CellPassable(int gx, int gz)
        {
            if (Terrain == null) return true;
            return Terrain.IsPassableCell(gx, gz);
        }

        private void EnsureBuffers(int cells)
        {
            if (_prev != null && _prev.Length == cells) return;
            _prev = new int[cells];
            _stamp = new int[cells];
            _g = new float[cells];
            _f = new float[cells];
            _closed = new byte[cells];
            _heap = new int[cells * 2];
            _heapCount = 0;
            _generation = 0;
        }

        // Binary min-heap over cell indices, ordered by A* f-score with the cell index as a
        // deterministic tie-break. No allocation, no LINQ, stable across repeated runs.
        private bool Better(int a, int b)
        {
            float fa = _f[a], fb = _f[b];
            return fa < fb || (fa <= fb + 1e-5f && fa >= fb - 1e-5f && a < b);
        }

        private void HeapPush(int node)
        {
            if (_heapCount == _heap.Length) System.Array.Resize(ref _heap, _heap.Length * 2);
            int i = _heapCount++;
            _heap[i] = node;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (!Better(_heap[i], _heap[p])) break;
                int tmp = _heap[i]; _heap[i] = _heap[p]; _heap[p] = tmp;
                i = p;
            }
        }

        private int HeapPop()
        {
            int best = _heap[0];
            int last = _heap[--_heapCount];
            if (_heapCount > 0)
            {
                _heap[0] = last;
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, m = i;
                    if (l < _heapCount && Better(_heap[l], _heap[m])) m = l;
                    if (r < _heapCount && Better(_heap[r], _heap[m])) m = r;
                    if (m == i) break;
                    int tmp = _heap[i]; _heap[i] = _heap[m]; _heap[m] = tmp;
                    i = m;
                }
            }
            return best;
        }

        private static float Heuristic(int ax, int az, int bx, int bz)
        {
            int dx = ax > bx ? ax - bx : bx - ax;
            int dz = az > bz ? az - bz : bz - az;
            int lo = dx < dz ? dx : dz, hi = dx > dz ? dx : dz;
            return hi + (1.41421354f - 1f) * lo;
        }

        // Cheap public probe for callers that only need a direction: when the straight segment is
        // already walkable there is no reason to run A*.
        public bool IsStraightClear(Vector3 a, Vector3 b) => Terrain == null || LineClear(a, b);

        // True when a soldier-sized agent can walk the straight segment a->b. Uses the cached
        // cell grid instead of a full clearance query per sample; the old version spent most of
        // a path request re-testing a 3x3 neighbourhood every half metre.
        private bool LineClear(Vector3 a, Vector3 b)
        {
            int n = Terrain.GridSize;
            float dx = b.x - a.x;
            float dz = b.z - a.z;
            float len = Mathf.Sqrt(dx * dx + dz * dz);
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / Mathf.Max(0.1f, Terrain.CellSize())));
            for (int s = 0; s <= steps; s++)
            {
                float t = (float)s / steps;
                Vector2 g = Terrain.WorldToGrid(new Vector2(a.x + dx * t, a.z + dz * t));
                int gx = Mathf.Clamp(Mathf.RoundToInt(g.x), 0, n - 1);
                int gz = Mathf.Clamp(Mathf.RoundToInt(g.y), 0, n - 1);
                if (!Terrain.IsPassableCell(gx, gz)) return false;
            }
            return true;
        }

        /// Deterministic A* path over the passable vertex grid, then string-pulled so the anchor
        /// walks straight legs instead of a grid staircase.
        /// Returns the waypoint sequence from `from` to `to`. If no path exists, returns an EMPTY
        /// array so callers can retry later and fall back to a straight march.
        public Vector3[] GetPath(Vector3 from, Vector3 to)
            => GetPath(from, to, DefaultMaxExpansions);

        public Vector3[] GetPath(Vector3 from, Vector3 to, int maxExpansions)
        {
            return GetPathInternal(from, to, maxExpansions);
        }

        private Vector3[] GetPathInternal(Vector3 from, Vector3 to, int maxExpansions)
        {
            LastExpandedCells = 0;
            _expansionLimit = Mathf.Max(256, maxExpansions);
            if (Terrain == null)
                return new Vector3[] { from, to };

            if (LineClear(from, to))
                return new[] { from, to };

            var n = Terrain.GridSize;
            var step = Terrain.CellSize();
            var gx0 = Mathf.RoundToInt((from.x + Terrain.HalfExtent) / step);
            var gz0 = Mathf.RoundToInt((from.z + Terrain.HalfExtent) / step);
            var gx1 = Mathf.RoundToInt((to.x + Terrain.HalfExtent) / step);
            var gz1 = Mathf.RoundToInt((to.z + Terrain.HalfExtent) / step);
            gx0 = Mathf.Clamp(gx0, 0, n - 1);
            gz0 = Mathf.Clamp(gz0, 0, n - 1);
            gx1 = Mathf.Clamp(gx1, 0, n - 1);
            gz1 = Mathf.Clamp(gz1, 0, n - 1);

            if (gx0 == gx1 && gz0 == gz1)
                return System.Array.Empty<Vector3>();

            // A blocked goal can never be reached; without this early out A* explored the whole
            // grid (30k nodes) before admitting it, which showed up as 10-15 ms order spikes.
            int goalRegion = Terrain.RegionOfCell(gx1, gz1);
            if (goalRegion == 0)
                return System.Array.Empty<Vector3>();

            // O(1) connected-component reachability check: if start and goal are separated by
            // intact city walls, rivers or massifs, reject immediately with 0 A* expansions!
            int startRegion = Terrain.RegionOfCell(gx0, gz0);
            if (startRegion != goalRegion)
            {
                if (startRegion != 0)
                    return System.Array.Empty<Vector3>();
                bool touchesGoalRegion = false;
                for (int k = 0; k < Dx.Length; k++)
                {
                    int nx = gx0 + Dx[k];
                    int nz = gz0 + Dz[k];
                    if (nx < 0 || nx >= n || nz < 0 || nz >= n) continue;
                    if (k >= 4 && (!CellPassable(nx, gz0) || !CellPassable(gx0, nz))) continue;
                    if (Terrain.RegionOfCell(nx, nz) == goalRegion)
                    {
                        touchesGoalRegion = true;
                        break;
                    }
                }
                if (!touchesGoalRegion)
                    return System.Array.Empty<Vector3>();
            }

            EnsureBuffers(n * n);
            if (++_generation == int.MaxValue)
            {
                System.Array.Clear(_stamp, 0, _stamp.Length);
                _generation = 1;
            }
            _heapCount = 0;
            var prev = _prev;
            int startIdx = gz0 * n + gx0;
            _stamp[startIdx] = _generation;
            _g[startIdx] = 0f;
            _f[startIdx] = Heuristic(gx0, gz0, gx1, gz1);
            _closed[startIdx] = 0;
            prev[startIdx] = -1;
            HeapPush(startIdx);

            int goalIdx = -1;
            while (_heapCount > 0)
            {
                int cur = HeapPop();
                if (_closed[cur] == 1) continue; // stale heap entry from an improved score
                _closed[cur] = 1;
                LastExpandedCells++;
                if (LastExpandedCells >= _expansionLimit) break;
                int cx = cur % n;
                int cz = cur / n;
                if (cx == gx1 && cz == gz1)
                {
                    goalIdx = cur;
                    break;
                }
                float baseG = _g[cur];
                for (int k = 0; k < Dx.Length; k++)
                {
                    int nx = cx + Dx[k];
                    int nz = cz + Dz[k];
                    if (nx < 0 || nx >= n || nz < 0 || nz >= n) continue;
                    int ni = nz * n + nx;
                    if (!CellPassable(nx, nz)) continue;
                    if (k >= 4 && (!CellPassable(nx, cz) || !CellPassable(cx, nz))) continue;
                    float tentative = baseG + (k >= 4 ? 1.41421354f : 1f);
                    if (_stamp[ni] == _generation && (_closed[ni] == 1 || tentative >= _g[ni])) continue;
                    _stamp[ni] = _generation;
                    _g[ni] = tentative;
                    _f[ni] = tentative + Heuristic(nx, nz, gx1, gz1);
                    _closed[ni] = 0;
                    prev[ni] = cur;
                    HeapPush(ni);
                }
            }

            if (goalIdx < 0)
                return System.Array.Empty<Vector3>();

            // Reconstruct reverse path.
            _path.Clear();
            int node = goalIdx;
            while (node >= 0)
            {
                var cx = node % n;
                var cz = node / n;
                var w = Terrain.GridToWorldXZ(cx, cz);
                _path.Add(new Vector3(w.x, Terrain.SampleHeight(w), w.y));
                node = prev[node];
            }
            _path.Reverse();

            if (_path.Count < 2) return System.Array.Empty<Vector3>();
            if (LineClear(from, _path[1])) _path[0] = from;
            if (LineClear(_path[_path.Count - 2], to)) _path[_path.Count - 1] = to;

            // String-pull: keep a waypoint only when the leg past it is not walkable in a
            // straight line. Deterministic (single forward pass, no randomness).
            _smoothed.Clear();
            int keep = 0;
            _smoothed.Add(_path[0]);
            for (int i = 2; i < _path.Count; i++)
            {
                if (!LineClear(_path[keep], _path[i]))
                {
                    _smoothed.Add(_path[i - 1]);
                    keep = i - 1;
                }
            }
            _smoothed.Add(_path[_path.Count - 1]);
            return _smoothed.ToArray();
        }
    }
}
