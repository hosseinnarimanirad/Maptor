using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Core.Spatial.Helpers.MapGrids;

/// <summary>Which of a grid's two families a line belongs to.</summary>
public enum MapGridAxis
{
    /// <summary>Constant easting or longitude — a roughly vertical line, numbered along the bottom and top.</summary>
    X,

    /// <summary>Constant northing or latitude — a roughly horizontal line, numbered up the left and right.</summary>
    Y,
}

/// <summary>How heavily a line is drawn.</summary>
public enum MapGridLineKind
{
    /// <summary>A line at the chosen interval; these are the ones that carry values.</summary>
    Major,

    /// <summary>A subdivision of the major interval, drawn lighter and left unnumbered.</summary>
    Minor,

    /// <summary>
    /// A boundary where the grid restarts: a UTM zone meridian, or the edge of an MGRS grid zone
    /// cell. Not a grid line at all.
    /// </summary>
    ZoneSeam,

    /// <summary>The edge of a named block — an MGRS 100 km square. Carries a value like a major line, drawn heavier.</summary>
    Block,

    /// <summary>
    /// A short mark: across a line of the graticule where a subdivision meets it (its
    /// <c>Axis</c> and <c>Value</c> are the subdivision's), or the piece of a numbered line that
    /// crosses the collar. Only produced for a grid laid out on a screen.
    /// </summary>
    Tick,
}

/// <summary>
/// One grid line, as a polyline in Web Mercator.
/// </summary>
/// <remarks>
/// A line is <em>always</em> a polyline and never a ring: that is the whole difference from the
/// MGRS overlay, which emits cells as polygons. A line of constant easting bows in Web Mercator,
/// so it carries many vertices; a meridian or parallel is straight there and carries two.
/// </remarks>
public sealed class MapGridLine
{
    public MapGridLine(MapGridAxis axis, MapGridLineKind kind, double value, List<Point> webMercatorPoints, int? zone = null)
    {
        Axis = axis;
        Kind = kind;
        Value = value;
        WebMercatorPoints = webMercatorPoints;
        Zone = zone;
    }

    public MapGridAxis Axis { get; }

    public MapGridLineKind Kind { get; }

    /// <summary>The line's own value, in the grid's units: degrees for a graticule, metres otherwise.</summary>
    public double Value { get; }

    /// <summary>The UTM zone this line belongs to; null for every other kind of grid.</summary>
    public int? Zone { get; }

    public List<Point> WebMercatorPoints { get; }
}

/// <summary>
/// One number written on the map: the value of a line, placed where that line meets an edge of the
/// view.
/// </summary>
/// <remarks>
/// A sheet prints a grid value <em>once per line</em> against the margin, not once per cell, and
/// abbreviates it to the digits that change — which is why <see cref="IsFull"/> exists. The first
/// line met on each side is spelled out so the short forms after it have something to be read
/// against.
/// </remarks>
public sealed class MapGridLabel
{
    public MapGridLabel(string text, Point position, MapGridAxis axis, MapGridSide side, MapGridLineKind kind, bool isFull, double value, int? zone = null, int? principalLength = null, int principalStart = 0, int trailingPrincipalLength = 0)
    {
        Text = text;
        Position = position;
        Axis = axis;
        Side = side;
        Kind = kind;
        IsFull = isFull;
        Value = value;
        Zone = zone;
        PrincipalStart = Math.Min(Math.Max(principalStart, 0), text.Length);
        PrincipalLength = Math.Min(Math.Max(principalLength ?? text.Length, 0), text.Length - PrincipalStart);
        TrailingPrincipalLength = Math.Min(Math.Max(trailingPrincipalLength, 0), text.Length - PrincipalStart - PrincipalLength);
    }

    public string Text { get; }

    /// <summary>
    /// How many characters of <see cref="Text"/>, from <see cref="PrincipalStart"/>, are written
    /// full size. What comes before and after is written smaller, as a chart's border does: of
    /// northing 4 150 000 on a 10 km grid, <c>15</c> is what tells the line from its neighbours,
    /// the <c>4</c> before it and the zeros after it only place it. Equal to the length of the text
    /// when it is all one size.
    /// </summary>
    public int PrincipalLength { get; }

    /// <summary>Where the full-size part of <see cref="Text"/> begins; 0 unless leading digits are written small.</summary>
    public int PrincipalStart { get; }

