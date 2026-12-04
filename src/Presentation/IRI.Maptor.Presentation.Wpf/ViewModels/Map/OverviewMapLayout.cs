using System;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Helpers;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Map;

/// <summary>
/// What an overview map of a given size shows for a main map extent: the tile level and extent of its own picture,
/// and where the main map's view falls on it, in the overview's pixels. It only works that out; it draws nothing.
/// </summary>
/// <param name="ZoomLevel">The tile level of the overview's picture.</param>
/// <param name="Extent">What the overview shows, in Web Mercator.</param>
/// <param name="ViewLeft">The left edge of the main map's view, in pixels from the overview's left.</param>
/// <param name="ViewTop">The top edge of the main map's view, in pixels from the overview's top.</param>
/// <param name="ViewWidth">The width of the main map's view, in pixels.</param>
/// <param name="ViewHeight">The height of the main map's view, in pixels.</param>
/// <param name="ShowsView">
/// False when the main map shows more than the overview can (zoomed out to the world): there is then no rectangle
/// to draw.
/// </param>
public sealed record OverviewMapLayout(
    int ZoomLevel, BoundingBox Extent, double ViewLeft, double ViewTop, double ViewWidth, double ViewHeight, bool ShowsView)
{
    /// <summary>The main map's view takes at most this share of the overview's width and of its height.</summary>
    public const double MaxViewShare = 0.4;

    /// <summary>The overview is never further out than this level, where the world is 512 pixels wide.</summary>
    public const int MinZoomLevel = 1;

    public const int MaxZoomLevel = 22;

    /// <summary>The length of a pixel at <paramref name="zoomLevel"/>, in Web Mercator units.</summary>
    public static double PixelSizeAt(int zoomLevel) => WebMercatorUtility.ToWebMercatorLength(zoomLevel, 1);

    /// <summary>
    /// The layout for a main map showing <paramref name="mainExtent"/> (Web Mercator) on an overview of
    /// <paramref name="width"/> by <paramref name="height"/> pixels, or null when there is nothing to lay out.
    /// </summary>
    /// <remarks>
    /// The level is the deepest whole tile level at which the main view still takes no more than
    /// <see cref="MaxViewShare"/> of the overview, so the rectangle is between a fifth and two fifths of it at every
    /// zoom of the main map. The overview is centred on the main map, but does not leave the world.
    /// </remarks>
    public static OverviewMapLayout? Create(BoundingBox mainExtent, double width, double height)
    {
        if (mainExtent.IsNaN() || !(mainExtent.Width > 0) || !(mainExtent.Height > 0) || !(width > 0) || !(height > 0))
            return null;

        // the coarsest pixel the rectangle needs to stay within its share
        var needed = Math.Max(mainExtent.Width / (MaxViewShare * width), mainExtent.Height / (MaxViewShare * height));

        // a pixel halves with each level: the first level whose pixel is at least that coarse
        var level = (int)Math.Floor(Math.Log(PixelSizeAt(0) / needed, 2));

        level = Math.Max(MinZoomLevel, Math.Min(MaxZoomLevel, level));

        var pixel = PixelSizeAt(level);

        var world = PixelSizeAt(0) * 256;

        var centre = mainExtent.Center;

        var extentWidth = width * pixel;
        var extentHeight = height * pixel;

        var x = KeepInWorld(centre.X, extentWidth, world);
        var y = KeepInWorld(centre.Y, extentHeight, world);

        var extent = new BoundingBox(x - extentWidth / 2, y - extentHeight / 2, x + extentWidth / 2, y + extentHeight / 2);

        var viewWidth = mainExtent.Width / pixel;
        var viewHeight = mainExtent.Height / pixel;

        return new OverviewMapLayout(
            level,
            extent,
            (mainExtent.XMin - extent.XMin) / pixel,
            (extent.YMax - mainExtent.YMax) / pixel,
            viewWidth,
            viewHeight,
            ShowsView: viewWidth < width && viewHeight < height);
    }

    /// <summary>The Web Mercator point under a pixel of the overview.</summary>
    public Point ToMap(double left, double top)
    {
        var pixel = PixelSizeAt(ZoomLevel);

        return new Point(Extent.XMin + left * pixel, Extent.YMax - top * pixel);
    }

    // the centre of a span of the given size that stays inside the world; a span wider than the world is centred on it
    private static double KeepInWorld(double centre, double size, double world)
    {
        if (size >= world)
            return 0;

        var limit = (world - size) / 2;

        return Math.Max(-limit, Math.Min(limit, centre));
    }
}
