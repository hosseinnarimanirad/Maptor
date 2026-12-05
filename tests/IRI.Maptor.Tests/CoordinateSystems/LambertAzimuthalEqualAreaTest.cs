using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Prj;
using IRI.Maptor.Core.Spatial.IO.ProjJson;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Tests.CoordinateSystems;

/// <summary>
/// <see cref="LambertAzimuthalEqualArea"/>: its parameters, EPSG codes and file formats. The coordinates
/// themselves are checked against PROJ in <see cref="ProjCrossCheckTest.LambertAzimuthalEqualArea_MatchesProj_BothWays"/>.
/// </summary>
public class LambertAzimuthalEqualAreaTest
{
    private const string LaeaEuropePrj =
        @"PROJCS[""ETRS_1989_LAEA"",GEOGCS[""GCS_ETRS_1989"",DATUM[""D_ETRS_1989"",SPHEROID[""GRS_1980"",6378137.0,298.257222101]],PRIMEM[""Greenwich"",0.0],UNIT[""Degree"",0.0174532925199433]],PROJECTION[""Lambert_Azimuthal_Equal_Area""],PARAMETER[""False_Easting"",4321000.0],PARAMETER[""False_Northing"",3210000.0],PARAMETER[""Central_Meridian"",10.0],PARAMETER[""Latitude_Of_Origin"",52.0],UNIT[""Meter"",1.0],AUTHORITY[""EPSG"",3035]]";

    [Fact]
    public void Parameters_AreKept()
    {
        var laea = new LambertAzimuthalEqualArea(Ellipsoids.GRS80, 52.0, 10.0, 4_321_000.0, 3_210_000.0, 3035);

        Assert.Equal(SpatialReferenceType.LambertAzimuthalEqualArea, laea.Type);
        Assert.Equal(52.0, laea.LatitudeOfOrigin);
        Assert.Equal(10.0, laea.CentralMeridian);
        Assert.Equal(4_321_000.0, laea.FalseEasting);
        Assert.Equal(3_210_000.0, laea.FalseNorthing);
        Assert.Equal(3035, laea.Srid);
    }

    [Theory]
    [InlineData(52.0)]
    [InlineData(90.0)]
    [InlineData(-90.0)]
    public void Centre_MapsToTheFalseOrigin_AndBack(double latitudeOfOrigin)
    {
        var laea = new LambertAzimuthalEqualArea(Ellipsoids.WGS84, latitudeOfOrigin, 10.0, 1_000.0, 2_000.0);

        var centre = laea.FromGeodetic(new Point(10.0, latitudeOfOrigin));

        Assert.Equal(1_000.0, centre.X, 6);
        Assert.Equal(2_000.0, centre.Y, 6);

        Assert.Equal(latitudeOfOrigin, laea.ToGeodetic(new Point(1_000.0, 2_000.0)).Y, 9);
    }

    [Fact]
    public void EpsgCode_3035_GivesLaeaEurope()
    {
        var laea = Assert.IsType<LambertAzimuthalEqualArea>(SridHelper.AsSrsBase(3035));

        Assert.Equal(3035, laea.Srid);
        Assert.Equal(52.0, laea.LatitudeOfOrigin);
        Assert.Equal(10.0, laea.CentralMeridian);
        Assert.Equal(4_321_000.0, laea.FalseEasting);
        Assert.Equal(3_210_000.0, laea.FalseNorthing);
    }

    [Theory]
    [InlineData(3571, 180.0)]
    [InlineData(3572, -150.0)]
    [InlineData(3573, -100.0)]
    [InlineData(3574, -40.0)]
    [InlineData(3575, 10.0)]
    [InlineData(3576, 90.0)]
    public void EpsgCodes_3571To3576_GiveTheNorthPoleLaea(int srid, double centralMeridian)
    {
        var laea = Assert.IsType<LambertAzimuthalEqualArea>(SridHelper.AsSrsBase(srid));

        Assert.Equal(srid, laea.Srid);
        Assert.Equal(90.0, laea.LatitudeOfOrigin);
        Assert.Equal(centralMeridian, laea.CentralMeridian);
    }

    [Fact]
    public void Prj_IsReadAsLaea()
    {
        var prj = EsriPrjFile.Parse(LaeaEuropePrj);

        var laea = Assert.IsType<LambertAzimuthalEqualArea>(prj.AsMapProjection());

        var expected = SrsBases.LaeaEuropeEtrs89.FromGeodetic(new Point(2.3, 48.9));
        var projected = laea.FromGeodetic(new Point(2.3, 48.9));

        Assert.Equal(expected.X, projected.X, 6);
        Assert.Equal(expected.Y, projected.Y, 6);
    }

    [Fact]
    public void Prj_WritesAndReadsBack()
    {
        var laea = new LambertAzimuthalEqualArea(Ellipsoids.WGS84, -90.0, 30.0, 1_000.0, 2_000.0);

        var back = Assert.IsType<LambertAzimuthalEqualArea>(EsriPrjFile.Parse(laea.AsEsriCrsWkt()).AsMapProjection());

        Assert.Equal(laea.LatitudeOfOrigin, back.LatitudeOfOrigin);
        Assert.Equal(laea.CentralMeridian, back.CentralMeridian);
        Assert.Equal(laea.FalseEasting, back.FalseEasting);
        Assert.Equal(laea.FalseNorthing, back.FalseNorthing);
    }

    [Fact]
    public void ProjJson_UsesTheEpsgMethod()
    {
        var json = ProjJsonWriter.Write(SrsBases.LaeaEuropeEtrs89);

        Assert.NotNull(json);
        Assert.Contains("\"Lambert Azimuthal Equal Area\"", json);
        Assert.Contains("\"code\":9820", json);
        Assert.Contains("\"code\":3035", json);
    }
}