    /// <summary>
    /// How many characters at the end of <see cref="Text"/> are full size again: the <c>E</c> or
    /// <c>N</c> a spelled-out metric value ends in, after its small zeros and <c>m</c>. 0 otherwise.
    /// </summary>
    public int TrailingPrincipalLength { get; }

    /// <summary>Whether the character at <paramref name="index"/> of <see cref="Text"/> is written small.</summary>
    public bool IsSmallAt(int index)
        => (index < PrincipalStart || index >= PrincipalStart + PrincipalLength) && index < Text.Length - TrailingPrincipalLength;

    /// <summary>Where to draw it, in Web Mercator.</summary>
    public Point Position { get; }

    public MapGridAxis Axis { get; }

    /// <summary>Exactly one of <see cref="MapGridSide"/>'s four edges.</summary>
    public MapGridSide Side { get; }

    public MapGridLineKind Kind { get; }

    /// <summary>True when the value is spelled out in full rather than abbreviated to its changing digits.</summary>
    public bool IsFull { get; }

    public double Value { get; }

    public int? Zone { get; }
}

/// <summary>
/// A name written inside the grid rather than against its edge: an MGRS grid zone (<c>39S</c>) or
/// 100 km square (<c>39S WV</c>), placed in the middle of the part of it that is in view.
/// </summary>
public sealed class MapGridCaption
{
    public MapGridCaption(string text, Point position)
    {
        Text = text;
        Position = position;
    }

    public string Text { get; }

    /// <summary>Where to draw it, in Web Mercator.</summary>
    public Point Position { get; }
}

/// <summary>
/// The frame a grid's values are written in: a band along each edge of the view, and the line that
/// closes it on the inside. In Web Mercator.
/// </summary>
/// <remarks>
/// Only produced when the caller says how large a pixel is, because a collar is a thing of fixed
/// size on the screen. Several grids on one map nest: each has its own ring, one inside the other.
/// </remarks>
public sealed class MapGridCollar
{
    public MapGridCollar(List<BoundingBox> bands, BoundingBox inner)
    {
        Bands = bands;
        Inner = inner;
    }

    /// <summary>The four strips of this grid's ring — bottom, top, left, right — which never overlap.</summary>
    public List<BoundingBox> Bands { get; }

    /// <summary>The inside edge of the ring: the neat line.</summary>
    public BoundingBox Inner { get; }
}

/// <summary>The lines and numbers of one grid over one view.</summary>
public sealed class MapGrid
{
    public MapGrid(
        MapGridDefinition definition,
        double majorInterval,
        double? minorInterval,
        List<MapGridLine> lines,
        List<MapGridLabel> labels,
        MapGridCollar? collar = null,
        List<MapGridCaption>? captions = null)
    {
        Definition = definition;
        MajorInterval = majorInterval;
        MinorInterval = minorInterval;
        Lines = lines;
        Labels = labels;
        Collar = collar;
        Captions = captions ?? new List<MapGridCaption>();
    }

    public MapGridDefinition Definition { get; }

    /// <summary>The interval actually used — the one asked for, or the one the extent chose.</summary>
    public double MajorInterval { get; }

    /// <summary>The subdivision interval, or null when the grid is at the finest step of its ladder.</summary>
    public double? MinorInterval { get; }

    /// <summary>
    /// Every line, in one list. Callers that style major and minor apart filter on
    /// <see cref="MapGridLine.Kind"/> rather than reading separate collections, because the layer
    /// draws them from a single feature set.
    /// </summary>
    public List<MapGridLine> Lines { get; }

    public List<MapGridLabel> Labels { get; }

    /// <summary>The band the values are written in, or null when the grid was laid out without one.</summary>
    public MapGridCollar? Collar { get; }

    /// <summary>Names written inside the grid; only an MGRS grid has any.</summary>
    public List<MapGridCaption> Captions { get; }

    public IEnumerable<MapGridLine> MajorLines => Lines.Where(l => l.Kind == MapGridLineKind.Major);

    public IEnumerable<MapGridLine> MinorLines => Lines.Where(l => l.Kind == MapGridLineKind.Minor);

    public IEnumerable<MapGridLine> ZoneSeams => Lines.Where(l => l.Kind == MapGridLineKind.ZoneSeam);

    public static MapGrid Empty(MapGridDefinition definition, double majorInterval = 0)
        => new MapGrid(definition, majorInterval, null, new List<MapGridLine>(), new List<MapGridLabel>());

    public override string ToString()
        => $"{Definition.Key}: {Lines.Count} lines, {Labels.Count} labels @ {MajorInterval}";
}
