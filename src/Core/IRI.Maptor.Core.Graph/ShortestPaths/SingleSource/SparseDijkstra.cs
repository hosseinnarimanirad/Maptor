using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.DataStructures;

namespace IRI.Maptor.Core.Graph;

/// <summary>
/// Dijkstra's shortest paths over a sparse graph given by its neighbours (non-negative weights), with a binary heap:
/// for graphs too big for the matrix of <see cref="DijkstraProblem"/> (a map's edges in view: thousands of nodes, a
/// few neighbours each).
/// </summary>
public static class SparseDijkstra
{
    /// <summary>
    /// The shortest path from <paramref name="source"/> to <paramref name="target"/>, as the nodes on it in order
    /// (both ends included); null when the target cannot be reached.
    /// </summary>
    /// <param name="nodeCount">The nodes are 0 to <paramref name="nodeCount"/> − 1.</param>
    /// <param name="neighbours">The nodes one step from a node, with the weight of that step.</param>
    /// <param name="isBlocked">Steps not to take (from, to); none when null.</param>
    public static List<int>? FindPath(
        int nodeCount,
        Func<int, IEnumerable<(int To, double Weight)>> neighbours,
        int source,
        int target,
        Func<int, int, bool>? isBlocked = null)
    {
        if (source < 0 || source >= nodeCount || target < 0 || target >= nodeCount)
            return null;

        var distance = new double[nodeCount];
        var previous = new int[nodeCount];

        for (int i = 0; i < nodeCount; i++)
        {
            distance[i] = double.PositiveInfinity;
            previous[i] = -1;
        }

        distance[source] = 0;

        var heap = new MinBinaryHeap<(double Distance, int Node)>();

        heap.Insert((0, source));

        while (heap.Length > 0)
        {
            var (d, node) = heap.ReleaseValue();

            // an older, longer entry of a node already reached more cheaply
            if (d > distance[node])
                continue;

            if (node == target)
                break;

            foreach (var (to, weight) in neighbours(node))
            {
                if (isBlocked?.Invoke(node, to) == true)
                    continue;

                var candidate = d + weight;

                if (candidate < distance[to])
                {
                    distance[to] = candidate;
                    previous[to] = node;

                    heap.Insert((candidate, to));
                }
            }
        }

        if (double.IsPositiveInfinity(distance[target]))
            return null;

        var path = new List<int>();

        for (var node = target; node != -1; node = previous[node])
            path.Add(node);

        path.Reverse();

        return path;
    }
}
