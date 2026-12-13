using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>
/// Cuts a polygon or multipolygon with a line: the line's stretches inside the polygon become new boundaries, and
/// every area they close off is a polygon of its own. Holes are kept (a hole the line runs through opens into the
/// pieces around it); a polygon of a multipolygon that the line does not cross stays a piece as it is. The line may
/// cross many times and run in any direction; stretches of it that end inside the polygon without reaching the
/// boundary cut nothing.
/// <para>
/// Coordinates are taken as flat (a projected SRS such as Web Mercator), as the shape is drawn; the tolerance is in
/// coordinate units. Vertices of the polygon keep their exact coordinates; new ones are where the line crosses the
/// boundary, plus the line's own vertices inside. Rings follow the house way: never closed, outer
/// counterclockwise, holes clockwise.
/// </para>
/// </summary>
public static class PolygonCut
{
    /// <summary>
    /// The pieces, largest first, each a polygon; null when the line cuts nothing (it does not get across), or the
    /// geometry is not a polygon.
    /// </summary>
    /// <param name="polygon">A polygon or multipolygon.</param>
    /// <param name="line">The cut, two points or more. Its ends may lie on the boundary or beyond it.</param>
    /// <param name="tolerance">Points closer than this are one point; the line's ends are carried this far on, so an end snapped onto the boundary reaches it.</param>
    public static IReadOnlyList<Geometry<T>>? Cut<T>(Geometry<T> polygon, IReadOnlyList<T> line, double tolerance) where T : IPoint, new()
    {
        if (polygon is null || line is null || polygon.Type is not (GeometryType.Polygon or GeometryType.MultiPolygon))
            return null;

        tolerance = Math.Max(tolerance, 1e-9);

        var rings = Rings(polygon);

        var cut = PathPlaces.WithoutRepeats(line.Select(p => new Point(p.X, p.Y)), tolerance).Select(p => (p.X, p.Y)).ToList();

        if (rings.Count == 0 || cut.Count < 2)
            return null;

        Reach(cut, tolerance);

        var graph = new Graph(tolerance);

        // the boundary: every edge, cut where the line crosses it; the inside is on its left
        var cutSegments = Enumerable.Range(0, cut.Count - 1).Select(i => new List<(double T, int Node)>()).ToList();

        foreach (var ring in rings)
        {
            for (int i = 0; i < ring.Length; i++)
            {
                var p = ring[i];
                var q = ring[(i + 1) % ring.Length];

                var places = new List<(double T, int Node)> { (0, graph.Node(p)), (1, graph.Node(q)) };

                for (int k = 0; k < cut.Count - 1; k++)
                {
                    if (!SegmentCrossings.Intersect(P(p), P(q), P(cut[k]), P(cut[k + 1]), out var t, out var u))
                        continue;

                    var node = t <= 0 ? graph.Node(p) : t >= 1 ? graph.Node(q) : graph.Node((p.X + t * (q.X - p.X), p.Y + t * (q.Y - p.Y)));

                    places.Add((t, node));
                    cutSegments[k].Add((u, node));
                }

                foreach (var (from, to) in Steps(places))
                    graph.AddEdge(from, to, isCut: false);
            }
        }

        // the line: its stretches inside the polygon, both ways round
        var inside = new List<(int From, int To)>();

        for (int k = 0; k < cut.Count - 1; k++)
        {
            var places = cutSegments[k];

            places.Add((0, graph.Node(cut[k])));
            places.Add((1, graph.Node(cut[k + 1])));

            foreach (var (from, to) in Steps(places))
            {
                var a = graph.Points[from];
                var b = graph.Points[to];

                var middle = ((a.X + b.X) / 2, (a.Y + b.Y) / 2);

                if (Contains(rings, middle) && !OnBoundary(rings, middle, tolerance))
                    inside.Add((from, to));
            }
        }

        // stretches that lead nowhere (the line stops inside) close nothing off
        inside = WithoutLooseEnds(inside, graph);

        if (inside.Count == 0)
            return null;

        foreach (var (from, to) in inside)
        {
            graph.AddEdge(from, to, isCut: true);
            graph.AddEdge(to, from, isCut: true);
        }

        var faces = graph.Faces();

        var outers = faces.Where(f => Area(f) > 0).OrderBy(Area).ToList();
        var holes = faces.Where(f => Area(f) < 0).ToList();

        if (outers.Count <= PolygonMeasure.PolygonsOf(polygon).Count)
            return null;

        var holesOf = outers.ToDictionary(o => o, _ => new List<(double X, double Y)[]>());

        foreach (var hole in holes)
        {
            // smallest outer first, so a hole goes to the piece right around it
            var owner = outers.FirstOrDefault(o => Contains(new[] { o }, Middle(hole[0], hole[1])));

            if (owner is not null)
                holesOf[owner].Add(hole);
        }

        Geometry<T> Ring((double X, double Y)[] ring)
            => Geometry<T>.CreatePolygonRing(ring.Select(p => new T { X = p.X, Y = p.Y }).ToList(), polygon.Srid);

        return outers
            .OrderByDescending(Area)
            .Select(o => Geometry<T>.Create(new[] { Ring(o) }.Concat(holesOf[o].Select(Ring)).ToList(), GeometryType.Polygon, polygon.Srid))
            .ToList();
    }

