using System.Globalization;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Metrics;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.Models;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using Ellipsoid = IRI.Maptor.Core.SpatialReferenceSystem.Ellipsoid<IRI.Maptor.Core.Common.Metrics.Meter, IRI.Maptor.Core.Common.Metrics.Degree>;

namespace IRI.Maptor.Core.Spatial.IO.Prj;

public class EsriPrjFile
{
    #region Constants

    public const string _esriLambertConformalConic = "Lambert_Conformal_Conic";
    public const string _esriTransverseMercator = "Transverse_Mercator";
    public const string _esriMercator = "Mercator";
    public const string _esriAzimuthalEquidistant = "Azimuthal_Equidistant";
    public const string _esriCylindricalEqualArea = "Cylindrical_Equal_Area";
    public const string _esriWebMercator = "Mercator_Auxiliary_Sphere";
    public const string _esriAlbers = "Albers";
    public const string _esriLambertAzimuthalEqualArea = "Lambert_Azimuthal_Equal_Area";
    public const string _esriStereographic = "Stereographic";
    public const string _esriStereographicNorthPole = "Stereographic_North_Pole";
    public const string _esriStereographicSouthPole = "Stereographic_South_Pole";
    public const string _esriPolarStereographicVariantA = "Polar_Stereographic_Variant_A";
    public const string _esriPolarStereographicVariantB = "Polar_Stereographic_Variant_B";
    public const string _esriDoubleStereographic = "Double_Stereographic";
    public const string _esriObliqueStereographic = "Oblique_Stereographic";
    public const string _esriHotineAzimuthNaturalOrigin = "Hotine_Oblique_Mercator_Azimuth_Natural_Origin";
    public const string _esriHotineAzimuthCenter = "Hotine_Oblique_Mercator_Azimuth_Center";
    public const string _esriRectifiedSkewOrthomorphicNaturalOrigin = "Rectified_Skew_Orthomorphic_Natural_Origin";
    public const string _esriRectifiedSkewOrthomorphicCenter = "Rectified_Skew_Orthomorphic_Center";

    public const string _spheroidWgs84 = "WGS_1984";

    public const string _projcs = "PROJCS";
    public const string _geogcs = "GEOGCS";
    public const string _spheroid = "SPHEROID";
    public const string _datum = "DATUM";
    public const string _projection = "PROJECTION";
    public const string _unit = "UNIT";
    public const string _parameter = "PARAMETER";
    public const string _primem = "PRIMEM";
    public const string _authority = "AUTHORITY";
    public const string _toWgs84 = "TOWGS84";

    public const string _falseEasting = "False_Easting";
    public const string _falseNorthing = "False_Northing";
    public const string _centralMeridian = "Central_Meridian";
    public const string _scaleFactor = "Scale_Factor";
    public const string _latitudeOfOrigin = "Latitude_Of_Origin";
    public const string _standardParallel1 = "Standard_Parallel_1";
    public const string _standardParallel2 = "Standard_Parallel_2";
    public const string _azimuth = "Azimuth";
    public const string _longitudeOfCenter = "Longitude_Of_Center";
    public const string _latitudeOfCenter = "Latitude_Of_Center";
    public const string _xyPlaneRotation = "XY_Plane_Rotation";
    public const string _auxiliarySphereType = "Auxiliary_Sphere_Type";
    public const string _greenwich = "Greenwich";
    public const string _degree = "degree";
    public const string _degreeValue = "0.0174532925199433";
    public const string _epsg = "EPSG";

    public const string _meter = "meter";
    #endregion

    private EsriPrjTreeNode _rootNode;


    public EsriPrjFile(EsriPrjTreeNode root)
    {
        _rootNode = root;

        //sample: AUTHORITY["EPSG", "4326"]
        //var authorityInfo = root.Children.SingleOrDefault(i => i.Name == _authority)?.Values;

        //int srid = 0;

        //if (authorityInfo != null && authorityInfo.Count == 2 && authorityInfo?[0] == _epsg)
        //{
        //    int.TryParse(authorityInfo[1], out srid);
        //}

        _srid = GetCrsSrid();
    }

    public EsriPrjFile(string prjFileName)
    {
        _rootNode = EsriPrjTreeNode.Parse(File.ReadAllText(prjFileName));

        _srid = GetCrsSrid();

    }

