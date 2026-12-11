using System.Collections.Generic;
using UnityEngine;

namespace AncientWarfare.Sim
{
    // Uniform grid over XZ for neighbor queries. Flat head/linked-list backing:
    // per-cell head index + per-soldier next link. Within a cell, soldiers are visited
    // in reverse insertion order (descending index) — deterministic.
    public sealed class SpatialHashGrid
    {
        public const float GridExtent = 400f; // world x/z span [-200, +200]

        private float _cellSize = 2f;
        private float _invCellSize = 0.5f;
        private int _width;
        private int[] _heads = System.Array.Empty<int>();
        private int[] _next = System.Array.Empty<int>();

        public float CellSize
        {
            get => _cellSize;
            set
            {
                _cellSize = value;
                _invCellSize = value > 0f ? 1f / value : 0.5f;
                SetupGrid();
            }
        }

        public SpatialHashGrid(float cellSize = 2f) { CellSize = cellSize; }

        private void SetupGrid()
        {
            _width = Mathf.CeilToInt(GridExtent * _invCellSize) + 1;
            _heads = new int[_width * _width];
            for (int i = 0; i < _heads.Length; i++) _heads[i] = -1;
        }

        private int CellX(float wx) =>
            Mathf.Clamp((int)Mathf.Floor((wx + GridExtent * 0.5f) * _invCellSize), 0, _width - 1);

        private int CellZ(float wz) =>
            Mathf.Clamp((int)Mathf.Floor((wz + GridExtent * 0.5f) * _invCellSize), 0, _width - 1);

        public void Rebuild(Vector3[] positions, int count)
        {
            if (_width == 0) SetupGrid();
            for (int i = 0; i < _heads.Length; i++) _heads[i] = -1;
            if (_next.Length < count) _next = new int[count];
            for (int i = 0; i < count; i++)
            {
                int gx = CellX(positions[i].x);
                int gz = CellZ(positions[i].z);
                int idx = gz * _width + gx;
                _next[i] = _heads[idx];
                _heads[idx] = i;
            }
        }

        // Reuses buf (cleared) to avoid per-query allocation. Returns candidate indices
        // within the radius bounding box; callers do the exact distance test.
        public List<int> QueryNeighbors(Vector3 pos, float radius, List<int> buf)
        {
            buf.Clear();
            if (_width == 0) return buf;
            int r = Mathf.Max(1, Mathf.CeilToInt(radius * _invCellSize));
            int cxi = CellX(pos.x);
            int czi = CellZ(pos.z);
            int x0 = Mathf.Max(0, cxi - r);
            int x1 = Mathf.Min(_width - 1, cxi + r);
            int z0 = Mathf.Max(0, czi - r);
            int z1 = Mathf.Min(_width - 1, czi + r);
            for (int gz = z0; gz <= z1; gz++)
            {
                int row = gz * _width;
                for (int gx = x0; gx <= x1; gx++)
                {
                    int h = _heads[row + gx];
                    while (h >= 0) { buf.Add(h); h = _next[h]; }
                }
            }
            return buf;
        }
    }
}