using System;
using System.Linq;
using System.Collections.Generic;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.FormatData;

/// <summary>
/// A small made-up town in WGS 84 (on the plains east of Denver, Colorado) for the file format pages: towns (points), roads (lines, one of them in two
/// parts) and parks (polygons, one with a hole and one in two parts), with text in Latin and Persian script,
/// whole numbers and decimals. The gallery ships no data files, so the pages write this set to a temp folder.
/// </summary>
public static class SampleTownData
{
    public const string TownsLayer = "towns";

    public const string RoadsLayer = "roads";

    public const string ParksLayer = "parks";

    public static IReadOnlyList<string> LayerNames { get; } = [TownsLayer, RoadsLayer, ParksLayer];

    private const int Srid = SridHelper.GeodeticWGS84;

    public static FeatureSet<Point> Create(string layerName)
    {
        var features = layerName switch
        {
            TownsLayer => Towns(),
            RoadsLayer => Roads(),
            ParksLayer => Parks(),
            _ => throw new ArgumentOutOfRangeException(nameof(layerName)),
        };

        var set = FeatureSet<Point>.Create(layerName, features);

        set.Srid = Srid;

        return set;
    }

    private static Dictionary<string, object> Attributes(string name, string localName, string kind, int count, double size)
        => new() { ["name"] = name, ["name_fa"] = localName, ["kind"] = kind, ["count"] = count, ["size"] = size };

    private static List<Feature<Point>> Towns() =>
    [
        new(Geometry<Point>.Create(-104.420, 39.700, Srid), Attributes("Market", "بازار", "centre", 1200, 3.5)),
        new(Geometry<Point>.Create(-104.380, 39.715, Srid), Attributes("North gate", "دروازه شمالی", "gate", 300, 0.8)),
        new(Geometry<Point>.Create(-104.450, 39.680, Srid), Attributes("Mill", "آسیاب", "works", 45, 0.25)),
        new(Geometry<Point>.Create(-104.395, 39.670, Srid), Attributes("Station", "ایستگاه", "transport", 800, 1.75)),
        new(Geometry<Point>.Create(-104.360, 39.690, Srid), Attributes("Orchard", "باغ", "farm", 12, 6.0)),
    ];

    private static Geometry<Point> Line(params (double X, double Y)[] points)
        => Geometry<Point>.Create(points.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, Srid);

    private static List<Feature<Point>> Roads() =>
    [
        new(Line((-104.460, 39.690), (-104.420, 39.700), (-104.380, 39.715)), Attributes("High street", "خیابان اصلی", "main", 2, 4.6)),
        new(Line((-104.420, 39.700), (-104.395, 39.670), (-104.360, 39.690)), Attributes("Station road", "جاده ایستگاه", "local", 1, 5.1)),
        new(Geometry<Point>.Create(
                [Line((-104.450, 39.680), (-104.440, 39.672)), Line((-104.435, 39.668), (-104.420, 39.660))],
                GeometryType.MultiLineString, Srid),
            Attributes("Mill lane", "کوچه آسیاب", "track", 1, 2.9)),
    ];

    private static Geometry<Point> Ring(params (double X, double Y)[] points)
        => Geometry<Point>.Create(points.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, Srid);

    private static List<Feature<Point>> Parks() =>
    [
        new(Geometry<Point>.Create(
                [Ring((-104.415, 39.705), (-104.400, 39.705), (-104.400, 39.716), (-104.415, 39.716)),
                 Ring((-104.410, 39.708), (-104.405, 39.708), (-104.405, 39.712), (-104.410, 39.712))],
                GeometryType.Polygon, Srid),
            Attributes("Pond park", "پارک برکه", "park", 3, 1.6)),
        new(Geometry<Point>.Create(
                [Geometry<Point>.Create([Ring((-104.370, 39.695), (-104.355, 39.695), (-104.355, 39.705), (-104.370, 39.705))], GeometryType.Polygon, Srid),
                 Geometry<Point>.Create([Ring((-104.350, 39.698), (-104.342, 39.698), (-104.342, 39.704))], GeometryType.Polygon, Srid)],
                GeometryType.MultiPolygon, Srid),
            Attributes("Twin gardens", "باغ های دوقلو", "garden", 2, 1.1)),
        new(Geometry<Point>.Create([Ring((-104.455, 39.675), (-104.442, 39.675), (-104.442, 39.684), (-104.455, 39.684))], GeometryType.Polygon, Srid),
            Attributes("Mill green", "چمن آسیاب", "green", 1, 1.0)),
    ];

    /// <summary>
    /// A made-up elevation grid over the town (a hill and a valley) as Esri ASCII grid text, with a NoData corner:
    /// 120 x 90 cells of 0.001°.
    /// </summary>
    public static string ElevationGridText()
    {
        const int columns = 120, rows = 90;
        const double cell = 0.001, x0 = -104.47, y0 = 39.65;

        var text = new System.Text.StringBuilder();

        text.AppendLine($"ncols {columns}");
        text.AppendLine($"nrows {rows}");
        text.AppendLine(FormattableString.Invariant($"xllcorner {x0}"));
        text.AppendLine(FormattableString.Invariant($"yllcorner {y0}"));
        text.AppendLine(FormattableString.Invariant($"cellsize {cell}"));
        text.AppendLine("NODATA_value -9999");

        for (int i = 0; i < rows; i++)
        {
            var y = y0 + (rows - 0.5 - i) * cell; // the first row is the northern one

            var values = new string[columns];

            for (int j = 0; j < columns; j++)
            {
                var x = x0 + (j + 0.5) * cell;

                if (i < 12 && j < 15)
                {
                    values[j] = "-9999";
                    continue;
                }

                double Bump(double cx, double cy, double height, double width)
                    => height * Math.Exp(-(((x - cx) * (x - cx)) + ((y - cy) * (y - cy))) / (width * width));

                var z = 1100 + Bump(-104.40, 39.70, 450, 0.025) - Bump(-104.44, 39.68, 180, 0.015) + 40 * Math.Sin(x * 300);

                values[j] = z.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
            }

            text.AppendLine(string.Join(" ", values));
        }

        return text.ToString();
    }
}
