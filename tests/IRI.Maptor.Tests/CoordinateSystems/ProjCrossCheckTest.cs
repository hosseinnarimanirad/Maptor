using System.Linq;

using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

using Xunit.Abstractions;

namespace IRI.Maptor.Tests.CoordinateSystems;

/// <summary>
/// The projections checked against PROJ, the reference implementation behind GDAL, QGIS and
/// pyproj. The reference values are in <see cref="ProjReferenceData"/>, written by
/// <c>tools/ProjReference/make_projection_reference.py</c> for synthetic points.
/// </summary>
public class ProjCrossCheckTest
{
    /// <summary>One millimetre, in metres.</summary>
    private const double Millimetre = 0.001;

    /// <summary>About 1 mm on the ground, in degrees of latitude.</summary>
    private const double MillimetreInDegrees = 1e-8;

    private readonly ITestOutputHelper _output;

    public ProjCrossCheckTest(ITestOutputHelper output) => _output = output;

    [Fact]
    public void Utm_FromGeodetic_MatchesProj()
    {
        var worst = ProjReferenceData.Utm
            .Select(r => (row: r, got: MapProjects.GeodeticToUTM(new Point((double)r[2], (double)r[3]), Ellipsoids.WGS84, (int)r[0], (bool)r[1])))
            .Select(x => (x.row, error: Distance(x.got.X, x.got.Y, (double)x.row[4], (double)x.row[5])))
            .OrderByDescending(x => x.error)
            .First();

        Report("UTM forward", worst.row, worst.error, "m");

        Assert.True(worst.error < Millimetre, $"worst: {Describe(worst.row)} off by {worst.error:E3} m");
    }

    [Fact]
    public void UtmClass_FromGeodetic_MatchesProj()
    {
        var worst = ProjReferenceData.Utm
            .Select(r => (row: r, got: UTM.CreateForZone(Ellipsoids.WGS84, (int)r[0], (bool)r[1]).FromGeodetic(new Point((double)r[2], (double)r[3]))))
            .Select(x => (x.row, error: Distance(x.got.X, x.got.Y, (double)x.row[4], (double)x.row[5])))
            .OrderByDescending(x => x.error)
            .First();

        Report("UTM class forward", worst.row, worst.error, "m");

        Assert.True(worst.error < Millimetre, $"worst: {Describe(worst.row)} off by {worst.error:E3} m");
    }

    [Fact]
    public void Utm_ToGeodetic_MatchesProj()
    {
        var worst = ProjReferenceData.Utm
            .Where(r => Math.Abs((double)r[3]) < 84.0001)
            .Select(r => (row: r, got: MapProjects.UTMToGeodetic(new Point((double)r[4], (double)r[5]), Ellipsoids.WGS84, MapProjects.CalculateCentralMeridian((int)r[0]), (bool)r[1])))
            .Select(x => (x.row, error: AngularError(x.got, (double)x.row[2], (double)x.row[3])))
            .OrderByDescending(x => x.error)
            .First();

        Report("UTM inverse", worst.row, worst.error, "deg");

        Assert.True(worst.error < MillimetreInDegrees, $"worst: {Describe(worst.row)} off by {worst.error:E3} degrees");
    }

    [Fact]
    public void UtmClass_ToGeodetic_MatchesProj()
    {
        var worst = ProjReferenceData.Utm
            .Select(r => (row: r, got: UTM.CreateForZone(Ellipsoids.WGS84, (int)r[0], (bool)r[1]).ToGeodetic(new Point((double)r[4], (double)r[5]))))
            .Select(x => (x.row, error: AngularError(x.got, (double)x.row[2], (double)x.row[3])))
            .OrderByDescending(x => x.error)
            .First();

        Report("UTM class inverse", worst.row, worst.error, "deg");

        Assert.True(worst.error < MillimetreInDegrees, $"worst: {Describe(worst.row)} off by {worst.error:E3} degrees");
    }

