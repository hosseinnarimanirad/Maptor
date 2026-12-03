using System;
using System.Collections.Generic;
using System.Linq;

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

        return Build(webMercatorExtent, definition, options ?? MapGridOptions.Default, pixelSize, new MapGridLabelRoom(), sharesTheView: false, MapGridSide.All);
    }

    /// <summary>
    /// Several grids over one view, laid out together so that they can all write in the same place.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The grids share the room along the edges: a value is left out where one is already written,
    /// whichever grid wrote it. Only values are ever left out; every line is drawn.
    /// </para>
    /// <para>
    /// Who gives way depends on the edge. Along the bottom and up the left the grids take their
    /// room in the order given, so the first keeps every value it would write alone. Along the top
    /// and up the right they take it in the opposite order, so there the last one does. Of any two
    /// grids, then, each has two edges on which it is never the one to give way. That matters for
    /// grids whose lines fall on each other, as a UTM grid and an MGRS grid at the same interval
    /// do: with one order for all four edges the later of the two would write nothing at all.
    /// </para>
    /// <para>
    /// Before any value, every grid writes the captions of its seams (<c>32 | 33</c> where a UTM
    /// grid restarts). A value can be read off its neighbours; the caption naming the two zones
    /// cannot, so no grid's value takes its place, whatever the order.
    /// </para>
    /// <para>
    /// With a pixel size there is one collar for all of them. Every grid stops its lines at it and
    /// puts its ticks and values in it; the first grid that has it carries it
    /// (<see cref="MapGrid.Collar"/>), so that it is drawn once.
    /// </para>
    /// </remarks>
    /// <param name="webMercatorExtent">The visible extent, in EPSG:3857.</param>
    /// <param name="definitions">The grids, in order of precedence.</param>
    /// <param name="options">The engine's knobs; <see cref="MapGridOptions.Default"/> when omitted.</param>
    /// <param name="pixelSize">Web Mercator units per screen pixel; see <see cref="Create"/>.</param>
    /// <returns>One grid per definition, in the same order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="definitions"/> or one of them is null.</exception>
    public static IReadOnlyList<MapGrid> CreateTogether(
        BoundingBox webMercatorExtent, IReadOnlyList<MapGridDefinition> definitions, MapGridOptions? options = null, double? pixelSize = null)
    {
        if (definitions is null)
            throw new ArgumentNullException(nameof(definitions));

        if (definitions.Any(definition => definition is null))
            throw new ArgumentNullException(nameof(definitions));

        var theOptions = options ?? MapGridOptions.Default;

        if (definitions.Count == 1)
            return new List<MapGrid> { Build(webMercatorExtent, definitions[0], theOptions, pixelSize, new MapGridLabelRoom(), false, MapGridSide.All) };

        // Two passes, each with a room of its own: the two pairs of edges never meet (the corners
        // are left empty), and each pair is filled in its own order.
        var nearRoom = new MapGridLabelRoom();
        var farRoom = new MapGridLabelRoom();

        List<MapGrid> Lay(IEnumerable<MapGridDefinition> inOrder, MapGridLabelRoom room, MapGridSide sides, MapGridFrame.Writing writes)
            => inOrder
                .Select(definition => HasSeamCaptions(definition) || writes != MapGridFrame.Writing.SeamCaptionsOnly
                    ? Build(webMercatorExtent, definition, theOptions, pixelSize, room, true, sides, HasSeamCaptions(definition) ? writes : MapGridFrame.Writing.Everything)
                    : MapGrid.Empty(definition))
                .ToList();

        const MapGridSide nearSides = MapGridSide.Bottom | MapGridSide.Left;
        const MapGridSide farSides = MapGridSide.Top | MapGridSide.Right;

        var backwards = definitions.Reverse().ToList();

        // The seams' captions first, on every edge, then the values.
        var nearSeams = Lay(definitions, nearRoom, nearSides, MapGridFrame.Writing.SeamCaptionsOnly);
        var farSeams = Lay(backwards, farRoom, farSides, MapGridFrame.Writing.SeamCaptionsOnly);

        farSeams.Reverse();

        var near = Lay(definitions, nearRoom, nearSides, MapGridFrame.Writing.ValuesOnly);
        var far = Lay(backwards, farRoom, farSides, MapGridFrame.Writing.ValuesOnly);

        far.Reverse();

        var grids = new List<MapGrid>(definitions.Count);

        var isCollarCarried = false;

        for (var i = 0; i < definitions.Count; i++)
        {
            // The lines are the same in both passes; the second adds only what it wrote.
            var lines = near[i].Lines;

            var labels = near[i].Labels;

            foreach (var pass in new[] { nearSeams[i], farSeams[i], far[i] })
            {
                lines.AddRange(pass.Lines.Where(line => line.Kind == MapGridLineKind.Tick));

                labels.AddRange(pass.Labels);
            }

            var collar = isCollarCarried ? null : near[i].Collar;

            isCollarCarried |= collar is not null;

            grids.Add(new MapGrid(definitions[i], near[i].MajorInterval, near[i].MinorInterval, lines, labels, collar, near[i].Captions));
        }

        return grids;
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

    /// <summary>Whether a grid of this kind writes captions on its seams. Only a UTM grid does.</summary>
    private static bool HasSeamCaptions(MapGridDefinition definition) => definition.Kind == MapGridKind.Utm;

    private static MapGrid Build(
        BoundingBox webMercatorExtent,
        MapGridDefinition definition,
        MapGridOptions options,
        double? pixelSize,
        MapGridLabelRoom room,
        bool sharesTheView,
        MapGridSide sides,
        MapGridFrame.Writing writes = MapGridFrame.Writing.Everything)
    {
        var view = ToClippedGeodetic(webMercatorExtent);

        // MGRS stops at 80°S and 84°N.
        var geodetic = definition.Kind == MapGridKind.Mgrs ? MgrsGridScheme.ClipToCoverage(view) : view;

        if (geodetic.IsNaN())
            return MapGrid.Empty(definition);

        // Too far out for an MGRS grid to write anything: no names.
        var isSilent = definition.Kind == MapGridKind.Mgrs && pixelSize.HasValue && pixelSize.Value > options.MgrsMaxLabelPixelSize;

        // A grid on its own is framed by what it covers, and a silent one has no collar to write
        // in. Grids that share a view share its collar: the same one for each of them, around the
        // whole view, and a silent grid still stops its lines at it.
        var frame = sharesTheView
            ? MapGridFrame.Create(view, definition, options, pixelSize, isSilent, room, sides, writes)
            : MapGridFrame.Create(geodetic, definition, options, isSilent ? null : pixelSize, isSilent, room, sides, writes);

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
