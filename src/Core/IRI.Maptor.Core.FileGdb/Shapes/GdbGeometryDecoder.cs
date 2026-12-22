using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.FileGdb.IO;
using IRI.Maptor.Core.FileGdb.Table;
using IRI.Maptor.Core.Spatial.IO;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.FileGdb.Shapes;

/// <summary>
/// Decodes the compressed shape buffer of a geometry field into <see cref="Geometry{Point}"/>.
/// </summary>
/// <remarks>
/// Layout (FGDB-Spec "Geometry field", cross-checked with GDAL's FileGDBOGRGeometryConverterImpl):
/// a varuint shape type, then for multi-part shapes the point count, part count, an optional curve
/// count, a bounding box and the per-part point counts, followed by the XY coordinates as signed
/// varint deltas. Z values, M values and curve descriptions all come after the XY array. Z/M are
/// not carried by <see cref="Point"/>, so they are skipped. A shape with curves
/// (<see cref="GdbDecodedGeometry.HasCurves"/>) is returned as straight geometry that follows them, as every
/// reader returns a curve: see "Curves" below.
/// </remarks>
internal static class GdbGeometryDecoder
{
    private const uint ZFlag = 0x80000000, MFlag = 0x40000000, CurveFlag = 0x20000000;

    // Shape type codes (low byte), as in ESRI's shapefile and extended shape buffer specs.
    private const int NullShape = 0;
    private const int Point = 1, PointZ = 9, PointZM = 11, PointM = 21, GeneralPoint = 52;
    private const int MultiPoint = 8, MultiPointZM = 18, MultiPointZ = 20, MultiPointM = 28, GeneralMultiPoint = 53;
    private const int Polyline = 3, PolylineZ = 10, PolylineZM = 13, PolylineM = 23, GeneralPolyline = 50;
    private const int Polygon = 5, PolygonZM = 15, PolygonZ = 19, PolygonM = 25, GeneralPolygon = 51;
    private const int MultiPatchM = 31, MultiPatch = 32, GeneralMultiPatch = 54;

    /// <summary>
    /// Decodes a geometry value as returned by <see cref="GdbRow"/> (the bytes after the row's
    /// length prefix). Returns <c>null</c> for a null shape.
    /// </summary>
    /// <exception cref="InvalidDataException">The blob is truncated or malformed.</exception>
    /// <exception cref="NotSupportedException">Multipatch shapes.</exception>
    public static GdbDecodedGeometry? Decode(byte[] blob, GdbGeometryFieldInfo field, int srid)
    {
        var reader = new GdbByteReader(blob);

        ulong rawType = reader.ReadVarUInt64();

        if (rawType > uint.MaxValue)
            throw new InvalidDataException($"Invalid shape type {rawType}.");

        uint shapeType = (uint)rawType;

        switch ((int)(shapeType & 0xFF))
        {
            case NullShape:
                return null;

            case Point:
            case PointZ:
            case PointZM:
            case PointM:
            case GeneralPoint:
                return new GdbDecodedGeometry(ReadPoint(ref reader, field, srid), false);

            case MultiPoint:
            case MultiPointZM:
            case MultiPointZ:
            case MultiPointM:
                return new GdbDecodedGeometry(ReadMultiPoint(ref reader, field, srid), false);

            case Polyline:
            case PolylineZ:
            case PolylineZM:
            case PolylineM:
            case GeneralPolyline:
                return ReadMultiPart(ref reader, field, srid, shapeType, isPolygon: false);

            case Polygon:
            case PolygonZM:
            case PolygonZ:
            case PolygonM:
            case GeneralPolygon:
                return ReadMultiPart(ref reader, field, srid, shapeType, isPolygon: true);

            case MultiPatchM:
            case MultiPatch:
            case GeneralMultiPatch:
                throw new NotSupportedException("Multipatch geometries are not supported.");

            case GeneralMultiPoint:
                // layout not documented; GDAL does not read it either
                throw new NotSupportedException("General multipoint geometries are not supported.");

            default:
                throw new InvalidDataException($"Unknown shape type {shapeType}.");
        }
    }

