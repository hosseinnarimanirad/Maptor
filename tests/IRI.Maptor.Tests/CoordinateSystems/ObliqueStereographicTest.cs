using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Prj;
using IRI.Maptor.Core.Spatial.IO.ProjJson;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Extensions;

namespace IRI.Maptor.Tests.CoordinateSystems;

/// <summary>
/// <see cref="ObliqueStereographic"/>: its parameters, EPSG code and file formats. The coordinates
/// themselves are checked against PROJ in <see cref="ProjCrossCheckTest.ObliqueStereographic_MatchesProj_BothWays"/>.
/// </summary>
public class ObliqueStereographicTest
{
    private const string RdNewPrj =
        @"PROJCS[""RD_New"",GEOGCS[""GCS_Amersfoort"",DATUM[""D_Amersfoort"",SPHEROID[""Bessel_1841"",6377397.155,299.1528128]],PRIMEM[""Greenwich"",0.0],UNIT[""Degree"",0.0174532925199433]],PROJECTION[""Double_Stereographic""],PARAMETER[""False_Easting"",155000.0],PARAMETER[""False_Northing"",463000.0],PARAMETER[""Central_Meridian"",5.38763888888889],PARAMETER[""Scale_Factor"",0.9999079],PARAMETER[""Latitude_Of_Origin"",52.15616055555555],UNIT[""Meter"",1.0],AUTHORITY[""EPSG"",28992]]";

    private static readonly Point[] DutchPoints = [new(5.38763888888889, 52.15616055555555), new(4.9, 52.37), new(6.57, 53.22), new(3.6, 51.4)];

    [Fact]
    public void Parameters_AreKept()
    {
        var stereographic = SrsBases.RdNew;

        Assert.Equal(SpatialReferenceType.ObliqueStereographic, stereographic.Type);
        Assert.Equal(52.15616055555555, stereographic.LatitudeOfOrigin);
        Assert.Equal(5.38763888888889, stereographic.CentralMeridian);
        Assert.Equal(0.9999079, stereographic.ScaleFactor);
        Assert.Equal(155_000.0, stereographic.FalseEasting);
        Assert.Equal(463_000.0, stereographic.FalseNorthing);
        Assert.Equal(28992, stereographic.Srid);
        Assert.Same(stereographic, SridHelper.AsSrsBase(28992));
    }

    [Fact]
    public void Centre_MapsToTheFalseOrigin_AndBack()
    {
        var centre = SrsBases.RdNew.FromGeodetic(new Point(5.38763888888889, 52.15616055555555));

        Assert.Equal(155_000.0, centre.X, 6);
        Assert.Equal(463_000.0, centre.Y, 6);

        var back = SrsBases.RdNew.ToGeodetic(new Point(155_000.0, 463_000.0));

        Assert.Equal(5.38763888888889, back.X, 9);
        Assert.Equal(52.15616055555555, back.Y, 9);
    }

    [Theory]
    [InlineData("Double_Stereographic")]
    [InlineData("Oblique_Stereographic")]
    public void Prj_IsReadAsObliqueStereographic(string esriName)
    {
        var prj = EsriPrjFile.Parse(RdNewPrj.Replace("Double_Stereographic", esriName));

        var stereographic = Assert.IsType<ObliqueStereographic>(prj.AsMapProjection());

        AssertSameGrid(SrsBases.RdNew, stereographic);
    }

    [Fact]
    public void Prj_PlainStereographicOffThePole_IsNotTakenForEither()
    {
        // ESRI's plain Stereographic is Snyder's single oblique stereographic, a different projection
        var prj = EsriPrjFile.Parse(RdNewPrj.Replace("Double_Stereographic", "Stereographic"));

        Assert.Throws<NotImplementedException>(() => prj.AsMapProjection());
    }

    [Fact]
    public void Prj_WritesAndReadsBack()
    {
        var back = Assert.IsType<ObliqueStereographic>(EsriPrjFile.Parse(SrsBases.RdNew.AsEsriCrsWkt()).AsMapProjection());

        AssertSameGrid(SrsBases.RdNew, back);
    }

    [Fact]
    public void ProjJson_UsesTheEpsgMethod()
    {
        var json = ProjJsonWriter.Write(SrsBases.RdNew);

        Assert.NotNull(json);
        Assert.Contains("\"Oblique Stereographic\"", json);
        Assert.Contains("\"code\":9809", json);
        Assert.Contains("\"code\":28992", json);
    }

    private static void AssertSameGrid(SrsBase expected, SrsBase actual)
    {
        foreach (var point in DutchPoints)
        {
            Assert.Equal(expected.FromGeodetic(point).X, actual.FromGeodetic(point).X, 6);
            Assert.Equal(expected.FromGeodetic(point).Y, actual.FromGeodetic(point).Y, 6);
        }
    }
}