    [Fact]
    public void WideTransverseMercator_MatchesProj_BothWays()
    {
        var tm = new TransverseMercator(Ellipsoids.WGS84, 0, 0, 0, 0, 1);

        var forward = ProjReferenceData.WideTransverseMercator
            .Select(r => (row: r, got: tm.FromGeodetic(new Point((double)r[0], (double)r[1]))))
            .Select(x => (x.row, error: Distance(x.got.X, x.got.Y, (double)x.row[2], (double)x.row[3])))
            .OrderByDescending(x => x.error)
            .First();

        var inverse = ProjReferenceData.WideTransverseMercator
            .Select(r => (row: r, got: tm.ToGeodetic(new Point((double)r[2], (double)r[3]))))
            .Select(x => (x.row, error: AngularError(x.got, (double)x.row[0], (double)x.row[1])))
            .OrderByDescending(x => x.error)
            .First();

        Report("wide TM forward", forward.row, forward.error, "m");
        Report("wide TM inverse", inverse.row, inverse.error, "deg");

        Assert.True(forward.error < Millimetre, $"forward worst: {Describe(forward.row)} off by {forward.error:E3} m");
        Assert.True(inverse.error < MillimetreInDegrees, $"inverse worst: {Describe(inverse.row)} off by {inverse.error:E3} degrees");
    }

    [Fact]
    public void BritishNationalGrid_MatchesProj_BothWays()
    {
        var bng = new TransverseMercator(Ellipsoids.Airy1830, -2.0, 49.0, 400_000.0, -100_000.0, 0.9996012717);

        foreach (var r in ProjReferenceData.BritishNationalGrid)
        {
            var projected = bng.FromGeodetic(new Point((double)r[0], (double)r[1]));

            Assert.True(Distance(projected.X, projected.Y, (double)r[2], (double)r[3]) < Millimetre, $"forward {Describe(r)}: got ({projected.X}, {projected.Y})");

            var geodetic = bng.ToGeodetic(new Point((double)r[2], (double)r[3]));

            Assert.True(AngularError(geodetic, (double)r[0], (double)r[1]) < MillimetreInDegrees, $"inverse {Describe(r)}: got ({geodetic.X}, {geodetic.Y})");
        }
    }