    public static EsriPrjFile Parse(string esriWktPrj)
    {
        return new EsriPrjFile(EsriPrjTreeNode.Parse(esriWktPrj));
    }

    //Prj file type: GEOGCS, PROJCS
    public EsriSrType Type
    {
        get
        {
            switch (_rootNode?.Name)
            {
                case _projcs:
                    return EsriSrType.Projcs;

                case _geogcs:
                    return EsriSrType.Geogcs;

                default:
                    throw new NotImplementedException();
            }
        }
    }


    // Projection Type
    private string _projectionName;
    public string ProjectionName
    {
        get
        {
            if (string.IsNullOrEmpty(_projectionName))
                _projectionName = GetProjectionName();

            return _projectionName;
        }
    }

    public SpatialReferenceType ProjectionType
    {
        get
        {
            switch (ProjectionName)
            {
                case _esriLambertConformalConic:
                    return SpatialReferenceType.LambertConformalConic;

                case _esriTransverseMercator:
                    return SpatialReferenceType.TransverseMercator;

                case _esriMercator:
                    return SpatialReferenceType.Mercator;

                case _esriAzimuthalEquidistant:
                    return SpatialReferenceType.AzimuthalEquidistant;

                case _esriCylindricalEqualArea:
                    return SpatialReferenceType.CylindricalEqualArea;

                case _esriWebMercator:
                    return SpatialReferenceType.WebMercator;

                case _esriAlbers:
                    return SpatialReferenceType.AlbersEqualAreaConic;

                case _esriLambertAzimuthalEqualArea:
                    return SpatialReferenceType.LambertAzimuthalEqualArea;

                case _esriStereographicNorthPole:
                case _esriStereographicSouthPole:
                case _esriPolarStereographicVariantA:
                case _esriPolarStereographicVariantB:
                    return SpatialReferenceType.PolarStereographic;

                // ESRI's plain Stereographic is Snyder's single (not double) oblique one: only its polar case is read
                case _esriStereographic when Math.Abs(Math.Abs(GetParameter(EsriPrjParameterType.LatitudeOfOrigin, 0)) - 90) < 1e-10:
                    return SpatialReferenceType.PolarStereographic;

                case _esriDoubleStereographic:
                case _esriObliqueStereographic:
                    return SpatialReferenceType.ObliqueStereographic;

                case _esriHotineAzimuthNaturalOrigin:
                case _esriHotineAzimuthCenter:
                case _esriRectifiedSkewOrthomorphicNaturalOrigin:
                case _esriRectifiedSkewOrthomorphicCenter:
                    return SpatialReferenceType.HotineObliqueMercator;

                case "None":
                    return SpatialReferenceType.None;

                default:
                    throw new NotImplementedException();
            }
        }
    }

    public string Title
    {
        get { return _rootNode?.Values?.First(); }
    }

    private EsriPrjTreeNode _geogcsNode;
    private EsriPrjTreeNode GeogcsNode
    {
        get
        {
            if (_geogcsNode is null)
                _geogcsNode = GetGeogcs();

            return _geogcsNode;
        }
    }

    private EsriPrjTreeNode _datumNode;
    private EsriPrjTreeNode DatumNode
    {
        get
        {
            if (_datumNode is null)
                _datumNode = GetDatumNode();

            return _datumNode;
        }
    }

    private int _srid;
    public int Srid
    {
        get { return _srid; }
    }

    // Ellipsoid
    private string _ellipsoidName;
    public string EllipsoidName
    {
        get
        {
            if (string.IsNullOrEmpty(_ellipsoidName))
                _ellipsoidName = GetEllipsoidName();

            return _ellipsoidName;
        }
    }

