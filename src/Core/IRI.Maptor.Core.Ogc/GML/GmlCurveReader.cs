using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Ogc.GML;

/// <summary>
/// Reads the GML 3 curve elements (<c>Curve</c> with its <c>segments</c>, <c>CompositeCurve</c>,
/// <c>OrientableCurve</c>, <c>Ring</c>) into the positions of a line. Its one job is that: the arcs among the
/// segments are followed, as every reader follows a curve (<see cref="CurveReading"/>), so what comes back is
/// straight.
/// <para>
/// Segments read: <c>LineStringSegment</c>, <c>Geodesic</c>, <c>GeodesicString</c> (straight between their
/// positions), <c>Arc</c>, <c>ArcString</c>, <c>Circle</c> (the whole circle through three positions) and
/// <c>ArcByBulge</c>. Any other segment (<c>ArcByCenterPoint</c>, <c>CircleByCenterPoint</c>, the splines, ...)
/// gives a <see cref="FormatException"/> that names it. A segment is also read where a curve is expected, with
/// no <c>Curve</c> and <c>segments</c> around it: SQL Server writes an arc string that way.
/// </para>
/// </summary>
internal static class GmlCurveReader
{
    /// <summary>True for the elements <see cref="Read"/> reads.</summary>
    public static bool IsCurveElement(XElement element)
        => element.Name.LocalName is "Curve" or "CompositeCurve" or "OrientableCurve" or "Ring"
            or "Arc" or "ArcString" or "Circle" or "ArcByBulge";

    /// <summary>
    /// The positions (x, y and, when every position has one, z) of the line a curve element stands for.
    /// </summary>
    /// <param name="srid">Decides the tolerance: for 4326 the share of the radius alone.</param>
    public static List<double[]> Read(XElement curve, int srid)
    {
        var pieces = ReadPieces(curve);

        if (!pieces.Any(p => p.IsArc))
            return Join(pieces);

        bool hasZ = pieces.All(p => p.Positions.All(c => c.Length >= 3));

        return hasZ
            ? Follow(pieces, srid, c => new PointZ { X = c[0], Y = c[1], Z = c[2] }, p => new[] { p.X, p.Y, p.Z })
            : Follow(pieces, srid, c => new Point(c[0], c[1]), p => new[] { p.X, p.Y });
    }

    // one run of a curve: the positions of an arc string (start, a point on the arc, end, ...) or of straight segments
    private readonly struct Piece
    {
        public Piece(List<double[]> positions, bool isArc)
        {
            Positions = positions;
            IsArc = isArc;
        }

        public List<double[]> Positions { get; }

        public bool IsArc { get; }
    }

    private static List<Piece> ReadPieces(XElement curve)
    {
        switch (curve.Name.LocalName)
        {
            case "LineString":
            case "LinearRing":
                return new List<Piece> { new Piece(GmlGeometryReader.ReadCoordinates(curve), isArc: false) };

            case "Curve":
                return curve.Elements()
                    .Where(e => e.Name.LocalName == "segments")
                    .SelectMany(segments => segments.Elements())
                    .Select(ReadSegment)
                    .ToList();

            case "CompositeCurve":
            case "Ring":
                return Members(curve, "curveMember", "curveMembers").SelectMany(ReadPieces).ToList();

            case "OrientableCurve":
                var pieces = Members(curve, "baseCurve").SelectMany(ReadPieces).ToList();

                if ((string?)curve.Attribute("orientation") == "-")
                {
                    // the same line the other way: an arc string read backwards is still one
                    pieces.Reverse();

                    foreach (var piece in pieces)
                        piece.Positions.Reverse();
                }

                return pieces;

            default:
                // a segment standing by itself, as SQL Server writes an arc string: no Curve and segments around it
                return new List<Piece> { ReadSegment(curve) };
        }
    }

    private static IEnumerable<XElement> Members(XElement element, params string[] memberNames)
        => element.Elements().Where(e => memberNames.Contains(e.Name.LocalName)).SelectMany(member => member.Elements());

