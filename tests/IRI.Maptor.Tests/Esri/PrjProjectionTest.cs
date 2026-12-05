using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Prj;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Tests.Esri;

/// <summary>
/// <see cref="EsriPrjFile.AsMapProjection"/> builds the projection the .prj describes, with all of its
/// parameters, and a projection written to a .prj reads back the same.
/// </summary>
public class PrjProjectionTest
{
    private const string JamaicaOneParallel =
        @"PROJCS[""JAD_1969_Jamaica_National_Grid"",GEOGCS[""GCS_Jamaica_1969"",DATUM[""D_Jamaica_1969"",SPHEROID[""Clarke_1866"",6378206.4,294.9786982]],PRIMEM[""Greenwich"",0.0],UNIT[""Degree"",0.0174532925199433]],PROJECTION[""Lambert_Conformal_Conic""],PARAMETER[""False_Easting"",250000.0],PARAMETER[""False_Northing"",150000.0],PARAMETER[""Central_Meridian"",-77.0],PARAMETER[""Standard_Parallel_1"",18.0],PARAMETER[""Scale_Factor"",1.0],PARAMETER[""Latitude_Of_Origin"",18.0],UNIT[""Meter"",1.0]]";

    private const string CylindricalEqualAreaWithParameters =
        @"PROJCS[""Custom_CEA"",GEOGCS[""GCS_WGS_1984"",DATUM[""D_WGS_1984"",SPHEROID[""WGS_1984"",6378137.0,298.257223563]],PRIMEM[""Greenwich"",0.0],UNIT[""Degree"",0.0174532925199433]],PROJECTION[""Cylindrical_Equal_Area""],PARAMETER[""False_Easting"",1000.0],PARAMETER[""False_Northing"",2000.0],PARAMETER[""Central_Meridian"",10.0],PARAMETER[""Standard_Parallel_1"",30.0],UNIT[""Meter"",1.0]]";

    [Fact]
    public void LambertWithOneParallel_IsReadAsOneParallel()
    {
        var srs = EsriPrjFile.Parse(JamaicaOneParallel).AsMapProjection();

        var lcc = Assert.IsType<LambertConformalConic1P>(srs);

        Assert.Equal(18.0, lcc.LatitudeOfOrigin);
        Assert.Equal(-77.0, lcc.CentralMeridian);

        var projected = lcc.FromGeodetic(new Point(-(76.0 + 56.0 / 60.0 + 37.26 / 3600.0), 17.0 + 55.0 / 60.0 + 55.80 / 3600.0));

        Assert.Equal(255_966.58, projected.X, 2);
        Assert.Equal(142_493.51, projected.Y, 2);
    }

    [Fact]
    public void LambertWithOneParallel_WritesAndReadsBack()
    {
        var lcc = new LambertConformalConic1P(Ellipsoids.Clarke1866, -77.0, 18.0, 250_000.0, 150_000.0, 1.0);

        // used to throw InvalidCastException: the writer cast every Lambert to the 2-parallel class
        var wkt = lcc.AsEsriCrsWkt();

        var back = Assert.IsType<LambertConformalConic1P>(EsriPrjFile.Parse(wkt).AsMapProjection());

        Assert.Equal(lcc.LatitudeOfOrigin, back.LatitudeOfOrigin);
        Assert.Equal(lcc.CentralMeridian, back.CentralMeridian);
        Assert.Equal(lcc.ScaleFactor, back.ScaleFactor);
        Assert.Equal(lcc.FalseEasting, back.FalseEasting);
        Assert.Equal(lcc.FalseNorthing, back.FalseNorthing);
    }

    [Fact]
    public void CylindricalEqualArea_ReadsItsParameters()
    {
        var cea = Assert.IsType<CylindricalEqualArea>(EsriPrjFile.Parse(CylindricalEqualAreaWithParameters).AsMapProjection());

        Assert.Equal(10.0, cea.CentralMeridian);
        Assert.Equal(30.0, cea.StandardParallel1);
        Assert.Equal(1_000.0, cea.FalseEasting);
        Assert.Equal(2_000.0, cea.FalseNorthing);
    }

    [Fact]
    public void CylindricalEqualArea_WritesAndReadsBack()
    {
        var cea = new CylindricalEqualArea(string.Empty, Ellipsoids.WGS84, 0, 10.0, 30.0, 1_000.0, 2_000.0);

        var back = Assert.IsType<CylindricalEqualArea>(EsriPrjFile.Parse(cea.AsEsriCrsWkt()).AsMapProjection());

        Assert.Equal(10.0, back.CentralMeridian);
        Assert.Equal(30.0, back.StandardParallel1);
        Assert.Equal(1_000.0, back.FalseEasting);
        Assert.Equal(2_000.0, back.FalseNorthing);
    }

    [Fact]
    public void SouthernUtm_WritesAndReadsBack()
    {
        var utm = UTM.CreateForZone(Ellipsoids.WGS84, 33, isNorthHemisphere: false);

        var prj = EsriPrjFile.Parse(utm.AsEsriCrsWkt());

        Assert.Equal(32733, prj.Srid);

        var back = prj.AsMapProjection();

        var point = new Point(15.5, -10.2);

        Assert.Equal(utm.FromGeodetic(point).Y, back.FromGeodetic(point).Y, 3);
    }
}
