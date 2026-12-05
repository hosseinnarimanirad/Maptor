using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Prj;
using IRI.Maptor.Core.Spatial.IO.ProjJson;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Tests.CoordinateSystems;

/// <summary>
/// <see cref="AlbersEqualAreaConic"/>: its parameters, EPSG codes and file formats. The coordinates
/// themselves are checked against PROJ in <see cref="ProjCrossCheckTest.Albers_MatchesProj_BothWays"/>.
/// </summary>
public class AlbersEqualAreaConicTest
{
    private const string ConusAlbersPrj =
        @"PROJCS[""NAD_1983_Contiguous_USA_Albers"",GEOGCS[""GCS_North_American_1983"",DATUM[""D_North_American_1983"",SPHEROID[""GRS_1980"",6378137.0,298.257222101]],PRIMEM[""Greenwich"",0.0],UNIT[""Degree"",0.0174532925199433]],PROJECTION[""Albers""],PARAMETER[""False_Easting"",0.0],PARAMETER[""False_Northing"",0.0],PARAMETER[""Central_Meridian"",-96.0],PARAMETER[""Standard_Parallel_1"",29.5],PARAMETER[""Standard_Parallel_2"",45.5],PARAMETER[""Latitude_Of_Origin"",23.0],UNIT[""Meter"",1.0],AUTHORITY[""EPSG"",5070]]";

    [Fact]
    public void Parameters_AreKept()
    {
        var albers = new AlbersEqualAreaConic(Ellipsoids.GRS80, 29.5, 45.5, -96.0, 23.0, 1_000.0, 2_000.0, 5070);

        Assert.Equal(SpatialReferenceType.AlbersEqualAreaConic, albers.Type);
        Assert.Equal(29.5, albers.StandardParallel1);
        Assert.Equal(45.5, albers.StandardParallel2);
        Assert.Equal(-96.0, albers.CentralMeridian);
        Assert.Equal(23.0, albers.LatitudeOfOrigin);
        Assert.Equal(1_000.0, albers.FalseEasting);
        Assert.Equal(2_000.0, albers.FalseNorthing);
        Assert.Equal(5070, albers.Srid);
    }

    [Fact]
    public void FalseOrigin_ShiftsTheResult()
    {
        var plain = new AlbersEqualAreaConic(Ellipsoids.GRS80, 29.5, 45.5, -96.0, 23.0);
        var shifted = new AlbersEqualAreaConic(Ellipsoids.GRS80, 29.5, 45.5, -96.0, 23.0, 1_000.0, 2_000.0);

        var point = new Point(-75.0, 35.0);

        Assert.Equal(plain.FromGeodetic(point).X + 1_000.0, shifted.FromGeodetic(point).X, 6);
        Assert.Equal(plain.FromGeodetic(point).Y + 2_000.0, shifted.FromGeodetic(point).Y, 6);
    }

    [Fact]
    public void SymmetricParallels_HaveNoCone()
    {
        Assert.Throws<ArgumentException>(() => new AlbersEqualAreaConic(Ellipsoids.WGS84, 30.0, -30.0, 0.0, 0.0));
    }

    [Theory]
    [InlineData(5070, -96.0, 29.5, 45.5)]
    [InlineData(3577, 132.0, -18.0, -36.0)]
    public void EpsgCode_GivesTheAlbers(int srid, double centralMeridian, double parallel1, double parallel2)
    {
        var albers = Assert.IsType<AlbersEqualAreaConic>(SridHelper.AsSrsBase(srid));

        Assert.Equal(srid, albers.Srid);
        Assert.Equal(centralMeridian, albers.CentralMeridian);
        Assert.Equal(parallel1, albers.StandardParallel1);
        Assert.Equal(parallel2, albers.StandardParallel2);
    }

    [Fact]
    public void ArrayFunctions_StillMatchTheClass()
    {
        var albers = new AlbersEqualAreaConic(Ellipsoids.Clarke1866, 29.5, 45.5, -96.0, 23.0);

        var projected = MapProjects.GeodeticToAlbersEqualAreaConic([-75.0], [35.0], Ellipsoids.Clarke1866, -96.0, 23.0, 29.5, 45.5);

        var expected = albers.FromGeodetic(new Point(-75.0, 35.0));

        Assert.Equal(expected.X, projected[0][0], 9);
        Assert.Equal(expected.Y, projected[1][0], 9);

        var back = MapProjects.AlbersEqualAreaConicToGeodetic(projected[0], projected[1], Ellipsoids.Clarke1866, -96.0, 23.0, 29.5, 45.5);

        Assert.Equal(-75.0, back[0][0], 9);
        Assert.Equal(35.0, back[1][0], 9);
    }

    [Fact]
    public void Prj_IsReadAsAlbers()
    {
        var prj = EsriPrjFile.Parse(ConusAlbersPrj);

        Assert.Equal(5070, prj.Srid);

        var albers = Assert.IsType<AlbersEqualAreaConic>(prj.AsMapProjection());

        Assert.Equal(-96.0, albers.CentralMeridian);
        Assert.Equal(29.5, albers.StandardParallel1);
        Assert.Equal(45.5, albers.StandardParallel2);
        Assert.Equal(23.0, albers.LatitudeOfOrigin);

        var expected = SrsBases.AlbersConusNad83.FromGeodetic(new Point(-75.0, 35.0));
        var projected = albers.FromGeodetic(new Point(-75.0, 35.0));

        Assert.Equal(expected.X, projected.X, 6);
        Assert.Equal(expected.Y, projected.Y, 6);
    }

    [Fact]
    public void Prj_WritesAndReadsBack()
    {
        var albers = new AlbersEqualAreaConic(Ellipsoids.GRS80, -18.0, -36.0, 132.0, 0.0, 1_000.0, 2_000.0);

        var back = Assert.IsType<AlbersEqualAreaConic>(EsriPrjFile.Parse(albers.AsEsriCrsWkt()).AsMapProjection());

        Assert.Equal(albers.StandardParallel1, back.StandardParallel1);
        Assert.Equal(albers.StandardParallel2, back.StandardParallel2);
        Assert.Equal(albers.CentralMeridian, back.CentralMeridian);
        Assert.Equal(albers.LatitudeOfOrigin, back.LatitudeOfOrigin);
        Assert.Equal(albers.FalseEasting, back.FalseEasting);
        Assert.Equal(albers.FalseNorthing, back.FalseNorthing);
    }

    [Fact]
    public void ProjJson_UsesTheEpsgMethod()
    {
        var json = ProjJsonWriter.Write(SrsBases.AlbersConusNad83);

        Assert.NotNull(json);
        Assert.Contains("\"Albers Equal Area\"", json);
        Assert.Contains("\"code\":9822", json);
        Assert.Contains("\"code\":5070", json);
        Assert.Contains("\"Latitude of 2nd standard parallel\"", json);
    }
}
