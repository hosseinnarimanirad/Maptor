using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Prj;
using IRI.Maptor.Core.Spatial.IO.ProjJson;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Tests.CoordinateSystems;

/// <summary>
/// <see cref="HotineObliqueMercator"/>: its variants, EPSG codes and file formats. The coordinates
/// themselves are checked against PROJ in <see cref="ProjCrossCheckTest.HotineObliqueMercator_MatchesProj_BothWays"/>.
/// </summary>
public class HotineObliqueMercatorTest
{
    private const string Lv95Prj =
        @"PROJCS[""CH1903+_LV95"",GEOGCS[""GCS_CH1903+"",DATUM[""D_CH1903+"",SPHEROID[""Bessel_1841"",6377397.155,299.1528128]],PRIMEM[""Greenwich"",0.0],UNIT[""Degree"",0.0174532925199433]],PROJECTION[""Hotine_Oblique_Mercator_Azimuth_Center""],PARAMETER[""False_Easting"",2600000.0],PARAMETER[""False_Northing"",1200000.0],PARAMETER[""Scale_Factor"",1.0],PARAMETER[""Azimuth"",90.0],PARAMETER[""Longitude_Of_Center"",7.439583333333333],PARAMETER[""Latitude_Of_Center"",46.95240555555556],UNIT[""Meter"",1.0],AUTHORITY[""EPSG"",2056]]";

    private const string PeninsulaRsoPrj =
        @"PROJCS[""GDM_2000_Peninsula_RSO"",GEOGCS[""GCS_GDM_2000"",DATUM[""D_GDM_2000"",SPHEROID[""GRS_1980"",6378137.0,298.257222101]],PRIMEM[""Greenwich"",0.0],UNIT[""Degree"",0.0174532925199433]],PROJECTION[""Rectified_Skew_Orthomorphic_Natural_Origin""],PARAMETER[""False_Easting"",804671.0],PARAMETER[""False_Northing"",0.0],PARAMETER[""Scale_Factor"",0.99984],PARAMETER[""Azimuth"",323.0257964666666],PARAMETER[""Longitude_Of_Center"",102.25],PARAMETER[""Latitude_Of_Center"",4.0],PARAMETER[""XY_Plane_Rotation"",323.1301023611111],UNIT[""Meter"",1.0],AUTHORITY[""EPSG"",3375]]";

    private static readonly Point[] SwissPoints = [new(7.439583333333333, 46.95240555555556), new(8.54, 47.37), new(6.14, 46.2)];

    private static readonly Point[] MalaysianPoints = [new(102.25, 4.0), new(101.7, 3.1), new(103.8, 1.5)];

    [Fact]
    public void Parameters_AreKept_AndTheGridAngleDefaultsToTheAzimuth()
    {
        var hotine = new HotineObliqueMercator(Ellipsoids.WGS84, HotineObliqueMercatorVariant.B, -20.0, 140.0, 30.0, null, 0.9996, 1_000.0, 2_000.0, 1234);

        Assert.Equal(SpatialReferenceType.HotineObliqueMercator, hotine.Type);
        Assert.Equal(HotineObliqueMercatorVariant.B, hotine.Variant);
        Assert.Equal(-20.0, hotine.LatitudeOfOrigin);
        Assert.Equal(140.0, hotine.CentralMeridian);
        Assert.Equal(30.0, hotine.Azimuth);
        Assert.Equal(30.0, hotine.RectifiedGridAngle);
        Assert.Equal(0.9996, hotine.ScaleFactor);
        Assert.Equal(1234, hotine.Srid);
    }

    [Fact]
    public void VariantB_PutsTheCentreAtTheGivenEastingAndNorthing()
    {
        var centre = SrsBases.SwissLv95.FromGeodetic(SwissPoints[0]);

        Assert.Equal(2_600_000.0, centre.X, 6);
        Assert.Equal(1_200_000.0, centre.Y, 6);
    }

    [Fact]
    public void APole_CannotBeTheCentre()
    {
        Assert.Throws<ArgumentException>(() => new HotineObliqueMercator(Ellipsoids.WGS84, HotineObliqueMercatorVariant.A, 90.0, 0.0, 30.0, null, 1.0));
    }

