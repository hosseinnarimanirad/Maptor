using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.Labeling;

/// <summary>
/// Where a polygon's label goes: inside the visible part of the polygon, as far from its border
/// as possible. Screen pixels. Nothing else: it does not measure or place the label.
/// </summary>
/// <remarks>
/// The point is the "pole of inaccessibility" (the centre of the largest circle that fits in the
/// polygon), found by splitting the polygon's box into cells and refining only the cells that can
/// still beat the best one. Unlike the mean of the vertices it is always inside, also for a
/// U-shaped polygon or one with a hole in the middle. The visible part is used, so a polygon
/// larger than the picture is labelled in the picture; a multipolygon is labelled on its largest
/// visible part.
/// <para>
/// The search is the costly part, so it is made only for a polygon that can hold the label: one
/// smaller than the label on either side has it at the mean of its visible corners, and the
/// label covers the polygon anyway.
/// </para>
/// </remarks>
public static class PolygonLabelPoint
{
    // below this size (pixels) no label fits inside, whatever its text
    private const double SmallPolygon = 8;

    // how close to the best possible point the search stops, in pixels, at the least
    private const double MinPrecision = 1;

    // a bound on the work for one polygon, whatever its shape
    private const int MaxCells = 4000;

    /// <summary>
    /// The label point of a polygon or a multipolygon (screen pixels); false when none of it is
    /// in <paramref name="view"/>.
    /// </summary>
    public static bool TryFind(Geometry<Point> geometry, BoundingBox view, out double x, out double y)
        => TryFind(geometry, view, 0, 0, out x, out y);

    /// <summary>
    /// The label point for a label of at least <paramref name="minWidth"/> x
    /// <paramref name="minHeight"/> pixels: a polygon smaller than that has it at the mean of its
    /// visible corners (no search), and the search stops a quarter of the label's height from the
    /// best point, closer than anyone sees.
    /// </summary>
    public static bool TryFind(Geometry<Point> geometry, BoundingBox view, double minWidth, double minHeight, out double x, out double y)
    {
        x = y = double.NaN;

        List<List<ScreenPoint>>? best = null;

        var bestArea = 0.0;

        if (geometry.Type == GeometryType.Polygon)
        {
            best = ClipPolygon(geometry, view, out bestArea);
        }
        else if (geometry.Type == GeometryType.MultiPolygon && geometry.Geometries is { } parts)
        {
            foreach (var part in parts)
            {
                var rings = ClipPolygon(part, view, out var area);

                if (rings is not null && area > bestArea)
                {
                    best = rings;
                    bestArea = area;
                }
            }
        }

        if (best is null)
            return false;

        return TryFindInside(best, minWidth, minHeight, out x, out y);
    }

