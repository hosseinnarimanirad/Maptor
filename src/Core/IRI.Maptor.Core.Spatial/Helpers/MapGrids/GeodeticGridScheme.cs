using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Core.Spatial.Helpers.MapGrids;

/// <summary>
/// The graticule: meridians and parallels.
/// </summary>
/// <remarks>
/// The simplest of the three schemes, and the only one that needs no sampling. Web Mercator maps
/// every meridian and every parallel to a straight line, so each is exactly two vertices — and
/// because the values are read straight off the view's own degrees, there is no plane to walk and
/// no clipping to do.
/// </remarks>
internal static class GeodeticGridScheme
{
    internal static MapGrid Create(BoundingBox geodeticView, MapGridDefinition definition, MapGridOptions options, MapGridFrame frame)
    {
        var ladder = MapGridLadders.Degrees;

        var span = Math.Max(geodeticView.Width, geodeticView.Height);

        var major = definition.MajorInterval ?? MapGridLadders.ChooseMajor(span, ladder, options.MinMajorLines, options.MaxMajorLines);

        var minor = options.ShowMinorLines ? MapGridLadders.MinorOf(major, ladder) : null;

        var lines = new List<MapGridLine>();

        var placer = new MapGridLabelPlacer(definition, options, frame);

        // When the subdivisions are numbered too, it is their interval the values are written to.
        var labelInterval = minor.HasValue && options.LabelMinorLines ? minor.Value : major;

        AddLines(MapGridAxis.X, MapGridLineKind.Major, major, major, labelInterval, isDrawn: true, geodeticView, options, frame, lines, placer);
        AddLines(MapGridAxis.Y, MapGridLineKind.Major, major, major, labelInterval, isDrawn: true, geodeticView, options, frame, lines, placer);

        // On a screen the subdivisions are ticks along the lines, not lines of their own: only
        // their values reach the edges.
        var asTicks = minor.HasValue && options.GraticuleTicks && frame.PixelSize.HasValue;

        if (asTicks)
            AddTicks(major, minor!.Value, ladder, geodeticView, options, frame, lines);

        if (minor.HasValue)
        {
            AddLines(MapGridAxis.X, MapGridLineKind.Minor, minor.Value, major, labelInterval, isDrawn: !asTicks, geodeticView, options, frame, lines, placer);
            AddLines(MapGridAxis.Y, MapGridLineKind.Minor, minor.Value, major, labelInterval, isDrawn: !asTicks, geodeticView, options, frame, lines, placer);
        }

        if (options.ShowInnerValues && frame.PixelSize.HasValue && frame.IsLaidOutInPixels)
            AddInnerValues(major, geodeticView, options, frame, placer);

        lines.AddRange(placer.Ticks);

        return new MapGrid(definition, major, minor, lines, placer.Labels, frame.Collar);
    }

    /// <summary>
    /// The subdivisions as ticks across every meridian and parallel drawn: long at each multiple of
    /// <paramref name="minor"/>, short at the next finer step of the ladder where that leaves them
    /// room. None where two lines cross: the crossing is the mark.
    /// </summary>
    private static void AddTicks(
        double major,
        double minor,
        IReadOnlyList<double> ladder,
        BoundingBox view,
        MapGridOptions options,
        MapGridFrame frame,
        List<MapGridLine> lines)
    {
        var pixelSize = frame.PixelSize!.Value;

        // Along a parallel a degree is the same number of pixels everywhere; up a meridian it is
        // more, never less, so what has room along a parallel has room everywhere.
        var pixelsPerDegree = (MapGridGeometry.ToWebMercator(view.XMax, 0).X - MapGridGeometry.ToWebMercator(view.XMin, 0).X) / view.Width / pixelSize;

        if (minor * pixelsPerDegree < options.MinTickSpacing)
            return;

        var fine = MapGridLadders.MinorOf(minor, ladder);

        var step = fine.HasValue && fine.Value * pixelsPerDegree >= options.MinTickSpacing ? fine.Value : minor;

        var box = frame.LineBox;

        var limit = lines.Count + options.MaxLines * 8;

        foreach (var lineAxis in new[] { MapGridAxis.X, MapGridAxis.Y })
        {
            var isMeridian = lineAxis == MapGridAxis.X;

            // the lines the ticks sit on, and the values the ticks mark along them
            var firstLine = Math.Ceiling((isMeridian ? box.XMin : box.YMin) / major) * major;
            var lastLine = isMeridian ? box.XMax : box.YMax;

            var firstTick = Math.Ceiling((isMeridian ? box.YMin : box.XMin) / step) * step;
            var lastTick = isMeridian ? box.YMax : box.XMax;

            for (var line = firstLine; line <= lastLine; line += major)
            {
                for (var i = 0; ; i++)
                {
                    var value = firstTick + i * step;

                    if (value > lastTick || lines.Count >= limit)
                        break;

                    if (MapGridPlaneWalker.IsMultipleOf(value, major))
                        continue;

                    var length = MapGridPlaneWalker.IsMultipleOf(value, minor) ? options.LongTickLength : options.ShortTickLength;

                    var half = length * pixelSize / 2;

                    var centre = isMeridian ? MapGridGeometry.ToWebMercator(line, value) : MapGridGeometry.ToWebMercator(value, line);

                    var ends = isMeridian
                        ? new List<Point> { new Point(centre.X - half, centre.Y), new Point(centre.X + half, centre.Y) }
                        : new List<Point> { new Point(centre.X, centre.Y - half), new Point(centre.X, centre.Y + half) };

                    // a tick on a meridian marks a latitude, and the other way round
                    lines.Add(new MapGridLine(isMeridian ? MapGridAxis.Y : MapGridAxis.X, MapGridLineKind.Tick, value, ends));
                }
            }
        }
    }