    [Theory]
    [InlineData(2056, HotineObliqueMercatorVariant.B)]
    [InlineData(21781, HotineObliqueMercatorVariant.B)]
    [InlineData(3375, HotineObliqueMercatorVariant.A)]
    [InlineData(3376, HotineObliqueMercatorVariant.A)]
    [InlineData(26931, HotineObliqueMercatorVariant.A)]
    public void EpsgCode_GivesTheHotine(int srid, HotineObliqueMercatorVariant variant)
    {
        var hotine = Assert.IsType<HotineObliqueMercator>(SridHelper.AsSrsBase(srid));

        Assert.Equal(srid, hotine.Srid);
        Assert.Equal(variant, hotine.Variant);
    }

    [Fact]
    public void Prj_HotineAzimuthCenter_IsReadAsVariantB()
    {
        var hotine = Assert.IsType<HotineObliqueMercator>(EsriPrjFile.Parse(Lv95Prj).AsMapProjection());

        Assert.Equal(HotineObliqueMercatorVariant.B, hotine.Variant);
        Assert.Equal(90.0, hotine.RectifiedGridAngle);

        AssertSameGrid(SrsBases.SwissLv95, hotine, SwissPoints);
    }

    [Fact]
    public void Prj_RectifiedSkewOrthomorphicNaturalOrigin_IsReadAsVariantA()
    {
        var hotine = Assert.IsType<HotineObliqueMercator>(EsriPrjFile.Parse(PeninsulaRsoPrj).AsMapProjection());

        Assert.Equal(HotineObliqueMercatorVariant.A, hotine.Variant);
        Assert.Equal(323.1301023611111, hotine.RectifiedGridAngle);

        AssertSameGrid(SrsBases.MalaysiaPeninsulaRso, hotine, MalaysianPoints);
    }

    [Theory]
    [InlineData(2056, "Hotine_Oblique_Mercator_Azimuth_Center")]
    [InlineData(3375, "Rectified_Skew_Orthomorphic_Natural_Origin")]
    [InlineData(26931, "Hotine_Oblique_Mercator_Azimuth_Natural_Origin")]
    public void Prj_WritesTheEsriName_AndReadsBack(int srid, string esriName)
    {
        var hotine = (HotineObliqueMercator)SridHelper.AsSrsBase(srid)!;

        var wkt = hotine.AsEsriCrsWkt();

        Assert.Contains($"PROJECTION[\"{esriName}\"]", wkt);

        var back = Assert.IsType<HotineObliqueMercator>(EsriPrjFile.Parse(wkt).AsMapProjection());

        Assert.Equal(hotine.Variant, back.Variant);
        // the .prj writer keeps 15 significant digits (AsExactString): 323.02579646666663 comes back as 323.025796466667
        Assert.Equal(hotine.Azimuth, back.Azimuth, 12);
        Assert.Equal(hotine.RectifiedGridAngle, back.RectifiedGridAngle, 12);
        Assert.Equal(hotine.ScaleFactor, back.ScaleFactor);
        Assert.Equal(hotine.FalseEasting, back.FalseEasting);
        Assert.Equal(hotine.FalseNorthing, back.FalseNorthing);
    }

    [Theory]
    [InlineData(2056, "Hotine Oblique Mercator (variant B)", 9815, "Easting at projection centre")]
    [InlineData(3375, "Hotine Oblique Mercator (variant A)", 9812, "False easting")]
    public void ProjJson_UsesTheEpsgMethod(int srid, string method, int code, string eastingName)
    {
        var json = ProjJsonWriter.Write(SridHelper.AsSrsBase(srid)!);

        Assert.NotNull(json);
        Assert.Contains($"\"{method}\"", json);
        Assert.Contains($"\"code\":{code}", json);
        Assert.Contains($"\"code\":{srid}", json);
        Assert.Contains($"\"{eastingName}\"", json);
        Assert.Contains("\"Angle from Rectified to Skew Grid\"", json);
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
