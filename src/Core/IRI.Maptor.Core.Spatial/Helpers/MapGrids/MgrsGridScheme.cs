using System;
using System.Collections.Generic;
using System.Globalization;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections.Mgrs;

namespace IRI.Maptor.Core.Spatial.Helpers.MapGrids;

/// <summary>
/// The MGRS grid, as lines: the edges of the grid zone cells, the edges of their 100 km squares,
/// and the 10 km to 10 m lines inside them.
/// </summary>
/// <remarks>
/// <para>
/// An MGRS grid is the UTM grid cut differently and numbered differently. It is cut at the
/// <em>grid zone cells</em> rather than at the nominal 6° strips — which is the same thing
/// everywhere except south-west Norway and Svalbard, where the cells are widened — and a line is
/// known by the digits it contributes to a reference, not by its whole number of metres. So each
/// cell in view is walked in its own UTM plane by the same walker the UTM grid uses.
/// </para>
/// <para>
/// Lines, not cells. <see cref="MgrsGridHelper"/> still builds the squares as polygons, for a
/// caller that needs to ask which square a position is in; on the map a shared edge drawn by both
/// its squares came out twice as dark as an edge at the border of the view.
/// </para>
/// <para>
/// How fine the grid is follows the zoom, by <see cref="MgrsGridHelper.ChooseLevel"/>. At the
/// coarsest step only the grid zone cells are drawn. The name of every square in view is written
/// in the middle of the part of it that can be seen, so one name stays in sight whether the view
/// is inside one square or spans several.
/// </para>
/// </remarks>
internal static class MgrsGridScheme
{
    /// <summary>MGRS covers the UTM band only; the polar caps need UPS.</summary>
    private const double MinLatitude = -80.0;

    private const double MaxLatitude = 84.0;

    private const double Square100Km = 100000.0;

    private const double MaxLongitude = 179.999999;

    /// <summary>Samples per edge when finding the visible part of a 100 km square.</summary>
    private const int SamplesPerSquareEdge = 4;

    /// <summary>The view, cut down to the latitudes MGRS covers.</summary>
    internal static BoundingBox ClipToCoverage(BoundingBox geodeticView)
    {
        if (geodeticView.IsNaN())
            return BoundingBox.NaN;

        var south = Math.Max(geodeticView.YMin, MinLatitude);
        var north = Math.Min(geodeticView.YMax, MaxLatitude);

        if (south >= north)
            return BoundingBox.NaN;

        return new BoundingBox(geodeticView.XMin, south, geodeticView.XMax, north);
    }

