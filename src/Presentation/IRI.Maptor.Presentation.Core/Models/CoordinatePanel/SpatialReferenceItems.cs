using IRI.Maptor.Core.SpatialReferenceSystem;

using static IRI.Maptor.Presentation.Core.Properties.Resources;

namespace IRI.Maptor.Presentation.Core.Models;

/// <summary>
/// The coordinate systems a coordinate panel can offer.
/// </summary>
/// <remarks>
/// Every property returns a <b>new</b> item on each call. An item holds the state of one panel
/// (whether it is selected, and the values it shows), so a shared instance made two maps in one
/// process show each other's selection and numbers, and left the second one with no selection.
/// </remarks>
public static class SpatialReferenceItems
{
    public static SpatialReferenceItem GeodeticWgs84
        => new SpatialReferenceItem(CoordinateDisplayMode.GeodeticDecimal,
                                    nameof(srs_geodeticTitle),
                                    nameof(srs_geodeticSubTitle),
                                    nameof(srs_defaultLongitude),
                                    nameof(srs_defaultLatitude));

    public static SpatialReferenceItem GeodeticDmsWgs84
        => new SpatialReferenceItem(CoordinateDisplayMode.GeodeticDms,
                                    nameof(srs_geodeticDmsTitle),
                                    nameof(srs_geodeticDmsSubTitle),
                                    nameof(srs_defaultLongitude),
                                    nameof(srs_defaultLatitude));

    public static SpatialReferenceItem UtmWgs84
        => new SpatialReferenceItem(CoordinateDisplayMode.UTM,
                                    nameof(srs_utmTitle),
                                    nameof(srs_utmSubTitle),
                                    nameof(srs_defaultX),
                                    nameof(srs_defaultY),
                                    nameof(srs_utmZone))
        { IsZoneVisible = true };

    public static SpatialReferenceItem MercatorWgs84
        => new SpatialReferenceItem(CoordinateDisplayMode.Mercator,
                                    nameof(srs_mercatorTitle),
                                    nameof(srs_mercatorSubTitle),
                                    nameof(srs_defaultX),
                                    nameof(srs_defaultY));

    public static SpatialReferenceItem WebMercator
        => new SpatialReferenceItem(CoordinateDisplayMode.WebMercator,
                                    nameof(srs_webMercatorTitle),
                                    nameof(srs_webMercatorSubTitle),
                                    nameof(srs_defaultX),
                                    nameof(srs_defaultY));

    public static SpatialReferenceItem TmWgs84
        => new SpatialReferenceItem(CoordinateDisplayMode.TM,
                                    nameof(srs_tmTitle),
                                    nameof(srs_tmSubTitle),
                                    nameof(srs_defaultX),
                                    nameof(srs_defaultY));

    public static SpatialReferenceItem CylindricalEqualAreaWgs84
        => new SpatialReferenceItem(CoordinateDisplayMode.CylindricalEqualArea,
                                    nameof(srs_ceaTitle),
                                    nameof(srs_ceaSubTitle),
                                    nameof(srs_defaultX),
                                    nameof(srs_defaultY));
}
