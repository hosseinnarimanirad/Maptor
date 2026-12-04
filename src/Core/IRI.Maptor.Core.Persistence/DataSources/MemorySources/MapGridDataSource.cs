using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.Helpers.MapGrids;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Core.Persistence.DataSources;

/// <summary>
/// A whole map grid as one layer's worth of features: a polyline per line, a point per value
/// written against the edges, and — for a map at a known scale — the collar those values sit in.
/// </summary>
/// <remarks>
/// <para>
/// Built the way <see cref="MgrsGridDataSource"/> is — generated per request from the extent it is
/// asked for, never cached here, no search — with one difference that is the whole point of the
/// feature: the lines are <strong>LineString</strong> features, not polygons. An MGRS square is a
/// named region and is properly a polygon; a grid line is a line.
/// </para>
/// <para>
/// <strong>Lines and values share one source, and therefore one layer.</strong> They are told apart
/// by <see cref="KindFieldName"/>, which every symbolizer filters on, so a grid is a single entry in
/// the legend. Splitting them was tried and reverted: a grid drawn as a group of layers cannot be
/// taken off the map again, because <c>LayerManager.Remove</c> matches its rule only against
/// non-group layers and so never removes the group itself.
/// </para>
/// <para>
/// The definition is held by reference, so a caller that edits its interval, label sides or tier in
/// place gets the change on the next render with nothing to rewire.
/// </para>
/// </remarks>
public class MapGridDataSource : VectorDataSource
{
    /// <summary>
    /// A line's <see cref="MapGridLineKind"/> (Major, Minor, ZoneSeam, Block, Tick), or one of
    /// <see cref="LabelKind"/>, <see cref="CaptionKind"/>, <see cref="BandKind"/> and
    /// <see cref="FrameKind"/> — what every symbolizer filters on, so the line weights, the values
    /// and the collar can share one layer.
    /// </summary>
    public const string KindFieldName = "Kind";

    /// <summary>The value of <see cref="KindFieldName"/> on the point features that carry the text.</summary>
    public const string LabelKind = "Label";

    /// <summary>A name written inside the grid — an MGRS grid zone or 100 km square. A point feature.</summary>
    public const string CaptionKind = "Caption";

    /// <summary>One strip of the collar the values are written in. The only polygon features a grid has.</summary>
    public const string BandKind = "Band";

    /// <summary>The line closing the collar on the inside.</summary>
    public const string FrameKind = "Frame";

    /// <summary>The text itself; the label attribute of a label feature.</summary>
    public const string LabelFieldName = "Label";

    /// <summary>
    /// Marks, inside a label's text, each place where the writing changes size: a text starts full
    /// size, turns small at the first marker, full size again at the second, and so on (the small
    /// digits around a metric value's large pair; see <see cref="MapGridLabel.PrincipalLength"/>).
    /// A zero-width space: a renderer that knows nothing of it draws the value in one size and no
    /// worse.
    /// </summary>
    public const char SmallTextMarker = '\u200B';

    /// <summary>A label's text with a marker wherever its writing changes size.</summary>
    private static string MarkSizes(MapGridLabel label)
    {
        var text = new System.Text.StringBuilder(label.Text.Length + 4);

        // a text starts full size
        var isSmall = false;

        for (var i = 0; i < label.Text.Length; i++)
        {
            if (label.IsSmallAt(i) != isSmall)
            {
                text.Append(SmallTextMarker);

                isSmall = !isSmall;
            }

            text.Append(label.Text[i]);
        }

        return text.ToString();
    }

    /// <summary>Bottom, Top, Left or Right for a label; empty for a line.</summary>
    public const string SideFieldName = "Side";

    /// <summary>X for a line of constant easting or longitude, Y for constant northing or latitude.</summary>
    public const string AxisFieldName = "Axis";

    /// <summary>The line's own value, in the grid's units: degrees for a graticule, metres otherwise.</summary>
    public const string ValueFieldName = "Value";

    /// <summary>The UTM zone, or 0 for a grid that has no zones.</summary>
    public const string ZoneFieldName = "Zone";

