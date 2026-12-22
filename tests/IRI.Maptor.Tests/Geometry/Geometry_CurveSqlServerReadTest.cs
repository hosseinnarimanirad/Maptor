using System.Collections.Generic;
using System.Data.SqlTypes;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.OgcSFA;
using IRI.Maptor.Core.Spatial.IO.SqlServerNativeBinary;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Extensions;
using IRI.Maptor.Tests.Spatial;

using Microsoft.SqlServer.Types;

namespace IRI.Maptor.Tests.TheGeometry;

/// <summary>
/// Curves read from what SQL Server stores (its native binary, version 2) and from a <c>SqlGeometry</c>: every
/// one comes back as straight geometry, the same points the WKT reader gives for the same curve. The bytes are
/// SQL Server's own (<see cref="CurveReferenceData.Natives"/>).
/// </summary>
public class Geometry_CurveSqlServerReadTest
{
    public static IEnumerable<object[]> Natives => CurveReferenceData.Natives;

    private static List<(double X, double Y)> PointsOf(IGeometry geometry) => geometry switch
    {
        Geometry<Point> g => g.GetAllPoints().Select(p => (p.X, p.Y)).ToList(),
        Geometry<PointZ> g => g.GetAllPoints().Select(p => (p.X, p.Y)).ToList(),
        _ => throw new ArgumentException("An unknown point type."),
    };

    private static void AssertSamePoints(IGeometry expected, IGeometry actual)
    {
        Assert.Equal(expected.Type, actual.Type);
        Assert.Equal(expected.Srid, actual.Srid);

        var a = PointsOf(expected);
        var b = PointsOf(actual);

        Assert.Equal(a.Count, b.Count);

        for (int i = 0; i < a.Count; i++)
        {
            Assert.Equal(a[i].X, b[i].X, 9);
            Assert.Equal(a[i].Y, b[i].Y, 9);
        }
    }

    [Theory]
    [MemberData(nameof(Natives))]
    public void StoredBytes_AreReadAsStraightGeometry(string name, string wkt, bool isGeography, string storedHex, double length, double area)
    {
        int srid = isGeography ? 4326 : 32639;

        var read = SqlServerSpatialNativeBinary.Deserialize(Convert.FromHexString(storedHex), isGeography);

        Assert.False(read.Type.IsCurve());
        Assert.Equal(srid, read.Srid);

        if (name.StartsWith("empty"))
        {
            Assert.Empty(PointsOf(read));
            Assert.Equal(wkt.StartsWith("CURVEPOLYGON") ? GeometryType.Polygon : GeometryType.LineString, read.Type);
            return;
        }

        if (read is Geometry<PointZ> withZ)
        {
            Assert.False(withZ.HasCurves());
            Assert.All(withZ.GetAllPoints(), p => Assert.True(p.Z == 5 || p.Z == 7));
        }
        else
        {
            var flat = Assert.IsType<Geometry<Point>>(read);

            Assert.False(flat.HasCurves());

            if (!isGeography && flat.Type != GeometryType.GeometryCollection)
            {
                // straight segments are inside their arcs: never longer, and short by little
                double straight = flat.GetEuclideanLength();

                Assert.True(straight <= length + 1e-9 * Math.Max(1, length) && straight >= length * (1 - 5e-4), $"exact {length:R}, straight {straight:R}");
                Assert.True(Math.Abs(flat.EuclideanArea - area) <= 2e-3 * Math.Max(1, area), $"area {area:R}, straight {flat.EuclideanArea:R}");
            }
        }

        // the WKT readers do not read a collection
        if (!wkt.StartsWith("GEOMETRYCOLLECTION"))
            AssertSamePoints(WktReader.Parse(wkt, srid), read);
    }

    [Fact]
    public void ACollectionWithAnArc_KeepsItsMembers()
    {
        var row = CurveReferenceData.Natives.Single(r => (string)r[0] == "collection with an arc");

        var read = Assert.IsType<Geometry<Point>>(SqlServerSpatialNativeBinary.Deserialize(Convert.FromHexString((string)row[3])));

        Assert.Equal(GeometryType.GeometryCollection, read.Type);
        Assert.Equal([GeometryType.Polygon, GeometryType.LineString, GeometryType.Point], read.Geometries!.Select(g => g.Type));
        Assert.Equal(4, read.Geometries![0].Geometries![0].NumberOfPoints);
        Assert.Equal(37, read.Geometries![1].NumberOfPoints);
    }

    [Fact]
    public void AGeographyArc_IsReadInLongitudeLatitudeOrder()
    {
        var row = CurveReferenceData.Natives.Single(r => (bool)r[2]);

        var line = Assert.IsType<Geometry<Point>>(SqlServerSpatialNativeBinary.Deserialize(Convert.FromHexString((string)row[3]), isGeography: true));

        Assert.Equal(GeometryType.LineString, line.Type);
        Assert.Equal(10, line.Points![0].X, 12);
        Assert.Equal(50, line.Points![0].Y, 12);
        Assert.Equal(11, line.Points![^1].X, 12);
        Assert.True(line.NumberOfPoints > 3);
    }

    [Fact]
    public void TheEfCoreEntryPoint_ReadsACurve()
    {
        var row = CurveReferenceData.Natives.Single(r => (string)r[0] == "half disc");

        var polygon = SqlServerSpatialNativeBinary.DeserializeGeometryPoint(Convert.FromHexString((string)row[3]))!;

        Assert.Equal(GeometryType.Polygon, polygon.Type);
    }

    [Theory]
    [MemberData(nameof(Natives))]
    public void ASqlGeometry_IsReadAsStraightGeometry(string name, string wkt, bool isGeography, string storedHex, double length, double area)
    {
        _ = (name, storedHex, length, area);

        if (isGeography)
            return;

        var sqlGeometry = SqlGeometry.STGeomFromText(new SqlChars(wkt), 32639);

        var read = sqlGeometry.AsGeometry();

        Assert.False(read.HasCurves());
        Assert.Equal(32639, read.Srid);

        // from the stored bytes without Z: AsGeometry reads no Z
        if (!name.Contains("with z"))
            AssertSamePoints(SqlServerSpatialNativeBinary.Deserialize(Convert.FromHexString(storedHex)), read);
    }

    [Fact]
    public void AValueOfAnUnknownVersion_IsRefused()
    {
        var bytes = Convert.FromHexString((string)CurveReferenceData.Natives[0][3]);
        bytes[4] = 3;

        Assert.Throws<NotSupportedException>(() => SqlServerSpatialNativeBinary.Deserialize(bytes));
    }
}