    private static Piece ReadSegment(XElement segment)
    {
        string name = segment.Name.LocalName;
        var positions = GmlGeometryReader.ReadCoordinates(segment);

        switch (name)
        {
            case "LineStringSegment":
            case "Geodesic":
            case "GeodesicString":
                return new Piece(positions, isArc: false);

            case "Arc":
                if (positions.Count != 3)
                    throw new FormatException($"An Arc has three positions; this one has {positions.Count}.");

                return new Piece(positions, isArc: true);

            case "ArcString":
                if (positions.Count < 3 || positions.Count % 2 == 0)
                    throw new FormatException($"An ArcString has an odd number of positions, at least three; this one has {positions.Count}.");

                return new Piece(positions, isArc: true);

            case "Circle":
                if (positions.Count != 3)
                    throw new FormatException($"A Circle has three positions; this one has {positions.Count}.");

                return new Piece(WholeCircle(positions), isArc: true);

            case "ArcByBulge":
                if (positions.Count != 2)
                    throw new FormatException($"An ArcByBulge has two positions; this one has {positions.Count}.");

                return new Piece(new List<double[]> { positions[0], BulgePoint(segment, positions), positions[1] }, isArc: true);

            default:
                throw new FormatException($"The curve segment '{name}' is not supported.");
        }
    }

    // The circle through three positions as two arcs: the three positions, then on round to the first again
    // through the middle of what is left (as GDAL builds it). A point added takes the Z of the third position.
    private static List<double[]> WholeCircle(List<double[]> positions)
    {
        var arc = CircularArc.FromThreePoints(positions[0][0], positions[0][1], positions[1][0], positions[1][1], positions[2][0], positions[2][1]);

        if (arc.IsStraight)
            throw new FormatException("The three positions of a Circle are on one line.");

        double wholeTurn = arc.SweepAngle > 0 ? 2 * Math.PI : -2 * Math.PI;
        double angle = arc.StartAngle + (arc.SweepAngle + wholeTurn) / 2;

        var added = Like(positions[2], arc.Center.X + arc.Radius * Math.Cos(angle), arc.Center.Y + arc.Radius * Math.Sin(angle));

        return new List<double[]> { positions[0], positions[1], positions[2], added, (double[])positions[0].Clone() };
    }

    // The point on the arc between two positions: off the middle of the chord by the bulge, on the side its
    // normal names (as GDAL reads it).
    private static double[] BulgePoint(XElement segment, List<double[]> positions)
    {
        double Number(string elementName)
        {
            var element = segment.Elements().FirstOrDefault(e => e.Name.LocalName == elementName)
                ?? throw new FormatException($"An ArcByBulge has no '{elementName}'.");

            return GmlCoordinateText.ParsePosition(element.Value)[0];
        }

        double bulge = Number("bulge"), normal = Number("normal");

        double[] from = positions[0], to = positions[1];

        double normalX = -(to[1] - from[1]), normalY = to[0] - from[0];
        double length = Math.Sqrt(normalX * normalX + normalY * normalY);

        if (length != 0)
        {
            normalX /= length;
            normalY /= length;
        }

        return Like(from, (from[0] + to[0]) / 2 + normalX * bulge * normal, (from[1] + to[1]) / 2 + normalY * bulge * normal);
    }

    // a position at (x, y) with the other values of the given one
    private static double[] Like(double[] position, double x, double y)
    {
        var result = (double[])position.Clone();

        result[0] = x;
        result[1] = y;

        return result;
    }

    private static List<double[]> Follow<T>(List<Piece> pieces, int srid, Func<double[], T> toPoint, Func<T, double[]> toPosition) where T : IPoint, new()
    {
        var members = new List<Geometry<T>>();
        List<T>? straight = null;

        foreach (var piece in pieces)
        {
            var points = piece.Positions.Select(toPoint).ToList();

            if (!piece.IsArc)
            {
                // straight pieces in a row are one line; the position where two meet is given once
                if (straight is null)
                    straight = points;
                else
                    straight.AddRange(points.Skip(1));

                continue;
            }

            if (straight is not null && straight.Count >= 2)
                members.Add(Geometry<T>.Create(straight, GeometryType.LineString, srid));

            straight = null;

            members.Add(Geometry<T>.CreateCircularString(CurveReading.MendFullCircles(points), srid));
        }

        if (straight is not null && straight.Count >= 2)
            members.Add(Geometry<T>.Create(straight, GeometryType.LineString, srid));

        try
        {
            return CurveReading.ToStraight(Geometry<T>.CreateCompoundCurve(members, srid)).Points!.Select(toPosition).ToList();
        }
        catch (ArgumentException e)
        {
            throw new FormatException($"A GML curve cannot be read: {e.Message}", e);
        }
    }

    // the positions of pieces that hold no arc, the position where two meet given once
    private static List<double[]> Join(List<Piece> pieces)
    {
        var result = new List<double[]>();

        foreach (var piece in pieces)
        {
            bool meets = result.Count > 0 && piece.Positions.Count > 0 && result[result.Count - 1].SequenceEqual(piece.Positions[0]);

            result.AddRange(meets ? piece.Positions.Skip(1) : piece.Positions);
        }

        return result;
    }
}
