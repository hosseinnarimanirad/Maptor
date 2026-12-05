using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Spatial.IO.Prj;

namespace IRI.Maptor.Extensions;

public static class CoordinateSystemExtensions
{
    public static string AsEsriCrsWkt(this SrsBase srsBase)
    {
        return AsEsriPrj(srsBase).AsEsriCrsWkt();   
    }

    public static EsriPrjFile AsEsriPrj(this SrsBase mapProjection)
    {
        switch (mapProjection.Type)
        {
            case SpatialReferenceType.None:
            case SpatialReferenceType.Geodetic:
                return new EsriPrjFile(new EsriPrjTreeNode(mapProjection.Ellipsoid, mapProjection.Title, mapProjection.Srid));

            case SpatialReferenceType.AlbersEqualAreaConic:
                return AsEsriPrjFile((AlbersEqualAreaConic)mapProjection);

            case SpatialReferenceType.LambertAzimuthalEqualArea:
                return AsEsriPrjFile((LambertAzimuthalEqualArea)mapProjection);

            case SpatialReferenceType.PolarStereographic:
                return AsEsriPrjFile((PolarStereographic)mapProjection);

            case SpatialReferenceType.ObliqueStereographic:
                return AsEsriPrjFile((ObliqueStereographic)mapProjection);

            case SpatialReferenceType.HotineObliqueMercator:
                return AsEsriPrjFile((HotineObliqueMercator)mapProjection);

            case SpatialReferenceType.AzimuthalEquidistant:
                throw new NotImplementedException();

            case SpatialReferenceType.CylindricalEqualArea:
                return AsEsriPrjFile((CylindricalEqualArea)mapProjection);

            case SpatialReferenceType.LambertConformalConic:
                return mapProjection is LambertConformalConic1P oneParallel
                    ? AsEsriPrjFile(oneParallel)
                    : AsEsriPrjFile((LambertConformalConic2P)mapProjection);

            case SpatialReferenceType.Mercator:
                return AsEsriPrjFile((Mercator)mapProjection);

            case SpatialReferenceType.TransverseMercator:
                return AsEsriPrjFile((TransverseMercator)mapProjection);

            case SpatialReferenceType.UTM:
                return AsEsriPrjFile((UTM)mapProjection);

            case SpatialReferenceType.WebMercator:
                return AsEsriPrjFile((WebMercator)mapProjection);

            default:
                throw new NotImplementedException();
        }
    }

    /// <summary>
    /// A projected <c>.prj</c>: the base geographic system, the ESRI projection name and its parameters in
    /// the given order, in metres. The name of the system is the projection's title, or the projection name.
    /// </summary>
    private static EsriPrjFile ProjectedPrj(MapProjectionBase projection, string projectionName, params (string Name, double Value)[] parameters)
    {
        var root = new EsriPrjTreeNode
        {
            Name = EsriPrjFile._projcs,
            Values = new List<string>() { string.IsNullOrWhiteSpace(projection.Title) ? projectionName : projection.Title },
        };

        root.Children = new List<EsriPrjTreeNode>()
        {
            new EsriPrjTreeNode(projection.Ellipsoid, projection.DatumName, projection.Ellipsoid.Srid),
            new EsriPrjTreeNode(EsriPrjFile._projection, projectionName),
        };

        root.Children.AddRange(parameters.Select(p => new EsriPrjTreeNode(EsriPrjFile._parameter, p.Name, p.Value.AsExactString())));

        root.Children.Add(EsriPrjTreeNode.MeterUnit);

        return new EsriPrjFile(root);
    }

    private static EsriPrjFile AsEsriPrjFile(LambertAzimuthalEqualArea laea)
        => ProjectedPrj(laea, EsriPrjFile._esriLambertAzimuthalEqualArea,
            (EsriPrjFile._falseEasting, laea.FalseEasting),
            (EsriPrjFile._falseNorthing, laea.FalseNorthing),
            (EsriPrjFile._centralMeridian, laea.CentralMeridian),
            (EsriPrjFile._latitudeOfOrigin, laea.LatitudeOfOrigin));

