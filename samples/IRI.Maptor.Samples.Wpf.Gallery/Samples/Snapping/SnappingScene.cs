using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.Snapping;

/// <summary>
/// A made-up neighbourhood of about 640 × 420 m, laid out so that every kind of snap target has a clear spot: roads
/// with free ends, a crossing and a T junction that have no vertex, parcels with corners and long sides, and a power
/// line with its towers. Water and a park are there for the look. It builds the layers and names the spots; it does
/// not touch the map.
/// <para>Positions are written in metres east and north of <see cref="Origin"/> and returned in Web Mercator.</para>
/// </summary>
public static class SnappingScene
{
    public const string WaterLayer = "Water";
    public const string ParkLayer = "Park";
    public const string RoadsLayer = "Roads";
    public const string ParcelsLayer = "Parcels";
    public const string PowerLineLayer = "Power line";
    public const string TowersLayer = "Towers";

    /// <summary>The layers that are there for the look only; the page leaves them out of snapping.</summary>
    public static IReadOnlyList<string> BackdropLayers { get; } = [WaterLayer, ParkLayer];

    // the south-west corner of the scene (WGS 84); no base map is shown, so the place does not matter
    private const double OriginLongitude = 2.20;
    private const double OriginLatitude = 48.84;

    private const double MetresPerDegree = 111_320;

    private const int Srid = SridHelper.WebMercator;

    // ---------------------------------------------------------------- the shapes, in metres

    private static readonly (double X, double Y)[] MainStreet = [(10, 130), (430, 120), (590, 60)];

    // crosses the main street and the power line between their vertices
    private static readonly (double X, double Y)[] CrossStreet = [(280, 10), (320, 390)];

    private static readonly (double X, double Y)[] PowerLine = [(30, 60), (170, 40), (320, 65), (460, 35), (585, 15)];

    // parcels: 3 × 2 of 70 × 80 m, north of the main street and east of the cross street
    private const double BlockWest = 340, BlockSouth = 170, ParcelWidth = 70, ParcelHeight = 80;

    // where the lane leaves the main street: on its first segment, which has no vertex there
    private static readonly (double X, double Y) LaneStart = Along(MainStreet[0], MainStreet[1], 0.26);

    private static readonly (double X, double Y)[] Lane = [LaneStart, (120, 250), (180, 300)];

    // ---------------------------------------------------------------- the named spots

    /// <summary>The free end of the lane: a line end.</summary>
    public static Point LaneEnd => At(Lane[^1]);

    /// <summary>The bend of the lane: a vertex.</summary>
    public static Point LaneBend => At(Lane[1]);

    /// <summary>The west end of the main street: a line end.</summary>
    public static Point MainStreetEnd => At(MainStreet[0]);

    /// <summary>The bend of the main street: a vertex.</summary>
    public static Point MainStreetBend => At(MainStreet[1]);

    /// <summary>Where the cross street crosses the main street; neither has a vertex there: an intersection.</summary>
    public static Point Crossing => At(Intersection(MainStreet[0], MainStreet[1], CrossStreet[0], CrossStreet[1]));

    /// <summary>Where the lane meets the main street, which has no vertex there: an intersection (a T junction).</summary>
    public static Point Junction => At(LaneStart);

    /// <summary>Where the power line crosses the cross street: an intersection of two layers.</summary>
    public static Point PowerCrossing => At(Intersection(PowerLine[1], PowerLine[2], CrossStreet[0], CrossStreet[1]));

    /// <summary>The south-west corner of the block of parcels: a vertex.</summary>
    public static Point ParcelCorner => At(BlockWest, BlockSouth);

    /// <summary>The middle of the south side of the first parcel: a midpoint.</summary>
    public static Point ParcelSideMiddle => At(BlockWest + ParcelWidth / 2, BlockSouth);

    /// <summary>A point a quarter along the west side of the first parcel: an edge, nothing more.</summary>
    public static Point ParcelSidePoint => At(BlockWest, BlockSouth + ParcelHeight * 0.25);

