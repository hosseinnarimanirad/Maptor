using System;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Core.Spatial.Helpers.MapGrids;

/// <summary>
/// Builds a map grid over a view: the lines, and the values written against the edges.
/// </summary>
/// <remarks>
/// <para>
/// The entry point for the whole engine. Hand it a Web Mercator extent and a
/// <see cref="MapGridDefinition"/> and it returns the grid — how fine, which lines, what is written
/// where. Several definitions may be built over the same view and drawn together; a geodetic
/// graticule and a UTM grid at once is the case this exists for.
/// </para>
/// <para>
/// <strong>Lines, not cells.</strong> Everything returned is a polyline. That is the deliberate
/// difference from <see cref="MgrsGridHelper"/>, which emits polygons because an MGRS square is a
/// named region; here a grid line is a line, and the numbering is a property of the line rather
/// than of a cell.
/// </para>
/// </remarks>
public static class MapGridHelper
{
    /// <summary>
    /// Web Mercator is undefined past about ±85.05°, where y runs to infinity. Every view is clipped
    /// to it before anything is generated.
    /// </summary>
    public const double MaxWebMercatorLatitude = 85.05;

    /// <summary>
    /// The grid over <paramref name="webMercatorExtent"/>.
    /// </summary>
    /// <param name="webMercatorExtent">The visible extent, in EPSG:3857.</param>
    /// <param name="definition">What kind of grid, and how it is labelled.</param>
    /// <param name="options">The engine's knobs; <see cref="MapGridOptions.Default"/> when omitted.</param>
    /// <param name="pixelSize">
    /// Web Mercator units per screen pixel, when the grid is for a screen. With it the values are
    /// written in a collar of fixed size along the edges, each numbered line gets a tick into it,
    /// and values keep clear of each other by their real width. Without it the values sit a
    /// fraction of the view in from each edge and the lines run to the edge.
    /// </param>
    /// <returns>
    /// A grid, possibly empty — an extent that is NaN, degenerate, or entirely outside Web
    /// Mercator's latitude range yields <see cref="MapGrid.Empty"/> rather than an exception. A
    /// grid layer is asked for an extent on every pan; throwing there would be the wrong contract.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="definition"/> is null.</exception>
    public static MapGrid Create(BoundingBox webMercatorExtent, MapGridDefinition definition, MapGridOptions? options = null, double? pixelSize = null)
    {
        if (definition is null)
            throw new ArgumentNullException(nameof(definition));

        return Build(webMercatorExtent, definition, options ?? MapGridOptions.Default, pixelSize);
    }

    /// <summary>
    /// The interval the grid would use for this view, in the definition's own units — degrees for a
    /// graticule, metres otherwise.
    /// </summary>
    public static double ChooseMajorInterval(BoundingBox webMercatorExtent, MapGridDefinition definition, MapGridOptions? options = null)
        => Create(webMercatorExtent, definition, options).MajorInterval;

    /// <summary>The view in geodetic degrees, clipped to what Web Mercator and the grid can represent.</summary>
    /// <returns><see cref="BoundingBox.NaN"/> when nothing survives the clip.</returns>
    public static BoundingBox ToClippedGeodetic(BoundingBox webMercatorExtent)
    {
        if (webMercatorExtent.IsNaN() || !webMercatorExtent.IsValid())
            return BoundingBox.NaN;

        var geodetic = webMercatorExtent.Transform(MapProjects.WebMercatorToGeodeticWgs84);

        if (geodetic.IsNaN())
            return BoundingBox.NaN;

        var west = Math.Max(geodetic.XMin, -180.0);
        var east = Math.Min(geodetic.XMax, 180.0);
        var south = Math.Max(geodetic.YMin, -MaxWebMercatorLatitude);
        var north = Math.Min(geodetic.YMax, MaxWebMercatorLatitude);

        if (west >= east || south >= north)
            return BoundingBox.NaN;

        return new BoundingBox(west, south, east, north);
    }

    private static MapGrid Build(BoundingBox webMercatorExtent, MapGridDefinition definition, MapGridOptions options, double? pixelSize)
    {
        var geodetic = ToClippedGeodetic(webMercatorExtent);

        // MGRS stops at 80°S and 84°N; the collar then frames what the grid covers.
        if (definition.Kind == MapGridKind.Mgrs)
            geodetic = MgrsGridScheme.ClipToCoverage(geodetic);

        if (geodetic.IsNaN())
            return MapGrid.Empty(definition);

        // Too far out for an MGRS grid to write anything: no names, and so no collar to write in.
        var isSilent = definition.Kind == MapGridKind.Mgrs && pixelSize.HasValue && pixelSize.Value > options.MgrsMaxLabelPixelSize;

        var frame = MapGridFrame.Create(geodetic, definition, options, isSilent ? null : pixelSize, isSilent);

        switch (definition.Kind)
        {
            case MapGridKind.Geodetic:
                return GeodeticGridScheme.Create(geodetic, definition, options, frame);

            case MapGridKind.Utm:
                return UtmGridScheme.Create(geodetic, definition, options, frame);

            case MapGridKind.Projected:
                return ProjectedGridScheme.Create(geodetic, definition, options, frame);

            case MapGridKind.Mgrs:
                return MgrsGridScheme.Create(geodetic, definition, options, frame);

            default:
                return MapGrid.Empty(definition);
        }
    }
}