    private static EsriPrjFile AsEsriPrjFile(AlbersEqualAreaConic albers)
        => ProjectedPrj(albers, EsriPrjFile._esriAlbers,
            (EsriPrjFile._falseEasting, albers.FalseEasting),
            (EsriPrjFile._falseNorthing, albers.FalseNorthing),
            (EsriPrjFile._centralMeridian, albers.CentralMeridian),
            (EsriPrjFile._standardParallel1, albers.StandardParallel1),
            (EsriPrjFile._standardParallel2, albers.StandardParallel2),
            (EsriPrjFile._latitudeOfOrigin, albers.LatitudeOfOrigin));

    /// <summary>
    /// Variant B as ESRI's <c>Stereographic_North_Pole</c>/<c>_South_Pole</c> (its standard parallel);
    /// variant A as <c>Polar_Stereographic_Variant_A</c> (the pole and its scale factor).
    /// </summary>
    private static EsriPrjFile AsEsriPrjFile(PolarStereographic polar)
        => polar.Variant == PolarStereographicVariant.B
            ? ProjectedPrj(polar, polar.IsNorthPole ? EsriPrjFile._esriStereographicNorthPole : EsriPrjFile._esriStereographicSouthPole,
                (EsriPrjFile._falseEasting, polar.FalseEasting),
                (EsriPrjFile._falseNorthing, polar.FalseNorthing),
                (EsriPrjFile._centralMeridian, polar.CentralMeridian),
                (EsriPrjFile._standardParallel1, polar.StandardParallel1))
            : ProjectedPrj(polar, EsriPrjFile._esriPolarStereographicVariantA,
                (EsriPrjFile._falseEasting, polar.FalseEasting),
                (EsriPrjFile._falseNorthing, polar.FalseNorthing),
                (EsriPrjFile._centralMeridian, polar.CentralMeridian),
                (EsriPrjFile._scaleFactor, polar.ScaleFactor),
                (EsriPrjFile._latitudeOfOrigin, polar.LatitudeOfOrigin));

    private static EsriPrjFile AsEsriPrjFile(ObliqueStereographic stereographic)
        => ProjectedPrj(stereographic, EsriPrjFile._esriDoubleStereographic,
            (EsriPrjFile._falseEasting, stereographic.FalseEasting),
            (EsriPrjFile._falseNorthing, stereographic.FalseNorthing),
            (EsriPrjFile._centralMeridian, stereographic.CentralMeridian),
            (EsriPrjFile._scaleFactor, stereographic.ScaleFactor),
            (EsriPrjFile._latitudeOfOrigin, stereographic.LatitudeOfOrigin));

    /// <summary>
    /// ESRI's four names: <c>Hotine_Oblique_Mercator_Azimuth_*</c> when the grid is not rotated from the
    /// initial line (rectified grid angle = azimuth), <c>Rectified_Skew_Orthomorphic_*</c> with its
    /// <c>XY_Plane_Rotation</c> otherwise; <c>*_Natural_Origin</c> for variant A, <c>*_Center</c> for B.
    /// </summary>
    private static EsriPrjFile AsEsriPrjFile(HotineObliqueMercator hotine)
    {
        bool rotated = hotine.RectifiedGridAngle != hotine.Azimuth;

        bool centre = hotine.Variant == HotineObliqueMercatorVariant.B;

        var name = rotated
            ? (centre ? EsriPrjFile._esriRectifiedSkewOrthomorphicCenter : EsriPrjFile._esriRectifiedSkewOrthomorphicNaturalOrigin)
            : (centre ? EsriPrjFile._esriHotineAzimuthCenter : EsriPrjFile._esriHotineAzimuthNaturalOrigin);

        var parameters = new List<(string, double)>()
        {
            (EsriPrjFile._falseEasting, hotine.FalseEasting),
            (EsriPrjFile._falseNorthing, hotine.FalseNorthing),
            (EsriPrjFile._scaleFactor, hotine.ScaleFactor),
            (EsriPrjFile._azimuth, hotine.Azimuth),
            (EsriPrjFile._longitudeOfCenter, hotine.CentralMeridian),
            (EsriPrjFile._latitudeOfCenter, hotine.LatitudeOfOrigin),
        };

        if (rotated)
            parameters.Add((EsriPrjFile._xyPlaneRotation, hotine.RectifiedGridAngle));

        return ProjectedPrj(hotine, name, parameters.ToArray());
    }