    internal static MapGrid Create(BoundingBox geodeticView, MapGridDefinition definition, MapGridOptions options, MapGridFrame frame)
    {
        var ellipsoid = Ellipsoids.WGS84;

        var level = ChooseLevel(geodeticView, definition, options);

        var size = level == MgrsGridLevel.GridZone ? 0.0 : MgrsGridHelper.GetCellSize(level);

        var lines = new List<MapGridLine>();

        var captions = new List<MapGridCaption>();

        var named = new HashSet<string>(StringComparer.Ordinal);

        var placer = new MapGridLabelPlacer(definition, options, frame);

        AddBandParallels(geodeticView, frame, options, lines);

        // One zone further each way than the nominal strips say: a widened cell (32V, 31X-37X)
        // reaches into its neighbour's strip.
        var firstZone = Math.Max(1, (int)MapProjects.FindUtmZone(geodeticView.XMin) - 1);

        var lastZone = Math.Min(60, (int)MapProjects.FindUtmZone(Math.Min(geodeticView.XMax, MaxLongitude)) + 1);

        foreach (var band in MgrsConverter.BandLetters)
        {
            var (bandSouth, bandNorth) = MgrsConverter.GetBandLatitudeRange(band);

            var south = Math.Max(geodeticView.YMin, bandSouth);
            var north = Math.Min(geodeticView.YMax, bandNorth);

            if (south >= north)
                continue;

            // North and south of the equator are different UTM origins.
            var isNorth = bandSouth >= 0;

            for (var zone = firstZone; zone <= lastZone; zone++)
            {
                var (cellWest, cellEast) = MgrsConverter.GetGridZoneLongitudeRange(zone, band);

                // 32X, 34X and 36X do not exist.
                if (double.IsNaN(cellWest) || double.IsNaN(cellEast))
                    continue;

                var west = Math.Max(geodeticView.XMin, cellWest);
                var east = Math.Min(geodeticView.XMax, cellEast);

                if (west >= east)
                    continue;

                var cell = new BoundingBox(west, south, east, north);

                // Each cell draws its own west edge; its east edge is its neighbour's west one.
                if (cellWest > geodeticView.XMin)
                    AddSeam(MapGridAxis.X, cellWest, new Point(cellWest, south), new Point(cellWest, north), zone, frame, options, lines);

                var gridZone = zone.ToString(CultureInfo.InvariantCulture) + band;

                if (level == MgrsGridLevel.GridZone)
                {
                    AddCaption(gridZone, cell, frame, captions, named);

                    continue;
                }

                if (lines.Count >= options.MaxLines)
                    continue;

                var centralMeridian = MapProjects.CalculateCentralMeridian(zone);

                var theZone = zone;

                var plane = MapGridGeometry.PlaneBounds(
                    point => MapProjects.GeodeticToUTM(point, ellipsoid, theZone, isNorth), cell, options.SamplesPerViewEdge);

                if (plane.IsNaN())
                    continue;

                Point Inverse(Point point) => MapProjects.UTMToGeodetic(point, ellipsoid, centralMeridian, isNorth);

                MapGridPlaneWalker.Walk(
                    cell,
                    plane,
                    Inverse,
                    size,
                    minor: null,
                    zone,
                    zone.ToString(CultureInfo.InvariantCulture) + (isNorth ? "N" : "S"),
                    options,
                    frame,
                    lines,
                    placer,
                    kindOf: value => MapGridPlaneWalker.IsMultipleOf(value, Square100Km) ? MapGridLineKind.Block : MapGridLineKind.Major,
                    labelOf: (axis, value) => GetLabel(value, size, level));

                AddSquareNames(cell, plane, Inverse, frame, captions, named);
            }
        }

        lines.AddRange(placer.Ticks);

        return new MapGrid(definition, size, null, lines, placer.Labels, frame.Collar, captions);
    }

    /// <summary>
    /// How fine the grid is: pinned by the definition's interval, or else chosen from how much
    /// ground is in view.
    /// </summary>
    private static MgrsGridLevel ChooseLevel(BoundingBox geodeticView, MapGridDefinition definition, MapGridOptions options)
    {
        if (!definition.MajorInterval.HasValue)
            return MgrsGridHelper.ChooseLevel(geodeticView, options.MgrsMaxCellsAcross);

        var interval = definition.MajorInterval.Value;

        // Anything coarser than a 100 km square is the grid zone cells alone.
        if (double.IsNaN(interval) || interval > Square100Km)
            return MgrsGridLevel.GridZone;

        foreach (var level in new[] { MgrsGridLevel.Km100, MgrsGridLevel.Km10, MgrsGridLevel.Km1, MgrsGridLevel.M100, MgrsGridLevel.M10 })
        {
            if (MgrsGridHelper.GetCellSize(level) <= interval)
                return level;
        }

        return MgrsGridLevel.M10;
    }

    /// <summary>
    /// What a line is known by: its digits inside the 100 km square, spelled out with the square's
    /// name on the first line met in each square. A 100 km grid writes nothing on its lines — the
    /// names of the squares say it all.
    /// </summary>
    private static (long HighPart, Func<bool, Point, string> Text)? GetLabel(double value, double size, MgrsGridLevel level)
    {
        if (level <= MgrsGridLevel.Km100)
            return null;

        var digits = MgrsGridHelper.GetPrincipalDigits(value, size, (int)level);

        // The run is the 100 km square: crossing into the next one spells the reference out again.
        var square = (long)Math.Floor(value / Square100Km + 1e-9);

        return (square, (full, position) => full ? Spell(position, digits) : digits);
    }