    private static readonly List<Field> _fields = new List<Field>
    {
        new() { IsNullable = false, Name = KindFieldName, Length = 0, TypeFullName = typeof(string).FullName },
        new() { IsNullable = false, Name = AxisFieldName, Length = 0, TypeFullName = typeof(string).FullName },
        new() { IsNullable = false, Name = ValueFieldName, Length = 0, TypeFullName = typeof(double).FullName },
        new() { IsNullable = false, Name = ZoneFieldName, Length = 0, TypeFullName = typeof(int).FullName },
        new() { IsNullable = false, Name = LabelFieldName, Length = 0, TypeFullName = typeof(string).FullName },
        new() { IsNullable = false, Name = SideFieldName, Length = 0, TypeFullName = typeof(string).FullName },
    };

    /// <summary>What kind of grid this is, and how it is labelled. Held by reference, and live.</summary>
    public MapGridDefinition Definition { get; }

    public MapGridOptions Options { get; set; } = MapGridOptions.Default;

    /// <summary>
    /// The grids this one shares its map with. When set, the grid is laid out together with them,
    /// so they all write in one collar without printing on each other, and the composer's options
    /// are the ones used. Null for a grid on its own.
    /// </summary>
    public MapGridComposer? Composer { get; set; }

    public override string SourceAddress => $"Map Grid Data Source ({Definition.Key})";

    public override BoundingBox WebMercatorExtent
    {
        get => new BoundingBox(-180.0, -MapGridHelper.MaxWebMercatorLatitude, 180.0, MapGridHelper.MaxWebMercatorLatitude)
            .Transform(MapProjects.GeodeticWgs84ToWebMercator);
        protected set => _ = value;
    }

    public override int Srid => SridHelper.WebMercator;

    public override GeometryType? GeometryType
    {
        get => Common.Enums.GeometryType.LineString;
        protected set => _ = value;
    }

    public MapGridDataSource(MapGridDefinition definition) : base(_fields)
    {
        Definition = definition ?? throw new ArgumentNullException(nameof(definition));
    }

    public static MapGridDataSource Create(MapGridDefinition definition, MapGridOptions? options = null, MapGridComposer? composer = null)
        => new MapGridDataSource(definition) { Options = options ?? MapGridOptions.Default, Composer = composer };

    public override string ToString() => $"{nameof(MapGridDataSource)} {Definition}";

    /// <summary>The grid with no screen to lay it out for: values a fraction of the view in from each edge, no collar.</summary>
    public override Task<FeatureSet<Point>> GetAsFeatureSetAsync(BoundingBox boundingBox)
        => Task.FromResult(Build(boundingBox, pixelSize: null));

    public override Task<FeatureSet<Point>> GetAsFeatureSetAsync(Geometry<Point>? geometry)
        => Task.FromResult(Build(geometry?.GetBoundingBox() ?? WebMercatorExtent, pixelSize: null));

    /// <summary>
    /// The grid for a map at a known scale, which is what the map layer asks for: the values go in a
    /// collar of fixed size on the screen.
    /// </summary>
    public override Task<FeatureSet<Point>> GetAsFeatureSetAsync(double mapScale, BoundingBox boundingBox)
        => Task.FromResult(Build(boundingBox, PixelSizeAt(mapScale)));

    /// <summary>
    /// The lines of the grid as a map at <paramref name="mapScale"/> showing <paramref name="boundingBox"/> draws
    /// them, and nothing else of it: no collar, no ticks, no values. Which lines a grid has depends on the scale,
    /// so a caller that wants the lines on the screen (snapping) asks here, not for the features of an extent.
    /// </summary>
    public IReadOnlyList<Geometry<Point>> GetDrawnLines(double mapScale, BoundingBox boundingBox)
    {
        var lines = new List<Geometry<Point>>();

        foreach (var line in CreateGrid(boundingBox, PixelSizeAt(mapScale)).Lines)
        {
            if (line.Kind != MapGridLineKind.Tick)
                lines.Add(Geometry<Point>.Create(line.WebMercatorPoints, Common.Enums.GeometryType.LineString, SridHelper.WebMercator));
        }

        return lines;
    }

    /// <summary>A grid has nothing to search: its lines are generated, not stored.</summary>
    public override Task<FeatureSet<Point>> SearchAsync(string searchText) => throw new NotImplementedException();

    private static double? PixelSizeAt(double mapScale)
    {
        var usable = mapScale > 0 && !double.IsNaN(mapScale) && !double.IsInfinity(mapScale);

        return usable ? WebMercatorUtility.CalculateGroundResolution(mapScale) : (double?)null;
    }