    private static Geometry<Point> ReadPoint(ref GdbByteReader reader, GdbGeometryFieldInfo field, int srid)
    {
        // Point coordinates are stored as (value + 1); 0 marks an empty point.
        ulong x = reader.ReadVarUInt64();
        ulong y = reader.ReadVarUInt64();

        if (x == 0 || y == 0)
            return Geometry<Point>.CreateEmpty(GeometryType.Point, srid);

        return Geometry<Point>.Create((x - 1) / field.XYScale + field.XOrigin, (y - 1) / field.XYScale + field.YOrigin, srid);
    }

    private static Geometry<Point> ReadMultiPoint(ref GdbByteReader reader, GdbGeometryFieldInfo field, int srid)
    {
        int pointCount = ReadCount(ref reader, "point count");

        if (pointCount == 0)
            return Geometry<Point>.CreateEmpty(GeometryType.MultiPoint, srid);

        SkipBoundingBox(ref reader);

        long dx = 0, dy = 0;
        var points = ReadPoints(ref reader, field, pointCount, ref dx, ref dy);

        return Geometry<Point>.Create(points, GeometryType.MultiPoint, srid);
    }

    private static GdbDecodedGeometry ReadMultiPart(ref GdbByteReader reader, GdbGeometryFieldInfo field, int srid, uint shapeType, bool isPolygon)
    {
        var emptyType = isPolygon ? GeometryType.Polygon : GeometryType.LineString;

        int pointCount = ReadCount(ref reader, "point count");

        if (pointCount == 0)
            return new GdbDecodedGeometry(Geometry<Point>.CreateEmpty(emptyType, srid), false);

        int partCount = ReadCount(ref reader, "part count");

        // Only general (extended) shape types carry a curve count, and only when flagged.
        int curveCount = (shapeType & CurveFlag) != 0 ? ReadCount(ref reader, "curve count") : 0;

        if (partCount == 0)
            return new GdbDecodedGeometry(Geometry<Point>.CreateEmpty(emptyType, srid), curveCount > 0);

        SkipBoundingBox(ref reader);

        var partSizes = ReadPartSizes(ref reader, pointCount, partCount);

        // Deltas run on across parts: they are not reset at a part boundary.
        long dx = 0, dy = 0;
        var parts = new List<List<Point>>(partCount);

        foreach (var size in partSizes)
            parts.Add(ReadPoints(ref reader, field, size, ref dx, ref dy));

        if (curveCount > 0)
            parts = FollowCurves(ref reader, parts, pointCount, curveCount, shapeType, srid);

        var geometry = isPolygon ? BuildPolygon(parts, srid) : BuildPolyline(parts, srid);

        return new GdbDecodedGeometry(geometry, curveCount > 0);
    }

    private static Geometry<Point> BuildPolyline(List<List<Point>> parts, int srid)
    {
        if (parts.Count == 1)
            return Geometry<Point>.Create(parts[0], GeometryType.LineString, srid);

        var lines = parts.Select(p => Geometry<Point>.Create(p, GeometryType.LineString, srid)).ToList();

        return Geometry<Point>.Create(lines, GeometryType.MultiLineString, srid);
    }

    private static Geometry<Point> BuildPolygon(List<List<Point>> parts, int srid)
    {
        // Esri rings repeat their first vertex at the end; Maptor rings are stored open.
        var rings = parts.Select(p => Geometry<Point>.CreatePolygonRing(p, srid)).ToList();

        return Geometry<Point>.CreatePolygonOrMultiPolygon(rings, srid);
    }

    private static List<Point> ReadPoints(ref GdbByteReader reader, GdbGeometryFieldInfo field, int count, ref long dx, ref long dy)
    {
        var points = new List<Point>(count);

        for (int i = 0; i < count; i++)
        {
            dx += reader.ReadVarInt64();
            dy += reader.ReadVarInt64();

            points.Add(new Point(dx / field.XYScale + field.XOrigin, dy / field.XYScale + field.YOrigin));
        }

        return points;
    }

