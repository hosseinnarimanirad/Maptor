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
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Samples.Wpf.Gallery.Shell;

/// <summary>
/// What a sample needs to build a made-up scene in code, with no base map and no data file: positions written in
/// metres east and north of one origin and returned in Web Mercator, and layers in memory made from them.
/// </summary>
public static class MadeUpScene
{
    // the south-west corner of every scene (WGS 84); no base map is shown, so the place does not matter
    public const double OriginLongitude = 2.20;
    public const double OriginLatitude = 48.84;

    public const int Srid = SridHelper.WebMercator;

    private const double MetresPerDegree = 111_320;

    /// <summary>Metres east and north of the origin as a Web Mercator point.</summary>
    public static Point At(double east, double north) => MapProjects.GeodeticWgs84ToWebMercator(Geodetic(east, north));

    public static Point At((double X, double Y) metres) => At(metres.X, metres.Y);

    /// <summary>Metres east and north of the origin as longitude and latitude (WGS 84).</summary>
    public static Point Geodetic(double east, double north)
    {
        var longitude = OriginLongitude + east / (MetresPerDegree * Math.Cos(OriginLatitude * Math.PI / 180));
        var latitude = OriginLatitude + north / MetresPerDegree;

        return new Point(longitude, latitude);
    }

    public static List<Point> Points(params (double X, double Y)[] points) => points.Select(At).ToList();

    public static Geometry<Point> Line(params (double X, double Y)[] points)
        => Geometry<Point>.Create(Points(points), GeometryType.LineString, Srid);

    /// <summary>A polygon of one ring; the ring is not closed.</summary>
    public static Geometry<Point> Polygon(params (double X, double Y)[] ring)
        => Geometry<Point>.CreatePolygon(Points(ring), Srid);

    /// <summary>The point at a fraction of the way from one point to another.</summary>
    public static (double X, double Y) Along((double X, double Y) from, (double X, double Y) to, double fraction)
        => (from.X + (to.X - from.X) * fraction, from.Y + (to.Y - from.Y) * fraction);

    /// <summary>Where the lines through a-b and c-d meet; they must not be parallel.</summary>
    public static (double X, double Y) Intersection((double X, double Y) a, (double X, double Y) b, (double X, double Y) c, (double X, double Y) d)
    {
        var denominator = (a.X - b.X) * (c.Y - d.Y) - (a.Y - b.Y) * (c.X - d.X);

        var t = ((a.X - c.X) * (c.Y - d.Y) - (a.Y - c.Y) * (c.X - d.X)) / denominator;

        return Along(a, b, t);
    }

    /// <summary>A layer in memory; each feature gets a <c>Name</c> of the layer's name and its number.</summary>
    public static VectorLayer Layer(string name, IReadOnlyList<Geometry<Point>> geometries, VisualParameters parameters)
    {
        var features = geometries
            .Select((g, i) => new Feature<Point>(g, new Dictionary<string, object> { ["Name"] = $"{name} {i + 1}" }))
            .ToList();

        return new VectorLayer(name, new MemoryDataSource(features), parameters,
            LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.DrawingVisual, ScaleInterval.All);
    }

    public static Brush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

        brush.Freeze();

        return brush;
    }
}
