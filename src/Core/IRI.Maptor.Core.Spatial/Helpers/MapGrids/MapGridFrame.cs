using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Core.Spatial.Helpers.MapGrids;

/// <summary>
/// Where one grid sits in the view: the box its lines are drawn in, the line each edge's values are
/// written along, and — when the size of a pixel is known — the collar those values are written in.
/// </summary>
/// <remarks>
/// <para>
/// Two layouts, and with the second a choice (<see cref="MapGridOptions.ShowBand"/>): the strips
/// the values are written in can be a drawn band that the lines stop at, or left clear, with the
/// lines running to the edge and the values written on the map. Without a pixel size the values sit a fraction of the view in from each edge and
/// the lines run to the edge: that is all a caller with no screen can ask for. With one, the view
/// gets a collar of fixed size on the screen — a band along every edge — the lines stop at its
/// inside, and a short tick carries each numbered line into the band. Every grid over a view is
/// laid out in the same collar; what keeps their values apart is the <see cref="Room"/> they share.
/// </para>
/// <para>
/// The collar is laid out in Web Mercator, because that is where it is a rectangle of even width,
/// and handed to the schemes in geodetic degrees, because that is where they clip. A meridian and a
/// parallel are straight in both, so the conversion is exact.
/// </para>
/// </remarks>
internal sealed class MapGridFrame
{
    /// <summary>What a build writes against the edges.</summary>
    internal enum Writing
    {
        /// <summary>Every value: a grid built on its own.</summary>
        Everything,

        /// <summary>Only the captions of the seams, where a grid restarts.</summary>
        SeamCaptionsOnly,

        /// <summary>The values of the lines; the seams' captions are already written.</summary>
        ValuesOnly,
    }

    /// <summary>Tiers are pushed inward and would eventually meet in the middle; this stops them well short.</summary>
    private const double MaxInset = 0.4;

    /// <summary>The most of the view, on either axis, that the collar may take.</summary>
    private const double MaxCollarShare = 0.3;

    private readonly Dictionary<MapGridSide, BoundingBox> _tickBoxes = new Dictionary<MapGridSide, BoundingBox>();

    /// <summary>
    /// With a pixel size: the view less the strips the values are written in, in geodetic degrees.
    /// The strips are laid out whether or not a band is drawn in them.
    /// </summary>
    private BoundingBox? _insideTheStrips;

    private MapGridFrame(BoundingBox view, MapGridLabelRoom room)
    {
        View = view;
        LineBox = view;
        Room = room;
    }

    /// <summary>The room values are written in; shared by the grids that are built together.</summary>
    internal MapGridLabelRoom Room { get; }

    /// <summary>
    /// The edges values are written on in this pass, whatever the definition asks for. All four,
    /// except for grids built together, which are laid out one pair of edges at a time.
    /// </summary>
    internal MapGridSide Sides { get; private set; } = MapGridSide.All;

    /// <summary>
    /// What is written in this pass. Grids built together write the captions of their seams first,
    /// all of them, and their values after: a value can be read off its neighbours, the caption
    /// naming two zones cannot.
    /// </summary>
    internal Writing Writes { get; private set; } = Writing.Everything;

    internal bool IsWritten(MapGridLineKind kind)
        => Writes == Writing.Everything || (Writes == Writing.SeamCaptionsOnly) == (kind == MapGridLineKind.ZoneSeam);

    /// <summary>The view, in geodetic degrees, already clipped to what the grid can cover.</summary>
    internal BoundingBox View { get; }

    /// <summary>The box lines are drawn in, in geodetic degrees: the view, or the inside of the collar.</summary>
    internal BoundingBox LineBox { get; private set; }

    /// <summary>The collar, or null in the layout without one.</summary>
    internal MapGridCollar? Collar { get; private set; }

    internal bool HasCollar => Collar is not null;

    /// <summary>True when the values are laid out in pixels, in strips of fixed size along the edges, band or no band.</summary>
    internal bool IsLaidOutInPixels => _insideTheStrips.HasValue;

    /// <summary>Web Mercator units per pixel, when the caller gave one that can be used.</summary>
    internal double? PixelSize { get; private set; }

    /// <summary>The latitude the bottom edge's values are written along.</summary>
    internal double BottomLatitude { get; private set; }

    internal double TopLatitude { get; private set; }

    /// <summary>The longitude the left edge's values are written along.</summary>
    internal double LeftLongitude { get; private set; }

    internal double RightLongitude { get; private set; }

    /// <summary>True when the grid draws its lines and writes nothing at all — no values, no names.</summary>
    internal bool IsSilent { get; private set; }

    internal static MapGridFrame Create(
        BoundingBox geodeticView,
        MapGridDefinition definition,
        MapGridOptions options,
        double? pixelSize,
        bool isSilent = false,
        MapGridLabelRoom? room = null,
        MapGridSide sides = MapGridSide.All,
        Writing writes = Writing.Everything)
    {
        var frame = new MapGridFrame(geodeticView, room ?? new MapGridLabelRoom()) { IsSilent = isSilent, Sides = sides, Writes = writes };

        var usable = pixelSize.HasValue && pixelSize.Value > 0
            && !double.IsNaN(pixelSize.Value) && !double.IsInfinity(pixelSize.Value);

        if (usable)
        {
            frame.PixelSize = pixelSize;

            if (frame.TryLayOutCollar(options, pixelSize!.Value))
                return frame;
        }

        frame.LayOutWithoutCollar(definition, options);

        return frame;
    }

