using System.IO;
using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.IO.SqlServerNativeBinary;

// Version 2 of the format: what SQL Server stores when a value holds a circular arc. Checked against the bytes
// SQL Server itself stores (tests: CurveReferenceData.Natives), since the version 2 part of [MS-SSCLRT] is not in
// OfficialDoc.md:
//
//   figure attribute   1 = a line (also a ring of straight segments, and a point), 2 = an arc string,
//                      3 = a composite curve: lines and arcs in one figure
//   shape type         8 = CircularString, 9 = CompoundCurve, 10 = CurvePolygon (each figure a ring), 11 = FullGlobe
//   after the shapes   when a figure is composite: the number of segments, then one byte for each, for all
//                      composite figures in order: 2 = first line, 0 = line, 3 = first arc, 1 = arc.
//                      A line takes one more point, an arc two; "first" starts a new part of the compound curve.
//
// The value is read as the curve it is and returned as straight geometry, as every reader returns.
public static partial class SqlServerSpatialNativeBinary
{
    private const byte LineFigure = 1, ArcFigure = 2, CompositeFigure = 3;

    private const byte LineSegment = 0, ArcSegment = 1, FirstLineSegment = 2, FirstArcSegment = 3;

    // bit 5 of the properties: a geography larger than a hemisphere
    private const byte LargerThanHemisphereFlag = 0x20;

    private static IGeometry DeserializeVersion2(BinaryReader reader, int srid, byte properties, bool isGeography)
    {
        if ((properties & LargerThanHemisphereFlag) != 0)
            throw new NotSupportedException("A geography larger than a hemisphere is not supported.");

        bool hasZ = (properties & (byte)SerializationProp.Z) != 0;
        bool hasM = (properties & (byte)SerializationProp.M) != 0;

        int pointCount = reader.ReadInt32();

        var xs = new double[pointCount];
        var ys = new double[pointCount];

        for (int i = 0; i < pointCount; i++)
            (xs[i], ys[i]) = ReadXY(reader, isGeography);

        double[]? zs = hasZ ? ReadDoubles(reader, pointCount) : null;
        double[]? ms = hasM ? ReadDoubles(reader, pointCount) : null;

        var tree = new CurveTree { PointCount = pointCount };

        int figureCount = reader.ReadInt32();
        tree.FigureAttributes = new byte[figureCount];
        tree.FigurePointOffsets = new int[figureCount];

        for (int i = 0; i < figureCount; i++)
        {
            tree.FigureAttributes[i] = reader.ReadByte();
            tree.FigurePointOffsets[i] = reader.ReadInt32();
        }

        int shapeCount = reader.ReadInt32();

        if (shapeCount < 1)
            throw new InvalidDataException("A geometry must have at least one shape.");

        tree.ShapeParents = new int[shapeCount];
        tree.ShapeFigures = new int[shapeCount];
        tree.ShapeTypes = new byte[shapeCount];

        for (int i = 0; i < shapeCount; i++)
        {
            tree.ShapeParents[i] = reader.ReadInt32();
            tree.ShapeFigures[i] = reader.ReadInt32();
            tree.ShapeTypes[i] = reader.ReadByte();
        }

        tree.Segments = Array.IndexOf(tree.FigureAttributes, CompositeFigure) >= 0
            ? reader.ReadBytes(reader.ReadInt32())
            : [];

        // where each composite figure's segments start: they are stored in the order of the figures
        tree.FigureSegmentStarts = new int[figureCount];

        for (int f = 0, next = 0; f < figureCount; f++)
        {
            tree.FigureSegmentStarts[f] = next;

            if (tree.FigureAttributes[f] == CompositeFigure)
                next += CountSegments(tree, f, next);
        }

        if (hasZ && hasM)
            return CurveReading.ToStraight(BuildCurveShape(0, tree, srid, i => new PointZM { X = xs[i], Y = ys[i], Z = zs![i], M = ms![i] }));
        else if (hasZ)
            return CurveReading.ToStraight(BuildCurveShape(0, tree, srid, i => new PointZ { X = xs[i], Y = ys[i], Z = zs![i] }));
        else if (hasM)
            return CurveReading.ToStraight(BuildCurveShape(0, tree, srid, i => new PointM { X = xs[i], Y = ys[i], M = ms![i] }));
        else
            return CurveReading.ToStraight(BuildCurveShape(0, tree, srid, i => new Point(xs[i], ys[i])));
    }

    private static double[] ReadDoubles(BinaryReader reader, int count)
    {
        var result = new double[count];

        for (int i = 0; i < count; i++)
            result[i] = reader.ReadDouble();

        return result;
    }

    // the decoded figures, shapes and segments of one version 2 value
    private sealed class CurveTree
    {
        public int PointCount;
        public byte[] FigureAttributes = [];
        public int[] FigurePointOffsets = [];
        public int[] FigureSegmentStarts = [];
        public int[] ShapeParents = [];
        public int[] ShapeFigures = [];
        public byte[] ShapeTypes = [];
        public byte[] Segments = [];

        public int FigureEnd(int figure) => figure + 1 < FigurePointOffsets.Length ? FigurePointOffsets[figure + 1] : PointCount;
    }

    // how many segments a composite figure has: as many as use up its points after the first
    private static int CountSegments(CurveTree tree, int figure, int firstSegment)
    {
        int pointsLeft = tree.FigureEnd(figure) - tree.FigurePointOffsets[figure] - 1;
        int count = 0;

        while (pointsLeft > 0)
        {
            if (firstSegment + count >= tree.Segments.Length)
                throw new InvalidDataException("A composite curve has fewer segments than its points need.");

            byte segment = tree.Segments[firstSegment + count++];

            pointsLeft -= segment is ArcSegment or FirstArcSegment ? 2 : 1;
        }

        if (pointsLeft < 0)
            throw new InvalidDataException("The segments of a composite curve do not fit its points.");

        return count;
    }