    /// <summary>The Albers cases of the generator script, by name.</summary>
    private static AlbersEqualAreaConic Albers(string name) => name switch
    {
        "Conus" => new AlbersEqualAreaConic(Ellipsoids.GRS80, 29.5, 45.5, -96.0, 23.0),
        "Australia" => new AlbersEqualAreaConic(Ellipsoids.GRS80, -18.0, -36.0, 132.0, 0.0),
        "OneParallel" => new AlbersEqualAreaConic(Ellipsoids.WGS84, 40.0, 40.0, 10.0, 40.0, 500_000.0, 300_000.0),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    [Fact]
    public void Albers_MatchesProj_BothWays()
    {
        foreach (var r in ProjReferenceData.Albers)
        {
            var albers = Albers((string)r[0]);

            var projected = albers.FromGeodetic(new Point((double)r[1], (double)r[2]));

            var forwardError = Distance(projected.X, projected.Y, (double)r[3], (double)r[4]);

            Assert.True(forwardError < Millimetre, $"forward {Describe(r)}: got ({projected.X}, {projected.Y})");

            var geodetic = albers.ToGeodetic(new Point((double)r[3], (double)r[4]));

            // near a pole the longitude has no meaning; AngularError scales it by cos(latitude)
            Assert.True(AngularError(geodetic, (double)r[1], (double)r[2]) < MillimetreInDegrees, $"inverse {Describe(r)}: got ({geodetic.X}, {geodetic.Y})");
        }
    }

    /// <summary>The Lambert azimuthal equal-area cases of the generator script, by name.</summary>
    private static LambertAzimuthalEqualArea Laea(string name) => name switch
    {
        "Europe" => new LambertAzimuthalEqualArea(Ellipsoids.GRS80, 52.0, 10.0, 4_321_000.0, 3_210_000.0),
        "NorthPole" => new LambertAzimuthalEqualArea(Ellipsoids.WGS84, 90.0, 10.0),
        "SouthPole" => new LambertAzimuthalEqualArea(Ellipsoids.WGS84, -90.0, 0.0),
        "Equatorial" => new LambertAzimuthalEqualArea(Ellipsoids.WGS84, 0.0, -60.0),
        _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
    };

    [Fact]
    public void LambertAzimuthalEqualArea_MatchesProj_BothWays()
    {
        foreach (var r in ProjReferenceData.LambertAzimuthalEqualArea)
        {
            var laea = Laea((string)r[0]);

            var projected = laea.FromGeodetic(new Point((double)r[1], (double)r[2]));

            Assert.True(Distance(projected.X, projected.Y, (double)r[3], (double)r[4]) < Millimetre, $"forward {Describe(r)}: got ({projected.X}, {projected.Y})");

            var geodetic = laea.ToGeodetic(new Point((double)r[3], (double)r[4]));

            Assert.True(AngularError(geodetic, (double)r[1], (double)r[2]) < MillimetreInDegrees, $"inverse {Describe(r)}: got ({geodetic.X}, {geodetic.Y})");
        }
    }

    /// <summary>
    /// A case of the generator script: "Epsg&lt;code&gt;" is the library's own definition of that EPSG code,
    /// so a mistyped parameter in <see cref="SrsBases"/> fails here; other names are built by <paramref name="custom"/>.
    /// </summary>
    private static SrsBase Case(string name, Func<string, SrsBase> custom)
        => name.StartsWith("Epsg") ? SridHelper.AsSrsBase(int.Parse(name.Substring(4)))! : custom(name);

    private static void AssertMatchesProjBothWays(object[][] rows, Func<string, SrsBase> custom)
    {
        foreach (var r in rows)
        {
            var srs = Case((string)r[0], custom);

            var projected = srs.FromGeodetic(new Point((double)r[1], (double)r[2]));

            Assert.True(Distance(projected.X, projected.Y, (double)r[3], (double)r[4]) < Millimetre, $"forward {Describe(r)}: got ({projected.X}, {projected.Y})");

            var geodetic = srs.ToGeodetic(new Point((double)r[3], (double)r[4]));

            Assert.True(AngularError(geodetic, (double)r[1], (double)r[2]) < MillimetreInDegrees, $"inverse {Describe(r)}: got ({geodetic.X}, {geodetic.Y})");
        }
    }

    [Fact]
    public void PolarStereographic_MatchesProj_BothWays()
        => AssertMatchesProjBothWays(ProjReferenceData.PolarStereographic, name => name switch
        {
            "SouthVariantA" => PolarStereographic.VariantA(Ellipsoids.GRS80, isNorthPole: false, 30.0, 0.97, 100_000.0, 200_000.0),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
        });

    [Fact]
    public void ObliqueStereographic_MatchesProj_BothWays()
        => AssertMatchesProjBothWays(ProjReferenceData.ObliqueStereographic, name => name switch
        {
            "South" => new ObliqueStereographic(Ellipsoids.WGS84, -30.0, 25.0, 0.9999, 1_000.0, 2_000.0),
            "Equator" => new ObliqueStereographic(Ellipsoids.GRS80, 0.0, 0.0, 1.0),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
        });

    [Fact]
    public void HotineObliqueMercator_MatchesProj_BothWays()
        => AssertMatchesProjBothWays(ProjReferenceData.HotineObliqueMercator, name => name switch
        {
            "SouthVariantB" => new HotineObliqueMercator(Ellipsoids.WGS84, HotineObliqueMercatorVariant.B, -20.0, 140.0, 30.0, 25.0, 0.9996, 1_000.0, 2_000.0),
            "SouthVariantA" => new HotineObliqueMercator(Ellipsoids.WGS84, HotineObliqueMercatorVariant.A, -20.0, 140.0, 30.0, 25.0, 0.9996, 1_000.0, 2_000.0),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
        });

    private static double Distance(double x, double y, double expectedX, double expectedY)
        => Math.Sqrt((x - expectedX) * (x - expectedX) + (y - expectedY) * (y - expectedY));

    /// <summary>The larger of the latitude error and the longitude error scaled to the ground, in degrees.</summary>
    private static double AngularError(IPoint got, double longitude, double latitude)
        => Math.Max(Math.Abs(got.Y - latitude), Math.Abs(MapProjects.NormalizeLongitude(got.X - longitude)) * Math.Cos(latitude * Math.PI / 180.0));

    private static string Describe(object[] row) => "[" + string.Join(", ", row) + "]";

    private void Report(string what, object[] row, double error, string unit)
        => _output.WriteLine($"{what}: worst {error:E3} {unit} at {Describe(row)}");
}
