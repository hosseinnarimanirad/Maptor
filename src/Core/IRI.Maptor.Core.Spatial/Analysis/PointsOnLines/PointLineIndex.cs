using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Spatial.AdvancedStructures;
using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Core.Spatial.Analysis.PointsOnLines;

/// <summary>
/// One line layer prepared for <see cref="PointLineTopologyBuilder{T}"/>: the usable parts of each line, the length
/// along each part to every vertex, and a grid of the segments. It does not depend on the points or the tolerance, so
/// one index serves every build over the same lines (several point layers, several tolerances) and the line layer is
/// prepared once. Read-only once built.
/// </summary>
public sealed class PointLineIndex<T> where T : IPoint, new()
{
    /// <param name="lines">The line layer; null or unusable entries are kept so that indices stay aligned.</param>
    /// <param name="isGeodetic">Whether coordinates are geodetic WGS84; null = decided from the SRID of the first usable line.</param>
    /// <param name="gridCellSize">Cell size of the segment grid in coordinate units; null = 0.01° for geodetic data, 1000 units otherwise.</param>
    public PointLineIndex(IReadOnlyList<Geometry<T>?> lines, bool? isGeodetic = null, double? gridCellSize = null)
    {
        Lines = lines ?? throw new ArgumentNullException(nameof(lines));

        IsGeodetic = isGeodetic ?? lines.FirstOrDefault(l => l is not null && !l.IsNullOrEmpty())?.Srid == SridHelper.GeodeticWGS84;

        Prepared = PrepareLines(lines, IsGeodetic);

        // A prefilter over segment boxes; the builder's distance test decides.
        Grid = new BoxGrid<SegmentRef>(gridCellSize ?? (IsGeodetic ? 0.01 : 1000));

        foreach (var line in Prepared)
        {
            for (int position = 0; position < line.Parts.Count; position++)
            {
                var vertices = line.Parts[position].Vertices;

                for (int s = 0; s < vertices.Count - 1; s++)
                {
                    var start = vertices[s];
                    var end = vertices[s + 1];

                    Grid.Add(new SegmentRef(line.Index, position, s),
                        Math.Min(start.X, end.X), Math.Min(start.Y, end.Y), Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
                }
            }
        }
    }

    /// <summary>The lines as given.</summary>
    public IReadOnlyList<Geometry<T>?> Lines { get; }

    public bool IsGeodetic { get; }

    /// <summary>One entry per line, in the given order; a line with no usable part has none.</summary>
    internal IReadOnlyList<PreparedLine> Prepared { get; }

    internal BoxGrid<SegmentRef> Grid { get; }

    internal static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

    internal sealed class PreparedPart
    {
        public int Index;
        public List<T> Vertices = new();
        public double[] Cumulative = Array.Empty<double>();
        public double Length => Cumulative.Length == 0 ? 0 : Cumulative[Cumulative.Length - 1];
    }

    internal sealed class PreparedLine
    {
        public int Index;
        public Geometry<T>? Geometry;
        public List<PreparedPart> Parts = new();
        public double[] PartLengths = Array.Empty<double>();
    }

    /// <summary>A segment: the line, the position in the prepared line's part list (not the input part index), the segment.</summary>
    internal readonly struct SegmentRef : IEquatable<SegmentRef>
    {
        public SegmentRef(int line, int partPosition, int segment)
        {
            Line = line;
            PartPosition = partPosition;
            Segment = segment;
        }

        public int Line { get; }

        public int PartPosition { get; }

        public int Segment { get; }

        public bool Equals(SegmentRef other) => Line == other.Line && PartPosition == other.PartPosition && Segment == other.Segment;

        public override bool Equals(object? obj) => obj is SegmentRef other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Line, PartPosition, Segment);
    }

    private static List<PreparedLine> PrepareLines(IReadOnlyList<Geometry<T>?> lines, bool isGeodetic)
    {
        var prepared = new List<PreparedLine>(lines.Count);

        for (int i = 0; i < lines.Count; i++)
        {
            var geometry = lines[i];

            var line = new PreparedLine { Index = i, Geometry = geometry };

            var parts = PartsOf(geometry);

            line.PartLengths = new double[parts.Count];

            for (int p = 0; p < parts.Count; p++)
            {
                var vertices = parts[p].Where(v => v is not null && IsFinite(v.X) && IsFinite(v.Y)).ToList();

                if (vertices.Count < 2)
                    continue;

                var cumulative = new double[vertices.Count];

                for (int v = 1; v < vertices.Count; v++)
                    cumulative[v] = cumulative[v - 1] + Length(vertices[v - 1], vertices[v], isGeodetic);

                if (cumulative[cumulative.Length - 1] <= 0)
                    continue;

                line.Parts.Add(new PreparedPart { Index = p, Vertices = vertices, Cumulative = cumulative });
                line.PartLengths[p] = cumulative[cumulative.Length - 1];
            }

            prepared.Add(line);
        }

        return prepared;
    }

    /// <summary>The vertex lists of a line or multi-line; anything else yields its leaf point lists.</summary>
    private static List<List<T>> PartsOf(Geometry<T>? geometry)
    {
        var parts = new List<List<T>>();

        void Collect(Geometry<T>? g)
        {
            if (g is null)
                return;

            if (g.Geometries is { Count: > 0 })
            {
                foreach (var child in g.Geometries)
                    Collect(child);
            }
            else if (g.Points is not null)
            {
                parts.Add(g.Points);
            }
        }

        Collect(geometry);

        return parts;
    }

    private static double Length(T first, T second, bool isGeodetic)
    {
        if (!isGeodetic)
            return SpatialUtility.GetEuclideanLength(first, second);

        var length = SpatialUtility.GetEllipsoidalLength(first, second);

        return IsFinite(length) ? length : 0;
    }
}
