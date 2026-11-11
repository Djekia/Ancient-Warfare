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
        private SpatialHashGrid _pathGrid;

        public NavQuery(BattleTerrain ground = null)
        {
            Terrain = ground;
            _pathGrid = new SpatialHashGrid(1f);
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
            // Passable only if all four corners of the cell are passable (same as _cell_passable).
            for (int cz = gz; cz <= gz + 1; cz++)
            {
                for (int cx = gx; cx <= gx + 1; cx++)
                {
                    var w = Terrain.GridToWorldXZ(cx, cz);
                    if (!Terrain.IsPassable(w, BattleTerrain.AgentClearance))
                        return false;
                }
            }
            return true;
        }

        /// Deterministic shortest path over the passable vertex grid using BFS.
        /// Returns the waypoint sequence from `from` to `to`. If no path exists,
        /// returns a straight-line fallback {from, to} so callers don't block.
        public Vector3[] GetPath(Vector3 from, Vector3 to)
        {
            if (Terrain == null)
                return new Vector3[] { from, to };

            var n = Terrain.GridSize;
            var step = Terrain.CellSize();
            var gx0 = Mathf.FloorToInt((from.x + Terrain.HalfExtent) / step);
            var gz0 = Mathf.FloorToInt((from.z + Terrain.HalfExtent) / step);
            var gx1 = Mathf.FloorToInt((to.x + Terrain.HalfExtent) / step);
            var gz1 = Mathf.FloorToInt((to.z + Terrain.HalfExtent) / step);
            gx0 = Mathf.Clamp(gx0, 0, n - 1);
            gz0 = Mathf.Clamp(gz0, 0, n - 1);
            gx1 = Mathf.Clamp(gx1, 0, n - 1);
            gz1 = Mathf.Clamp(gz1, 0, n - 1);

            if (gx0 == gx1 && gz0 == gz1)
                return new Vector3[] { from, to };

            // BFS over the grid; deterministic order: up, down, left, right.
            var dist = new int[n * n];
            var prev = new int[n * n];
            var q = new int[n * n];
            for (int i = 0; i < dist.Length; i++) dist[i] = -1;
            int head = 0, tail = 0;
            var startIdx = gz0 * n + gx0;
            dist[startIdx] = 0;
            prev[startIdx] = -1;
            q[tail++] = startIdx;

            int[] dx = { 0, 0, -1, 1 };
            int[] dz = { -1, 1, 0, 0 };
            int goalIdx = -1;

            while (head < tail)
            {
                int cur = q[head++];
                var cx = cur % n;
                var cz = cur / n;
                if (cx == gx1 && cz == gz1)
                {
                    goalIdx = cur;
                    break;
                }
                for (int k = 0; k < 4; k++)
                {
                    var nx = cx + dx[k];
                    var nz = cz + dz[k];
                    if (nx < 0 || nx >= n || nz < 0 || nz >= n) continue;
                    var ni = nz * n + nx;
                    if (dist[ni] >= 0) continue;
                    if (!CellPassable(nx, nz)) continue;
                    dist[ni] = dist[cur] + 1;
                    prev[ni] = cur;
                    q[tail++] = ni;
                }
            }

            if (goalIdx < 0)
                return new Vector3[] { from, to };

            // Reconstruct reverse path.
            var path = new List<Vector3>();
            int node = goalIdx;
            while (node >= 0)
            {
                var cx = node % n;
                var cz = node / n;
                var w = Terrain.GridToWorldXZ(cx, cz);
                path.Add(new Vector3(w.x, Terrain.SampleHeight(w), w.y));
                node = prev[node];
            }
            path.Reverse();

            if (path.Count == 0)
                return new Vector3[] { from, to };
            if (Vector3.Distance(path[0], from) > step * 1.5f)
                path.Insert(0, from);
            if (path.Count > 0 && Vector3.Distance(path[path.Count - 1], to) > step * 1.5f)
                path.Add(to);
            return path.ToArray();
        }
    }
}