    private MapGrid CreateGrid(BoundingBox webMercatorExtent, double? pixelSize)
        => Composer is not null
            ? Composer.Create(webMercatorExtent, Definition, pixelSize)
            : MapGridHelper.Create(webMercatorExtent, Definition, Options, pixelSize);

    private FeatureSet<Point> Build(BoundingBox webMercatorExtent, double? pixelSize)
    {
        var grid = CreateGrid(webMercatorExtent, pixelSize);

        var features = new List<Feature<Point>>(grid.Lines.Count + grid.Labels.Count + grid.Captions.Count + 5);

        // Of the grids that share a map only one carries the collar, so it is drawn once.
        if (grid.Collar is not null)
        {
            foreach (var band in grid.Collar.Bands)
            {
                features.Add(CreatePlain(features.Count, BandKind, GetCorners(band), Common.Enums.GeometryType.Polygon));
            }

            // A line string, so the first corner is repeated to close it.
            var frame = GetCorners(grid.Collar.Inner);

            frame.Add(new Point(frame[0].X, frame[0].Y));

            features.Add(CreatePlain(features.Count, FrameKind, frame, Common.Enums.GeometryType.LineString));
        }

        foreach (var line in grid.Lines)
        {
            features.Add(new Feature<Point>
            {
                Id = features.Count,

                // No LabelAttribute: nothing is written along a line. The values are the point
                // features below, so they can be placed against the edges of the view.
                TheGeometry = Geometry<Point>.Create(
                    line.WebMercatorPoints, Common.Enums.GeometryType.LineString, SridHelper.WebMercator),

                Attributes = new Dictionary<string, object>
                {
                    { KindFieldName, line.Kind.ToString() },
                    { AxisFieldName, line.Axis.ToString() },
                    { ValueFieldName, line.Value },
                    { ZoneFieldName, line.Zone ?? 0 },
                    { LabelFieldName, string.Empty },
                    { SideFieldName, string.Empty },
                },
            });
        }

        foreach (var label in grid.Labels)
        {
            features.Add(new Feature<Point>
            {
                Id = features.Count,
                LabelAttribute = LabelFieldName,
                TheGeometry = Geometry<Point>.Create(
                    new List<Point> { label.Position }, Common.Enums.GeometryType.Point, SridHelper.WebMercator),
                Attributes = new Dictionary<string, object>
                {
                    { KindFieldName, LabelKind },
                    { AxisFieldName, label.Axis.ToString() },
                    { ValueFieldName, label.Value },
                    { ZoneFieldName, label.Zone ?? 0 },
                    { LabelFieldName, MarkSizes(label) },
                    { SideFieldName, label.Side.ToString() },
                },
            });
        }

        foreach (var caption in grid.Captions)
        {
            features.Add(new Feature<Point>
            {
                Id = features.Count,
                LabelAttribute = LabelFieldName,
                TheGeometry = Geometry<Point>.Create(
                    new List<Point> { caption.Position }, Common.Enums.GeometryType.Point, SridHelper.WebMercator),
                Attributes = new Dictionary<string, object>
                {
                    { KindFieldName, CaptionKind },
                    { AxisFieldName, string.Empty },
                    { ValueFieldName, 0.0 },
                    { ZoneFieldName, 0 },
                    { LabelFieldName, caption.Text },
                    { SideFieldName, string.Empty },
                },
            });
        }

        return FeatureSet<Point>.Create(string.Empty, features);
    }

    /// <summary>A feature of the collar: a shape with a kind and nothing else to say.</summary>
    private static Feature<Point> CreatePlain(int id, string kind, List<Point> points, GeometryType type)
    {
        return new Feature<Point>
        {
            Id = id,
            TheGeometry = Geometry<Point>.Create(points, type, SridHelper.WebMercator),
            Attributes = new Dictionary<string, object>
            {
                { KindFieldName, kind },
                { AxisFieldName, string.Empty },
                { ValueFieldName, 0.0 },
                { ZoneFieldName, 0 },
                { LabelFieldName, string.Empty },
                { SideFieldName, string.Empty },
            },
        };
    }

    /// <summary>The corners of a box as a ring; a ring never repeats its first point.</summary>
    private static List<Point> GetCorners(BoundingBox box) => new List<Point>
    {
        new Point(box.XMin, box.YMin),
        new Point(box.XMin, box.YMax),
        new Point(box.XMax, box.YMax),
        new Point(box.XMax, box.YMin),
    };
}
