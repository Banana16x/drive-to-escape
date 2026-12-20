using System.Collections.Generic;
using UnityEngine;

namespace Escape
{
    /// <summary>
    /// A* over a square grid of walkable/solid cells, 8-way, cutting a corner only
    /// when both side cells are open. Small and allocation-light: the police ask
    /// for paths a few times a second.
    /// </summary>
    public class GridPathfinder
    {
        readonly int _size;
        readonly bool[] _solid;
        readonly float[] _g;
        readonly int[] _parent;
        readonly int[] _stamp;      // which search last touched each cell
        readonly bool[] _closed;
        int _search;

        static readonly Vector2Int[] Dirs =
        {
            new(1, 0), new(-1, 0), new(0, 1), new(0, -1),
            new(1, 1), new(1, -1), new(-1, 1), new(-1, -1),
        };

        public GridPathfinder(int size)
        {
            _size = size;
            int n = size * size;
            _solid = new bool[n];
            _g = new float[n];
            _parent = new int[n];
            _stamp = new int[n];
            _closed = new bool[n];
        }

        public void SetSolid(Vector2Int c, bool solid) => _solid[Index(c)] = solid;
        public bool IsSolid(Vector2Int c) => !InBounds(c) || _solid[Index(c)];

        bool InBounds(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < _size && c.y < _size;
        int Index(Vector2Int c) => c.y * _size + c.x;
        Vector2Int Cell(int i) => new(i % _size, i / _size);

        /// <summary>
        /// Cells from start to goal, inclusive. If the goal can't be reached, returns
        /// the path to the reachable cell closest to it. Empty if start is solid.
        /// </summary>
        public List<Vector2Int> FindPath(Vector2Int start, Vector2Int goal)
        {
            var result = new List<Vector2Int>();
            if (IsSolid(start))
                return result;
            _search++;
            var open = new MinHeap();
            int s = Index(start);
            Touch(s);
            _g[s] = 0f;
            open.Push(s, Heuristic(start, goal));
            int best = s;
            float bestH = Heuristic(start, goal);

            int expanded = 0;
            const int Budget = 6000;                        // unreachable goals (player on water) stop early
            while (open.Count > 0 && expanded++ < Budget)
            {
                int cur = open.Pop();
                if (_closed[cur])
                    continue;
                _closed[cur] = true;
                var c = Cell(cur);
                float h = Heuristic(c, goal);
                if (h < bestH)
                {
                    bestH = h;
                    best = cur;
                }
                if (c == goal)
                    break;
                for (int d = 0; d < Dirs.Length; d++)
                {
                    var n = c + Dirs[d];
                    if (IsSolid(n))
                        continue;
                    bool diagonal = d >= 4;
                    if (diagonal && (IsSolid(new Vector2Int(n.x, c.y)) || IsSolid(new Vector2Int(c.x, n.y))))
                        continue;
                    int ni = Index(n);
                    Touch(ni);
                    if (_closed[ni])
                        continue;
                    float g = _g[cur] + (diagonal ? 1.4142f : 1f);
                    if (g < _g[ni])
                    {
                        _g[ni] = g;
                        _parent[ni] = cur;
                        open.Push(ni, g + Heuristic(n, goal));
                    }
                }
            }

            for (int i = best; i != -1; i = _parent[i])
                result.Add(Cell(i));
            result.Reverse();
            return result;
        }

        void Touch(int i)
        {
            if (_stamp[i] == _search)
                return;
            _stamp[i] = _search;
            _g[i] = float.MaxValue;
            _parent[i] = -1;
            _closed[i] = false;
        }

        static float Heuristic(Vector2Int a, Vector2Int b)
        {
            int dx = Mathf.Abs(a.x - b.x), dy = Mathf.Abs(a.y - b.y);
            return Mathf.Max(dx, dy) + 0.4142f * Mathf.Min(dx, dy);
        }

        /// <summary>Binary min-heap of (cell, priority).</summary>
        class MinHeap
        {
            readonly List<(int item, float pri)> _a = new();
            public int Count => _a.Count;

            public void Push(int item, float pri)
            {
                _a.Add((item, pri));
                int i = _a.Count - 1;
                while (i > 0)
                {
                    int p = (i - 1) / 2;
                    if (_a[p].pri <= _a[i].pri)
                        break;
                    (_a[p], _a[i]) = (_a[i], _a[p]);
                    i = p;
                }
            }

            public int Pop()
            {
                int top = _a[0].item;
                _a[0] = _a[^1];
                _a.RemoveAt(_a.Count - 1);
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, m = i;
                    if (l < _a.Count && _a[l].pri < _a[m].pri) m = l;
                    if (r < _a.Count && _a[r].pri < _a[m].pri) m = r;
                    if (m == i)
                        break;
                    (_a[m], _a[i]) = (_a[i], _a[m]);
                    i = m;
                }
                return top;
            }
        }
    }
}
