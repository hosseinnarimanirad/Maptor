
using IRI.Maptor.Core.Common.Metrics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

public static class SrsBases
{
    static SrsBases()
    {
        GeodeticWgs84 = new NoProjection("Wgs84", Ellipsoids.WGS84);

        WebMercator = new WebMercator();

        //https://epsg.io/3200
        //LccFd58 = new LambertConformalConic(
        //   ellipsoid: Ellipsoids.FD58,
        //   standardParallel1: 29.655083333333333333333333333333,
        //   standardParallel2: 35.314694444444444444444444444444,
        //   centralMeridian: 45.0,
        //   latitudeOfOrigin: 32.5,
        //   falseEasting: 1500000.0,
        //   falseNorthing: 1166200.0,
        //   scaleFactor: 0.9987864078,
        //   srid: 3200);

        LccFd58 = new LambertConformalConic1P(
          ellipsoid: Ellipsoids.FD58,
          centralMeridian: 45.0,
          latitudeOfOrigin: 32.5,
          falseEasting: 1500000.0,
          falseNorthing: 1166200.0,
          scaleFactor: 0.9987864078,
          srid: 3200);


        LccNahrawanIraq = new LambertConformalConic2P(
           ellipsoid: Ellipsoids.NahrawanIraq,
           standardParallel1: 29.655083333333333333333333333333,
           standardParallel2: 35.314694444444444444444444444444,
           centralMeridian: 45.0,
           latitudeOfOrigin: 32.5,
           falseEasting: 1500000.0,
           falseNorthing: 1166200.0,
           scaleFactor: 1);


        LccNahrawan = new LambertConformalConic2P(
           ellipsoid: Ellipsoids.Nahrawan,
           standardParallel1: 29.655083333333333333333333333333,
           standardParallel2: 35.314694444444444444444444444444,
           centralMeridian: 45.0,
           latitudeOfOrigin: 32.5,
           falseEasting: 1500000.0,
           falseNorthing: 1166200.0,
           scaleFactor: 1);

        LccNiocWithClarke1880Rgs = new LambertConformalConic2P(
            ellipsoid: Ellipsoids.Clarke1880Rgs,
            standardParallel1: 29.655083333333333333333333333333,
            standardParallel2: 35.314694444444444444444444444444,
            centralMeridian: 45.0,
            latitudeOfOrigin: 32.5,
            falseEasting: 1500000.0,
            falseNorthing: 1166200.0,
            scaleFactor: 0.9987864078);

        LccNiocWithWgs84 = new LambertConformalConic2P(
            ellipsoid: Ellipsoids.WGS84,
            standardParallel1: 29.65508274166,
            standardParallel2: 35.31468809166,
            centralMeridian: 45.0,
            latitudeOfOrigin: 32.5,
            falseEasting: 1500000.0,
            falseNorthing: 1166200.0,
            scaleFactor: 0.9987864078);
                          
        UtmNorthZone38 = new UTM(Ellipsoids.WGS84, MapProjects.CalculateCentralMeridian(38));

        UtmNorthZone39 = new UTM(Ellipsoids.WGS84, MapProjects.CalculateCentralMeridian(39));

        UtmNorthZone40 = new UTM(Ellipsoids.WGS84, MapProjects.CalculateCentralMeridian(40));

        UtmNorthZone41 = new UTM(Ellipsoids.WGS84, MapProjects.CalculateCentralMeridian(41));

        // https://epsg.io/5070 (NAD83 is taken as geocentric: GRS 80 with no shift to WGS 84)
        AlbersConusNad83 = new AlbersEqualAreaConic(Ellipsoids.GRS80, 29.5, 45.5, -96.0, 23.0, 0, 0, SridHelper.AlbersConusNad83)
        {
            Title = "NAD83 / Conus Albers",
            DatumName = "D_North_American_1983",
        };

        // https://epsg.io/3577 (GDA94 is taken as geocentric: GRS 80 with no shift to WGS 84)
        AlbersAustraliaGda94 = new AlbersEqualAreaConic(Ellipsoids.GRS80, -18.0, -36.0, 132.0, 0.0, 0, 0, SridHelper.AlbersAustraliaGda94)
        {
            Title = "GDA94 / Australian Albers",
            DatumName = "D_GDA_1994",
        };
    }

    public static AlbersEqualAreaConic AlbersConusNad83 { get; private set; }

    // https://epsg.io/3035 (ETRS89 is taken as geocentric: GRS 80 with no shift to WGS 84)
    public static LambertAzimuthalEqualArea LaeaEuropeEtrs89 { get; } =
        new LambertAzimuthalEqualArea(Ellipsoids.GRS80, 52.0, 10.0, 4_321_000.0, 3_210_000.0, SridHelper.LaeaEuropeEtrs89)
        {
            Title = "ETRS89-extended / LAEA Europe",
            DatumName = "D_ETRS_1989",
        };