    // ---------------------------------------------------------------- the pieces of the work

    /// <summary>The rings of every polygon, outer counterclockwise and holes clockwise, without the closing repeat.</summary>
    private static List<(double X, double Y)[]> Rings<T>(Geometry<T> geometry) where T : IPoint, new()
    {
        var result = new List<(double X, double Y)[]>();

        foreach (var polygon in PolygonMeasure.PolygonsOf(geometry))
        {
            var rings = PolygonMeasure.RingsOf(polygon);

            for (int r = 0; r < rings.Count; r++)
            {
                var array = rings[r].Select(p => (p.X, p.Y)).ToArray();

                var area = Area(array);

                if (array.Length < 3 || area == 0)
                    continue;

                if ((r == 0) != (area > 0))
                    Array.Reverse(array);

                result.Add(array);
            }
        }

        return result;
    }

    /// <summary>Carries the line's two ends on by <paramref name="distance"/>, in the direction of their segments.</summary>
    private static void Reach(List<(double X, double Y)> line, double distance)
    {
        (double X, double Y) On((double X, double Y) from, (double X, double Y) to)
        {
            var length = Math.Sqrt((to.X - from.X) * (to.X - from.X) + (to.Y - from.Y) * (to.Y - from.Y));

            return length <= 0 ? to : (to.X + (to.X - from.X) / length * distance, to.Y + (to.Y - from.Y) / length * distance);
        }

        line[0] = On(line[1], line[0]);
        line[line.Count - 1] = On(line[line.Count - 2], line[line.Count - 1]);
    }

    /// <summary>The steps between places on a segment, in order, without the ones that stay at one node.</summary>
    private static IEnumerable<(int From, int To)> Steps(List<(double T, int Node)> places)
    {
        var ordered = places.OrderBy(p => p.T).Select(p => p.Node).ToList();

        for (int i = 1; i < ordered.Count; i++)
        {
            if (ordered[i] != ordered[i - 1])
                yield return (ordered[i - 1], ordered[i]);
        }
    }

    private static List<(int From, int To)> WithoutLooseEnds(List<(int From, int To)> stretches, Graph graph)
    {
        var result = stretches.Distinct().ToList();

        while (true)
        {
            var degree = new Dictionary<int, int>();

            void Count(int node) => degree[node] = (degree.TryGetValue(node, out var d) ? d : 0) + 1;

            foreach (var (from, to) in result)
            {
                Count(from);
                Count(to);
            }

            // the boundary goes through a node once in and once out: count it as one more way on
            bool IsLoose(int node) => degree[node] + (graph.IsOnBoundary(node) ? 2 : 0) < 2;

            var loose = result.Where(s => IsLoose(s.From) || IsLoose(s.To)).ToList();

            if (loose.Count == 0)
                return result;

            result = result.Except(loose).ToList();
        }
    }

    private static double Area((double X, double Y)[] ring)
    {
        var sum = 0.0;

        for (int i = 0; i < ring.Length; i++)
        {
            var (x1, y1) = ring[i];
            var (x2, y2) = ring[(i + 1) % ring.Length];

            sum += x1 * y2 - x2 * y1;
        }

        return sum / 2;
    }

    private static (double X, double Y) Middle((double X, double Y) p, (double X, double Y) q) => ((p.X + q.X) / 2, (p.Y + q.Y) / 2);

