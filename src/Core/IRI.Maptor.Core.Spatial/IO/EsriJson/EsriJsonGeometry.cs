using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.IO.EsriJson;

public class EsriJsonGeometry
{
    private EsriJsonGeometryType? _geometryType;

    [JsonIgnore]
    public EsriJsonGeometryType Type
    {
        get => _geometryType ?? GetGeometryType();
        set => _geometryType = value;
    }

    public double? X { get; set; }

    public double? Y { get; set; }

    public double? Z { get; set; }

    public double? M { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasM { get; set; } = false;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasZ { get; set; } = false;

    //multipoint
    public double?[][] Points { get; set; }

    //polygon
    // exterior ring is CW, interior rings are CCW
    // last point is repeated
    public double?[][][] Rings { get; set; }

    //polyline or multipolyline
    public double?[][][] Paths { get; set; }

    public EsriJsonSpatialReference SpatialReference { get; set; }

    public EsriJsonGeometryType GetGeometryType()
    {
        if (X.HasValue)
        {
            return EsriJsonGeometryType.esriGeometryPoint;
        }
        else if (Points != null)
        {
            return EsriJsonGeometryType.esriGeometryMultipoint;
        }
        else if (Rings != null)
        {
            return EsriJsonGeometryType.esriGeometryPolygon;
        }
        else if (Paths != null)
        {
            return EsriJsonGeometryType.esriGeometryPolyline;
        }
        else
        {
            // no points, rings or paths: an empty point, which Esri JSON writes as {"x" : null} or {"x" : "NaN"}
            return EsriJsonGeometryType.esriGeometryPoint;
        }

    }

    public static EsriJsonGeometry? Parse(string esriGeometryJsonString)
    {
        try
        {
            var result = JsonHelper.Deserialize<EsriJsonGeometry>(esriGeometryJsonString);

            return result;
        }
        catch (Exception ex)
        {
            return null;
        }
    }

    public override string ToString()
    {
        var options = new JsonSerializerOptions()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        };

        return JsonHelper.Serialize(this, options);
    }

    public string AsWkt()
    {
        switch (Type)
        {
            case EsriJsonGeometryType.esriGeometryPoint:
                return EsriJsonHelper.PointToWkt(this);

            case EsriJsonGeometryType.esriGeometryMultipoint:
                return EsriJsonHelper.MultiPointToWkt(this);

            case EsriJsonGeometryType.esriGeometryPolyline:
                return EsriJsonHelper.PolylineToWkt(this);

            case EsriJsonGeometryType.esriGeometryPolygon:
                return EsriJsonHelper.PolygonToWkt(this);

            default:
                throw new NotImplementedException();
        }
    }

    //private string PointToWkt()
    //{
    //    var xValue = X.ToStringOrNull(false);

    //    var yValue = Y.ToStringOrNull(false);

    //    if (string.IsNullOrEmpty(xValue) || string.IsNullOrEmpty(yValue))
    //    {
    //        return "POINT EMPTY";
    //    }

    //    var mValue = M.ToStringOrNull(false);
    //    var zValue = Z.ToStringOrNull(mValue.Length > 0);

    //    if (string.IsNullOrEmpty(zValue) && string.IsNullOrEmpty(mValue))
    //    {
    //        return FormattableString.Invariant($"POINT({xValue.ToString(CultureInfo.InvariantCulture)} {yValue})");
    //    }
    //    else
    //    {
    //        return FormattableString.Invariant($"POINT({xValue} {yValue} {zValue} {mValue})");
    //    }

    //}

    //private string MultiPointToWkt()
    //{
    //    if (!(Points?.Length > 0))
    //    {
    //        return "MULTIPOINT EMPTY";
    //    }

    //    return FormattableString.Invariant($"MULTIPOINT{EsriJsonHelper.PointArrayToString(Points)}");
    //}

    //private string PolylineToWkt()
    //{
    //    if (!(Paths?.Length > 0))
    //    {
    //        return "LINESTRING EMPTY";
    //    }
    //    else if (Paths.Length == 1)
    //    {
    //        return FormattableString.Invariant($"LINESTRING{EsriJsonHelper.PointArrayToString(Paths[0])}");
    //    }
    //    else
    //    {
    //        return FormattableString.Invariant($"MULTILINESTRING({string.Join(", ", Paths.Select(i => EsriJsonHelper.PointArrayToString(i)))})");
    //    }