    private static Geometry<T> BuildCurveShape<T>(int shape, CurveTree tree, int srid, Func<int, T> makePoint) where T : IPoint, new()
    {
        byte type = tree.ShapeTypes[shape];
        int figure = tree.ShapeFigures[shape];
        bool isEmpty = figure < 0;

        switch (type)
        {
            case 1:
                return Geometry<T>.Create(isEmpty ? new List<T>() : new List<T> { makePoint(tree.FigurePointOffsets[figure]) }, GeometryType.Point, srid);

            case 2:
                return Geometry<T>.Create(isEmpty ? new List<T>() : FigurePoints(tree, figure, makePoint, stripClosingPoint: false), GeometryType.LineString, srid);

            case 3:
                var rings = new List<Geometry<T>>();

                for (int f = figure; !isEmpty && f < FiguresEnd(tree, shape); f++)
                    rings.Add(Geometry<T>.CreatePolygonRing(FigurePoints(tree, f, makePoint, stripClosingPoint: true), srid));

                return Geometry<T>.Create(rings, GeometryType.Polygon, srid);

            case 8:
                return isEmpty ? Geometry<T>.CreateEmpty(GeometryType.CircularString, srid) : BuildCurveFigure(tree, figure, srid, makePoint);

            case 9:
                return isEmpty ? Geometry<T>.CreateEmpty(GeometryType.CompoundCurve, srid) : BuildCurveFigure(tree, figure, srid, makePoint);

            case 10:
                var curveRings = new List<Geometry<T>>();

                for (int f = figure; !isEmpty && f < FiguresEnd(tree, shape); f++)
                    curveRings.Add(BuildCurveFigure(tree, f, srid, makePoint));

                return Geometry<T>.CreateCurvePolygon(curveRings, srid);

            case 4:
            case 5:
            case 6:
            case 7:
                var members = new List<Geometry<T>>();

                for (int j = 0; j < tree.ShapeParents.Length; j++)
                {
                    if (tree.ShapeParents[j] == shape)
                        members.Add(BuildCurveShape(j, tree, srid, makePoint));
                }

                return Geometry<T>.Create(members, type switch
                {
                    4 => GeometryType.MultiPoint,
                    5 => GeometryType.MultiLineString,
                    6 => GeometryType.MultiPolygon,
                    _ => GeometryType.GeometryCollection,
                }, srid);

            case 11:
                throw new NotSupportedException("A FullGlobe geography is not supported.");

            default:
                throw new InvalidDataException($"Unknown OpenGIS type {type}.");
        }
    }

    // one figure as the line it is: a line string (all its points, a closing one included), an arc string, or
    // a compound curve of both
    private static Geometry<T> BuildCurveFigure<T>(CurveTree tree, int figure, int srid, Func<int, T> makePoint) where T : IPoint, new()
    {
        switch (tree.FigureAttributes[figure])
        {
            case LineFigure:
                return Geometry<T>.Create(FigurePoints(tree, figure, makePoint, stripClosingPoint: false), GeometryType.LineString, srid);

            case ArcFigure:
                return Geometry<T>.CreateCircularString(FigurePoints(tree, figure, makePoint, stripClosingPoint: false), srid);

            case CompositeFigure:
                var parts = new List<Geometry<T>>();
                List<T>? points = null;
                bool isArc = false;

                int next = tree.FigurePointOffsets[figure];
                int end = tree.FigureEnd(figure);

                for (int s = tree.FigureSegmentStarts[figure]; next + 1 < end; s++)
                {
                    byte segment = tree.Segments[s];

                    if (segment is FirstLineSegment or FirstArcSegment || points is null)
                    {
                        AddPart(parts, points, isArc, srid);

                        // a part starts on the point the one before it ended on
                        points = new List<T> { makePoint(next) };
                        isArc = segment is FirstArcSegment or ArcSegment;
                    }

                    for (int taken = segment is ArcSegment or FirstArcSegment ? 2 : 1; taken > 0; taken--)
                        points.Add(makePoint(++next));
                }

                AddPart(parts, points, isArc, srid);

                return Geometry<T>.CreateCompoundCurve(parts, srid);

            default:
                throw new InvalidDataException($"Unknown figure attribute {tree.FigureAttributes[figure]} in a version 2 value.");
        }
    }

    private static void AddPart<T>(List<Geometry<T>> parts, List<T>? points, bool isArc, int srid) where T : IPoint, new()
    {
        if (points is null)
            return;

        parts.Add(isArc ? Geometry<T>.CreateCircularString(points, srid) : Geometry<T>.Create(points, GeometryType.LineString, srid));
    }

    // the figures of a shape run to the first figure of the next shape that has any
    private static int FiguresEnd(CurveTree tree, int shape)
    {
        int first = tree.ShapeFigures[shape];
        int end = tree.FigureAttributes.Length;

        foreach (int other in tree.ShapeFigures)
        {
            if (other > first && other < end)
                end = other;
        }

        return end;
    }

    private static List<T> FigurePoints<T>(CurveTree tree, int figure, Func<int, T> makePoint, bool stripClosingPoint) where T : IPoint, new()
    {
        int start = tree.FigurePointOffsets[figure];
        int end = tree.FigureEnd(figure);

        var points = new List<T>(end - start);

        for (int k = start; k < end; k++)
            points.Add(makePoint(k));

        // a polygon's ring is held without its closing point
        if (stripClosingPoint && points.Count >= 2 && points[0].X == points[^1].X && points[0].Y == points[^1].Y)
            points.RemoveAt(points.Count - 1);

        return points;
    }
}
