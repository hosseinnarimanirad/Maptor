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
/// Two layouts. Without a pixel size the values sit a fraction of the view in from each edge and
/// the lines run to the edge: that is all a caller with no screen can ask for. With one, each grid
/// gets a ring of fixed size on the screen — a band along every edge — its lines stop at the
/// innermost ring, and a short tick carries each numbered line into its own band.
/// </para>
/// <para>
/// The collar is laid out in Web Mercator, because that is where it is a rectangle of even width,
/// and handed to the schemes in geodetic degrees, because that is where they clip. A meridian and a
/// parallel are straight in both, so the conversion is exact.
/// </para>
/// </remarks>
internal sealed class MapGridFrame
{
    /// <summary>Tiers are pushed inward and would eventually meet in the middle; this stops them well short.</summary>
    private const double MaxInset = 0.4;

    /// <summary>The most of the view, on either axis, that the rings of every grid together may take.</summary>
    private const double MaxCollarShare = 0.3;

    private readonly Dictionary<MapGridSide, BoundingBox> _tickBoxes = new Dictionary<MapGridSide, BoundingBox>();

    private MapGridFrame(BoundingBox view)
    {
        View = view;
        LineBox = view;
    }

    /// <summary>The view, in geodetic degrees, already clipped to what the grid can cover.</summary>
    internal BoundingBox View { get; }

    /// <summary>The box lines are drawn in, in geodetic degrees: the view, or the inside of the innermost ring.</summary>
    internal BoundingBox LineBox { get; private set; }

    /// <summary>This grid's ring, or null in the layout without one.</summary>
    internal MapGridCollar? Collar { get; private set; }

    internal bool HasCollar => Collar is not null;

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
        BoundingBox geodeticView, MapGridDefinition definition, MapGridOptions options, double? pixelSize, bool isSilent = false)
    {
        var frame = new MapGridFrame(geodeticView) { IsSilent = isSilent };

        var usable = pixelSize.HasValue && pixelSize.Value > 0
            && !double.IsNaN(pixelSize.Value) && !double.IsInfinity(pixelSize.Value);

        if (usable)
        {
            frame.PixelSize = pixelSize;

            if (frame.TryLayOutCollar(definition, options, pixelSize!.Value))
                return frame;
        }

        frame.LayOutWithoutCollar(definition, options);

        return frame;
    }

    /// <summary>The strip a numbered line's tick is cut from on one side, or null without a collar.</summary>
    internal BoundingBox? GetTickBox(MapGridSide side)
        => _tickBoxes.TryGetValue(side, out var box) ? box : (BoundingBox?)null;

    /// <summary>
    /// The part of a line that is drawn: all of it without a collar, the part inside the innermost
    /// ring with one.
    /// </summary>
    internal List<List<Point>> ClipForDrawing(List<Point> geodeticPart)
    {
        if (!HasCollar)
            return new List<List<Point>> { geodeticPart };

        return MapGridGeometry.ClipToBox(geodeticPart, LineBox);
    }

    /// <summary>
    /// Whether a value on this side falls on the straight run of its band rather than in a corner,
    /// where the band of the neighbouring edge already is.
    /// </summary>
    internal bool IsOnTheRunOf(MapGridSide side, Point geodeticPosition)
    {
        if (!HasCollar)
            return true;

        return side == MapGridSide.Bottom || side == MapGridSide.Top
            ? geodeticPosition.X >= LineBox.XMin && geodeticPosition.X <= LineBox.XMax
            : geodeticPosition.Y >= LineBox.YMin && geodeticPosition.Y <= LineBox.YMax;
    }

    private void LayOutWithoutCollar(MapGridDefinition definition, MapGridOptions options)
    {
        var inset = Math.Min(options.GetInset(definition.LabelTier), MaxInset);

        BottomLatitude = View.YMin + View.Height * inset;
        TopLatitude = View.YMax - View.Height * inset;
        LeftLongitude = View.XMin + View.Width * inset;
        RightLongitude = View.XMax - View.Width * inset;
    }

    private bool TryLayOutCollar(MapGridDefinition definition, MapGridOptions options, double pixelSize)
    {
        var southWest = MapGridGeometry.ToWebMercator(View.XMin, View.YMin);
        var northEast = MapGridGeometry.ToWebMercator(View.XMax, View.YMax);

        var tier = Math.Max(0, definition.LabelTier);

        var count = Math.Max(tier + 1, definition.LabelTierCount);

        var width = options.SideBandWidth * pixelSize;
        var depth = options.BandDepth * pixelSize;
        var tick = Math.Min(options.TickLength, Math.Min(options.BandDepth, options.SideBandWidth) / 2) * pixelSize;

        if (!(width > 0) || !(depth > 0))
            return false;

        // A view too small to frame is laid out the old way rather than drowned in its own collar.
        if (count * width > (northEast.X - southWest.X) * MaxCollarShare
            || count * depth > (northEast.Y - southWest.Y) * MaxCollarShare)
        {
            return false;
        }

        BoundingBox Ring(int index) => new BoundingBox(
            southWest.X + index * width,
            southWest.Y + index * depth,
            northEast.X - index * width,
            northEast.Y - index * depth);

        var outer = Ring(tier);
        var inner = Ring(tier + 1);
        var innermost = Ring(count);

        LineBox = ToGeodetic(innermost);

        // A value is centred in what is left of its band once the tick has taken its share.
        BottomLatitude = ToLatitude(outer.YMin + (depth - tick) / 2);
        TopLatitude = ToLatitude(outer.YMax - (depth - tick) / 2);
        LeftLongitude = ToLongitude(outer.XMin + (width - tick) / 2);
        RightLongitude = ToLongitude(outer.XMax - (width - tick) / 2);

        _tickBoxes[MapGridSide.Bottom] = ToGeodetic(new BoundingBox(innermost.XMin, inner.YMin - tick, innermost.XMax, inner.YMin));
        _tickBoxes[MapGridSide.Top] = ToGeodetic(new BoundingBox(innermost.XMin, inner.YMax, innermost.XMax, inner.YMax + tick));
        _tickBoxes[MapGridSide.Left] = ToGeodetic(new BoundingBox(inner.XMin - tick, innermost.YMin, inner.XMin, innermost.YMax));
        _tickBoxes[MapGridSide.Right] = ToGeodetic(new BoundingBox(inner.XMax, innermost.YMin, inner.XMax + tick, innermost.YMax));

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