    private static int[] ReadPartSizes(ref GdbByteReader reader, int pointCount, int partCount)
    {
        var sizes = new int[partCount];
        long sum = 0;

        // The last part's size is not stored: it is whatever remains of the total.
        for (int i = 0; i < partCount - 1; i++)
        {
            sizes[i] = ReadCount(ref reader, "part size");
            sum += sizes[i];
        }

        if (sum > pointCount)
            throw new InvalidDataException($"Part sizes ({sum} points) exceed the total of {pointCount} points.");

        sizes[partCount - 1] = (int)(pointCount - sum);

        return sizes;
    }

    /// <summary>
    /// Reads a count and checks it against the bytes left: every counted item takes at least one byte.
    /// </summary>
    private static int ReadCount(ref GdbByteReader reader, string what)
    {
        ulong count = reader.ReadVarUInt64();

        if (count > (ulong)reader.Remaining)
            throw new InvalidDataException($"Geometry {what} {count} is larger than the remaining {reader.Remaining} bytes.");

        return (int)count;
    }

    private static void SkipBoundingBox(ref GdbByteReader reader)
    {
        for (int i = 0; i < 4; i++)
            reader.ReadVarUInt64();
    }

    #region Curves

    // After the XY array come the Z values, the M values and then the curves, each one replacing the straight
    // segment that starts at one vertex (as GDAL reads them: CreateCurveGeometry in filegdbtable.cpp and
    // OGRCreateFromShapeBin / OGRShapeCreateCompoundCurve in ogrpgeogeometry.cpp):
    //
    //   varuint  index of the vertex the segment starts at, counted over all parts
    //   varuint  kind: 1 circular arc, 4 cubic Bézier, 5 elliptic arc
    //   arc      2 doubles and an int32 of bits: a point on the arc when bit 0x80 is set, otherwise the centre
    //            with bit 0x08 for counter-clockwise (the old form); bits 0x01 empty, 0x20 line, 0x40 point
    //   Bézier   4 doubles: the two control points
    //   ellipse  5 doubles (centre x, centre y, rotation in radians, half major axis, minor / major) and an int32
    //            of bits: 0x1000 the shorter way round, 0x2000 the whole ellipse; with 0x200 or 0x400 the five
    //            numbers mean something else, which GDAL does not read either
    //
    // A circular arc is read as an arc and turned into points with every other reader's tolerance; a Bézier and
    // an elliptic arc are never kept as curves, they become points at once. A curve that is not understood stays
    // the straight segment between its two vertices.

    private const int ArcSegment = 1, BezierSegment = 4, EllipseSegment = 5;

    private const int ArcIsEmpty = 0x1, ArcIsCounterClockwise = 0x8, ArcIsLine = 0x20, ArcIsPoint = 0x40, ArcHasPointOnIt = 0x80;

    private const int EllipseCenterTo = 0x200, EllipseCenterFrom = 0x400, EllipseIsMinor = 0x1000, EllipseIsComplete = 0x2000;

    // one piece of a part: an arc string (start, a point on it, end) or a run of straight segments
    private readonly struct Piece
    {
        public Piece(List<Point> points, bool isArc)
        {
            Points = points;
            IsArc = isArc;
        }

        public List<Point> Points { get; }

        public bool IsArc { get; }
    }