    //}

    //private string PolygonToWkt()
    //{
    //    if (!(Rings?.Length > 0))
    //    {
    //        return "POLYGON EMPTY";
    //    }
    //    else if (Rings.Length == 1)
    //    {
    //        return FormattableString.Invariant($"POLYGON({EsriJsonHelper.PointArrayToString(Rings[0])})");
    //    }
    //    else
    //    {
    //        return FormattableString.Invariant($"MULTIPOLYGON({string.Join(", ", Rings.Select(i => $"({EsriJsonHelper.PointArrayToString(i)})"))})");
    //    }

    //}

    public static EsriJsonGeometry CreateEmpty(EsriJsonGeometryType type) => new EsriJsonGeometry() { Type = type, };


    #region Convert to Geometry<T>

    public IGeometry Parse(int srid)
    {
        // A point carries its own z and m values; the other types say with hasZ / hasM how many values
        // each position has: [x, y], [x, y, z], [x, y, m] or [x, y, z, m] (ArcGIS REST API, "Geometry objects").
        var isPoint = GetGeometryType() == EsriJsonGeometryType.esriGeometryPoint;

        var readsZ = HasZ || (isPoint && Z.HasValue);
        var readsM = HasM || (isPoint && M.HasValue);

        if (readsZ && readsM)
            return ParseInternal<PointZM>(srid, new PointZMFactory());
        if (readsZ)
            return ParseInternal<PointZ>(srid, new PointZFactory());
        if (readsM)
            return ParseInternal<PointM>(srid, new PointMFactory());
        return ParseInternal<Point>(srid, new PointFactory());
    }

    /// <summary>
    /// One position as the point type of the geometry being built. <paramref name="values"/> are the numbers
    /// after x and y, in file order; a value the file leaves out becomes NaN.
    /// </summary>
    private static T CreatePoint<T>(IPointFactory<T> factory, double x, double y, params double?[] values) where T : IPoint, new()
    {
        // the point type says how many values a position has
        var coords = new double[2 + (HasZValue<T>() ? 1 : 0) + (HasMValue<T>() ? 1 : 0)];
        coords[0] = x;
        coords[1] = y;

        for (int i = 2; i < coords.Length; i++)
            coords[i] = i - 2 < values.Length && values[i - 2].HasValue ? values[i - 2]!.Value : double.NaN;

        return factory.Create(x, y, coords);
    }

    private static bool HasZValue<T>() => typeof(IHasZ).IsAssignableFrom(typeof(T));

    private static bool HasMValue<T>() => typeof(IHasM).IsAssignableFrom(typeof(T));

    /// <summary>The position at <paramref name="coord"/> of a points, paths or rings array.</summary>
    private static T CreatePoint<T>(IPointFactory<T> factory, double?[] coord) where T : IPoint, new()
        => CreatePoint(factory, coord[0]!.Value, coord[1]!.Value, coord.Skip(2).ToArray());

    private IGeometry ParseInternal<T>(int srid, IPointFactory<T> factory) where T : IPoint, new()
    {
        return GetGeometryType() switch
        {
            EsriJsonGeometryType.esriGeometryPoint => ConvertToPoint<T>(srid, factory),
            EsriJsonGeometryType.esriGeometryMultipoint => ConvertToMultiPoint<T>(srid, factory),
            EsriJsonGeometryType.esriGeometryPolyline => ConvertToPolyline<T>(srid, factory),
            EsriJsonGeometryType.esriGeometryPolygon => ConvertToPolygon<T>(srid, factory),
            _ => throw new NotSupportedException($"Unsupported geometry type: {GetGeometryType()}")
        };
    }

    #region Point and MultiPoint

