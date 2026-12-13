using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Graph;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>Builds an <see cref="EdgeTrace{T}"/>.</summary>
public static class EdgeTrace
{
    /// <summary>The edges joined into one network, ready to trace along.</summary>
    /// <param name="edges">The segments (of lines and rings, any layer), in any order.</param>
    /// <param name="tolerance">Ends closer than this are one node, and an end this close to another segment joins it there.</param>
    public static EdgeTrace<T> Build<T>(IEnumerable<(T A, T B)> edges, double tolerance) where T : IPoint, new()
        => new EdgeTrace<T>(edges, tolerance);
}

/// <summary>
/// The way along existing edges between two points on them: what a drawing follows when it traces a neighbour's
/// boundary instead of placing every vertex. The edges are joined where they share a vertex (within the tolerance),
/// where they cross, and where an end lies on another edge; the way is the shortest along that network
/// (<see cref="SparseDijkstra"/>), and the other way is the shortest that uses none of its steps (round a ring, the
/// other side).
/// <para>
/// Coordinates are flat (a projected SRS such as Web Mercator), as the shape is drawn; the tolerance is in coordinate
/// units. It does not look for edges and changes nothing: the network is built once from the edges given, and each
/// <see cref="Find"/> asks it again.
/// </para>
/// </summary>
public sealed class EdgeTrace<T> where T : IPoint, new()
{
    // a long segment lies in many cells; past this many it is tested against every other one instead
    private const int MaxCellsPerSegment = 1024;

    // the grid for finding crossings has at most this many cells across
    private const int GridCells = 256;

    private readonly double _tolerance;

    private readonly MergedPoints _nodes;

    private readonly List<List<(int To, double Weight)>> _neighbours = new();

    private readonly List<(int A, int B)> _steps = new();

    internal EdgeTrace(IEnumerable<(T A, T B)> edges, double tolerance)
    {
        if (!(tolerance > 0) || double.IsInfinity(tolerance))
            throw new ArgumentOutOfRangeException(nameof(tolerance), "The tolerance must be above zero.");

        _tolerance = tolerance;
        _nodes = new MergedPoints(tolerance);

        var segments = new List<((double X, double Y) A, (double X, double Y) B)>();

        foreach (var (a, b) in edges ?? Array.Empty<(T, T)>())
        {
            if (a is null || b is null || double.IsNaN(a.X) || double.IsNaN(a.Y) || double.IsNaN(b.X) || double.IsNaN(b.Y))
                continue;

            if (a.X == b.X && a.Y == b.Y)
                continue;

            segments.Add(((a.X, a.Y), (b.X, b.Y)));
        }

        Join(segments);
    }

    /// <summary>The nodes of the network: shared vertices, crossings and the ends of every edge.</summary>
    public int NodeCount => _nodes.Points.Count;

    /// <summary>The steps of the network: the edges, cut at every node on them.</summary>
    public int StepCount => _steps.Count;