    /// <summary>The middle of the first segment of the cross street, north of the crossing: a midpoint of a road.</summary>
    public static Point CrossStreetMiddle => At(Along(CrossStreet[0], CrossStreet[1], 0.5));

    /// <summary>The towers, west to east; the first and the last are also the ends of the power line.</summary>
    public static IReadOnlyList<Point> Towers { get; } = PowerLine.Select(At).ToList();

    /// <summary>The whole scene with a margin.</summary>
    public static BoundingBox Extent
    {
        get
        {
            var southWest = At(-20, -10);
            var northEast = At(620, 410);

            return new BoundingBox(southWest.X, southWest.Y, northEast.X, northEast.Y);
        }
    }

    /// <summary>
    /// A plot sketched beside the parcels with its corners a few metres off: edit it and drag them onto the parcel
    /// corners and the street. Rings are not closed.
    /// </summary>
    public static Geometry<Point> SketchedPlot()
        => Geometry<Point>.CreatePolygon(Points((348, 138), (404, 136), (407, 163), (346, 165)), Srid);

    /// <summary>The look of <see cref="SketchedPlot"/>: the parcels' outline colour, so it reads as one more of them.</summary>
    public static VisualParameters SketchedPlotStyle() => new(Brush("#33B15B34"), Brush("#B15B34"), 2, 1);

    // ---------------------------------------------------------------- the layers

    private const string RoadColor = "#5E594F", ParcelColor = "#B15B34", PowerColor = "#2E5236";

    /// <summary>The layers in drawing order: the backdrop first, the towers on top.</summary>
    public static IReadOnlyList<VectorLayer> CreateLayers() =>
    [
        Layer(WaterLayer, [River()], new VisualParameters(Brush("#BDD7E5"), Brush("#9CC3D8"), 1, 1)),
        Layer(ParkLayer, [Park()], new VisualParameters(Brush("#CFE2C4"), Brush("#A9C99A"), 1, 1)),
        Layer(ParcelsLayer, Parcels(), new VisualParameters(Brush("#EBD9C8"), Brush(ParcelColor), 2, 1)),
        Layer(RoadsLayer, [Line(MainStreet), Line(CrossStreet), Line(Lane)], new VisualParameters(null, Brush(RoadColor), 5, 1)),
        Layer(PowerLineLayer, [Line(PowerLine)], new VisualParameters(null, Brush(PowerColor), 2, 1) { DashStyle = DashStyles.Dash }),
        Layer(TowersLayer, PowerLine.Select(p => Geometry<Point>.Create(At(p).X, At(p).Y, Srid)).ToList(),
            new VisualParameters(Brush(PowerColor), Brush("#F4F1EA"), 2, 1) { PointSymbol = new SimplePointSymbolizer(pointSize: 10) }),
    ];

    /// <summary>
    /// The names of the layers that are snapped to, each at a spot beside its features and in its colour, so the
    /// label of a snap marker ("Vertex — Towers") can be matched to what is on the map. Positions are WGS 84.
    /// </summary>
    public static IReadOnlyList<(string Text, Point Position, string Color)> Labels { get; } =
    [
        (RoadsLayer, Geodetic(62, 143), RoadColor),
        (ParcelsLayer, Geodetic(445, 348), ParcelColor),
        (PowerLineLayer, Geodetic(245, 34), PowerColor),
        (TowersLayer, Geodetic(30, 38), PowerColor),
    ];

    private static VectorLayer Layer(string name, IReadOnlyList<Geometry<Point>> geometries, VisualParameters parameters)
    {
        var features = geometries
            .Select((g, i) => new Feature<Point>(g, new Dictionary<string, object> { ["Name"] = $"{name} {i + 1}" }))
            .ToList();

        return new VectorLayer(name, new MemoryDataSource(features), parameters,
            LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.DrawingVisual, ScaleInterval.All);
    }