    private Geometry<T> ConvertToPoint<T>(int srid, IPointFactory<T> factory) where T : IPoint, new()
    {
        if (!X.HasValue || !Y.HasValue)
            return Geometry<T>.CreateEmpty(GeometryType.Point, srid);

        // a point lists z before m; when it has only m, m is the one value after x and y
        var point = HasZValue<T>() ? CreatePoint(factory, X.Value, Y.Value, Z, M) : CreatePoint(factory, X.Value, Y.Value, M);

        return Geometry<T>.Create(new List<T>() { point }, GeometryType.Point, srid);
    }

    private Geometry<T> ConvertToMultiPoint<T>(int srid, IPointFactory<T> factory) where T : IPoint, new()
    {
        if (Points == null || Points.Length == 0)
            return Geometry<T>.CreateEmpty(GeometryType.MultiPoint, srid);
        var points = new List<T>();
        foreach (var coord in Points)
        {
            if (coord != null && coord.Length >= 2 && coord[0].HasValue && coord[1].HasValue)
            {
                points.Add(CreatePoint(factory, coord));
            }
        }
        return Geometry<T>.Create(points, GeometryType.MultiPoint, srid);
    }

    #endregion

    #region Polyline

    private Geometry<T> ConvertToPolyline<T>(int srid, IPointFactory<T> factory) where T : IPoint, new()
    {
        if (Paths == null || Paths.Length == 0)
            return Geometry<T>.CreateEmpty(GeometryType.LineString, srid);

        var lineStrings = new List<Geometry<T>>();
        foreach (var path in Paths)
        {
            var points = ExtractPointsFromPath<T>(path, factory);
            if (points.Count >= 2)
                lineStrings.Add(Geometry<T>.Create(points, GeometryType.LineString, srid));
        }

        if (lineStrings.Count == 0)
            return Geometry<T>.CreateEmpty(GeometryType.LineString, srid);
        if (lineStrings.Count == 1)
            return lineStrings[0];
        return Geometry<T>.Create(lineStrings, GeometryType.MultiLineString, srid);
    }

    #endregion

    #region Polygon (using Geometry<T>.CreatePolygonOrMultiPolygon)

    private Geometry<T> ConvertToPolygon<T>(int srid, IPointFactory<T> factory) where T : IPoint, new()
    {
        if (Rings == null || Rings.Length == 0)
            return Geometry<T>.CreateEmpty(GeometryType.Polygon, srid);

        // Convert each Esri ring to a Geometry<T> (LineString) using CreatePolygonRing,
        // which removes the duplicate closing point and prepares a closed ring.
        var rings = new List<Geometry<T>>();
        foreach (var ringCoords in Rings)
        {
            var points = ExtractPointsFromPath<T>(ringCoords, factory);
            if (points.Count < 3) continue;
            // CreatePolygonRing returns a LineString that represents a closed ring (first != last)
            var ring = Geometry<T>.CreatePolygonRing(points, srid);
            rings.Add(ring);
        }

        if (rings.Count == 0)
            return Geometry<T>.CreateEmpty(GeometryType.Polygon, srid);

        // Use the existing method that groups rings by area and ensures correct orientation
        return Geometry<T>.CreatePolygonOrMultiPolygon(rings, srid);
    }

    #endregion

    #region Helpers

    private List<T> ExtractPointsFromPath<T>(double?[][] path, IPointFactory<T> factory) where T : IPoint, new()
    {
        var points = new List<T>();
        if (path == null) return points;
        foreach (var coord in path)
        {
            if (coord != null && coord.Length >= 2 && coord[0].HasValue && coord[1].HasValue)
            {
                points.Add(CreatePoint(factory, coord));
            }
        }
        return points;
    }

    #endregion

    #endregion

    //public IGeometry Parse(int srid)
    //{
    //    if (HasM == true)
    //    {
    //        return Geometry<IRI.Maptor.Core.Common.Primitives.PointZM>.FromWkt(this.AsWkt(), srid);
    //    }
    //    else if (HasZ == true)
    //    {
    //        return Geometry<IRI.Maptor.Core.Common.Primitives.PointZ>.FromWkt(this.AsWkt(), srid);
    //    }
    //    else
    //    {
    //        return Geometry<IRI.Maptor.Core.Common.Primitives.Point>.FromWkt(this.AsWkt(), srid);
    //    }
    //}

}