    /// <summary>Even–odd test over every ring.</summary>
    private static bool Contains(IEnumerable<(double X, double Y)[]> rings, (double X, double Y) point)
    {
        var inside = false;

        foreach (var ring in rings)
        {
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
            {
                var (xi, yi) = ring[i];
                var (xj, yj) = ring[j];

                if ((yi > point.Y) != (yj > point.Y) && point.X < (xj - xi) * (point.Y - yi) / (yj - yi) + xi)
                    inside = !inside;
            }
        }

        return inside;
    }

    private static bool OnBoundary(List<(double X, double Y)[]> rings, (double X, double Y) point, double tolerance)
    {
        foreach (var ring in rings)
        {
            for (int i = 0; i < ring.Length; i++)
            {
                var p = ring[i];
                var q = ring[(i + 1) % ring.Length];

                if (LineCoverage.PointSegmentDistance(point.X, point.Y, p.X, p.Y, q.X, q.Y) <= tolerance)
                    return true;
            }
        }

        return false;
    }

    // ---------------------------------------------------------------- the planar graph and its faces

    /// <summary>
    /// Nodes (points within the tolerance are one node) and directed edges. A face is walked with its inside on
    /// the left: at each node the way on is the first edge clockwise from the way back.
    /// </summary>
    private sealed class Graph
    {
        private readonly double _tolerance;

        private readonly Dictionary<(long, long), List<int>> _cells = new();

        private readonly List<List<int>> _outgoing = new();

        private readonly HashSet<int> _onBoundary = new();

        public Graph(double tolerance) => _tolerance = tolerance;

        public List<(double X, double Y)> Points { get; } = new();

        public List<(int From, int To)> Edges { get; } = new();

        public bool IsOnBoundary(int node) => _onBoundary.Contains(node);

        public int Node((double X, double Y) point)
        {
            var cx = (long)Math.Floor(point.X / _tolerance);
            var cy = (long)Math.Floor(point.Y / _tolerance);

            for (long x = cx - 1; x <= cx + 1; x++)
            {
                for (long y = cy - 1; y <= cy + 1; y++)
                {
                    if (!_cells.TryGetValue((x, y), out var nodes))
                        continue;

                    foreach (var node in nodes)
                    {
                        var p = Points[node];

                        if ((p.X - point.X) * (p.X - point.X) + (p.Y - point.Y) * (p.Y - point.Y) <= _tolerance * _tolerance)
                            return node;
                    }
                }
            }

            Points.Add(point);
            _outgoing.Add(new List<int>());

            if (!_cells.TryGetValue((cx, cy), out var cell))
                _cells[(cx, cy)] = cell = new List<int>();

            cell.Add(Points.Count - 1);

            return Points.Count - 1;
        }

        public void AddEdge(int from, int to, bool isCut)
        {
            if (from == to)
                return;

            Edges.Add((from, to));
            _outgoing[from].Add(Edges.Count - 1);

            if (!isCut)
            {
                _onBoundary.Add(from);
                _onBoundary.Add(to);
            }
        }

        public List<(double X, double Y)[]> Faces()
        {
            var used = new bool[Edges.Count];

            var faces = new List<(double X, double Y)[]>();

            for (int start = 0; start < Edges.Count; start++)
            {
                if (used[start])
                    continue;

                var ring = new List<(double X, double Y)>();

                var edge = start;

                var closed = false;

                for (int guard = 0; guard <= Edges.Count; guard++)
                {
                    used[edge] = true;

                    ring.Add(Points[Edges[edge].From]);

                    var next = Next(edge);

                    if (next < 0)
                        break;

                    if (next == start)
                    {
                        closed = true;
                        break;
                    }

                    if (used[next])
                        break;

                    edge = next;
                }

                if (closed && ring.Count >= 3)
                    faces.Add(ring.ToArray());
            }

            return faces;
        }

        private int Next(int edge)
        {
            var (from, at) = Edges[edge];

            var back = Angle(at, from);

            var best = -1;
            var bestTurn = double.MaxValue;

            foreach (var candidate in _outgoing[at])
            {
                var turn = back - Angle(at, Edges[candidate].To);

                while (turn <= 1e-12)
                    turn += 2 * Math.PI;

                if (turn < bestTurn)
                {
                    bestTurn = turn;
                    best = candidate;
                }
            }

            return best;
        }

        private double Angle(int from, int to) => Math.Atan2(Points[to].Y - Points[from].Y, Points[to].X - Points[from].X);
    }

    private static Point P((double X, double Y) p) => new Point(p.X, p.Y);
}