    /// <summary>
    /// The points from <paramref name="from"/> to <paramref name="to"/> along the edges, both ends included (each
    /// moved onto the edge it lies on). Null when either is not within the tolerance of an edge, when they are one
    /// point, when no way joins them, or when the way would have more than <paramref name="maxPoints"/> points.
    /// </summary>
    /// <param name="from">Where the way starts: on an edge, or within the tolerance of one.</param>
    /// <param name="to">Where it ends, the same way.</param>
    /// <param name="maxPoints">The most points a way may have.</param>
    /// <param name="reach">How far from an edge an end may be; the tolerance when null or smaller.</param>
    /// <param name="otherWay">
    /// False for the shortest way; true for the shortest way that takes none of its steps (round a ring, the other
    /// side), null when there is none.
    /// </param>
    public IReadOnlyList<T>? Find(T from, T to, bool otherWay = false, int maxPoints = int.MaxValue, double? reach = null)
    {
        if (from is null || to is null || NodeCount == 0)
            return null;

        var within = Math.Max(_tolerance, reach ?? 0);

        var start = Locate((from.X, from.Y), within);
        var end = Locate((to.X, to.Y), within);

        if (start is null || end is null || Distance(start.Value.Point, end.Value.Point) <= _tolerance)
            return null;

        var places = new Places(this, start.Value, end.Value);

        if (places.Source == places.Target)
            return null;

        var path = SparseDijkstra.FindPath(places.Count, places.Neighbours, places.Source, places.Target);

        if (path is not null && otherWay)
        {
            var taken = new HashSet<(int, int)>();

            for (int i = 1; i < path.Count; i++)
                taken.Add(Pair(path[i - 1], path[i]));

            path = SparseDijkstra.FindPath(places.Count, places.Neighbours, places.Source, places.Target, (a, b) => taken.Contains(Pair(a, b)));
        }

        if (path is null || path.Count > maxPoints)
            return null;

        var result = new List<T>(path.Count);

        foreach (var node in path)
        {
            var (x, y) = places.PointOf(node);

            result.Add(new T { X = x, Y = y });
        }

        return result;
    }

    /// <summary>The length of a way <see cref="Find"/> returned.</summary>
    public static double Length(IReadOnlyList<T> way)
    {
        var length = 0.0;

        for (int i = 1; i < (way?.Count ?? 0); i++)
            length += Distance((way![i - 1].X, way[i - 1].Y), (way[i].X, way[i].Y));

        return length;
    }

    // ---------------------------------------------------------------- building