    //TODO: TEST EPSG
    public Ellipsoid Ellipsoid
    {
        get
        {
            var spheroidValues = DatumNode.Children.Single(i => i.Name.EqualsIgnoreCase(_spheroid)).Values;

            var toWgs84Values = DatumNode.Children.SingleOrDefault(i => i.Name.EqualsIgnoreCase(_toWgs84))?.Values;

            var srid = GetEllipsoidSrid();

            if (srid == 0)
            {
                if (Type == EsriSrType.Geogcs && spheroidValues.First().EqualsIgnoreCase(_spheroidWgs84))
                {
                    srid = SridHelper.GeodeticWGS84;
                }
            }

            if (toWgs84Values is null)
            {
                return new Ellipsoid(spheroidValues.First(),
                                    new Meter(double.Parse(spheroidValues.Skip(1).First(), CultureInfo.InvariantCulture)),
                                    double.Parse(spheroidValues.Skip(2).First(), CultureInfo.InvariantCulture), srid)
                {
                    EsriName = spheroidValues.First(),
                };
            }
            else
            {
                var dx = double.Parse(toWgs84Values[0], CultureInfo.InvariantCulture);
                var dy = double.Parse(toWgs84Values[1], CultureInfo.InvariantCulture);
                var dz = double.Parse(toWgs84Values[2], CultureInfo.InvariantCulture);

                var drx = double.Parse(toWgs84Values[3], CultureInfo.InvariantCulture);
                var dry = double.Parse(toWgs84Values[4], CultureInfo.InvariantCulture);
                var drz = double.Parse(toWgs84Values[5], CultureInfo.InvariantCulture);

                return new Ellipsoid(spheroidValues.First(),
                                    new Meter(double.Parse(spheroidValues.Skip(1).First(), CultureInfo.InvariantCulture)),
                                    double.Parse(spheroidValues.Skip(2).First(), CultureInfo.InvariantCulture),
                                    new Cartesian3DPoint<Meter>(new Meter(dx), new Meter(dy), new Meter(dz)),
                                    new OrientationParameter(new Degree(drx), new Degree(dry), new Degree(drz)),
                                    srid)
                {
                    EsriName = spheroidValues.First(),
                };
            }
        }
    }


    #region Private Methods

    private string GetProjectionName()
    {
        switch (Type)
        {
            case EsriSrType.Projcs:
                return _rootNode.Children.Single(i => i.Name.EqualsIgnoreCase(_projection)).Values.First();

            case EsriSrType.Geogcs:
                return "None";

            default:
                throw new NotImplementedException();
        }
    }

    private EsriPrjTreeNode GetDatumNode()
    {
        return GeogcsNode.Children.Single(i => i.Name.EqualsIgnoreCase(_datum));
    }

    private EsriPrjTreeNode GetGeogcs()
    {
        switch (Type)
        {
            case EsriSrType.Projcs:
                return _rootNode.Children.Single(i => i.Name.EqualsIgnoreCase(_geogcs));

            case EsriSrType.Geogcs:
                return _rootNode;

            default:
                throw new NotImplementedException();
        }
    }

    private string GetEllipsoidName()
    {
        return DatumNode.Children.Single(i => i.Name.EqualsIgnoreCase(_spheroid)).Values?.First();
    }

    private int GetCrsSrid()
    {
        // First, try to get SRID from AUTHORITY node
        var crsAuthorityNode = _rootNode.Children.SingleOrDefault(i => i.Name.EqualsIgnoreCase(_authority));

        var srid = GetSridFromAuthorityNode(crsAuthorityNode);

        if (srid != 0)
            return srid;

        // Second, try to detect UTM projections
        if (Type == EsriSrType.Projcs && ProjectionName.EqualsIgnoreCase(_esriTransverseMercator))
        {
            srid = TryDetectUtm();
        }
        // try Geodetic WGS84
        else if (Type == EsriSrType.Geogcs && Ellipsoid.Name.EqualsIgnoreCase(_spheroidWgs84))
        {
            srid = SridHelper.GeodeticWGS84;
        }
        // try web mercator
        else if (Type == EsriSrType.Projcs && ProjectionName.EqualsIgnoreCase(_esriWebMercator))
        {
            srid = SridHelper.WebMercator;
        }

        return srid;
    }

