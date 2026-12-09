using IRI.Maptor.Core.Common.Abstractions;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>How a line meets itself.</summary>
public enum SelfIntersectionKind
{
    /// <summary>Two of its segments meet at one point.</summary>
    Cross,

    /// <summary>Two of its segments lie on top of each other along a stretch (the line runs back on its own path).</summary>
    Overlap,
}

/// <summary>A place where a line, or the boundary of a polygon, meets itself.</summary>
public sealed class SelfIntersection<T> where T : IPoint, new()
{
    public SelfIntersection(int lineIndex, SelfIntersectionKind kind, int partIndex, int otherPartIndex, T location)
    {
        LineIndex = lineIndex;
        Kind = kind;
        PartIndex = partIndex;
        OtherPartIndex = otherPartIndex;
        Location = location;
    }

    public int LineIndex { get; }

    public SelfIntersectionKind Kind { get; }

    /// <summary>The <see cref="MeasuredPart{T}.Index"/> of the first segment's part.</summary>
    public int PartIndex { get; }

    /// <summary>The <see cref="MeasuredPart{T}.Index"/> of the second segment's part (the same part, or a later one).</summary>
    public int OtherPartIndex { get; }

    /// <summary>The meeting point, or the middle of the shared stretch.</summary>
    public T Location { get; }

    public override string ToString() => $"{LineIndex}: {Kind} of parts {PartIndex} and {OtherPartIndex}";
}

/// <summary>
/// Where each line of a list meets itself: its own segments against each other, never those of another line
/// (<see cref="SegmentCrossings"/> does that). Segments are straight in the data's coordinates, as they are drawn.
/// <list type="bullet">
/// <item>Two segments that follow each other share a vertex and that is not a meeting; they are reported only when
/// the second runs back over the first (an overlap). The same holds for the first and last segment of a closed part.</item>
/// <item>With <c>touchesCount</c> (lines): any other contact within one part counts, also at a vertex; between two
/// parts of a multi-part line a contact at an end of either part does not (parts join at their ends, and a part may
/// branch off another).</item>
/// <item>Without it (polygon rings): only a crossing inside both segments counts, so a ring touching itself or
/// another ring at one point is not reported.</item>
/// </list>
/// Meetings of one line at the same place are reported once per kind. Where a line runs back over itself, the
/// overlapping segments also touch their neighbours at the vertices of the stretch; those touches are part of the
/// overlap and are not reported as crossings.
/// </summary>
public static class SelfIntersections
{
    private const double Slack = 1e-9;

    public static IReadOnlyList<SelfIntersection<T>> Find<T>(IReadOnlyList<MeasuredLine<T>> lines, bool touchesCount)
        where T : IPoint, new()
    {
        if (lines is null)
            throw new ArgumentNullException(nameof(lines));

        var grid = SegmentIndex.Build(lines);

        var result = new List<SelfIntersection<T>>();

        for (int l = 0; l < lines.Count; l++)
        {
            var ofLine = new List<SelfIntersection<T>>();

            // touches at a vertex, kept until the line's overlapping segments are known
            var touches = new List<(SelfIntersection<T> Found, (int Part, int Segment) First, (int Part, int Segment) Second)>();
            var overlapping = new HashSet<(int Part, int Segment)>();

            for (int p = 0; p < lines[l].Parts.Count; p++)
            {
                var part = lines[l].Parts[p];

                for (int s = 0; s < part.SegmentCount; s++)
                {
                    var a0 = part.Vertices[s];
                    var a1 = part.Vertices[s + 1];

                    foreach (var reference in grid.Query(Math.Min(a0.X, a1.X), Math.Min(a0.Y, a1.Y), Math.Max(a0.X, a1.X), Math.Max(a0.Y, a1.Y)))
                    {
                        // each pair of the line's segments once
                        if (reference.Line != l || reference.Part < p || (reference.Part == p && reference.Segment <= s))
                            continue;

                        var otherPart = lines[l].Parts[reference.Part];
                        var b0 = otherPart.Vertices[reference.Segment];
                        var b1 = otherPart.Vertices[reference.Segment + 1];

                        if (Overlap(a0, a1, b0, b1, out var middle))
                        {
                            Add(ofLine, new SelfIntersection<T>(l, SelfIntersectionKind.Overlap, part.Index, otherPart.Index, middle));
                            overlapping.Add((p, s));
                            overlapping.Add((reference.Part, reference.Segment));
                            continue;
                        }

                        var samePart = reference.Part == p;

                        if (samePart && Follow(part, s, reference.Segment))
                            continue;

                        if (!SegmentCrossings.Intersect(a0, a1, b0, b1, out var t, out var u))
                            continue;

                        var inside = t > Slack && t < 1 - Slack && u > Slack && u < 1 - Slack;

                        var counts = !touchesCount ? inside
                                   : samePart ? true
                                   : !AtPartEnd(part, s, t) && !AtPartEnd(otherPart, reference.Segment, u);

                        if (!counts)
                            continue;

                        var location = new T { X = a0.X + t * (a1.X - a0.X), Y = a0.Y + t * (a1.Y - a0.Y) };

                        var cross = new SelfIntersection<T>(l, SelfIntersectionKind.Cross, part.Index, otherPart.Index, location);

                        if (inside)
                            Add(ofLine, cross);
                        else
                            touches.Add((cross, (p, s), (reference.Part, reference.Segment)));
                    }
                }
            }

            foreach (var touch in touches)
            {
                if (!overlapping.Contains(touch.First) && !overlapping.Contains(touch.Second))
                    Add(ofLine, touch.Found);
            }

            result.AddRange(ofLine);
        }

        return result;
    }