    /// <summary>
    /// The parts with their curved segments turned into points. When the curves cannot be read the parts are
    /// returned as they are, straight between their vertices, as GDAL does.
    /// </summary>
    private static List<List<Point>> FollowCurves(ref GdbByteReader reader, List<List<Point>> parts, int pointCount, int curveCount, uint shapeType, int srid)
    {
        try
        {
            // Z: one varint for each point. M: the same, or the single byte 66 when the shape has no M values.
            if ((shapeType & ZFlag) != 0)
                SkipVarInts(ref reader, pointCount);

            if ((shapeType & MFlag) != 0)
            {
                if (reader.PeekByte() == 66)
                    reader.Skip(1);
                else
                    SkipVarInts(ref reader, pointCount);
            }

            // the piece each curved segment becomes, by the index of the vertex it starts at
            var curves = new Dictionary<int, Piece>();

            var all = parts.SelectMany(p => p).ToList();

            for (int i = 0; i < curveCount; i++)
            {
                int start = ReadCount(ref reader, "curve start");
                ulong kind = reader.ReadVarUInt64();

                Piece? piece = kind switch
                {
                    ArcSegment => ReadArc(ref reader, all, start),
                    BezierSegment => ReadBezier(ref reader, all, start, srid),
                    EllipseSegment => ReadEllipticArc(ref reader, all, start, srid),
                    _ => throw new InvalidDataException($"Unknown curve kind {kind}."),
                };

                if (piece is not null)
                    curves[start] = piece.Value;
            }

            var result = new List<List<Point>>(parts.Count);
            int partStart = 0;

            foreach (var part in parts)
            {
                result.Add(FollowCurves(part, partStart, curves, srid));
                partStart += part.Count;
            }

            return result;
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException)
        {
            return parts;
        }
    }

    private static List<Point> FollowCurves(List<Point> part, int partStart, Dictionary<int, Piece> curves, int srid)
    {
        var pieces = new List<Piece>();

        for (int i = 0; i + 1 < part.Count; i++)
        {
            // a curve that starts on the last vertex of a part has no end: it is not looked up
            if (curves.TryGetValue(partStart + i, out var curve))
            {
                pieces.Add(curve);
            }
            else if (pieces.Count > 0 && !pieces[^1].IsArc)
            {
                pieces[^1].Points.Add(part[i + 1]);
            }
            else
            {
                pieces.Add(new Piece(new List<Point> { part[i], part[i + 1] }, isArc: false));
            }
        }

        if (!pieces.Any(p => p.IsArc))
            return pieces.Count == 0 ? part : Join(pieces);

        var members = pieces
            .Select(p => p.IsArc
                ? Geometry<Point>.CreateCircularString(CurveReading.MendFullCircles(p.Points), srid)
                : Geometry<Point>.Create(p.Points, GeometryType.LineString, srid))
            .ToList();

        return CurveReading.ToStraight(Geometry<Point>.CreateCompoundCurve(members, srid)).Points!;
    }

    // the points of pieces that hold no arc, a vertex where two meet given once
    private static List<Point> Join(List<Piece> pieces)
    {
        var result = new List<Point>(pieces[0].Points);

        for (int i = 1; i < pieces.Count; i++)
            result.AddRange(pieces[i].Points.Skip(1));

        return result;
    }

    private static Piece? ReadArc(ref GdbByteReader reader, List<Point> all, int start)
    {
        double x = reader.ReadDouble(), y = reader.ReadDouble();
        int bits = reader.ReadInt32();

        if (start + 1 >= all.Count)
            return null;

        Point from = all[start], to = all[start + 1];

        if ((bits & ArcHasPointOnIt) != 0 && (bits & ArcIsLine) == 0)
        {
            // an arc from a vertex back to itself through that same vertex is a point
            if (from.X == to.X && from.Y == to.Y && from.X == x && from.Y == y)
                return null;

            return new Piece(new List<Point> { from, new Point(x, y), to }, isArc: true);
        }

        if ((bits & (ArcIsEmpty | ArcIsLine | ArcIsPoint)) != 0)
            return null;

        // the old form: the centre, and which way round. The radius is taken to the end vertex, as GDAL takes it.
        double startAngle = Math.Atan2(from.Y - y, from.X - x);
        double endAngle = Math.Atan2(to.Y - y, to.X - x);
        double radius = Math.Sqrt((to.X - x) * (to.X - x) + (to.Y - y) * (to.Y - y));

        if ((bits & ArcIsCounterClockwise) != 0)
        {
            if (startAngle >= endAngle)
                endAngle += 2 * Math.PI;
        }
        else if (startAngle <= endAngle)
        {
            endAngle -= 2 * Math.PI;
        }

        double middleAngle = (startAngle + endAngle) / 2;

        var middle = new Point(x + radius * Math.Cos(middleAngle), y + radius * Math.Sin(middleAngle));

        return new Piece(new List<Point> { from, middle, to }, isArc: true);
    }