    // https://epsg.io/3413
    public static PolarStereographic PolarStereographicNsidcNorth { get; } =
        Named(PolarStereographic.VariantB(Ellipsoids.WGS84, 70.0, -45.0, 0, 0, SridHelper.PolarStereographicNsidcNorth), "WGS 84 / NSIDC Sea Ice Polar Stereographic North");

    // https://epsg.io/3995
    public static PolarStereographic PolarStereographicArctic { get; } =
        Named(PolarStereographic.VariantB(Ellipsoids.WGS84, 71.0, 0.0, 0, 0, SridHelper.PolarStereographicArctic), "WGS 84 / Arctic Polar Stereographic");

    // https://epsg.io/3031
    public static PolarStereographic PolarStereographicAntarctic { get; } =
        Named(PolarStereographic.VariantB(Ellipsoids.WGS84, -71.0, 0.0, 0, 0, SridHelper.PolarStereographicAntarctic), "WGS 84 / Antarctic Polar Stereographic");

    // https://epsg.io/32661: Universal Polar Stereographic, the polar companion of UTM beyond 84°N
    public static PolarStereographic UpsNorth { get; } =
        Named(PolarStereographic.VariantA(Ellipsoids.WGS84, isNorthPole: true, 0.0, 0.994, 2_000_000.0, 2_000_000.0, SridHelper.UpsNorth), "WGS 84 / UPS North (N,E)");

    // https://epsg.io/32761: Universal Polar Stereographic beyond 80°S
    public static PolarStereographic UpsSouth { get; } =
        Named(PolarStereographic.VariantA(Ellipsoids.WGS84, isNorthPole: false, 0.0, 0.994, 2_000_000.0, 2_000_000.0, SridHelper.UpsSouth), "WGS 84 / UPS South (N,E)");

    // https://epsg.io/28992 (Bessel 1841; the Amersfoort datum shift to WGS 84 is not applied)
    public static ObliqueStereographic RdNew { get; } =
        new ObliqueStereographic(Ellipsoids.Bessel1841, 52.15616055555555, 5.38763888888889, 0.9999079, 155_000.0, 463_000.0, SridHelper.RdNew)
        {
            Title = "Amersfoort / RD New",
            DatumName = "D_Amersfoort",
        };

    // https://epsg.io/2056 (Bessel 1841; the CH1903+ datum shift to WGS 84 is not applied)
    public static HotineObliqueMercator SwissLv95 { get; } =
        new HotineObliqueMercator(Ellipsoids.Bessel1841, HotineObliqueMercatorVariant.B, 46.95240555555556, 7.439583333333333, 90.0, 90.0, 1.0, 2_600_000.0, 1_200_000.0, SridHelper.SwissLv95)
        {
            Title = "CH1903+ / LV95",
            DatumName = "D_CH1903+",
        };

    // https://epsg.io/21781 (Bessel 1841; the CH1903 datum shift to WGS 84 is not applied)
    public static HotineObliqueMercator SwissLv03 { get; } =
        new HotineObliqueMercator(Ellipsoids.Bessel1841, HotineObliqueMercatorVariant.B, 46.95240555555556, 7.439583333333333, 90.0, 90.0, 1.0, 600_000.0, 200_000.0, SridHelper.SwissLv03)
        {
            Title = "CH1903 / LV03",
            DatumName = "D_CH1903",
        };

    // https://epsg.io/3375 (GDM2000 is taken as geocentric: GRS 80 with no shift to WGS 84)
    public static HotineObliqueMercator MalaysiaPeninsulaRso { get; } =
        new HotineObliqueMercator(Ellipsoids.GRS80, HotineObliqueMercatorVariant.A, 4.0, 102.25, 323.02579646666663, 323.13010236111114, 0.99984, 804_671.0, 0.0, SridHelper.MalaysiaPeninsulaRso)
        {
            Title = "GDM2000 / Peninsula RSO",
            DatumName = "D_GDM_2000",
        };

    // https://epsg.io/3376 (GDM2000 is taken as geocentric: GRS 80 with no shift to WGS 84)
    public static HotineObliqueMercator MalaysiaEastBrso { get; } =
        new HotineObliqueMercator(Ellipsoids.GRS80, HotineObliqueMercatorVariant.A, 4.0, 115.0, 53.315809949999995, 53.13010236111111, 0.99984, 0.0, 0.0, SridHelper.MalaysiaEastBrso)
        {
            Title = "GDM2000 / East Malaysia BRSO",
            DatumName = "D_GDM_2000",
        };