    /// <summary>
    /// The values written inside the map: each meridian's beside the parallel nearest the middle of
    /// the view, each parallel's beside the meridian nearest the middle, spelled out. A meridian's
    /// sits to the right of its line and below that parallel, a parallel's above its line and to
    /// the left of that meridian, so the two at the middle crossing do not meet.
    /// </summary>
    private static void AddInnerValues(double major, BoundingBox view, MapGridOptions options, MapGridFrame frame, MapGridLabelPlacer placer)
    {
        var pixelSize = frame.PixelSize!.Value;

        var box = frame.LineBox;

        var middleMeridian = Math.Round((box.XMin + box.XMax) / 2 / major) * major;
        var middleParallel = Math.Round((box.YMin + box.YMax) / 2 / major) * major;

        if (middleMeridian < box.XMin || middleMeridian > box.XMax || middleParallel < box.YMin || middleParallel > box.YMax)
            return;

        var southWest = MapGridGeometry.ToWebMercator(box.XMin, box.YMin);
        var northEast = MapGridGeometry.ToWebMercator(box.XMax, box.YMax);

        // clear of the values along the edges
        var margin = (options.BandDepth + options.LabelHeight) * pixelSize;

        var rise = (options.LabelHeight / 2 + 3) * pixelSize;

        foreach (var axis in new[] { MapGridAxis.X, MapGridAxis.Y })
        {
            var isMeridian = axis == MapGridAxis.X;

            var first = Math.Ceiling((isMeridian ? box.XMin : box.YMin) / major) * major;
            var last = isMeridian ? box.XMax : box.YMax;

            for (var value = first; value <= last && !placer.IsFull; value += major)
            {
                var text = MapGridLabelFormatter.FormatGeodetic(value, isLatitude: !isMeridian, major, full: true);

                if (text.Length == 0)
                    continue;

                var aside = (text.Length * options.LabelCharacterWidth / 2 + 5) * pixelSize;

                var crossing = isMeridian ? MapGridGeometry.ToWebMercator(value, middleParallel) : MapGridGeometry.ToWebMercator(middleMeridian, value);

                var position = isMeridian
                    ? new Point(crossing.X + aside, crossing.Y - rise)
                    : new Point(crossing.X - aside, crossing.Y + rise);

                if (position.X - aside < southWest.X + margin || position.X + aside > northEast.X - margin
                    || position.Y < southWest.Y + margin || position.Y > northEast.Y - margin)
                {
                    continue;
                }

                placer.AddInside(new MapGridLabel(text, position, axis, MapGridSide.None, MapGridLineKind.Major, isFull: true, value));
            }
        }
    }

    private static void AddLines(
        MapGridAxis axis,
        MapGridLineKind kind,
        double step,
        double major,
        double labelInterval,
        bool isDrawn,
        BoundingBox view,
        MapGridOptions options,
        MapGridFrame frame,
        List<MapGridLine> lines,
        MapGridLabelPlacer placer)
    {
        var from = axis == MapGridAxis.X ? view.XMin : view.YMin;
        var to = axis == MapGridAxis.X ? view.XMax : view.YMax;

        var first = Math.Ceiling(from / step) * step;

        var count = (int)Math.Floor((to - first) / step) + 1;

        if (count <= 0 || count > options.MaxLines * 4)
            return;

        var isMeridian = axis == MapGridAxis.X;

        for (var i = 0; i < count; i++)
        {
            // the cap is on lines drawn; a subdivision shown as ticks adds none
            if (isDrawn && lines.Count >= options.MaxLines)
                return;

            var value = first + i * step;

            if (kind == MapGridLineKind.Minor && MapGridPlaneWalker.IsMultipleOf(value, major))
                continue;

            var geodetic = isMeridian
                ? new List<Point> { new Point(value, view.YMin), new Point(value, view.YMax) }
                : new List<Point> { new Point(view.XMin, value), new Point(view.XMax, value) };

            // With a collar the line stops at its inside edge, and one that falls under a side band
            // is not drawn at all.
            var drawn = frame.ClipForDrawing(geodetic);

            if (drawn.Count == 0)
                continue;

            // A subdivision shown as ticks has no line of its own, only a value where it would
            // meet the edge.
            if (isDrawn)
                lines.Add(new MapGridLine(axis, kind, value, MapGridGeometry.ToWebMercator(drawn[0])));

            placer.Place(
                new List<List<Point>> { geodetic },
                axis,
                kind,
                value,
                zone: null,
                MapGridLabelFormatter.GetGeodeticHighPart(value, labelInterval),
                (full, _) => MapGridLabelFormatter.FormatGeodetic(value, isLatitude: !isMeridian, labelInterval, full),
                groupKey: string.Empty);
        }
    }
}