    private static Piece? ReadBezier(ref GdbByteReader reader, List<Point> all, int start, int srid)
    {
        var control1 = new Point(reader.ReadDouble(), reader.ReadDouble());
        var control2 = new Point(reader.ReadDouble(), reader.ReadDouble());

        if (start + 1 >= all.Count)
            return null;

        return new Piece(CurveReading.BezierToPoints(all[start], control1, control2, all[start + 1], srid), isArc: false);
    }

    private static Piece? ReadEllipticArc(ref GdbByteReader reader, List<Point> all, int start, int srid)
    {
        var center = new Point(reader.ReadDouble(), reader.ReadDouble());
        double rotation = reader.ReadDouble();
        double semiMajor = reader.ReadDouble();
        double semiMinor = semiMajor * reader.ReadDouble();
        int bits = reader.ReadInt32();

        if (start + 1 >= all.Count || (bits & (EllipseCenterTo | EllipseCenterFrom)) != 0 || semiMajor == 0 || semiMinor == 0)
            return null;

        Point from = all[start], to = all[start + 1];

        double startAngle = AngleOnEllipse(from, center, rotation, semiMajor, semiMinor);
        double sweep = AngleOnEllipse(to, center, rotation, semiMajor, semiMinor) - startAngle;

        // Which way round is not read from the bits (GDAL does not read it either): the whole ellipse goes
        // clockwise, a minor arc the shorter way, any other the longer way.
        if ((bits & EllipseIsComplete) != 0)
        {
            sweep = -2 * Math.PI;
        }
        else if ((bits & EllipseIsMinor) != 0)
        {
            if (sweep > Math.PI) sweep -= 2 * Math.PI;
            else if (sweep < -Math.PI) sweep += 2 * Math.PI;
        }
        else
        {
            if (sweep > 0 && sweep < Math.PI) sweep -= 2 * Math.PI;
            else if (sweep < 0 && sweep > -Math.PI) sweep += 2 * Math.PI;
        }

        var points = CurveReading.EllipticArcToPoints(center, semiMajor, semiMinor, rotation, startAngle, sweep, srid);

        // the ends are the stored vertices, exactly
        points[0] = from;
        points[^1] = to;

        return new Piece(points, isArc: false);
    }

    // the parameter angle of a point of the ellipse: the angle of the point of the unit circle it comes from
    private static double AngleOnEllipse(Point point, Point center, double rotation, double semiMajor, double semiMinor)
    {
        double dx = point.X - center.X, dy = point.Y - center.Y;
        double cos = Math.Cos(rotation), sin = Math.Sin(rotation);

        return Math.Atan2((-sin * dx + cos * dy) / semiMinor, (cos * dx + sin * dy) / semiMajor);
    }

    private static void SkipVarInts(ref GdbByteReader reader, int count)
    {
        for (int i = 0; i < count; i++)
            reader.ReadVarInt64();
    }

    #endregion
}

/// <summary>
/// A decoded geometry and whether the stored shape had curved segments.
/// </summary>
internal sealed class GdbDecodedGeometry
{
    public GdbDecodedGeometry(Geometry<Point> geometry, bool hasCurves)
    {
        Geometry = geometry;
        HasCurves = hasCurves;
    }

    public Geometry<Point> Geometry { get; }

    /// <summary>
    /// True when the shape contained true curves (arcs, Béziers, elliptic arcs); they are returned
    /// as straight segments that follow each curve within the readers' tolerance.
    /// </summary>
    public bool HasCurves { get; }
}