    /// <summary>The strip a numbered line's tick is cut from on one side, or null without a collar.</summary>
    internal BoundingBox? GetTickBox(MapGridSide side)
        => _tickBoxes.TryGetValue(side, out var box) ? box : (BoundingBox?)null;

    /// <summary>
    /// The part of a line that is drawn: all of it without a collar, the part inside the collar
    /// with one.
    /// </summary>
    internal List<List<Point>> ClipForDrawing(List<Point> geodeticPart)
    {
        if (!HasCollar)
            return new List<List<Point>> { geodeticPart };

        return MapGridGeometry.ClipToBox(geodeticPart, LineBox);
    }

    /// <summary>
    /// Whether a value on this side falls on the straight run of its strip rather than in a corner,
    /// where the strip of the neighbouring edge already is.
    /// </summary>
    internal bool IsOnTheRunOf(MapGridSide side, Point geodeticPosition)
    {
        if (_insideTheStrips is not { } inside)
            return true;

        return side == MapGridSide.Bottom || side == MapGridSide.Top
            ? geodeticPosition.X >= inside.XMin && geodeticPosition.X <= inside.XMax
            : geodeticPosition.Y >= inside.YMin && geodeticPosition.Y <= inside.YMax;
    }

    private void LayOutWithoutCollar(MapGridDefinition definition, MapGridOptions options)
    {
        var inset = Math.Min(options.GetInset(definition.LabelTier), MaxInset);

        BottomLatitude = View.YMin + View.Height * inset;
        TopLatitude = View.YMax - View.Height * inset;
        LeftLongitude = View.XMin + View.Width * inset;
        RightLongitude = View.XMax - View.Width * inset;
    }

    private bool TryLayOutCollar(MapGridOptions options, double pixelSize)
    {
        var southWest = MapGridGeometry.ToWebMercator(View.XMin, View.YMin);
        var northEast = MapGridGeometry.ToWebMercator(View.XMax, View.YMax);

        var width = options.SideStripWidth * pixelSize;
        var depth = options.BandDepth * pixelSize;
        // No band, no tick: the line itself runs under its value.
        var tick = options.ShowBand ? Math.Min(options.TickLength, Math.Min(options.BandDepth, options.SideStripWidth) / 2) * pixelSize : 0;

        if (!(width > 0) || !(depth > 0))
            return false;

        // A view too small to frame is laid out the old way rather than drowned in its own collar.
        if (width > (northEast.X - southWest.X) * MaxCollarShare
            || depth > (northEast.Y - southWest.Y) * MaxCollarShare)
        {
            return false;
        }

        // One collar whatever the grid's tier: every grid over the view writes in the same band.
        var outer = new BoundingBox(southWest.X, southWest.Y, northEast.X, northEast.Y);
        var inner = new BoundingBox(southWest.X + width, southWest.Y + depth, northEast.X - width, northEast.Y - depth);

        _insideTheStrips = ToGeodetic(inner);

        // A value is centred in what is left of its band once the tick has taken its share.
        BottomLatitude = ToLatitude(outer.YMin + (depth - tick) / 2);
        TopLatitude = ToLatitude(outer.YMax - (depth - tick) / 2);
        LeftLongitude = ToLongitude(outer.XMin + (width - tick) / 2);
        RightLongitude = ToLongitude(outer.XMax - (width - tick) / 2);

        // Without a band that is all: the lines run to the edge of the view and nothing is drawn
        // in the strips but the values.
        if (!options.ShowBand)
            return true;

        LineBox = _insideTheStrips.Value;

        _tickBoxes[MapGridSide.Bottom] = ToGeodetic(new BoundingBox(inner.XMin, inner.YMin - tick, inner.XMax, inner.YMin));
        _tickBoxes[MapGridSide.Top] = ToGeodetic(new BoundingBox(inner.XMin, inner.YMax, inner.XMax, inner.YMax + tick));
        _tickBoxes[MapGridSide.Left] = ToGeodetic(new BoundingBox(inner.XMin - tick, inner.YMin, inner.XMin, inner.YMax));
        _tickBoxes[MapGridSide.Right] = ToGeodetic(new BoundingBox(inner.XMax, inner.YMin, inner.XMax + tick, inner.YMax));

        // Four strips that meet without overlapping: the band is translucent, and a doubled corner
        // would show as a darker square.
        var bands = new List<BoundingBox>
        {
            new BoundingBox(outer.XMin, outer.YMin, outer.XMax, inner.YMin),
            new BoundingBox(outer.XMin, inner.YMax, outer.XMax, outer.YMax),
            new BoundingBox(outer.XMin, inner.YMin, inner.XMin, inner.YMax),
            new BoundingBox(inner.XMax, inner.YMin, outer.XMax, inner.YMax),
        };

        Collar = new MapGridCollar(bands, inner);

        return true;
    }

    private static double ToLatitude(double webMercatorY)
        => MapProjects.WebMercatorToGeodeticWgs84(new Point(0, webMercatorY)).Y;

    private static double ToLongitude(double webMercatorX)
        => MapProjects.WebMercatorToGeodeticWgs84(new Point(webMercatorX, 0)).X;

    private static BoundingBox ToGeodetic(BoundingBox webMercator)
        => new BoundingBox(
            ToLongitude(webMercator.XMin),
            ToLatitude(webMercator.YMin),
            ToLongitude(webMercator.XMax),
            ToLatitude(webMercator.YMax));
}