    /// <summary>Segments <paramref name="first"/> &lt; <paramref name="second"/> of one part share a vertex by construction.</summary>
    private static bool Follow<T>(MeasuredPart<T> part, int first, int second) where T : IPoint, new()
    {
        if (second == first + 1)
            return true;

        if (first != 0 || second != part.SegmentCount - 1)
            return false;

        var start = part.Vertices[0];
        var end = part.Vertices[part.Vertices.Count - 1];

        return part.IsRing || (start.X == end.X && start.Y == end.Y);
    }

    private static bool AtPartEnd<T>(MeasuredPart<T> part, int segment, double fraction) where T : IPoint, new()
        => (segment == 0 && fraction <= Slack) || (segment == part.SegmentCount - 1 && fraction >= 1 - Slack);

    /// <summary>True when the segments lie on one line and share a stretch of it; <paramref name="middle"/> is its middle.</summary>
    private static bool Overlap<T>(T a0, T a1, T b0, T b1, out T middle) where T : IPoint, new()
    {
        middle = new T();

        var rx = a1.X - a0.X;
        var ry = a1.Y - a0.Y;
        var sx = b1.X - b0.X;
        var sy = b1.Y - b0.Y;
        var qx = b0.X - a0.X;
        var qy = b0.Y - a0.Y;

        var lengthA = Math.Sqrt(rx * rx + ry * ry);
        var lengthB = Math.Sqrt(sx * sx + sy * sy);

        if (lengthA <= 0 || lengthB <= 0)
            return false;

        // parallel, and b0 on a's line
        if (Math.Abs(rx * sy - ry * sx) > Slack * lengthA * lengthB)
            return false;

        if (Math.Abs(qx * ry - qy * rx) / lengthA > Slack * Math.Max(lengthA, lengthB))
            return false;

        var from = (qx * rx + qy * ry) / (lengthA * lengthA);
        var to = ((qx + sx) * rx + (qy + sy) * ry) / (lengthA * lengthA);

        var low = Math.Max(0, Math.Min(from, to));
        var high = Math.Min(1, Math.Max(from, to));

        if (high - low <= Slack)
            return false;

        var at = (low + high) / 2;

        middle = new T { X = a0.X + at * rx, Y = a0.Y + at * ry };

        return true;
    }

    /// <summary>A meeting at a vertex is found from several pairs of segments: keep one per kind and place.</summary>
    private static void Add<T>(List<SelfIntersection<T>> ofLine, SelfIntersection<T> found) where T : IPoint, new()
    {
        var tolerance = Slack * Math.Max(1, Math.Max(Math.Abs(found.Location.X), Math.Abs(found.Location.Y)));

        foreach (var other in ofLine)
        {
            if (other.Kind == found.Kind
                && Math.Abs(other.Location.X - found.Location.X) <= tolerance
                && Math.Abs(other.Location.Y - found.Location.Y) <= tolerance)
                return;
        }

        ofLine.Add(found);
    }
}