    /// <summary>The pole of inaccessibility of rings already in pixels: the first is the outer one, the rest are holes.</summary>
    internal static bool TryFindInside(List<List<ScreenPoint>> rings, double minWidth, double minHeight, out double x, out double y)
    {
        x = y = double.NaN;

        var outer = rings[0];

        GetBounds(outer, out var minX, out var minY, out var maxX, out var maxY);

        var width = maxX - minX;
        var height = maxY - minY;

        if (!(width >= 0) || !(height >= 0))
            return false;

        // too small to hold the label: no search
        if (Math.Max(width, height) < SmallPolygon || width < minWidth || height < minHeight)
        {
            GetMean(outer, out x, out y);

            return true;
        }

        var precision = Math.Max(MinPrecision, minHeight / 4);

        var cellSize = Math.Min(width, height);

        // a very long thin polygon: fewer, larger cells to start with
        if (width / cellSize * (height / cellSize) > MaxCells / 4)
            cellSize = Math.Sqrt(width * height / (MaxCells / 4));

        if (cellSize <= 0)
        {
            x = minX + width / 2;
            y = minY + height / 2;

            return true;
        }

        var queue = new CellQueue();

        var half = cellSize / 2;

        for (var cx = minX; cx < maxX; cx += cellSize)
        {
            for (var cy = minY; cy < maxY; cy += cellSize)
                queue.Push(CreateCell(cx + half, cy + half, half, rings));
        }

        // the area centroid and the box's centre are good first guesses
        var bestCell = CreateCell(minX + width / 2, minY + height / 2, 0, rings);

        if (TryGetCentroid(outer, out var centroidX, out var centroidY))
        {
            var centroidCell = CreateCell(centroidX, centroidY, 0, rings);

            if (centroidCell.Distance > bestCell.Distance)
                bestCell = centroidCell;
        }

        var processed = 0;

        while (queue.Count > 0 && processed < MaxCells)
        {
            var cell = queue.Pop();

            processed++;

            if (cell.Distance > bestCell.Distance)
                bestCell = cell;

            // nothing inside this cell can be better by more than the precision
            if (cell.Max - bestCell.Distance <= precision)
                continue;

            var quarter = cell.Half / 2;

            queue.Push(CreateCell(cell.X - quarter, cell.Y - quarter, quarter, rings));
            queue.Push(CreateCell(cell.X + quarter, cell.Y - quarter, quarter, rings));
            queue.Push(CreateCell(cell.X - quarter, cell.Y + quarter, quarter, rings));
            queue.Push(CreateCell(cell.X + quarter, cell.Y + quarter, quarter, rings));
        }

        x = bestCell.X;
        y = bestCell.Y;

        return true;
    }

    /// <summary>The rings of one polygon cut to the view (outer first), and the visible area; null when nothing is visible.</summary>
    private static List<List<ScreenPoint>>? ClipPolygon(Geometry<Point> polygon, BoundingBox view, out double area)
    {
        area = 0;

        if (polygon.Geometries is not { Count: > 0 } rings || rings[0].Points is not { Count: > 2 } outerPoints)
            return null;

        if (!Intersects(outerPoints, view))
            return null;

        var outer = LabelClipping.ClipRing(outerPoints, view);

        if (outer.Count < 3)
            return null;

        area = Math.Abs(GetSignedArea(outer));

        var result = new List<List<ScreenPoint>> { outer };

        for (var i = 1; i < rings.Count; i++)
        {
            if (rings[i].Points is not { Count: > 2 } holePoints || !Intersects(holePoints, view))
                continue;

            var hole = LabelClipping.ClipRing(holePoints, view);

            if (hole.Count < 3)
                continue;

            area -= Math.Abs(GetSignedArea(hole));

            result.Add(hole);
        }

        return area > 0 ? result : null;
    }

    private static Cell CreateCell(double x, double y, double half, List<List<ScreenPoint>> rings)
        => new Cell(x, y, half, GetSignedDistance(x, y, rings));

    /// <summary>The distance from (x, y) to the polygon's border: positive inside, negative outside (even-odd over all rings).</summary>
    private static double GetSignedDistance(double x, double y, List<List<ScreenPoint>> rings)
    {
        var inside = false;

        var minSquared = double.PositiveInfinity;

        foreach (var ring in rings)
        {
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                var a = ring[i];
                var b = ring[j];

                if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
                    inside = !inside;

                minSquared = Math.Min(minSquared, GetSegmentDistanceSquared(x, y, a, b));
            }
        }

        var distance = Math.Sqrt(minSquared);