    private int TryDetectUtm()
    {
        // UTM specific parameters
        double scaleFactor = GetParameter(EsriPrjParameterType.ScaleFactor, double.NaN);
        double falseEasting = GetParameter(EsriPrjParameterType.FalseEasting, double.NaN);
        double centralMeridian = GetParameter(EsriPrjParameterType.CentralMeridian, double.NaN);
        double falseNorthing = GetParameter(EsriPrjParameterType.FalseNorthing, double.NaN);

        // UTM has scale factor 0.9996 and false easting 500000
        const double eps = 1e-8;

        if (Math.Abs(scaleFactor - 0.9996) < eps && Math.Abs(falseEasting - 500000.0) < eps && !double.IsNaN(centralMeridian))
        {
            // Determine zone from central meridian: zone = (centralMeridian + 183) / 6
            int zone = (int)Math.Round((centralMeridian + 183.0) / 6.0);

            if (zone >= 1 && zone <= 60)
            {
                // Hemisphere: North if false northing is 0, South if 10000000
                if (Math.Abs(falseNorthing) < eps)
                {
                    return 32600 + zone;   // EPSG for UTM north
                }
                else if (Math.Abs(falseNorthing - 10000000.0) < eps)
                {
                    return 32700 + zone;   // EPSG for UTM south
                }
            }
        }

        return 0;
    }

    private int GetEllipsoidSrid()
    {
        var ellipsoidAuthorityNode = GeogcsNode.Children.SingleOrDefault(i => i.Name.EqualsIgnoreCase(_authority));

        var srid = GetSridFromAuthorityNode(ellipsoidAuthorityNode);

        return srid;
    }

    private int GetSridFromAuthorityNode(EsriPrjTreeNode authorityNode)
    {
        int srid = 0;

        if (authorityNode?.Values?.Count == 2 && authorityNode?.Values?[0].EqualsIgnoreCase(_epsg) == true)
        {
            int.TryParse(authorityNode.Values[1], out srid);
        }

        return srid;
    }

    public bool IsSISystem()
    {
        var isDegree = GeogcsNode.Children.Single(i => i.Name.EqualsIgnoreCase(_unit)).Values.First().EqualsIgnoreCase(_degree);

        switch (Type)
        {
            case EsriSrType.Projcs:
                return isDegree && _rootNode.Children.Single(i => i.Name.EqualsIgnoreCase(_unit)).Values.First().EqualsIgnoreCase(_meter);//== "meter";

            case EsriSrType.Geogcs:
                return isDegree;

            default:
                throw new NotImplementedException();
        }
    }

    /// <summary>
    /// ESRI writes the one-parallel Lambert (EPSG 9801) under the same projection name as the
    /// two-parallel one, with no <c>Standard_Parallel_2</c> and <c>Latitude_Of_Origin</c> equal to
    /// <c>Standard_Parallel_1</c>. Some writers repeat the parallel as the second one.
    /// </summary>
    /// <summary>
    /// ESRI's polar stereographic names: <c>Stereographic_North_Pole</c>/<c>_South_Pole</c> and
    /// <c>Polar_Stereographic_Variant_B</c> give a standard parallel (variant B; the pole names fix its
    /// sign), <c>Polar_Stereographic_Variant_A</c> and a polar <c>Stereographic</c> a scale factor (variant A).
    /// </summary>
    private PolarStereographic PolarStereographicProjection()
    {
        var centralMeridian = GetParameter(EsriPrjParameterType.CentralMeridian, 0);

        var falseEasting = GetParameter(EsriPrjParameterType.FalseEasting, 0);

        var falseNorthing = GetParameter(EsriPrjParameterType.FalseNorthing, 0);

        switch (ProjectionName)
        {
            case _esriStereographicNorthPole:
            case _esriStereographicSouthPole:
            case _esriPolarStereographicVariantB:
                var standardParallel = GetParameter(EsriPrjParameterType.StandardParallel_1, double.NaN);

                if (ProjectionName == _esriStereographicNorthPole)
                    standardParallel = Math.Abs(standardParallel);
                else if (ProjectionName == _esriStereographicSouthPole)
                    standardParallel = -Math.Abs(standardParallel);

                return PolarStereographic.VariantB(Ellipsoid, standardParallel, centralMeridian, falseEasting, falseNorthing, Srid);

            default:
                return PolarStereographic.VariantA(Ellipsoid,
                                                   GetParameter(EsriPrjParameterType.LatitudeOfOrigin, 90) > 0,
                                                   centralMeridian,
                                                   GetParameter(EsriPrjParameterType.ScaleFactor, 1),
                                                   falseEasting,
                                                   falseNorthing,
                                                   Srid);
        }
    }

