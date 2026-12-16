using System.Collections.Generic;

namespace Pantheon.Sim.Core
{
    /// <summary>Occupancy grid for one combat. 7 columns × 10 rows: 4 per team, with empty ground between them to cross.</summary>
    public sealed class Board<T> where T : class
    {
        public const int Cols = 7;
        public const int RowsPerTeam = 4;
        /// <summary>Empty rows between the teams. Keep it even: the board must map onto itself when turned 180°.</summary>
        public const int GapRows = 2;
        public const int Rows = RowsPerTeam * 2 + GapRows;

        private readonly T?[,] _cells = new T?[Cols, Rows];

        public static bool InBounds(Hex h) => h.Col >= 0 && h.Col < Cols && h.Row >= 0 && h.Row < Rows;

        public T? At(Hex h) => InBounds(h) ? _cells[h.Col, h.Row] : null;

        public bool IsFree(Hex h) => InBounds(h) && _cells[h.Col, h.Row] == null;

        public void Set(Hex h, T? value) => _cells[h.Col, h.Row] = value;

        /// <summary>
        /// Breadth-first search from <paramref name="start"/> over free cells to the nearest cell within
        /// <paramref name="range"/> of <paramref name="target"/>. Returns the first step, or null if there is no path
        /// or <paramref name="start"/> is already in range. Fixed neighbour order keeps the result deterministic.
        /// </summary>
        public Hex? FirstStepToward(Hex start, Hex target, int range)
        {
            if (Hex.Distance(start, target) <= range) return null;
            var parent = new Dictionary<Hex, Hex>();
            var queue = new Queue<Hex>();
            queue.Enqueue(start);
            parent[start] = start;
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                for (int d = 0; d < 6; d++)
                {
                    var next = cur.Neighbor(d);
                    if (!IsFree(next) || parent.ContainsKey(next)) continue;
                    parent[next] = cur;
                    if (Hex.Distance(next, target) <= range)
                    {
                        // Walk back to the step right after start.
                        var step = next;
                        while (parent[step] != start) step = parent[step];
                        return step;
                    }
                    queue.Enqueue(next);
                }
            }
            return null;
        }

        /// <summary>Nearest free cell to <paramref name="near"/> (BFS through any cell), or null if the board is full.</summary>
        public Hex? NearestFree(Hex near)
        {
            if (IsFree(near)) return near;
            var seen = new HashSet<Hex> { near };
            var queue = new Queue<Hex>();
            queue.Enqueue(near);
            while (queue.Count > 0)
            {
                var cur = queue.Dequeue();
                for (int d = 0; d < 6; d++)
                {
                    var next = cur.Neighbor(d);
                    if (!InBounds(next) || !seen.Add(next)) continue;
                    if (IsFree(next)) return next;
                    queue.Enqueue(next);
                }
            }
            return null;
        }
    }
}
