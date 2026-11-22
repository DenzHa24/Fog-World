using System;
using System.Collections.Generic;
using UnityEngine;

namespace FogWorld.Enemies
{
    /// <summary>
    /// A* search over a grid of square cells for flying enemies. The grid isn't stored anywhere: cells are tested
    /// on demand with <c>isBlocked</c> (usually a physics overlap against the ground), so it works in any level and
    /// with streamed-in rooms. Moves in 8 directions but never cuts a wall's corner.
    /// If the goal can't be reached within <c>maxNodes</c>, returns a path to the explored cell closest to it.
    /// </summary>
    public static class FlightPathfinder
    {
        static readonly Vector2Int[] Neighbours =
        {
            new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
            new Vector2Int(1, 1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(-1, -1),
        };
        const float Diagonal = 1.41421356f;

        /// <summary>
        /// Waypoints (cell centres, ending exactly at <paramref name="goal"/>) from start to goal, not including start.
        /// Empty if start and goal share a cell.
        /// </summary>
        /// <param name="isBlocked">True if a body at this world point would overlap something solid.</param>
        public static List<Vector2> FindPath(Vector2 start, Vector2 goal, float cellSize, Func<Vector2, bool> isBlocked, int maxNodes = 2500)
        {
            var result = new List<Vector2>();
            Vector2Int startCell = ToCell(start, cellSize), goalCell = ToCell(goal, cellSize);
            if (startCell == goalCell) return result;

            var blockedCache = new Dictionary<Vector2Int, bool>();
            bool Blocked(Vector2Int c)
            {
                if (c == startCell || c == goalCell) return false; // Always allow standing where we are and arriving.
                if (!blockedCache.TryGetValue(c, out bool b)) blockedCache[c] = b = isBlocked(ToWorld(c, cellSize));
                return b;
            }

            var cameFrom = new Dictionary<Vector2Int, Vector2Int>();
            var cost = new Dictionary<Vector2Int, float> { [startCell] = 0f };
            var closed = new HashSet<Vector2Int>();
            var open = new MinHeap();
            open.Push(startCell, Heuristic(startCell, goalCell));

            Vector2Int best = startCell;
            float bestH = Heuristic(startCell, goalCell);
            int expanded = 0;

            while (open.Count > 0 && expanded < maxNodes)
            {
                Vector2Int current = open.Pop();
                if (!closed.Add(current)) continue; // Stale duplicate entry.
                expanded++;
                if (current == goalCell)
                {
                    best = goalCell;
                    break;
                }

                float h = Heuristic(current, goalCell);
                if (h < bestH)
                {
                    bestH = h;
                    best = current;
                }

                foreach (Vector2Int step in Neighbours)
                {
                    Vector2Int next = current + step;
                    if (closed.Contains(next) || Blocked(next)) continue;
                    bool diagonal = step.x != 0 && step.y != 0;
                    // No squeezing diagonally between two blocked cells or past a wall's corner.
                    if (diagonal && (Blocked(current + new Vector2Int(step.x, 0)) || Blocked(current + new Vector2Int(0, step.y))))
                        continue;

                    float newCost = cost[current] + (diagonal ? Diagonal : 1f);
                    if (cost.TryGetValue(next, out float old) && old <= newCost) continue;
                    cost[next] = newCost;
                    cameFrom[next] = current;
                    open.Push(next, newCost + Heuristic(next, goalCell));
                }
            }

            // Walk back from the best cell reached.
            for (Vector2Int c = best; c != startCell; c = cameFrom[c])
                result.Add(ToWorld(c, cellSize));
            result.Reverse();
            if (best == goalCell && result.Count > 0) result[result.Count - 1] = goal;
            return result;
        }

        public static Vector2Int ToCell(Vector2 p, float cellSize) =>
            new Vector2Int(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.y / cellSize));

        public static Vector2 ToWorld(Vector2Int c, float cellSize) => new Vector2((c.x + 0.5f) * cellSize, (c.y + 0.5f) * cellSize);

        /// <summary>Octile distance: exact cost of the shortest 8-direction route with nothing in the way.</summary>
        static float Heuristic(Vector2Int a, Vector2Int b)
        {
            int dx = Mathf.Abs(a.x - b.x), dy = Mathf.Abs(a.y - b.y);
            return Mathf.Max(dx, dy) + (Diagonal - 1f) * Mathf.Min(dx, dy);
        }

        /// <summary>Binary min-heap of cells by priority (duplicates allowed; stale ones are skipped by the caller).</summary>
        class MinHeap
        {
            readonly List<(Vector2Int cell, float priority)> items = new List<(Vector2Int, float)>();
            public int Count => items.Count;

            public void Push(Vector2Int cell, float priority)
            {
                items.Add((cell, priority));
                int i = items.Count - 1;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (items[parent].priority <= items[i].priority) break;
                    (items[parent], items[i]) = (items[i], items[parent]);
                    i = parent;
                }
            }

            public Vector2Int Pop()
            {
                Vector2Int top = items[0].cell;
                int last = items.Count - 1;
                items[0] = items[last];
                items.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int left = i * 2 + 1, right = left + 1, smallest = i;
                    if (left < items.Count && items[left].priority < items[smallest].priority) smallest = left;
                    if (right < items.Count && items[right].priority < items[smallest].priority) smallest = right;
                    if (smallest == i) break;
                    (items[smallest], items[i]) = (items[i], items[smallest]);
                    i = smallest;
                }
                return top;
            }
        }
    }
}