    private bool IsLambertOneParallel()
    {
        var firstParallel = GetParameter(EsriPrjParameterType.StandardParallel_1, double.NaN);

        if (double.IsNaN(firstParallel))
            return false;

        var secondParallel = GetParameter(EsriPrjParameterType.StandardParallel_2, double.NaN);

        var latitudeOfOrigin = GetParameter(EsriPrjParameterType.LatitudeOfOrigin, firstParallel);

        return (double.IsNaN(secondParallel) || secondParallel == firstParallel) && latitudeOfOrigin == firstParallel;
    }

    private static string ParameterName(EsriPrjParameterType parameter) => parameter switch
    {
        EsriPrjParameterType.FalseEasting => _falseEasting,
        EsriPrjParameterType.FalseNorthing => _falseNorthing,
        EsriPrjParameterType.CentralMeridian => _centralMeridian,
        EsriPrjParameterType.ScaleFactor => _scaleFactor,
        EsriPrjParameterType.LatitudeOfOrigin => _latitudeOfOrigin,
        EsriPrjParameterType.StandardParallel_1 => _standardParallel1,
        EsriPrjParameterType.StandardParallel_2 => _standardParallel2,
        EsriPrjParameterType.Azimuth => _azimuth,
        EsriPrjParameterType.LongitudeOfCenter => _longitudeOfCenter,
        EsriPrjParameterType.LatitudeOfCenter => _latitudeOfCenter,
        EsriPrjParameterType.XYPlaneRotation => _xyPlaneRotation,
        _ => throw new NotImplementedException(),
    };

    private bool HasParameter(EsriPrjParameterType parameter) => HasParameter(ParameterName(parameter));

    private bool HasParameter(string parameterName)
    {
        var parameters = _rootNode.Children.Where(i => i.Name.EqualsIgnoreCase(_parameter)).ToList();

        return parameters.Any(i => i.Values.First().EqualsIgnoreCase(parameterName));
    }

    private double GetParameter(EsriPrjParameterType parameter, double defaultValue)
        => HasParameter(parameter) ? GetParameter(ParameterName(parameter)) : defaultValue;

    private double GetParameter(string parameterName)
    {
        var parameters = _rootNode.Children.Where(i => i.Name.EqualsIgnoreCase(_parameter)).ToList();

        return double.Parse(parameters.Single(i => i.Values.First().EqualsIgnoreCase(parameterName)).Values.Skip(1).First(), CultureInfo.InvariantCulture);
    }

    #endregion


