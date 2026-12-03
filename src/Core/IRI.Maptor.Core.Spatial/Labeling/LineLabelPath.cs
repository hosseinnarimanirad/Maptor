using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.Labeling;

/// <summary>
/// The longest visible piece of a line, and where a label of a given width goes on it: in the
/// middle of the piece, turned to the line's direction there, never upside down. Screen pixels,
/// Y downwards; angles in degrees, clockwise, as the screen turns them. Nothing else: it does not
/// measure or place the label.
/// </summary>
public sealed class LineLabelPath
{
    private readonly List<ScreenPoint> _points;

    // the distance along the piece to each point
    private readonly double[] _distances;

    private LineLabelPath(List<ScreenPoint> points)
    {
        _points = points;

        _distances = new double[points.Count];

        for (var i = 1; i < points.Count; i++)
        {
            var dx = points[i].X - points[i - 1].X;
            var dy = points[i].Y - points[i - 1].Y;

            _distances[i] = _distances[i - 1] + Math.Sqrt(dx * dx + dy * dy);
        }
    }

    /// <summary>The visible piece's length in pixels.</summary>
    public double Length => _distances[_distances.Length - 1];

    /// <summary>
    /// The longest piece of a line or a multiline inside <paramref name="view"/>; null when
    /// nothing of it is visible.
    /// </summary>
    public static LineLabelPath? Create(Geometry<Point> geometry, BoundingBox view)
    {
        var pieces = new List<List<ScreenPoint>>();

        if (geometry.Type == GeometryType.LineString)
        {
            AddPieces(geometry, view, pieces);
        }
        else if (geometry.Type == GeometryType.MultiLineString && geometry.Geometries is { } parts)
        {
            foreach (var part in parts)
                AddPieces(part, view, pieces);
        }

        LineLabelPath? longest = null;

        foreach (var piece in pieces)
        {
            if (piece.Count < 2)
                continue;

            var path = new LineLabelPath(piece);

            if (path.Length > 0 && (longest is null || path.Length > longest.Length))
                longest = path;
        }

        return longest;
    }

    /// <summary>
    /// The centre and the angle of a straight label <paramref name="width"/> pixels long, laid
    /// on the middle of the piece: its two ends sit on the line. The centre is moved
    /// <paramref name="offset"/> pixels to the label's top side, so a label can sit above the
    /// line instead of across it. False when the label is longer than the piece.
    /// </summary>
    public bool TryGetPosition(double width, double offset, out double x, out double y, out double angle)
    {
        x = y = angle = double.NaN;

        var length = Length;

        if (!(width <= length))
            return false;

        var middle = length / 2;

        var half = Math.Max(width, 1) / 2;

        var start = GetPoint(Math.Max(0, middle - half));
        var end = GetPoint(Math.Min(length, middle + half));

        var dx = end.X - start.X;
        var dy = end.Y - start.Y;

        if (dx * dx + dy * dy < 1e-12)
        {
            // the piece turns back on itself around the middle: the direction of the segment there
            GetSegmentDirection(middle, out dx, out dy);
        }

        angle = Math.Atan2(dy, dx) * 180 / Math.PI;

        // never upside down: text reads left to right, and a vertical label reads upwards
        if (angle >= 90)
            angle -= 180;
        else if (angle < -90)
            angle += 180;

        var radians = angle * Math.PI / 180;

        // the label's "up" on the screen (Y downwards)
        var upX = Math.Sin(radians);
        var upY = -Math.Cos(radians);

        x = (start.X + end.X) / 2 + upX * offset;
        y = (start.Y + end.Y) / 2 + upY * offset;

        return true;
    }

    /// <summary>The point of the piece at <paramref name="distance"/> pixels from its start.</summary>
    internal ScreenPoint GetPoint(double distance)
    {
        var index = Array.BinarySearch(_distances, distance);

        if (index >= 0)
            return _points[index];

        var next = ~index;

        if (next <= 0)
            return _points[0];

        if (next >= _points.Count)
            return _points[_points.Count - 1];

        var a = _points[next - 1];
        var b = _points[next];

        var segment = _distances[next] - _distances[next - 1];

        var t = segment > 0 ? (distance - _distances[next - 1]) / segment : 0;

        return new ScreenPoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
    }

    private void GetSegmentDirection(double distance, out double dx, out double dy)
    {
        var next = Array.BinarySearch(_distances, distance);

        next = next >= 0 ? Math.Max(1, next) : Math.Max(1, ~next);

        next = Math.Min(next, _points.Count - 1);

        dx = _points[next].X - _points[next - 1].X;
        dy = _points[next].Y - _points[next - 1].Y;
    }

    private static void AddPieces(Geometry<Point> line, BoundingBox view, List<List<ScreenPoint>> pieces)
    {
        if (line.Points is not { Count: > 1 } points)
            return;

        LabelClipping.ClipLine(points, view, pieces);
    }
}