    /// <summary><c>36</c> becomes <c>39S WV 36</c>, named for where the value is written.</summary>
    private static string Spell(Point geodeticPosition, string digits)
    {
        return MgrsConverter.TryFromGeodetic(geodeticPosition.X, geodeticPosition.Y, MgrsPrecision.Km100, out var square)
            ? square + " " + digits
            : digits;
    }

    /// <summary>The parallels between latitude bands: the top and bottom edges of the grid zone cells.</summary>
    private static void AddBandParallels(BoundingBox geodeticView, MapGridFrame frame, MapGridOptions options, List<MapGridLine> lines)
    {
        foreach (var band in MgrsConverter.BandLetters)
        {
            var (bandSouth, _) = MgrsConverter.GetBandLatitudeRange(band);

            // Strictly inside: the bottom of the lowest band in view is the edge of the view.
            if (bandSouth <= geodeticView.YMin || bandSouth >= geodeticView.YMax)
                continue;

            AddSeam(
                MapGridAxis.Y,
                bandSouth,
                new Point(geodeticView.XMin, bandSouth),
                new Point(geodeticView.XMax, bandSouth),
                zone: null,
                frame,
                options,
                lines);
        }
    }

    private static void AddSeam(
        MapGridAxis axis, double value, Point from, Point to, int? zone, MapGridFrame frame, MapGridOptions options, List<MapGridLine> lines)
    {
        if (lines.Count >= options.MaxLines)
            return;

        // Meridians and parallels are straight in Web Mercator: two vertices are exact.
        foreach (var drawn in frame.ClipForDrawing(new List<Point> { from, to }))
        {
            lines.Add(new MapGridLine(axis, MapGridLineKind.ZoneSeam, value, MapGridGeometry.ToWebMercator(drawn), zone));
        }
    }

    /// <summary>
    /// Names every 100 km square of one grid zone cell that is in view, in the middle of the part
    /// of it that can be seen.
    /// </summary>
    private static void AddSquareNames(
        BoundingBox cell,
        BoundingBox plane,
        Func<Point, Point> inverse,
        MapGridFrame frame,
        List<MapGridCaption> captions,
        HashSet<string> named)
    {
        var firstEasting = Math.Floor(plane.XMin / Square100Km) * Square100Km;
        var firstNorthing = Math.Floor(plane.YMin / Square100Km) * Square100Km;

        var columns = (int)Math.Ceiling((plane.XMax - firstEasting) / Square100Km);
        var rows = (int)Math.Ceiling((plane.YMax - firstNorthing) / Square100Km);

        if (columns <= 0 || rows <= 0 || (long)columns * rows > 400)
            return;

        var visibleCell = cell.Intersect(frame.LineBox);

        if (visibleCell.IsNaN() || !visibleCell.IsValid())
            return;

        for (var column = 0; column < columns; column++)
        {
            for (var row = 0; row < rows; row++)
            {
                var easting = firstEasting + column * Square100Km;
                var northing = firstNorthing + row * Square100Km;

                var visible = GetVisiblePart(easting, northing, inverse, visibleCell);

                if (visible.IsNaN())
                    continue;

                AddCaption(null, visible, frame, captions, named);
            }
        }
    }