    public SrsBase AsMapProjection()
    {
        SrsBase result =
         ProjectionType switch
         {
             SpatialReferenceType.None =>
                new NoProjection(Title, Ellipsoid),

             SpatialReferenceType.AlbersEqualAreaConic =>
                new AlbersEqualAreaConic(
                   Ellipsoid,
                   GetParameter(EsriPrjParameterType.StandardParallel_1, double.NaN),
                   GetParameter(EsriPrjParameterType.StandardParallel_2, double.NaN),
                   GetParameter(EsriPrjParameterType.CentralMeridian, 0),
                   GetParameter(EsriPrjParameterType.LatitudeOfOrigin, 0),
                   GetParameter(EsriPrjParameterType.FalseEasting, 0),
                   GetParameter(EsriPrjParameterType.FalseNorthing, 0),
                   Srid),

             SpatialReferenceType.LambertAzimuthalEqualArea =>
                new LambertAzimuthalEqualArea(
                   Ellipsoid,
                   GetParameter(EsriPrjParameterType.LatitudeOfOrigin, 0),
                   GetParameter(EsriPrjParameterType.CentralMeridian, 0),
                   GetParameter(EsriPrjParameterType.FalseEasting, 0),
                   GetParameter(EsriPrjParameterType.FalseNorthing, 0),
                   Srid),

             SpatialReferenceType.PolarStereographic => PolarStereographicProjection(),

             SpatialReferenceType.ObliqueStereographic =>
                new ObliqueStereographic(
                   Ellipsoid,
                   GetParameter(EsriPrjParameterType.LatitudeOfOrigin, 0),
                   GetParameter(EsriPrjParameterType.CentralMeridian, 0),
                   GetParameter(EsriPrjParameterType.ScaleFactor, 1),
                   GetParameter(EsriPrjParameterType.FalseEasting, 0),
                   GetParameter(EsriPrjParameterType.FalseNorthing, 0),
                   Srid),

             SpatialReferenceType.HotineObliqueMercator =>
                new HotineObliqueMercator(
                   Ellipsoid,
                   ProjectionName.EndsWith("_Center", StringComparison.OrdinalIgnoreCase) ? HotineObliqueMercatorVariant.B : HotineObliqueMercatorVariant.A,
                   GetParameter(EsriPrjParameterType.LatitudeOfCenter, 0),
                   GetParameter(EsriPrjParameterType.LongitudeOfCenter, 0),
                   GetParameter(EsriPrjParameterType.Azimuth, 0),
                   HasParameter(EsriPrjParameterType.XYPlaneRotation) ? GetParameter(EsriPrjParameterType.XYPlaneRotation, 0) : null,
                   GetParameter(EsriPrjParameterType.ScaleFactor, 1),
                   GetParameter(EsriPrjParameterType.FalseEasting, 0),
                   GetParameter(EsriPrjParameterType.FalseNorthing, 0),
                   Srid),

             SpatialReferenceType.AzimuthalEquidistant =>
                throw new NotImplementedException(),

             SpatialReferenceType.CylindricalEqualArea =>
                new CylindricalEqualArea(
                   Title,
                   Ellipsoid,
                   Srid,
                   GetParameter(EsriPrjParameterType.CentralMeridian, 0),
                   GetParameter(EsriPrjParameterType.StandardParallel_1, 0),
                   GetParameter(EsriPrjParameterType.FalseEasting, 0),
                   GetParameter(EsriPrjParameterType.FalseNorthing, 0)),

             SpatialReferenceType.LambertConformalConic when IsLambertOneParallel() =>
                new LambertConformalConic1P(
                   Ellipsoid,
                   GetParameter(EsriPrjParameterType.CentralMeridian, 0),
                   GetParameter(EsriPrjParameterType.StandardParallel_1, 0),
                   GetParameter(EsriPrjParameterType.FalseEasting, 0),
                   GetParameter(EsriPrjParameterType.FalseNorthing, 0),
                   GetParameter(EsriPrjParameterType.ScaleFactor, 1),
                   Srid),

             SpatialReferenceType.LambertConformalConic =>
                new LambertConformalConic2P(
                   Ellipsoid,
                   GetParameter(EsriPrjParameterType.StandardParallel_1, double.NaN),
                   GetParameter(EsriPrjParameterType.StandardParallel_2, double.NaN),
                   GetParameter(EsriPrjParameterType.CentralMeridian, 0),
                   GetParameter(EsriPrjParameterType.LatitudeOfOrigin, 0),
                   GetParameter(EsriPrjParameterType.FalseEasting, 0),
                   GetParameter(EsriPrjParameterType.FalseNorthing, 0),
                   GetParameter(EsriPrjParameterType.ScaleFactor, 1),
                   Srid),

             SpatialReferenceType.Mercator =>
                new Mercator(Ellipsoid, Srid),

             SpatialReferenceType.TransverseMercator =>
                new TransverseMercator(
                   Ellipsoid,
                   GetParameter(EsriPrjParameterType.CentralMeridian, 0),
                   GetParameter(EsriPrjParameterType.LatitudeOfOrigin, 0),
                   GetParameter(EsriPrjParameterType.FalseEasting, 0),
                   GetParameter(EsriPrjParameterType.FalseNorthing, 0),
                   GetParameter(EsriPrjParameterType.ScaleFactor, 1),
                   Srid),

             SpatialReferenceType.UTM =>
                new UTM(Ellipsoid,
                        GetParameter(EsriPrjParameterType.CentralMeridian, 0),
                        isNorthHemisphere: GetParameter(EsriPrjParameterType.FalseNorthing, 0) == 0),

             SpatialReferenceType.WebMercator => SrsBases.WebMercator,

             SpatialReferenceType.Geodetic => new NoProjection(this.Title, Ellipsoid),

             _ =>
                 throw new NotImplementedException()
         };

        result.Title = Title;
        result.DatumName = GeogcsNode.Values?.FirstOrDefault();

        return result;
    }

    public string AsEsriCrsWkt()
    {
        return _rootNode.AsEsriCrsWkt();
    }

    public void Save(string prjFileName)
    {
        if (Path.GetExtension(prjFileName).ToLower() != ".prj")
            throw new NotImplementedException();

        File.WriteAllText(prjFileName, AsEsriCrsWkt());
    }
}