    private void Join(List<((double X, double Y) A, (double X, double Y) B)> segments)
    {
        // where along each segment another one meets it (0 and 1 are its ends)
        var places = new List<double>[segments.Count];

        for (int i = 0; i < segments.Count; i++)
            places[i] = new List<double> { 0, 1 };

        foreach (var (i, j) in Candidates(segments))
        {
            var (a0, a1) = segments[i];
            var (b0, b1) = segments[j];

            if (SegmentCrossings.Intersect(P(a0), P(a1), P(b0), P(b1), out var t, out var u))
            {
                places[i].Add(t);
                places[j].Add(u);
            }

            // an end on the other segment without a crossing to show for it: a T, or two that run on together
            AddEndOn(a0, b0, b1, places[j]);
            AddEndOn(a1, b0, b1, places[j]);
            AddEndOn(b0, a0, a1, places[i]);
            AddEndOn(b1, a0, a1, places[i]);
        }

        var seen = new HashSet<(int, int)>();

        for (int i = 0; i < segments.Count; i++)
        {
            var (a, b) = segments[i];

            var along = places[i];

            along.Sort();

            var previous = -1;

            foreach (var t in along)
            {
                var node = _nodes.Node((a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y)));

                while (_neighbours.Count < _nodes.Points.Count)
                    _neighbours.Add(new List<(int, double)>());

                if (previous >= 0 && previous != node && seen.Add(Pair(previous, node)))
                {
                    var weight = Distance(_nodes.Points[previous], _nodes.Points[node]);

                    _neighbours[previous].Add((node, weight));
                    _neighbours[node].Add((previous, weight));
                    _steps.Add((previous, node));
                }

                previous = node;
            }
        }
    }

    private void AddEndOn((double X, double Y) end, (double X, double Y) a, (double X, double Y) b, List<double> places)
    {
        var (t, distance) = Project(end, a, b);

        if (t > 0 && t < 1 && distance <= _tolerance)
            places.Add(t);
    }

    /// <summary>The pairs of segments (i &lt; j) whose boxes, widened by the tolerance, share a cell of a grid.</summary>
    private IEnumerable<(int I, int J)> Candidates(List<((double X, double Y) A, (double X, double Y) B)> segments)
    {
        if (segments.Count < 2)
            yield break;

        double xMin = double.MaxValue, yMin = double.MaxValue, xMax = double.MinValue, yMax = double.MinValue;

        foreach (var (a, b) in segments)
        {
            xMin = Math.Min(xMin, Math.Min(a.X, b.X));
            yMin = Math.Min(yMin, Math.Min(a.Y, b.Y));
            xMax = Math.Max(xMax, Math.Max(a.X, b.X));
            yMax = Math.Max(yMax, Math.Max(a.Y, b.Y));
        }

        var size = Math.Max(_tolerance, Math.Max(xMax - xMin, yMax - yMin) / GridCells);

        var cells = new Dictionary<(long, long), List<int>>();

        var everywhere = new List<int>();

        for (int i = 0; i < segments.Count; i++)
        {
            var (a, b) = segments[i];

            var x0 = (long)Math.Floor((Math.Min(a.X, b.X) - _tolerance - xMin) / size);
            var x1 = (long)Math.Floor((Math.Max(a.X, b.X) + _tolerance - xMin) / size);
            var y0 = (long)Math.Floor((Math.Min(a.Y, b.Y) - _tolerance - yMin) / size);
            var y1 = (long)Math.Floor((Math.Max(a.Y, b.Y) + _tolerance - yMin) / size);

            if ((x1 - x0 + 1) * (y1 - y0 + 1) > MaxCellsPerSegment)
            {
                everywhere.Add(i);
                continue;
            }

            for (var x = x0; x <= x1; x++)
            {
                for (var y = y0; y <= y1; y++)
                {
                    if (!cells.TryGetValue((x, y), out var cell))
                        cells[(x, y)] = cell = new List<int>();

                    cell.Add(i);
                }
            }
        }

        var pairs = new HashSet<(int, int)>();

        foreach (var cell in cells.Values)
        {
            for (int p = 0; p < cell.Count; p++)
            {
                for (int q = p + 1; q < cell.Count; q++)
                {
                    if (pairs.Add(Pair(cell[p], cell[q])))
                        yield return Pair(cell[p], cell[q]);
                }
            }
        }

        foreach (var i in everywhere)
        {
            for (int j = 0; j < segments.Count; j++)
            {
                if (j != i && pairs.Add(Pair(i, j)))
                    yield return Pair(i, j);
            }
        }
    }

    // ---------------------------------------------------------------- finding

    /// <summary>A point on the network: a node, or a place on a step between two nodes.</summary>
    private readonly struct Place
    {
        public Place(int node, int step, (double X, double Y) point, double along = 0)
        {
            Node = node;
            Step = step;
            Point = point;
            Along = along;
        }

        /// <summary>Where on its step the point is, from the step's first node (0) to its second (1).</summary>
        public double Along { get; }

        /// <summary>The node, or -1 when the point is on a step.</summary>
        public int Node { get; }

        /// <summary>The step, or -1 when the point is a node.</summary>
        public int Step { get; }

        public (double X, double Y) Point { get; }
    }

    /// <summary>The node within the tolerance, else the nearest step within <paramref name="within"/>; null when neither is.</summary>
    private Place? Locate((double X, double Y) point, double within)
    {
        var node = _nodes.Find(point);

        if (node >= 0)
            return new Place(node, -1, _nodes.Points[node]);

        var best = -1;
        var bestDistance = double.MaxValue;
        var bestPoint = point;
        var bestAlong = 0.0;

        for (int s = 0; s < _steps.Count; s++)
        {
            var a = _nodes.Points[_steps[s].A];
            var b = _nodes.Points[_steps[s].B];

            var (t, distance) = Project(point, a, b);

            if (distance <= within && distance < bestDistance)
            {
                best = s;
                bestDistance = distance;
                bestPoint = (a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y));
                bestAlong = t;
            }
        }

        return best < 0 ? null : new Place(-1, best, bestPoint, bestAlong);
    }

    /// <summary>
    /// The network with the two ends of one search added: an end on a step is a node of its own (numbered after the
    /// network's), joined to the two nodes of its step, and to the other end when both are on one step.
    /// </summary>
    private sealed class Places
    {
        private readonly EdgeTrace<T> _trace;
        private readonly Place _start;
        private readonly Place _end;

        public Places(EdgeTrace<T> trace, Place start, Place end)
        {
            _trace = trace;
            _start = start;
            _end = end;

            var n = trace._neighbours.Count;

            Count = n + 2;
            Source = start.Node >= 0 ? start.Node : n;
            Target = end.Node >= 0 ? end.Node : n + 1;
        }

        public int Count { get; }

        public int Source { get; }

        public int Target { get; }

        public (double X, double Y) PointOf(int node)
        {
            var n = _trace._neighbours.Count;

            return node == n ? _start.Point : node == n + 1 ? _end.Point : _trace._nodes.Points[node];
        }

        public IEnumerable<(int To, double Weight)> Neighbours(int node)
        {
            var n = _trace._neighbours.Count;

            if (node < n)
            {
                // a step an end lies on is replaced by its pieces either side of that end
                foreach (var next in _trace._neighbours[node])
                {
                    if (!IsStepOf(_start, node, next.To) && !IsStepOf(_end, node, next.To))
                        yield return next;
                }

                // a node reaches the end on its step, or, with both ends on one step, the nearer of the two
                if (_start.Step >= 0 && Reaches(node, _start, _end))
                    yield return (n, Distance(_trace._nodes.Points[node], _start.Point));

                if (_end.Step >= 0 && Reaches(node, _end, _start))
                    yield return (n + 1, Distance(_trace._nodes.Points[node], _end.Point));

                yield break;
            }

            var place = node == n ? _start : _end;
            var other = node == n ? _end : _start;
            var otherNode = node == n ? Target : Source;

            if (place.Step < 0)
                yield break;

            var (a, b) = _trace._steps[place.Step];

            if (other.Step != place.Step)
            {
                yield return (a, Distance(place.Point, _trace._nodes.Points[a]));
                yield return (b, Distance(place.Point, _trace._nodes.Points[b]));

                yield break;
            }

            // both on one step: a – first – second – b
            yield return (place.Along < other.Along ? a : b, Distance(place.Point, _trace._nodes.Points[place.Along < other.Along ? a : b]));
            yield return (otherNode, Distance(place.Point, other.Point));
        }

        private bool IsStepOf(Place place, int from, int to)
        {
            if (place.Step < 0)
                return false;

            var (a, b) = _trace._steps[place.Step];

            return (a == from && b == to) || (a == to && b == from);
        }

        private bool Reaches(int node, Place place, Place other)
        {
            var (a, b) = _trace._steps[place.Step];

            if (node != a && node != b)
                return false;

            if (other.Step != place.Step)
                return true;

            return node == a ? place.Along < other.Along : place.Along > other.Along;
        }
    }

    // ---------------------------------------------------------------- small helpers

    /// <summary>Where the foot of <paramref name="point"/> on segment aâ†’b lies (0â€“1) and how far the point is from it.</summary>
    private static (double T, double Distance) Project((double X, double Y) point, (double X, double Y) a, (double X, double Y) b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;

        var lengthSquared = dx * dx + dy * dy;

        var t = lengthSquared == 0 ? 0 : ((point.X - a.X) * dx + (point.Y - a.Y) * dy) / lengthSquared;

        t = Math.Max(0, Math.Min(1, t));

        return (t, Distance(point, (a.X + t * dx, a.Y + t * dy)));
    }

    private static double Distance((double X, double Y) p, (double X, double Y) q)
    {
        var dx = q.X - p.X;
        var dy = q.Y - p.Y;

        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static (int, int) Pair(int a, int b) => a < b ? (a, b) : (b, a);

    private static T P((double X, double Y) p) => new T { X = p.X, Y = p.Y };
}