    // https://epsg.io/26931 (NAD83 is taken as geocentric: GRS 80 with no shift to WGS 84)
    public static HotineObliqueMercator AlaskaZone1Nad83 { get; } =
        new HotineObliqueMercator(Ellipsoids.GRS80, HotineObliqueMercatorVariant.A, 57.0, -133.66666666666666, 323.13010236111114, 323.13010236111114, 0.9999, 5_000_000.0, -5_000_000.0, SridHelper.AlaskaZone1Nad83)
        {
            Title = "NAD83 / Alaska zone 1",
            DatumName = "D_North_American_1983",
        };

    /// <summary>Gives a definition built by a factory method its EPSG name.</summary>
    private static T Named<T>(T srs, string title) where T : SrsBase
    {
        srs.Title = title;

        return srs;
    }

    /// <summary>WGS 84 / North Pole LAEA, EPSG 3571 to 3576 (Bering Sea, Alaska, Canada, Atlantic, Europe, Russia).</summary>
    public static LambertAzimuthalEqualArea LaeaNorthPole(int srid)
    {
        string[] names = ["Bering Sea", "Alaska", "Canada", "Atlantic", "Europe", "Russia"];

        double[] centralMeridians = [180.0, -150.0, -100.0, -40.0, 10.0, 90.0];

        int i = srid - SridHelper.LaeaNorthPoleBeringSea;

        if (i < 0 || i >= names.Length)
            throw new ArgumentOutOfRangeException(nameof(srid), srid, "EPSG 3571 to 3576");

        return new LambertAzimuthalEqualArea(Ellipsoids.WGS84, 90.0, centralMeridians[i], 0, 0, srid)
        {
            Title = $"WGS 84 / North Pole LAEA {names[i]}",
        };
    }

    public static AlbersEqualAreaConic AlbersAustraliaGda94 { get; private set; }

    public static LambertConformalConic2P LccNiocWithWgs84 { get; private set; }
     
    public static LambertConformalConic2P LccNiocWithClarke1880Rgs { get; private set; }

    public static LambertConformalConic2P LccNahrawan { get; private set; }

    public static LambertConformalConic2P LccNahrawanIraq { get; private set; }

    //https://epsg.io/3200
    public static LambertConformalConic1P LccFd58 { get; private set; }

    public static NoProjection GeodeticWgs84 { get; private set; }

    public static WebMercator WebMercator { get; private set; }

    public static UTM UtmNorthZone38 { get; private set; }

    public static UTM UtmNorthZone39 { get; private set; }

    public static UTM UtmNorthZone40 { get; private set; }

    public static UTM UtmNorthZone41 { get; private set; }



    //  case MapProjectionType.None:
    //        

    //    case MapProjectionType.AlbersEqualAreaConic:
    //    case MapProjectionType.AzimuthalEquidistant:
    //        throw new NotImplementedException();

    //    case MapProjectionType.CylindricalEqualArea:
    //        return new CylindricalEqualArea(this.Title, this.Ellipsoid, Srid) { DatumName = this.Geogcs.Values?.First() };

    //    case MapProjectionType.LambertConformalConic:
    //        return new LambertConformalConic2P(
    //            this.Ellipsoid,
    //            GetParameter(EsriPrjParameterType.StandardParallel_1, double.NaN),
    //            GetParameter(EsriPrjParameterType.StandardParallel_2, double.NaN),
    //            GetParameter(EsriPrjParameterType.CentralMeridian, 0),
    //            GetParameter(EsriPrjParameterType.LatitudeOfOrigin, 0),
    //            GetParameter(EsriPrjParameterType.FalseEasting, 0),
    //            GetParameter(EsriPrjParameterType.FalseNorthing, 0),
    //            GetParameter(EsriPrjParameterType.ScaleFactor, 1),
    //            Srid)
    //        {
    //            Title = this.Title,
    //            DatumName = this.Geogcs.Values?.First()
    //        };

    //    case MapProjectionType.Mercator:
    //        return new Mercator(this.Ellipsoid, Srid)
    //        {
    //            Title = this.Title,
    //            DatumName = this.Geogcs.Values?.First()
    //        };

    //    case MapProjectionType.TransverseMercator:
    //    case MapProjectionType.UTM:
    //        return new TransverseMercator(
    //            this.Ellipsoid,
    //            GetParameter(EsriPrjParameterType.CentralMeridian, 0),
    //            GetParameter(EsriPrjParameterType.LatitudeOfOrigin, 0),
    //            GetParameter(EsriPrjParameterType.FalseEasting, 0),
    //            GetParameter(EsriPrjParameterType.FalseNorthing, 0),
    //            GetParameter(EsriPrjParameterType.ScaleFactor, 1),
    //            Srid)
    //        {
    //            Title = this.Title,
    //            DatumName = this.Geogcs.Values?.First()
    //        };

    //    case MapProjectionType.WebMercator:
    //        return new WebMercator()
    //        {
    //            Title = this.Title,
    //            DatumName = this.Geogcs.Values?.First()
    //        };

    //default:
    //        throw new NotImplementedException();
}

