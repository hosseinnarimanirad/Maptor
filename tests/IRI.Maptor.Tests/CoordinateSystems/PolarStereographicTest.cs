using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Prj;
using IRI.Maptor.Core.Spatial.IO.ProjJson;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Tests.CoordinateSystems;

/// <summary>
/// <see cref="PolarStereographic"/>: its variants, EPSG codes and file formats. The coordinates themselves
/// are checked against PROJ in <see cref="ProjCrossCheckTest.PolarStereographic_MatchesProj_BothWays"/>.
/// </summary>
public class PolarStereographicTest
{
    private const string NsidcNorthPrj =
        @"PROJCS[""WGS_1984_NSIDC_Sea_Ice_Polar_Stereographic_North"",GEOGCS[""GCS_WGS_1984"",DATUM[""D_WGS_1984"",SPHEROID[""WGS_1984"",6378137.0,298.257223563]],PRIMEM[""Greenwich"",0.0],UNIT[""Degree"",0.0174532925199433]],PROJECTION[""Stereographic_North_Pole""],PARAMETER[""False_Easting"",0.0],PARAMETER[""False_Northing"",0.0],PARAMETER[""Central_Meridian"",-45.0],PARAMETER[""Standard_Parallel_1"",70.0],UNIT[""Meter"",1.0]]";

    private const string UpsSouthPrj =
        @"PROJCS[""WGS_1984_UPS_South"",GEOGCS[""GCS_WGS_1984"",DATUM[""D_WGS_1984"",SPHEROID[""WGS_1984"",6378137.0,298.257223563]],PRIMEM[""Greenwich"",0.0],UNIT[""Degree"",0.0174532925199433]],PROJECTION[""Polar_Stereographic_Variant_A""],PARAMETER[""False_Easting"",2000000.0],PARAMETER[""False_Northing"",2000000.0],PARAMETER[""Central_Meridian"",0.0],PARAMETER[""Scale_Factor"",0.994],PARAMETER[""Latitude_Of_Origin"",-90.0],UNIT[""Meter"",1.0]]";

    private static readonly Point[] NorthPoints = [new(-45.0, 90.0), new(-45.0, 70.0), new(120.0, 60.0), new(-170.0, 45.0)];

    [Fact]
    public void VariantB_KeepsItsStandardParallel_AndPicksThePoleByItsSign()
    {
        var north = PolarStereographic.VariantB(Ellipsoids.WGS84, 70.0, -45.0);
        var south = PolarStereographic.VariantB(Ellipsoids.WGS84, -71.0, 0.0);

        Assert.Equal(SpatialReferenceType.PolarStereographic, north.Type);
        Assert.Equal(PolarStereographicVariant.B, north.Variant);
        Assert.True(north.IsNorthPole);
        Assert.Equal(90.0, north.LatitudeOfOrigin);
        Assert.Equal(70.0, north.LatitudeOfTrueScale);
        Assert.False(south.IsNorthPole);
        Assert.Equal(-90.0, south.LatitudeOfOrigin);
    }

    [Fact]
    public void VariantB_AtThePole_IsVariantA_WithScaleOne()
    {
        var b = PolarStereographic.VariantB(Ellipsoids.WGS84, 90.0, 10.0);
        var a = PolarStereographic.VariantA(Ellipsoids.WGS84, isNorthPole: true, 10.0, 1.0);

        foreach (var point in NorthPoints)
        {
            Assert.Equal(a.FromGeodetic(point).X, b.FromGeodetic(point).X, 6);
            Assert.Equal(a.FromGeodetic(point).Y, b.FromGeodetic(point).Y, 6);
        }
    }