    /// <summary>
    /// The ESRI form of the one-parallel Lambert: the same projection name as the two-parallel one,
    /// with the single parallel as both <c>Standard_Parallel_1</c> and <c>Latitude_Of_Origin</c>.
    /// </summary>
    private static EsriPrjFile AsEsriPrjFile(LambertConformalConic1P lcc)
    {
        EsriPrjTreeNode root = new EsriPrjTreeNode();

        root.Name = EsriPrjFile._projcs;

        root.Values = new List<string>() { string.IsNullOrWhiteSpace(lcc.Title) ? "LAMBERT CONFORMAL CONIC" : lcc.Title };

        var geogcs = new EsriPrjTreeNode(lcc.Ellipsoid, lcc.DatumName, lcc.Ellipsoid.Srid);

        var projection = new EsriPrjTreeNode(EsriPrjFile._projection, EsriPrjFile._esriLambertConformalConic);

        var falseEasting = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._falseEasting, lcc.FalseEasting.AsExactString());

        var falseNorthing = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._falseNorthing, lcc.FalseNorthing.AsExactString());

        var centralMeridian = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._centralMeridian, lcc.CentralMeridian.AsExactString());

        var standardParallel1 = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._standardParallel1, lcc.LatitudeOfOrigin.AsExactString());

        var scaleFactor = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._scaleFactor, lcc.ScaleFactor.AsExactString());

        var latitudeOfOrigin = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._latitudeOfOrigin, lcc.LatitudeOfOrigin.AsExactString());

        var unit = EsriPrjTreeNode.MeterUnit;

        root.Children = new List<EsriPrjTreeNode>() { geogcs, projection, falseEasting, falseNorthing, centralMeridian, standardParallel1, scaleFactor, latitudeOfOrigin, unit };

        return new EsriPrjFile(root);
    }

    private static EsriPrjFile AsEsriPrjFile(LambertConformalConic2P lcc)
    {
        EsriPrjTreeNode root = new EsriPrjTreeNode();

        root.Name = EsriPrjFile._projcs;

        root.Values = new List<string>() { string.IsNullOrWhiteSpace(lcc.Title) ? "LAMBERT CONFORMAL CONIC" : lcc.Title };

        var geogcs = new EsriPrjTreeNode(lcc.Ellipsoid, lcc.DatumName, lcc.Ellipsoid.Srid);

        var projection = new EsriPrjTreeNode(EsriPrjFile._projection, EsriPrjFile._esriLambertConformalConic);

        var falseEasting = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._falseEasting, lcc.FalseEasting.AsExactString());

        var falseNorthing = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._falseNorthing, lcc.FalseNorthing.AsExactString());

        var centralMeridian = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._centralMeridian, lcc.CentralMeridian.AsExactString());

        var standardParallel1 = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._standardParallel1, lcc.StandardParallel1.AsExactString());

        var standardParallel2 = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._standardParallel2, lcc.StandardParallel2.AsExactString());

        var scaleFactor = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._scaleFactor, lcc.ScaleFactor.AsExactString());

        var latitudeOfOrigin = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._latitudeOfOrigin, lcc.LatitudeOfOrigin.AsExactString());

        var unit = EsriPrjTreeNode.MeterUnit;

        root.Children = new List<EsriPrjTreeNode>() { geogcs, projection, falseEasting, falseNorthing, centralMeridian, standardParallel1, standardParallel2, scaleFactor, latitudeOfOrigin, unit };

        return new EsriPrjFile(root);
    }

    private static EsriPrjFile AsEsriPrjFile(UTM utm)
    {
        EsriPrjTreeNode root = new EsriPrjTreeNode();

        root.Name = EsriPrjFile._projcs;

        string ns = utm.FalseNorthing == 0 ? "N" : "S";

        var zone = MapProjects.FindUtmZone(utm.CentralMeridian);

        root.Values = new List<string>() { string.IsNullOrWhiteSpace(utm.Title) ? $"WGS_1984_UTM_Zone_{zone}{ns}" : utm.Title };

        var geogcs = new EsriPrjTreeNode(utm.Ellipsoid, utm.DatumName, utm.Ellipsoid.Srid);

        var projection = new EsriPrjTreeNode(EsriPrjFile._projection, EsriPrjFile._esriTransverseMercator);

        var falseEasting = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._falseEasting, utm.FalseEasting.AsExactString());

        var falseNorthing = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._falseNorthing, utm.FalseNorthing.AsExactString());

        var centralMeridian = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._centralMeridian, utm.CentralMeridian.AsExactString());

        var scaleFactor = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._scaleFactor, utm.ScaleFactor.AsExactString());

        var latitudeOfOrigin = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._latitudeOfOrigin, utm.LatitudeOfOrigin.AsExactString());

        var unit = EsriPrjTreeNode.MeterUnit;

        root.Children = new List<EsriPrjTreeNode>() { geogcs, projection, falseEasting, falseNorthing, centralMeridian, scaleFactor, latitudeOfOrigin, unit };

        return new EsriPrjFile(root);
    }

    private static EsriPrjFile AsEsriPrjFile(WebMercator webMercator)
    {
        EsriPrjTreeNode root = new EsriPrjTreeNode();

        root.Name = EsriPrjFile._projcs;

        root.Values = new List<string>() { string.IsNullOrWhiteSpace(webMercator.Title) ? $"{webMercator.Ellipsoid.EsriName}_Web_Mercator_Auxiliary_Sphere" : webMercator.Title };

        var geogcs = new EsriPrjTreeNode(webMercator.Ellipsoid, webMercator.DatumName, webMercator.Ellipsoid.Srid);

        var projection = new EsriPrjTreeNode(EsriPrjFile._projection, EsriPrjFile._esriWebMercator);

        var falseEasting = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._falseEasting, webMercator.FalseEasting.AsExactString());

        var falseNorthing = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._falseNorthing, webMercator.FalseNorthing.AsExactString());

        var centralMeridian = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._centralMeridian, webMercator.CentralMeridian.AsExactString());

        var standardParallel1 = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._standardParallel1, webMercator.StandardParallel1.AsExactString());

        var auxiliarySphereType = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._auxiliarySphereType, webMercator.AuxiliarySphereType.AsExactString());

        var unit = EsriPrjTreeNode.MeterUnit;

        root.Children = new List<EsriPrjTreeNode>() { geogcs, projection, falseEasting, falseNorthing, centralMeridian, standardParallel1, auxiliarySphereType, unit };

        return new EsriPrjFile(root);
    }

    private static EsriPrjFile AsEsriPrjFile(Mercator mercator)
    {
        EsriPrjTreeNode root = new EsriPrjTreeNode();

        root.Name = EsriPrjFile._projcs;

        root.Values = new List<string>() { string.IsNullOrWhiteSpace(mercator.Title) ? "WGS_1984_World_Mercator" : mercator.Title };

        var geogcs = new EsriPrjTreeNode(mercator.Ellipsoid, mercator.DatumName, mercator.Ellipsoid.Srid);

        var projection = new EsriPrjTreeNode(EsriPrjFile._projection, EsriPrjFile._esriMercator);

        var falseEasting = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._falseEasting, mercator.FalseEasting.AsExactString());

        var falseNorthing = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._falseNorthing, mercator.FalseNorthing.AsExactString());

        var centralMeridian = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._centralMeridian, mercator.CentralMeridian.AsExactString());

        var standardParallel1 = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._standardParallel1, mercator.StandardParallel1.AsExactString());

        var unit = EsriPrjTreeNode.MeterUnit;

        root.Children = new List<EsriPrjTreeNode>() { geogcs, projection, falseEasting, falseNorthing, centralMeridian, standardParallel1, unit };

        return new EsriPrjFile(root);
    }

    private static EsriPrjFile AsEsriPrjFile(CylindricalEqualArea cylindricalEqualArea)
    {
        EsriPrjTreeNode root = new EsriPrjTreeNode();

        root.Name = EsriPrjFile._projcs;

        root.Values = new List<string>() { string.IsNullOrWhiteSpace(cylindricalEqualArea.Title) ? "World_Cylindrical_Equal_Area" : cylindricalEqualArea.Title };

        var geogcs = new EsriPrjTreeNode(cylindricalEqualArea.Ellipsoid, cylindricalEqualArea.DatumName, cylindricalEqualArea.Ellipsoid.Srid);

        var projection = new EsriPrjTreeNode(EsriPrjFile._projection, EsriPrjFile._esriCylindricalEqualArea);

        var falseEasting = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._falseEasting, cylindricalEqualArea.FalseEasting.AsExactString());

        var falseNorthing = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._falseNorthing, cylindricalEqualArea.FalseNorthing.AsExactString());

        var centralMeridian = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._centralMeridian, cylindricalEqualArea.CentralMeridian.AsExactString());

        var standardParallel1 = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._standardParallel1, cylindricalEqualArea.StandardParallel1.AsExactString());

        var unit = EsriPrjTreeNode.MeterUnit;

        root.Children = new List<EsriPrjTreeNode>() { geogcs, projection, falseEasting, falseNorthing, centralMeridian, standardParallel1, unit };

        return new EsriPrjFile(root);
    }

    private static EsriPrjFile AsEsriPrjFile(TransverseMercator transverseMercator)
    {
        EsriPrjTreeNode root = new EsriPrjTreeNode();

        root.Name = EsriPrjFile._projcs;

        root.Values = new List<string>() { string.IsNullOrWhiteSpace(transverseMercator.Title) ? "Transverse Mercator" : transverseMercator.Title };

        var geogcs = new EsriPrjTreeNode(transverseMercator.Ellipsoid, transverseMercator.DatumName, transverseMercator.Ellipsoid.Srid);

        var projection = new EsriPrjTreeNode(EsriPrjFile._projection, EsriPrjFile._esriTransverseMercator);

        var falseEasting = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._falseEasting, transverseMercator.FalseEasting.AsExactString());

        var falseNorthing = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._falseNorthing, transverseMercator.FalseNorthing.AsExactString());

        var centralMeridian = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._centralMeridian, transverseMercator.CentralMeridian.AsExactString());

        var scaleFactor = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._scaleFactor, transverseMercator.ScaleFactor.AsExactString());

        var latitudeOfOrigin = new EsriPrjTreeNode(EsriPrjFile._parameter, EsriPrjFile._latitudeOfOrigin, transverseMercator.LatitudeOfOrigin.AsExactString());

        var unit = EsriPrjTreeNode.MeterUnit;

        root.Children = new List<EsriPrjTreeNode>() { geogcs, projection, falseEasting, falseNorthing, centralMeridian, scaleFactor, latitudeOfOrigin, unit };

        return new EsriPrjFile(root);
    }

}
