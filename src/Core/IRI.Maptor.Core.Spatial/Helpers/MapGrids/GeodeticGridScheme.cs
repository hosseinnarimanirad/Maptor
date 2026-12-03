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

        AddLines(MapGridAxis.X, MapGridLineKind.Major, major, major, geodeticView, options, frame, lines, placer);
        AddLines(MapGridAxis.Y, MapGridLineKind.Major, major, major, geodeticView, options, frame, lines, placer);

        // On a screen the subdivisions are ticks along the lines, not lines of their own.
        if (minor.HasValue && options.GraticuleTicks && frame.PixelSize.HasValue)
        {
            AddTicks(major, minor.Value, ladder, geodeticView, options, frame, lines);
        }
        else if (minor.HasValue)
        {
            AddLines(MapGridAxis.X, MapGridLineKind.Minor, minor.Value, major, geodeticView, options, frame, lines, placer);
            AddLines(MapGridAxis.Y, MapGridLineKind.Minor, minor.Value, major, geodeticView, options, frame, lines, placer);
        }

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

    private static void AddLines(
        MapGridAxis axis,
        MapGridLineKind kind,
        double step,
        double major,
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
            if (lines.Count >= options.MaxLines)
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

            lines.Add(new MapGridLine(axis, kind, value, MapGridGeometry.ToWebMercator(drawn[0])));

            placer.Place(
                new List<List<Point>> { geodetic },
                axis,
                kind,
                value,
                zone: null,
                MapGridLabelFormatter.GetGeodeticHighPart(value, major),
                (full, _) => MapGridLabelFormatter.FormatGeodetic(value, isLatitude: !isMeridian, major, full),
                groupKey: string.Empty);
        }
    }
}