    [Fact]
    public void VariantB_AtTheEquator_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => PolarStereographic.VariantB(Ellipsoids.WGS84, 0.0, 0.0));
    }

    [Fact]
    public void ThePole_MapsToTheFalseOrigin_AndBackToTheCentralMeridian()
    {
        var ups = SrsBases.UpsSouth;

        var pole = ups.FromGeodetic(new Point(0.0, -90.0));

        Assert.Equal(2_000_000.0, pole.X, 6);
        Assert.Equal(2_000_000.0, pole.Y, 6);

        var back = ups.ToGeodetic(new Point(2_000_000.0, 2_000_000.0));

        Assert.Equal(-90.0, back.Y, 9);
        Assert.Equal(0.0, back.X, 9);
    }

    [Theory]
    [InlineData(3413, PolarStereographicVariant.B, 90.0, -45.0)]
    [InlineData(3995, PolarStereographicVariant.B, 90.0, 0.0)]
    [InlineData(3031, PolarStereographicVariant.B, -90.0, 0.0)]
    [InlineData(32661, PolarStereographicVariant.A, 90.0, 0.0)]
    [InlineData(32761, PolarStereographicVariant.A, -90.0, 0.0)]
    public void EpsgCode_GivesThePolarStereographic(int srid, PolarStereographicVariant variant, double pole, double centralMeridian)
    {
        var polar = Assert.IsType<PolarStereographic>(SridHelper.AsSrsBase(srid));

        Assert.Equal(srid, polar.Srid);
        Assert.Equal(variant, polar.Variant);
        Assert.Equal(pole, polar.LatitudeOfOrigin);
        Assert.Equal(centralMeridian, polar.CentralMeridian);
    }

    [Fact]
    public void Prj_StereographicNorthPole_IsReadAsVariantB()
    {
        var polar = Assert.IsType<PolarStereographic>(EsriPrjFile.Parse(NsidcNorthPrj).AsMapProjection());

        Assert.Equal(PolarStereographicVariant.B, polar.Variant);
        Assert.Equal(70.0, polar.StandardParallel1);
        Assert.Equal(-45.0, polar.CentralMeridian);

        AssertSameGrid(SrsBases.PolarStereographicNsidcNorth, polar, NorthPoints);
    }

    [Fact]
    public void Prj_PolarStereographicVariantA_IsReadAsUps()
    {
        var polar = Assert.IsType<PolarStereographic>(EsriPrjFile.Parse(UpsSouthPrj).AsMapProjection());

        Assert.Equal(PolarStereographicVariant.A, polar.Variant);
        Assert.False(polar.IsNorthPole);
        Assert.Equal(0.994, polar.ScaleFactor);

        AssertSameGrid(SrsBases.UpsSouth, polar, [new(0.0, -90.0), new(45.0, -80.0), new(-120.0, -86.5)]);
    }

    [Fact]
    public void Prj_PolarStereographicStereographic_IsReadAsVariantA()
    {
        var prj = UpsSouthPrj.Replace("Polar_Stereographic_Variant_A", "Stereographic");

        var polar = Assert.IsType<PolarStereographic>(EsriPrjFile.Parse(prj).AsMapProjection());

        Assert.Equal(PolarStereographicVariant.A, polar.Variant);
        Assert.False(polar.IsNorthPole);
    }

    [Theory]
    [InlineData(32661)]
    [InlineData(32761)]
    [InlineData(3413)]
    [InlineData(3031)]
    public void Prj_WritesAndReadsBack(int srid)
    {
        var polar = (PolarStereographic)SridHelper.AsSrsBase(srid)!;

        var back = Assert.IsType<PolarStereographic>(EsriPrjFile.Parse(polar.AsEsriCrsWkt()).AsMapProjection());

        Assert.Equal(polar.Variant, back.Variant);
        Assert.Equal(polar.IsNorthPole, back.IsNorthPole);

        Point[] points = polar.IsNorthPole ? NorthPoints : [new(0.0, -90.0), new(166.7, -77.8), new(-60.0, -65.0)];

        AssertSameGrid(polar, back, points);
    }

    [Theory]
    [InlineData(32661, "Polar Stereographic (variant A)", 9810)]
    [InlineData(3413, "Polar Stereographic (variant B)", 9829)]
    public void ProjJson_UsesTheEpsgMethod(int srid, string method, int code)
    {
        var json = ProjJsonWriter.Write(SridHelper.AsSrsBase(srid)!);

        Assert.NotNull(json);
        Assert.Contains($"\"{method}\"", json);
        Assert.Contains($"\"code\":{code}", json);
        Assert.Contains($"\"code\":{srid}", json);
    }

    private static void AssertSameGrid(SrsBase expected, SrsBase actual, Point[] points)
    {
        foreach (var point in points)
        {
            Assert.Equal(expected.FromGeodetic(point).X, actual.FromGeodetic(point).X, 6);
            Assert.Equal(expected.FromGeodetic(point).Y, actual.FromGeodetic(point).Y, 6);
        }
    }
}