    private static List<Geometry<Point>> Parcels()
    {
        var parcels = new List<Geometry<Point>>();

        for (int row = 0; row < 2; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                var x = BlockWest + column * ParcelWidth;
                var y = BlockSouth + row * ParcelHeight;

                // the east side of the block leans in, so not every edge is upright
                var lean = column == 2 ? 12 * (row + 1) : 0;
                var leanBelow = column == 2 ? 12 * row : 0;

                parcels.Add(Geometry<Point>.CreatePolygon(
                    Points((x, y), (x + ParcelWidth - leanBelow, y), (x + ParcelWidth - lean, y + ParcelHeight), (x, y + ParcelHeight)), Srid));
            }
        }

        return parcels;
    }

    /// <summary>A band of 56 m along a curve through the north-west corner.</summary>
    private static Geometry<Point> River()
    {
        const int steps = 24;
        const double halfWidth = 28;

        (double X, double Y) start = (-140, 215), control = (40, 300), end = (160, 500);

        var left = new List<(double, double)>();
        var right = new List<(double, double)>();

        for (int i = 0; i <= steps; i++)
        {
            var t = i / (double)steps;

            var x = (1 - t) * (1 - t) * start.X + 2 * t * (1 - t) * control.X + t * t * end.X;
            var y = (1 - t) * (1 - t) * start.Y + 2 * t * (1 - t) * control.Y + t * t * end.Y;

            var dx = 2 * (1 - t) * (control.X - start.X) + 2 * t * (end.X - control.X);
            var dy = 2 * (1 - t) * (control.Y - start.Y) + 2 * t * (end.Y - control.Y);
            var length = Math.Sqrt(dx * dx + dy * dy);

            left.Add((x - dy / length * halfWidth, y + dx / length * halfWidth));
            right.Add((x + dy / length * halfWidth, y - dx / length * halfWidth));
        }

        right.Reverse();

        return Geometry<Point>.CreatePolygon(Points(left.Concat(right).ToArray()), Srid);
    }

    /// <summary>A rounded green between the lane and the cross street.</summary>
    private static Geometry<Point> Park()
    {
        const int steps = 36;

        var ring = new (double, double)[steps];

        for (int i = 0; i < steps; i++)
        {
            var angle = 2 * Math.PI * i / steps;

            // a little off a plain ellipse
            var radius = 1 + 0.08 * Math.Sin(3 * angle);

            ring[i] = (212 + 50 * radius * Math.Cos(angle), 208 + 44 * radius * Math.Sin(angle));
        }

        return Geometry<Point>.CreatePolygon(Points(ring), Srid);
    }

    // ---------------------------------------------------------------- helpers

    private static Geometry<Point> Line((double X, double Y)[] points)
        => Geometry<Point>.Create(Points(points), GeometryType.LineString, Srid);

    private static List<Point> Points(params (double X, double Y)[] points) => points.Select(At).ToList();

    private static Point At((double X, double Y) metres) => At(metres.X, metres.Y);

    /// <summary>Metres east and north of the origin as a Web Mercator point.</summary>
    private static Point At(double east, double north) => MapProjects.GeodeticWgs84ToWebMercator(Geodetic(east, north));

    /// <summary>Metres east and north of the origin as longitude and latitude (WGS 84).</summary>
    private static Point Geodetic(double east, double north)
    {
        var longitude = OriginLongitude + east / (MetresPerDegree * Math.Cos(OriginLatitude * Math.PI / 180));
        var latitude = OriginLatitude + north / MetresPerDegree;

        return new Point(longitude, latitude);
    }

    private static (double X, double Y) Along((double X, double Y) from, (double X, double Y) to, double fraction)
        => (from.X + (to.X - from.X) * fraction, from.Y + (to.Y - from.Y) * fraction);

    /// <summary>Where the lines through a-b and c-d meet (they are not parallel here).</summary>
    private static (double X, double Y) Intersection((double X, double Y) a, (double X, double Y) b, (double X, double Y) c, (double X, double Y) d)
    {
        var denominator = (a.X - b.X) * (c.Y - d.Y) - (a.Y - b.Y) * (c.X - d.X);

        var t = ((a.X - c.X) * (c.Y - d.Y) - (a.Y - c.Y) * (c.X - d.X)) / denominator;

        return Along(a, b, t);
    }

    private static Brush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

        brush.Freeze();

        return brush;
    }
}