    /// <summary>
    /// The box of the part of a 100 km square that lies inside <paramref name="within"/>, found by
    /// walking the square's outline and holding every vertex inside the box. A square wholly
    /// outside collapses to nothing and is reported as <see cref="BoundingBox.NaN"/>.
    /// </summary>
    private static BoundingBox GetVisiblePart(double easting, double northing, Func<Point, Point> inverse, BoundingBox within)
    {
        double xMin = double.MaxValue, xMax = double.MinValue, yMin = double.MaxValue, yMax = double.MinValue;

        void Walk(double fromEasting, double fromNorthing, double toEasting, double toNorthing)
        {
            for (var i = 0; i < SamplesPerSquareEdge; i++)
            {
                var t = (double)i / SamplesPerSquareEdge;

                var geodetic = inverse(new Point(
                    fromEasting + (toEasting - fromEasting) * t,
                    fromNorthing + (toNorthing - fromNorthing) * t));

                if (geodetic is null || !MapGridGeometry.IsFinite(geodetic))
                    continue;

                var longitude = Math.Min(Math.Max(geodetic.X, within.XMin), within.XMax);
                var latitude = Math.Min(Math.Max(geodetic.Y, within.YMin), within.YMax);

                xMin = Math.Min(xMin, longitude);
                xMax = Math.Max(xMax, longitude);
                yMin = Math.Min(yMin, latitude);
                yMax = Math.Max(yMax, latitude);
            }
        }

        Walk(easting, northing, easting + Square100Km, northing);
        Walk(easting + Square100Km, northing, easting + Square100Km, northing + Square100Km);
        Walk(easting + Square100Km, northing + Square100Km, easting, northing + Square100Km);
        Walk(easting, northing + Square100Km, easting, northing);

        if (xMin >= xMax || yMin >= yMax)
            return BoundingBox.NaN;

        return new BoundingBox(xMin, yMin, xMax, yMax);
    }

    /// <summary>The least room, in pixels, a name needs to be worth writing.</summary>
    private const double MinCaptionWidth = 64;

    private const double MinCaptionHeight = 24;

    /// <summary>The same test without a pixel size: a share of the view.</summary>
    private const double MinCaptionShareX = 0.06;

    private const double MinCaptionShareY = 0.04;

    /// <summary>
    /// Writes a name in the middle of a box, unless the box is too small to hold it or the name is
    /// already on the map.
    /// </summary>
    /// <param name="text">The name, or null to name the 100 km square the middle of the box is in.</param>
    private static void AddCaption(string? text, BoundingBox geodeticBox, MapGridFrame frame, List<MapGridCaption> captions, HashSet<string> named)
    {
        if (frame.IsSilent)
            return;

        var visible = geodeticBox.Intersect(frame.LineBox);

        if (visible.IsNaN() || !visible.IsValid() || visible.Width <= 0 || visible.Height <= 0)
            return;

        var southWest = MapGridGeometry.ToWebMercator(visible.XMin, visible.YMin);
        var northEast = MapGridGeometry.ToWebMercator(visible.XMax, visible.YMax);

        var width = northEast.X - southWest.X;
        var height = northEast.Y - southWest.Y;

        if (frame.PixelSize.HasValue)
        {
            if (width < MinCaptionWidth * frame.PixelSize.Value || height < MinCaptionHeight * frame.PixelSize.Value)
                return;
        }
        else
        {
            var viewSouthWest = MapGridGeometry.ToWebMercator(frame.View.XMin, frame.View.YMin);
            var viewNorthEast = MapGridGeometry.ToWebMercator(frame.View.XMax, frame.View.YMax);

            if (width < (viewNorthEast.X - viewSouthWest.X) * MinCaptionShareX
                || height < (viewNorthEast.Y - viewSouthWest.Y) * MinCaptionShareY)
            {
                return;
            }
        }

        // The middle on the map, not in degrees: a parallel's spacing grows with latitude.
        var centre = new Point((southWest.X + northEast.X) / 2, (southWest.Y + northEast.Y) / 2);

        if (text is null)
        {
            var geodeticCentre = MapProjects.WebMercatorToGeodeticWgs84(centre);

            if (!MgrsConverter.TryFromGeodetic(geodeticCentre.X, geodeticCentre.Y, MgrsPrecision.Km100, out text))
                return;
        }

        if (string.IsNullOrEmpty(text) || !named.Add(text))
            return;

        captions.Add(new MapGridCaption(text, centre));
    }
}