        return inside ? distance : -distance;
    }

    private static double GetSegmentDistanceSquared(double px, double py, ScreenPoint a, ScreenPoint b)
    {
        var x = a.X;
        var y = a.Y;
        var dx = b.X - x;
        var dy = b.Y - y;

        if (dx != 0 || dy != 0)
        {
            var t = ((px - x) * dx + (py - y) * dy) / (dx * dx + dy * dy);

            if (t > 1)
            {
                x = b.X;
                y = b.Y;
            }
            else if (t > 0)
            {
                x += dx * t;
                y += dy * t;
            }
        }

        dx = px - x;
        dy = py - y;

        return dx * dx + dy * dy;
    }

    internal static double GetSignedArea(List<ScreenPoint> ring)
    {
        var sum = 0.0;

        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            sum += (ring[j].X - ring[i].X) * (ring[j].Y + ring[i].Y);

        return sum / 2;
    }

    private static bool TryGetCentroid(List<ScreenPoint> ring, out double x, out double y)
    {
        double area = 0, sumX = 0, sumY = 0;

        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            var a = ring[i];
            var b = ring[j];

            var f = a.X * b.Y - b.X * a.Y;

            sumX += (a.X + b.X) * f;
            sumY += (a.Y + b.Y) * f;
            area += f * 3;
        }

        x = area == 0 ? double.NaN : sumX / area;
        y = area == 0 ? double.NaN : sumY / area;

        return area != 0 && !double.IsNaN(x) && !double.IsNaN(y);
    }

    private static void GetMean(List<ScreenPoint> ring, out double x, out double y)
    {
        double sumX = 0, sumY = 0;

        foreach (var point in ring)
        {
            sumX += point.X;
            sumY += point.Y;
        }

        x = sumX / ring.Count;
        y = sumY / ring.Count;
    }

    private static void GetBounds(List<ScreenPoint> ring, out double minX, out double minY, out double maxX, out double maxY)
    {
        minX = minY = double.PositiveInfinity;
        maxX = maxY = double.NegativeInfinity;

        foreach (var point in ring)
        {
            minX = Math.Min(minX, point.X);
            minY = Math.Min(minY, point.Y);
            maxX = Math.Max(maxX, point.X);
            maxY = Math.Max(maxY, point.Y);
        }
    }

    private static bool Intersects(List<Point> points, BoundingBox view)
    {
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity, maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;

        foreach (var point in points)
        {
            minX = Math.Min(minX, point.X);
            minY = Math.Min(minY, point.Y);
            maxX = Math.Max(maxX, point.X);
            maxY = Math.Max(maxY, point.Y);
        }

        return minX <= view.XMax && maxX >= view.XMin && minY <= view.YMax && maxY >= view.YMin;
    }

    private readonly struct Cell
    {
        public readonly double X;

        public readonly double Y;

        public readonly double Half;

        public readonly double Distance;

        // the best distance any point of the cell can have
        public readonly double Max;

        public Cell(double x, double y, double half, double distance)
        {
            X = x;
            Y = y;
            Half = half;
            Distance = distance;
            Max = distance + half * Math.Sqrt(2);
        }
    }

    // the cells with the highest Max first (netstandard2.1 has no PriorityQueue)
    private sealed class CellQueue
    {
        private readonly List<Cell> _heap = new List<Cell>();

        public int Count => _heap.Count;

        public void Push(Cell cell)
        {
            _heap.Add(cell);

            var i = _heap.Count - 1;

            while (i > 0)
            {
                var parent = (i - 1) / 2;

                if (_heap[parent].Max >= _heap[i].Max)
                    break;

                (_heap[parent], _heap[i]) = (_heap[i], _heap[parent]);

                i = parent;
            }
        }

        public Cell Pop()
        {
            var top = _heap[0];

            var last = _heap.Count - 1;

            _heap[0] = _heap[last];

            _heap.RemoveAt(last);

            var i = 0;

            while (true)
            {
                var left = 2 * i + 1;
                var right = left + 1;
                var largest = i;

                if (left < _heap.Count && _heap[left].Max > _heap[largest].Max)
                    largest = left;

                if (right < _heap.Count && _heap[right].Max > _heap[largest].Max)
                    largest = right;

                if (largest == i)
                    break;

                (_heap[largest], _heap[i]) = (_heap[i], _heap[largest]);

                i = largest;
            }

            return top;
        }
    }
}
