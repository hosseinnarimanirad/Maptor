using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Threading.Tasks;
using System.Collections.Generic;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Wpf.Controls.MapOptions;
using IRI.Maptor.Presentation.Wpf.Controls.MapMarkers;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;

using WpfPoint = System.Windows.Point;
using Point = IRI.Maptor.Core.Common.Primitives.Point;
using LineSegment = System.Windows.Media.LineSegment;
using Geometry = IRI.Maptor.Core.Spatial.Primitives.Geometry<IRI.Maptor.Core.Common.Primitives.Point>;
using IRI.Maptor.Presentation.Wpf.Views;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Core.Data;

namespace IRI.Maptor.Presentation.Wpf.Layers;

public partial class EditableFeatureLayer : SymbolizableLayer, IDisposable
{
    Transform _toScreen;

    Func<double, double> _screenToMap;


    private Geometry? _webMercatorGeometry;

    private Path? _feature;

    // While a sketch is drawn: the segment from the last placed vertex to the pointer, dashed, and for a polygon the
    // closing segment from the pointer back to the part's first vertex, dashed and fainter. The placed segments are
    // in _feature, solid, so it is clear which edges are fixed (V4 of the drawing and editing plan).
    private Path? _rubberBand;

    private Path? _closingBand;

    // the fill of a polygon sketch: the placed parts and, for the part being drawn, its points and the pointer
    private Path? _sketchFill;

    private Point? _rubberPointer;

    /// <summary>An edge shorter than this on screen shows no length label: the label would cover the edge (V5).</summary>
    public const double MinEdgePixelsForLabel = 60;

    private MouseButtonEventHandler? _featureRightButtonUpHandler;

    private PathGeometry? _pathGeometry;

    private RecursiveCollection<Locateable>? _vertices;

    /// <summary>
    /// One part of the geometry (a line or a ring) and what stands for it on the map. The vertices, the edge labels and
    /// the figure of the screen path are all in the order of the part's points, so what belongs to a vertex is found
    /// by its index, never by searching for its coordinates (two vertices can be at one place).
    /// </summary>
    private sealed class EditedPart
    {
        public Geometry Geometry = null!;

        /// <summary>The index of the part's figure in the screen path.</summary>
        public int Figure;

        /// <summary>The vertices of the part, in the order of its points (the same list as in <c>_vertices</c>).</summary>
        public List<Locateable> Vertices = new();

        /// <summary>The label of the edge that starts at each point, while edge labels are shown; else empty.</summary>
        public List<Locateable> EdgeLabels = new();
    }

    // rebuilt with the locateables (ReconstructLocateables); a vertex added to a sketch is appended
    private readonly List<EditedPart> _parts = new();

    private readonly Dictionary<Locateable, (EditedPart Part, int Index)> _addresses = new();

    // true while EditedPart.EdgeLabels and the total label are what UpdateEdgeLabels built: only then can a vertex
    // move update the labels it touches in place
    private bool _edgeLabelsInSync;

    // the label of the whole length or area, and the point of the geometry it was placed from
    private Locateable? _totalLabel;

    private Point? _totalLabelAnchor;


    private SpecialPointLayer _primaryVerticesLayer;

    // Edge Length
    private SpecialPointLayer _edgeLabelLayer;

    // Vertex Coordinates 
    private SpecialPointLayer _primaryVerticesLabelLayer;


    //public EditableFeatureLayerOptions Options { get; }
    private EditableFeatureLayerOptions _options;
    public EditableFeatureLayerOptions Options
    {
        get { return _options; }
        set
        {
            if (_options != null)
            {
                _options.RequestHandleMeasureVisibilityChanged = null;
            }

            _options = value;
            RaisePropertyChanged();
        }
    }


    public override BoundingBox Extent
    {
        get => _webMercatorGeometry.GetBoundingBox();

        protected set => throw new NotImplementedException();
    }

    public override LayerType Type => LayerType.EditableItem;

    private double _height;
    public double Height
    {
        get { return _height; }
        set
        {
            _height = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(GroundLength));
            RaisePropertyChanged(nameof(EuclideanLengthInUtm_Refined));
            RaisePropertyChanged(nameof(GroundArea));
        }
    }

    public bool IsMultiPartGeometry => _webMercatorGeometry?.IsMultiPartGeometry == true;

    /// <summary>A polygon (its measure is an area); a line's is a length. Fixed for the life of the edit.</summary>
    public bool HasArea => _webMercatorGeometry?.IsRingBase() == true;

    public bool IsPreviousPartAvailable => FindCurrentPartIndex() > 0;

    public bool IsNextPartAvailable
    {
        get
        {
            var current = FindCurrentPartIndex();

            return current >= 0 && current < GetPartsLocateables().Count - 1;
        }
    }

    /// <summary>How many parts the edited geometry has (the rings of a polygon count as its parts).</summary>
    public int PartCount => GetPartsLocateables().Count;

    /// <summary>
    /// Where the current part is among the parts, for the pager of the multi-part tab: "2 / 4"; "– / 4" while no
    /// vertex is chosen. Numbers only, so it reads the same in every language.
    /// </summary>
    public string PartPosition
    {
        get
        {
            var current = FindCurrentPartIndex();

            return $"{(current >= 0 ? (current + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : "\u2013")} / {PartCount.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        }
    }


    #region Actions

    public Action<FrameworkElement, MouseButtonEventArgs, ILocatable>? RequestRightClickOptions;

    public Action? RequestRemoveRightClickOptions;

    public Action<EditableFeatureLayer>? RequestRefresh;

    public Action<Geometry>? RequestConvertToDrawingItem;

    public Action<EditableFeatureLayer>? RequestShowGeometryDetails;

    // todo: check if duplicate
    //public Action<EditableFeatureLayer>? RequestShowCoordinates;

    // drawing
    public event EventHandler? OnRequestFinishDrawing;

    public Action? RequestCancelDrawing;

    // editing
    public Action<Geometry>? RequestFinishEditing;

    public Action<EditableFeatureLayer>? RequestCancelEditing;

    //public Action<EditableFeatureLayer>? RequestDeleteLayer;

    public Action<Locateable?, int>? RequestSelectedLocatableChanged;

    // zoom
    public Action<Point>? RequestZoomToPoint;

    public Action<Geometry>? RequestZoomToGeometry;

    // pan: centre the map on a point (web mercator) and keep the scale
    public Action<Point>? RequestPanToPoint;

    public event Action? LocateablesReconstructed;

    /// <summary>Raised whenever the geometry's points/parts are added or removed (not on coordinate moves).</summary>
    public event Action? OnGeometryChanged;

    /// <summary>True once a vertex was moved, added or removed in this session (Esc asks before discarding).</summary>
    public bool HasChanges { get; private set; }

    public Func<CoordinateDisplayMode>? RequestGetCoordinateDisplayMode;

    public Func<IMapSettings>? RequestGetMapSettings;

    #endregion




    /// <summary>
    /// For Polygons do not repeat first point in the last point
    /// </summary>
    /// <param name="name"></param>
    /// <param name="webMercatorPoints"></param>
    /// <param name="isClosed"></param>
    public EditableFeatureLayer(
        string name,
        List<Point> webMercatorPoints,
        Transform toScreen,
        Func<double, double> screenToMap,
        GeometryType type,
        Action<Locateable?, int> requestSelectedLocatableChanged,
        EditableFeatureLayerOptions? options = null)
        : this(name, Geometry.Create(webMercatorPoints, type, SridHelper.WebMercator), toScreen, screenToMap,
                requestSelectedLocatableChanged, options)
    {
    }

    /// <summary>
    /// For Polygons do not repeat first point in the last point
    /// </summary>
    /// <param name="name"></param>
    /// <param name="mercatorPoints"></param>
    /// <param name="isClosed"></param>
    public EditableFeatureLayer(
        string name,
        Geometry webMercatorGeometry,
        Transform toScreen,
        Func<double, double> screenToMap,
        Action<Locateable?, int> requestSelectedLocatableChanged,
        EditableFeatureLayerOptions options)
    {
        Options = options ?? EditableFeatureLayerOptions.CreateDefault();

        Options.RequestHandleMeasureVisibilityChanged = UpdateEdgeLabels;

        LayerName = name;

        _webMercatorGeometry = webMercatorGeometry;

        LayerId = Guid.NewGuid();

        _toScreen = toScreen;

        _screenToMap = screenToMap;

        VisibleRange = ScaleInterval.All;

        //this.VisualParameters = new VisualParameters(_mercatorGeometry.IsRingBase() ? _fill : null, _stroke, 3, 1);
        //this.VisualParameters = Options.Visual;
        SetSymbolizer(new SimpleSymbolizer(Options.Visual));

        _feature = GetDefaultEditingPath();

        _pathGeometry = new PathGeometry();

        MakePathGeometry();

        _feature.Data = _pathGeometry;

        //if 
        //{
        //    this._feature.MouseUp += (sender, e) => { this.RegisterMapOptionsForNewPath(e); };
        //}
        if (!Options.IsNewDrawing && !Options.IsMeasureMode)
        {
            // a right click on the line itself; one beside it (within reach of the edge handle) comes from the map
            _featureRightButtonUpHandler = (sender, e) => { ShowEditOptions(e, PathToMap(e.GetPosition(_feature))); };

            _feature.MouseRightButtonUp += _featureRightButtonUpHandler;
        }

        bool isMovable = !Options.IsNewDrawing;

        //var layerType = Options.IsNewDrawing ? LayerType.EditableItem : LayerType.MoveableItem | LayerType.EditableItem;
        var layerType = LayerType.EditableItem;

        this.RequestSelectedLocatableChanged = requestSelectedLocatableChanged;

        _primaryVerticesLayer = new SpecialPointLayer("#vert", new List<Locateable>(), 1, ScaleInterval.All, layerType) { AlwaysTop = true, IsMovable = isMovable };

        _primaryVerticesLayer.RequestSelectedLocatableChanged = (l, i) =>
        {
            RequestSelectedLocatableChanged?.Invoke(l, i);

            RaisePropertyChanged(nameof(IsPreviousPartAvailable));
            RaisePropertyChanged(nameof(IsNextPartAvailable));
            RaisePropertyChanged(nameof(PartPosition));
        };

        // the labels can be dragged, so the user can lay them out around the line or polygon (user decision 2026-11-28)
        _edgeLabelLayer = new SpecialPointLayer("#edge length", new List<Locateable>(), .9, ScaleInterval.All, layerType) { AlwaysTop = false, IsMovable = isMovable };

        _primaryVerticesLabelLayer = new SpecialPointLayer("#vert length", new List<Locateable>(), .9, ScaleInterval.All, layerType) { AlwaysTop = false, IsMovable = isMovable };

        ReconstructLocateables();

        // the initial build is not a change
        HasChanges = false;

        SelectPoint(0);
        //_primaryVerticesLayer.SelectLocatable(0);

        if (Options.IsNewDrawing)
        {
            if (webMercatorGeometry.Type.GetCategory() != GeometryCategory.Point)
            {
                _rubberBand = MakeSketchPath(opacityFactor: 1);

                _closingBand = webMercatorGeometry.IsRingBase() ? MakeSketchPath(opacityFactor: .5) : null;

                _sketchFill = webMercatorGeometry.IsRingBase()
                    ? new Path { Fill = Options.Visual.Fill, Opacity = Options.Visual.Opacity, IsHitTestVisible = false, Data = new PathGeometry() }
                    : null;
            }

            //add virtual vertex which show last point
            AddSemiVertex(webMercatorGeometry.Points == null ? webMercatorGeometry.Geometries.Last().Points.Last() : webMercatorGeometry.Points.Last());
        }

        // a label on an edge too short to hold it is left off the map (asked again on every pan and zoom)
        _edgeLabelLayer.ShowItem = item => item is not EdgeLabel label || label.ScreenLength(_screenToMap) >= MinEdgePixelsForLabel;
    }

    #region Changes of a whole part (the tools of the geometry details window)

    // Each is one step of undo, changes the points of the lines and rings in place, and builds the vertices again.

    private bool ChangeParts(List<Geometry> parts, Action<List<Point>> change)
    {
        if (parts.Count == 0 || parts.Any(p => p.Points is null))
            return false;

        RecordUndoPoint();

        foreach (var part in parts)
            change(part.Points);

        MakePathGeometry();

        ReconstructLocateables();

        RequestRefresh?.Invoke(this);

        return true;
    }

    /// <summary>Turns the line or ring (or every ring of a polygon) the other way round. See <see cref="PartsAt"/>.</summary>
    public bool TryReversePart(int? polygonIndex, int? partIndex)
        => ChangeParts(PartsAt(polygonIndex, partIndex).ToList(), points => points.Reverse(0, points.Count));

    /// <summary>Makes <paramref name="vertex"/> the first point of its ring, keeping the order round the ring. Rings only.</summary>
    public bool TrySetFirstVertex(Locateable vertex)
    {
        if (vertex is null || !_webMercatorGeometry.IsRingBase() || !_addresses.TryGetValue(vertex, out var address) || address.Index == 0)
            return false;

        var start = address.Index;

        return ChangeParts(new List<Geometry> { address.Part.Geometry }, points =>
        {
            var turned = points.Skip(start).Concat(points.Take(start)).ToList();

            points.Clear();
            points.AddRange(turned);
        });
    }

    /// <summary>
    /// Puts <paramref name="points"/> in place of the points of one line or ring (simplified, or with its repeated
    /// points removed). False when they are too few for it: two for a line, three for a ring.
    /// </summary>
    public bool TryReplacePartPoints(int? polygonIndex, int partIndex, IReadOnlyList<Point> points)
    {
        var parts = PartsAt(polygonIndex, partIndex).ToList();

        if (parts.Count != 1 || points is null || points.Count < (_webMercatorGeometry.IsRingBase() ? 3 : _webMercatorGeometry.Type.GetCategory() == GeometryCategory.Point ? 1 : 2))
            return false;

        var copy = points.Select(p => new Point(p.X, p.Y)).ToList();

        return ChangeParts(parts, list =>
        {
            list.Clear();
            list.AddRange(copy);
        });
    }

    /// <summary>Moves every point of the line, ring or polygon at the address by <paramref name="transform"/> (Web Mercator).</summary>
    public bool TryTransformParts(int? polygonIndex, int? partIndex, Func<Point, Point> transform)
        => ChangeParts(PartsAt(polygonIndex, partIndex).ToList(), points =>
        {
            for (int i = 0; i < points.Count; i++)
                points[i] = transform(points[i]);
        });

    /// <summary>The lines and rings at an address, as they are now (a copy): see <see cref="PartsAt"/>.</summary>
    public List<Geometry> GetPartsAt(int? polygonIndex, int? partIndex) => PartsAt(polygonIndex, partIndex).Select(p => p.Clone()).ToList();

    #endregion

    #region Highlight of a part

    // A wide, faint band under the polygon, ring or part that is picked in the list of the geometry details window,
    // so it is seen which one of several the points in that window belong to. The map shows it under the layer's
    // own path (GetHighlightPath); it is empty while nothing is highlighted.
    private readonly Path _highlight = new()
    {
        StrokeLineJoin = PenLineJoin.Round,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        Opacity = .4,
        IsHitTestVisible = false,
        Data = new PathGeometry(),
    };

    /// <summary>The band of the highlighted part, in screen coordinates like <see cref="GetPath"/>; drawn again here for the map's current view.</summary>
    public Path GetHighlightPath()
    {
        UpdateHighlight();

        return _highlight;
    }

    private (int? Polygon, int? Part)? _highlighted;

    // the figure of each highlighted part, to follow a vertex of it as it moves
    private readonly Dictionary<Geometry, PathFigure> _highlightFigures = new();

    /// <summary>True while a polygon, ring or part is highlighted on the map.</summary>
    public bool HasHighlight => _highlighted is not null;

    /// <summary>
    /// Highlights on the map a polygon of a multipolygon (<paramref name="polygonIndex"/> alone), one of its rings
    /// (both), or a ring of a polygon or a part of a multi-line or multi-point (<paramref name="partIndex"/> alone).
    /// It stays, and follows the edit, until another one is highlighted or <see cref="ClearHighlight"/>.
    /// </summary>
    public void HighlightPart(int? polygonIndex, int? partIndex)
    {
        _highlighted = (polygonIndex, partIndex);

        UpdateHighlight();
    }

    public void ClearHighlight()
    {
        _highlighted = null;

        UpdateHighlight();
    }

    private IEnumerable<Geometry> HighlightedParts()
        => _highlighted is { } address ? PartsAt(address.Polygon, address.Part) : Enumerable.Empty<Geometry>();

    /// <summary>
    /// The lines and rings at an address of the geometry: a polygon of a multipolygon (<paramref name="polygonIndex"/>
    /// alone: all its rings), one of its rings (both), a ring of a polygon or a part of a multi-line or multi-point
    /// (<paramref name="partIndex"/> alone), or the line or point that is the whole geometry. Nothing for an address
    /// that is not in the geometry.
    /// </summary>
    private IEnumerable<Geometry> PartsAt(int? polygonIndex, int? partIndex)
    {
        var address = (Polygon: polygonIndex, Part: partIndex);

        if (_webMercatorGeometry is null)
            yield break;

        var owner = _webMercatorGeometry;

        if (address.Polygon is int polygon)
        {
            if (owner.Geometries is null || polygon < 0 || polygon >= owner.Geometries.Count)
                yield break;

            owner = owner.Geometries[polygon];
        }

        if (owner.Points is not null)
        {
            yield return owner;
        }
        else if (address.Part is int part)
        {
            if (owner.Geometries is not null && part >= 0 && part < owner.Geometries.Count && owner.Geometries[part].Points is not null)
                yield return owner.Geometries[part];
        }
        else if (owner.Geometries is not null)
        {
            // a whole polygon: all its rings
            foreach (var ring in owner.Geometries.Where(g => g.Points is not null))
                yield return ring;
        }
    }

    private void UpdateHighlight()
    {
        if (_highlight.Data is not PathGeometry highlight)
            return;

        highlight.Figures.Clear();

        _highlightFigures.Clear();

        if (_highlighted is null || _toScreen is null)
            return;

        _highlight.Stroke = Options.Visual.Stroke;

        _highlight.StrokeThickness = Options.Visual.StrokeThickness + 8;

        var isClosed = _webMercatorGeometry.IsRingBase() && !Options.IsNewDrawing;

        foreach (var part in HighlightedParts())
        {
            if (part.Points.Count == 0)
                continue;

            var figure = new PathFigure(
                ToScreen(part.Points[0].AsWpfPoint()),
                part.Points.Skip(1).Select(p => (PathSegment)new LineSegment(ToScreen(p.AsWpfPoint()), true)),
                isClosed)
            { IsFilled = false };

            // one point alone has no line to widen: a dot
            if (part.Points.Count == 1)
                figure.Segments.Add(new LineSegment(figure.StartPoint, true));

            highlight.Figures.Add(figure);

            _highlightFigures[part] = figure;
        }
    }

    #endregion

    private Path MakeSketchPath(double opacityFactor)
    {
        return new Path
        {
            Stroke = Options.Visual.Stroke,
            StrokeThickness = Options.Visual.StrokeThickness,
            StrokeDashArray = new DoubleCollection { 4, 3 },
            Opacity = Options.Visual.Opacity * opacityFactor,
            StrokeLineJoin = PenLineJoin.Round,
            IsHitTestVisible = false,
            Data = new PathGeometry(),
        };
    }

    /// <summary>The dashed segments of a sketch being drawn (see <c>_rubberBand</c>); none for an edit.</summary>
    public IEnumerable<Path> GetSketchPaths()
    {
        UpdateRubberBand();

        // the fill first: it goes under the lines
        if (_sketchFill is not null)
            yield return _sketchFill;

        if (_rubberBand is not null)
            yield return _rubberBand;

        if (_closingBand is not null)
            yield return _closingBand;
    }

    private void UpdateSketchFill()
    {
        if (_sketchFill?.Data is not PathGeometry fill)
            return;

        fill.Figures.Clear();

        for (int p = 0; p < _parts.Count; p++)
        {
            var points = _parts[p].Geometry.Points?.Select(i => ToScreen(i.AsWpfPoint())).ToList();

            if (points is null)
                continue;

            // the part being drawn goes round through the pointer
            if (p == _parts.Count - 1 && _rubberPointer is { } pointer)
                points.Add(ToScreen(pointer.AsWpfPoint()));

            if (points.Count < 3)
                continue;

            fill.Figures.Add(new PathFigure(points[0], points.Skip(1).Select(i => (PathSegment)new LineSegment(i, false)), true));
        }
    }

    private void UpdateRubberBand()
    {
        if (_rubberBand?.Data is not PathGeometry rubber)
            return;

        rubber.Figures.Clear();

        if (_closingBand?.Data is PathGeometry closingGeometry)
            closingGeometry.Figures.Clear();

        UpdateSketchFill();

        var placed = _webMercatorGeometry?.GetLastPart();

        if (_rubberPointer is not { } pointer || placed is null || placed.Count == 0)
            return;

        var pointerOnScreen = ToScreen(pointer.AsWpfPoint());

        rubber.Figures.Add(new PathFigure(ToScreen(placed[placed.Count - 1].AsWpfPoint()), new[] { new LineSegment(pointerOnScreen, true) }, false));

        if (_closingBand?.Data is PathGeometry closing && placed.Count >= 2)
            closing.Figures.Add(new PathFigure(pointerOnScreen, new[] { new LineSegment(ToScreen(placed[0].AsWpfPoint()), true) }, false));
    }

    private WpfPoint ToScreen(WpfPoint point)
    {
        return _toScreen.Transform(point);
    }

    #region New Drawing

    // add point to the last part
    internal void StartNewPart(Point webMercatorPoint)
    {
        _webMercatorGeometry.Geometries.Last().InsertLastPoint(webMercatorPoint);

        MakePathGeometry();

        ReconstructLocateables();

        UpdateRubberBand();

        // undo while drawing covers the points of the part being drawn
        ClearUndoHistory();
    }

    // add an empty new part
    internal bool TryFinishDrawingPart()
    {
        var result = _webMercatorGeometry.TryAddNewPart();

        MakePathGeometry();

        ReconstructLocateables();

        UpdateRubberBand();

        ClearUndoHistory();

        return result;
    }

    /// <summary>
    /// Adds a new empty part to the geometry
    /// </summary>
    /// <returns>True if the part was successfully added, false otherwise</returns>
    public bool TryAddNewPart()
    {
        RecordUndoPoint();

        var result = _webMercatorGeometry.TryAddNewPart();

        if (result)
        {
            MakePathGeometry();
            ReconstructLocateables();
        }

        return result;
    }

    internal bool TryAddNewRing(int? currentPolygonIndex)
    {
        bool result = false;

        if (_webMercatorGeometry is null)
            return result;

        RecordUndoPoint();

        if (_webMercatorGeometry.Type == GeometryType.Polygon)
        {
            result = _webMercatorGeometry.TryAddNewRing();
        }
        else if (_webMercatorGeometry.Type == GeometryType.MultiPolygon)
        {
            if (currentPolygonIndex is not int polygonIndex || polygonIndex < 0 || polygonIndex >= _webMercatorGeometry.NumberOfGeometries)
                return false;

            result = _webMercatorGeometry.Geometries![polygonIndex].TryAddNewRing();
        }

        if (result)
        {
            MakePathGeometry();
            ReconstructLocateables();
        }

        return result;
    }

    internal void CancelDrawing()
    {
        RequestCancelDrawing?.Invoke();
    }

    #endregion


    #region Private Methods

    private Path GetDefaultEditingPath()
    {
        // A sketch's placed segments are solid: what is not fixed yet (the segment to the pointer, the closing one)
        // is dashed, in paths of its own, and its fill, which includes the pointer, too (V4).
        var result = new Path()
        {
            Stroke = Options.Visual.Stroke,
            StrokeThickness = Options.Visual.StrokeThickness,
            StrokeDashArray = Options.IsNewDrawing ? null : Options.Visual.DashStyle?.Dashes,
            Opacity = Options.Visual.Opacity,
            StrokeLineJoin = PenLineJoin.Round,
        };

        if (_webMercatorGeometry.IsRingBase() && !Options.IsNewDrawing)
        {
            result.Fill = Options.Visual.Fill;
        }

        return result;
    }

    private void ReconstructLocateables()
    {
        // Unwire the previous generation of locateables before discarding them so their
        // event subscriptions (and WPF marker elements) can be garbage collected.
        _vertices?.GetFlattenCollection().ForEach(l => l.Detach());

        _vertices = new RecursiveCollection<Locateable>();

        _parts.Clear();

        _addresses.Clear();

        InvalidateMeasures();

        MakeLocateables(_webMercatorGeometry, _vertices);

        _primaryVerticesLayer.Items.Clear();

        _primaryVerticesLabelLayer.Items.Clear();

        var primary = _vertices.GetFlattenCollection();

        foreach (var item in primary)
        {
            _primaryVerticesLayer.Items.Add(item);
        }

        UpdateEdgeLabels();

        // Notify that Locateables have been reconstructed
        LocateablesReconstructed?.Invoke();

        // Structural change (points/parts added or removed) funnels through here.
        HasChanges = true;

        UpdatePieces();

        OnGeometryChanged?.Invoke();

        RaisePropertyChanged(nameof(IsPreviousPartAvailable));
        RaisePropertyChanged(nameof(IsNextPartAvailable));
        RaisePropertyChanged(nameof(PartCount));
        RaisePropertyChanged(nameof(PartPosition));
    }


    /// <summary>
    /// Builds the edge labels and the label of the whole length or area again, from nothing. Used when the structure
    /// or what is shown changes; a vertex move goes through <see cref="UpdateLabelsAfterMove"/> instead.
    /// </summary>
    private void UpdateEdgeLabels()
    {
        _edgeLabelLayer.Items.Clear();

        _edgeLabelsInSync = false;

        _totalLabel = null;

        _totalLabelAnchor = null;

        foreach (var part in _parts)
        {
            part.EdgeLabels.Clear();
        }

        if (!_webMercatorGeometry.IsValid())
            return;

        if (this._webMercatorGeometry.Type.GetCategory() == GeometryCategory.Point)
            return;

        if (Options.IsMeasureVisible && Options.IsEdgeLabelVisible)
        {
            foreach (var part in _parts)
            {
                var points = part.Geometry.Points;

                var edges = EdgeCount(part);

                for (int i = 0; i < edges; i++)
                {
                    var label = ToEdgeLengthLocatable(points[i], points[(i + 1) % points.Count]);

                    part.EdgeLabels.Add(label);

                    _edgeLabelLayer.Items.Add(label);
                }
            }
        }

        if (Options.IsMeasureVisible)
        {
            var point = _webMercatorGeometry?.GetMeanOrLastPoint();

            if (point == null)
                return;

            var element = new RectangleLabelMarker(MeasureLabel);

            //do not show length/area when geometry has just one/two point or new part has just one/two point
            if (double.IsNaN(MeasureValue))
                return;

            element.TooltipValue = MeasureValue.ToInvariantString();

            var offset = _screenToMap(20);

            _totalLabel = new Locateable(AnchorFunctionHandlers.BottomCenter)
            {
                Element = element,
                X = point.X + offset,
                Y = point.Y + offset
            };

            _totalLabelAnchor = new Point(point.X, point.Y);

            _edgeLabelLayer.Items.Add(_totalLabel);
        }

        _edgeLabelsInSync = true;

        RaiseMeasuresChanged();
    }

    /// <summary>The number of edges of <paramref name="part"/>: a ring has one more than a line, the closing edge.</summary>
    private int EdgeCount(EditedPart part)
    {
        var count = part.Geometry.Points?.Count ?? 0;

        if (count < 2)
            return 0;

        return _webMercatorGeometry.IsRingBase() ? count : count - 1;
    }

    /// <summary>
    /// After the vertex at <paramref name="index"/> of <paramref name="part"/> moved by <paramref name="displacement"/>:
    /// the labels of its two edges get their new length and follow the middle of their edge, and the label of the
    /// whole follows the geometry. Each label is moved by how far its place moved, so a label the user dragged
    /// somewhere keeps its distance. The other labels are not touched.
    /// </summary>
    private void UpdateLabelsAfterMove(EditedPart part, int index, Point displacement)
    {
        if (!_edgeLabelsInSync)
        {
            UpdateEdgeLabels();

            return;
        }

        var edges = part.EdgeLabels.Count;

        if (edges > 0)
        {
            // the edge that starts at the vertex, and the one that ends at it (for the first vertex of a ring, the
            // closing edge)
            var next = index < edges ? index : -1;

            var previous = index > 0 ? index - 1 : (edges == part.Geometry.Points.Count ? edges - 1 : -1);

            UpdateEdgeLabel(part, next, displacement);

            if (previous != next)
                UpdateEdgeLabel(part, previous, displacement);
        }

        if (_totalLabel is not null && _totalLabelAnchor is not null && _webMercatorGeometry.GetMeanOrLastPoint() is { } anchor)
        {
            if (_totalLabel.Element is RectangleLabelMarker marker)
            {
                marker.LabelValue = MeasureLabel;

                marker.TooltipValue = MeasureValue.ToInvariantString();
            }

            _totalLabel.MoveTo(_totalLabel.X + anchor.X - _totalLabelAnchor.X, _totalLabel.Y + anchor.Y - _totalLabelAnchor.Y);

            _totalLabelAnchor = new Point(anchor.X, anchor.Y);
        }

        RaiseMeasuresChanged();
    }

    private void UpdateEdgeLabel(EditedPart part, int edge, Point displacement)
    {
        if (edge < 0 || edge >= part.EdgeLabels.Count)
            return;

        var points = part.Geometry.Points;

        var label = part.EdgeLabels[edge];

        var text = EdgeLengthLabel(points[edge], points[(edge + 1) % points.Count]);

        if (label is EdgeLabel edgeLabel)
            edgeLabel.Text = text;

        if (label.CreatedElement is RectangleLabelMarker marker)
            marker.LabelValue = text;

        // one end of the edge moved, so its middle moved by half of that
        label.MoveTo(label.X + displacement.X / 2.0, label.Y + displacement.Y / 2.0);
    }

    private void RaiseMeasuresChanged()
    {
        RaisePropertyChanged(nameof(EllipsoidalLength));
        RaisePropertyChanged(nameof(ScaleFactor));
        RaisePropertyChanged(nameof(EuclideanLengthInUtm));
        RaisePropertyChanged(nameof(EuclideanLengthInUtm_Refined));
        RaisePropertyChanged(nameof(SphericalLength));
        RaisePropertyChanged(nameof(GroundLength));

        RaisePropertyChanged(nameof(EuclideanArea));
        RaisePropertyChanged(nameof(EllipsoidalArea));
        RaisePropertyChanged(nameof(AuthalicSphereArea));
        RaisePropertyChanged(nameof(KarneyArea));
        RaisePropertyChanged(nameof(GroundArea));
    }

    private void UpdateCoordinate(Locateable locatable)
    {
        var locatables = _primaryVerticesLabelLayer.Get(locatable.Id);

        foreach (var item in locatables)
        {
            //(item.Element as CoordinateMarker).WebMercatorLocation = new Point(locatable.X, locatable.Y);
            (item.Element as CoordinateMarker)!.WebMercatorLocation = locatable;

            item.MoveTo(locatable.X, locatable.Y);
        }
    }

    private void MakeLocateables(Geometry geometry, RecursiveCollection<Locateable> primaryCollection)
    {
        if (geometry.Points != null)
        {
            primaryCollection.Values = new List<Locateable>();

            // the parts are met in the order MakePathGeometry adds their figures
            var part = new EditedPart { Geometry = geometry, Figure = _parts.Count, Vertices = primaryCollection.Values };

            _parts.Add(part);

            for (int i = 0; i < geometry.Points.Count; i++)
            {
                var locateable = ToPrimaryLocateable(geometry.Points[i]);

                primaryCollection.Values.Add(locateable);

                _addresses[locateable] = (part, i);
            }
        }
        else
        {
            primaryCollection.Collections = new List<RecursiveCollection<Locateable>>();

            foreach (var item in geometry.Geometries)
            {
                RecursiveCollection<Locateable> subPrimaryCollection = new RecursiveCollection<Locateable>();

                MakeLocateables(item, subPrimaryCollection);

                primaryCollection.Collections.Add(subPrimaryCollection);
            }
        }
    }

    internal void ChangeCurrentEditingPoint(Point point)
    {
        //find selected locatable

        var currentEditingPoint = _primaryVerticesLayer.FindSelectedLocatable();

        if (currentEditingPoint == null)
            return;

        // a coordinate typed on the sketch bar; the map also sets the point while a vertex is dragged, to where the
        // vertex already is: that is not a change of its own
        if (currentEditingPoint.X != point.X || currentEditingPoint.Y != point.Y)
            RecordUndoPoint();

        currentEditingPoint.MoveTo(point.X, point.Y);
    }

    private void MakePathGeometry()
    {
        _pathGeometry.Figures.Clear();

        MakePathGeometry(_webMercatorGeometry);

        UpdateHighlight();
    }

    private void MakePathGeometry(Geometry geometry)
    {
        if (geometry.Points != null)
        {
            PathFigure pathFigure = new PathFigure() { IsClosed = _webMercatorGeometry.IsRingBase() && !Options.IsNewDrawing };

            if (geometry.Points.Count > 0)
            {
                pathFigure.StartPoint = ToScreen(geometry.Points.First().AsWpfPoint());
            }

            for (int i = 1; i < geometry.Points.Count; i++)
            {
                var segment = new LineSegment(ToScreen(geometry.Points[i].AsWpfPoint()), true);

                pathFigure.Segments.Add(segment);
            }

            _pathGeometry.Figures.Add(pathFigure);
        }
        else if (geometry.Geometries != null)
        {
            foreach (var g in geometry.Geometries)
            {
                MakePathGeometry(g);
            }
        }
        //else
        //{
        //    return;
        //}
        RaisePropertyChanged(nameof(IsMultiPartGeometry));
    }



    private Locateable ToPrimaryLocateable(IPoint point)
    {
        var webMercatorPoint = point;

        var locateable = new Locateable(AnchorFunctionHandlers.CenterCenter)
        {
            X = webMercatorPoint.X,
            Y = webMercatorPoint.Y,
            Id = Guid.NewGuid(),
            CanBeUsedAsEditingPoint = true
        };

        // The control is made when the vertex goes on the map, so only for the vertices in view: a geometry of
        // thousands of vertices no longer makes thousands of controls (step 5 of the drawing and editing plan).
        locateable.CreateElement = () => MakeVertexElement(locateable, webMercatorPoint);

        locateable.RequestChangeIsSelected = (isSelected) =>
        {
            if (locateable.CreatedElement is IMapMarker marker)
                marker.IsSelected = isSelected;
        };

        locateable.OnPositionChanged += (sender, e) =>
        {
            var displacement = new Point(locateable.X - webMercatorPoint.X, locateable.Y - webMercatorPoint.Y);

            webMercatorPoint.X = locateable.X;
            webMercatorPoint.Y = locateable.Y;

            HasChanges = true;

            InvalidateMeasures();

            // only what the vertex touches is updated: its point of the screen path, the labels of its two edges and
            // the label of the whole
            if (_addresses.TryGetValue(locateable, out var address))
            {
                UpdatePathPoint(address.Part, address.Index, locateable);

                MovePieceTags();

                UpdateLabelsAfterMove(address.Part, address.Index, displacement);
            }
            else
            {
                UpdateEdgeLabels();
            }

            UpdateCoordinate(locateable);
        };

        return locateable;
    }

    /// <summary>The control of a vertex, with its mouse handlers; undone by the vertex's <see cref="Locateable.Detach"/>.</summary>
    private FrameworkElement MakeVertexElement(Locateable locateable, IPoint webMercatorPoint)
    {
        // the first vertex of a part is drawn larger, so a line's direction can be seen
        var element = new VertexHandle(isFirst: _addresses.TryGetValue(locateable, out var address) && address.Index == 0);

        if (Options.IsNewDrawing)
        {
            element.MouseDown -= Element_MouseDown;
            element.MouseDown += Element_MouseDown;

            locateable.OnDetach += () => element.MouseDown -= Element_MouseDown;

            //Finish Drawing if click on any point
            //locateable.Element.MouseDown += (sender, e) =>
            //{
            //    if (e.LeftButton == MouseButtonState.Pressed)
            //    {
            //        OnRequestFinishDrawing?.Invoke(this, EventArgs.Empty);

            //        e.Handled = true;
            //    }
            //};
        }
        else
        {
            MouseButtonEventHandler rightDown = (sender, e) =>
            {
                _primaryVerticesLayer.SelectLocatable(locateable);
            };

            MouseButtonEventHandler rightUp = (sender, e) =>
            {
                e.Handled = true;

                RegisterMapOptionsForVertices(e, webMercatorPoint, locateable);
            };

            element.MouseRightButtonDown += rightDown;

            element.MouseRightButtonUp += rightUp;

            locateable.OnDetach += () =>
            {
                element.MouseRightButtonDown -= rightDown;
                element.MouseRightButtonUp -= rightUp;
            };
        }

        return element;
    }


    // Finish Drawing if click on any point
    private void Element_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            OnRequestFinishDrawing?.Invoke(this, EventArgs.Empty);

            e.Handled = true;
        }
    }

    private void RegisterMapOptionsForVertices(MouseButtonEventArgs e, IPoint point, Locateable locateable)
    {
        var presenter = new MapOptionsViewModel(
                rightToolTip: IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_currentPoint_copyCoordinate,
                leftToolTip: IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_currentPoint_displayCoordinate,
                middleToolTip: IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_currentPoint_delete,

                rightSymbol: MapOptionsIcon.FromMaterial(MahApps.Metro.IconPacks.PackIconMaterialKind.ContentCopy),
                leftSymbol: MapOptionsIcon.FromMaterial(MahApps.Metro.IconPacks.PackIconMaterialKind.AxisArrowInfo),
                middleSymbol: MapOptionsIcon.FromMaterial(MahApps.Metro.IconPacks.PackIconMaterialKind.TrashCanOutline));

        presenter.RightCommandAction = i =>
        {
            var mode = RequestGetCoordinateDisplayMode?.Invoke() ?? CoordinateDisplayMode.GeodeticDecimal;

            var mapSettings = RequestGetMapSettings?.Invoke() ?? MapSettings.Default;

            var options = CopyCoordinateOptions.Create(mapSettings.Clipboard_LatLongPrecision, mapSettings.Clipboard_XyPrecision);

            ClipboardHelper.CopyToClipboard(new Point(point.X, point.Y), mode, options, mapSettings.Clipboard_IsLatitudeFirst /*null, null, null, null*/);

            RemoveMapOptions();
        };

        presenter.LeftCommandAction = i =>
        {
            if (_primaryVerticesLabelLayer.Items.Any(l => l.Id == locateable.Id))
            {
                _primaryVerticesLabelLayer.Remove(locateable.Id);
            }
            else
            {
                var displayMode = RequestGetCoordinateDisplayMode?.Invoke();

                var element = new CoordinateMarker(locateable, displayMode);

                var auxLocateable = new Locateable(AnchorFunctionHandlers.CenterLeft) { Element = element, X = point.X, Y = point.Y, Id = locateable.Id };

                _primaryVerticesLabelLayer.Items.Add(auxLocateable);
            }

            RemoveMapOptions();
        };

        presenter.MiddleCommandAction = i =>
        {
            TryDeleteVertex(locateable);

            RemoveMapOptions();
        };

        // an end of a line has more options: "continue line", and "extend to edge" when the end, carried straight
        // on, meets an edge. With four or five the delete moves to the upper left; with both, "extend" is in the
        // middle, so the four keep the places they have without it.
        var isLineEnd = !Options.IsMeasureMode && LineEndOf(locateable) is not null;

        var continueLine = isLineEnd ? RequestContinueLine : null;

        var extension = isLineEnd ? FindExtension(locateable) : null;

        // a vertex between two others has its own: "split here" (a line, in an edit that may split) and "position
        // on line" (a vertex on the straight line between its neighbours). They are never an end's options.
        var canSplit = !isLineEnd && CanSplitAt(locateable);

        var position = !isLineEnd && IsOnStraightLine(locateable) ? RequestPositionOnLine : null;

        if (continueLine is null && extension is null && !canSplit && position is null)
        {
            RequestRightClickOptions?.Invoke(new MapThreeOptions(false), e, presenter);

            return;
        }

        presenter.UpperLeftToolTip = presenter.MiddleToolTip;
        presenter.UpperLeftSymbol = presenter.MiddleSymbol;
        presenter.UpperLeftCommandAction = presenter.MiddleCommandAction;

        if (canSplit || position is not null)
        {
            var positionToolTip = IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_currentPoint_positionOnLine;
            var positionSymbol = MapOptionsIcon.FromMaterial(MahApps.Metro.IconPacks.PackIconMaterialKind.Ruler);

            Action<object> place = i =>
            {
                RemoveMapOptions();

                position?.Invoke(locateable);
            };

            // "split" at the upper right; "position" there when it is alone, in the middle when both are offered
            if (canSplit)
            {
                presenter.UpperRightToolTip = IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_edit_split;
                presenter.UpperRightSymbol = MapOptionsIcon.FromMaterial(SplitIcon);
                presenter.UpperRightCommandAction = i =>
                {
                    RemoveMapOptions();

                    ShowSplitKinds(e, intoFeatures => TrySplitAt(locateable, intoFeatures));
                };

                if (position is not null)
                {
                    presenter.MiddleToolTip = positionToolTip;
                    presenter.MiddleSymbol = positionSymbol;
                    presenter.MiddleCommandAction = place;
                }
            }
            else
            {
                presenter.UpperRightToolTip = positionToolTip;
                presenter.UpperRightSymbol = positionSymbol;
                presenter.UpperRightCommandAction = place;
            }

            RequestRightClickOptions?.Invoke(canSplit && position is not null ? new MapFiveOptions() : new MapFourOptions(), e, presenter);

            return;
        }

        if (continueLine is not null)
        {
            presenter.UpperRightToolTip = IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_currentPoint_continueLine;
            presenter.UpperRightSymbol = MapOptionsIcon.FromMaterial(MahApps.Metro.IconPacks.PackIconMaterialKind.VectorPolylinePlus);
            presenter.UpperRightCommandAction = i =>
            {
                RemoveMapOptions();

                continueLine(locateable);
            };
        }

        if (extension is null)
        {
            RequestRightClickOptions?.Invoke(new MapFourOptions(), e, presenter);

            return;
        }

        var extendToolTip = IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_currentPoint_extendToEdge;
        var extendSymbol = MapOptionsIcon.FromMaterial(MahApps.Metro.IconPacks.PackIconMaterialKind.RayStartArrow);

        Action<object> extend = i =>
        {
            RemoveMapOptions();

            TryExtendToEdge(locateable, extension);
        };

        if (continueLine is null)
        {
            presenter.UpperRightToolTip = extendToolTip;
            presenter.UpperRightSymbol = extendSymbol;
            presenter.UpperRightCommandAction = extend;

            RequestRightClickOptions?.Invoke(new MapFourOptions(), e, presenter);
        }
        else
        {
            presenter.MiddleToolTip = extendToolTip;
            presenter.MiddleSymbol = extendSymbol;
            presenter.MiddleCommandAction = extend;

            RequestRightClickOptions?.Invoke(new MapFiveOptions(), e, presenter);
        }

        // after the options: showing them takes away what was shown for the ones before
        RequestPreviewChange?.Invoke(new[] { extension.From, extension.To }, false);
    }

    /// <summary>
    /// The right-click options of the edited geometry at <paramref name="mapPoint"/> (Web Mercator): finish and cancel,
    /// and in the middle, when the point is on an edge (within reach of the edge handle), add a vertex there. On a
    /// piece of a line that sticks out beyond an edge there is a fourth one, "trim to edge" (<see cref="FindTrim"/>).
    /// </summary>
    public void ShowEditOptions(MouseButtonEventArgs e, Point mapPoint)
    {
        var hit = CanInsertVertices
            ? FindEdge(mapPoint, _screenToMap(EdgeHandleReach), _screenToMap(VertexReach))
            : null;

        var presenter = new MapOptionsViewModel(
            leftToolTip: IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_edit_cancel,
            rightToolTip: IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_edit_finish,
            middleToolTip: hit is null ? string.Empty : IRI.Maptor.Presentation.Core.Properties.Resources.map_draw_addPoint,

            leftSymbol: MapOptionsIcon.FromMaterial(MahApps.Metro.IconPacks.PackIconMaterialKind.CloseThick),
            rightSymbol: MapOptionsIcon.FromMaterial(MahApps.Metro.IconPacks.PackIconMaterialKind.CheckBold),
            middleSymbol: hit is null ? string.Empty : MapOptionsIcon.FromMaterial(MahApps.Metro.IconPacks.PackIconMaterialKind.VectorPolylinePlus)
            );

        presenter.RightCommandAction = i =>
        {
            FinishEditing();

            RemoveMapOptions();
        };

        presenter.LeftCommandAction = i =>
        {
            CancelEditing();
        };

        if (hit is { } edge)
        {
            // on the edge at the place the menu was opened for (the menu covers the pointer once it is open)
            presenter.MiddleCommandAction = i =>
            {
                RemoveMapOptions();

                // the new point can be placed by a distance along the line straight away
                if (InsertVertex(edge, edge.Point) is { } added)
                    RequestPositionOnLine?.Invoke(added);
            };

            var trim = FindTrim(edge);

            var canSplit = CanSplitAt(edge);

            // with four or five there is "add point" at the upper left. "Trim" is at the upper right; "split" too
            // when it is alone, and in the middle when both are offered, so "trim" keeps its place.
            if (trim is not null || canSplit)
            {
                presenter.UpperLeftToolTip = presenter.MiddleToolTip;
                presenter.UpperLeftSymbol = presenter.MiddleSymbol;
                presenter.UpperLeftCommandAction = presenter.MiddleCommandAction;

                var splitToolTip = IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_edit_split;
                var splitSymbol = MapOptionsIcon.FromMaterial(SplitIcon);

                Action<object> split = i =>
                {
                    RemoveMapOptions();

                    ShowSplitKinds(e, intoFeatures => TrySplitAt(edge, intoFeatures));
                };

                if (trim is not null)
                {
                    presenter.UpperRightToolTip = IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_edit_trimToEdge;
                    presenter.UpperRightSymbol = MapOptionsIcon.FromMaterial(MahApps.Metro.IconPacks.PackIconMaterialKind.ContentCut);
                    presenter.UpperRightCommandAction = i =>
                    {
                        RemoveMapOptions();

                        TryTrimToEdge(edge, trim);
                    };

                    if (canSplit)
                    {
                        presenter.MiddleToolTip = splitToolTip;
                        presenter.MiddleSymbol = splitSymbol;
                        presenter.MiddleCommandAction = split;
                    }
                }
                else
                {
                    presenter.UpperRightToolTip = splitToolTip;
                    presenter.UpperRightSymbol = splitSymbol;
                    presenter.UpperRightCommandAction = split;
                }

                RequestRightClickOptions?.Invoke(trim is not null && canSplit ? new MapFiveOptions() : new MapFourOptions(), e, presenter);

                // after the options: showing them takes away what was shown for the ones before
                if (trim is not null)
                    RequestPreviewChange?.Invoke(trim.Removed, true);

                return;
            }
        }

        RequestRightClickOptions?.Invoke(hit is null ? new MapTwoOptions(false) : new MapThreeOptions(false), e, presenter);
    }

    private void RemoveMapOptions()
    {
        RequestRemoveRightClickOptions?.Invoke();
    }

    // ---------------------------------------------------------------- inserting a vertex on an edge

    /// <summary>
    /// Above this many vertices in view no handles are drawn and the map asks to zoom in (decision D5): a handle is
    /// a control, and thousands of them make the map slow while giving nothing that can be aimed at.
    /// </summary>
    public const int MaxHandlesInView = 2_000;

    /// <summary>How far from an edge, in pixels, the edge handle shows and a press inserts a vertex (decision D6).</summary>
    public const double EdgeHandleReach = 6;

    /// <summary>Within this many pixels of a vertex the vertex is meant, not its edges: no edge handle there.</summary>
    public const double VertexReach = 8;

    /// <summary>An edge of the edited geometry and the point on it nearest to where it was looked for (Web Mercator).</summary>
    /// <param name="Part">The part, in the order of the geometry's lines and rings.</param>
    /// <param name="Edge">The edge's index in its part: from point <c>Edge</c> to the next one (for a ring's last edge, to the first).</param>
    public readonly record struct EdgeHit(int Part, int Edge, Point Start, Point End, Point Point, double Distance)
    {
        public Point Middle => new((Start.X + End.X) / 2.0, (Start.Y + End.Y) / 2.0);
    }

    /// <summary>True when a vertex can be added on an edge: an edit of a line or a polygon, not a sketch being drawn.</summary>
    public bool CanInsertVertices
        => !Options.IsNewDrawing && _webMercatorGeometry?.Type.GetCategory() is GeometryCategory.Polyline or GeometryCategory.Polygon;

    /// <summary>
    /// The edge nearest to <paramref name="mapPoint"/> within <paramref name="reach"/>, or null. Null too when a vertex
    /// is within <paramref name="vertexReach"/>: there the vertex is meant. Distances are in map units.
    /// </summary>
    public EdgeHit? FindEdge(Point mapPoint, double reach, double vertexReach)
    {
        if (!CanInsertVertices || mapPoint.IsNaN())
            return null;

        EdgeHit? best = null;

        for (int p = 0; p < _parts.Count; p++)
        {
            var points = _parts[p].Geometry.Points;

            if (points is null)
                continue;

            foreach (var point in points)
            {
                if (Distance(point, mapPoint) <= vertexReach)
                    return null;
            }

            var edges = EdgeCount(_parts[p]);

            for (int i = 0; i < edges; i++)
            {
                var start = points[i];
                var end = points[(i + 1) % points.Count];

                var nearest = NearestOnSegment(start, end, mapPoint);

                var distance = Distance(nearest, mapPoint);

                if (distance <= reach && (best is null || distance < best.Value.Distance))
                    best = new EdgeHit(p, i, new Point(start.X, start.Y), new Point(end.X, end.Y), nearest, distance);
            }
        }

        return best;
    }

    /// <summary>
    /// Adds a vertex at <paramref name="at"/> (Web Mercator) after the start of the edge <paramref name="hit"/>, selects
    /// it and returns it, or null when the edge is not there any more.
    /// </summary>
    public Locateable? InsertVertex(EdgeHit hit, Point at)
    {
        if (hit.Part < 0 || hit.Part >= _parts.Count || _parts[hit.Part].Geometry.Points is not { } points || hit.Edge >= points.Count)
            return null;

        return InsertVertexAt(_parts[hit.Part], points, hit.Edge + 1, at);
    }

    /// <summary>
    /// Makes a line longer at one of its ends: adds a vertex beyond <paramref name="end"/> (the first or the last
    /// vertex of a line), as far from it as the vertex next to it and in the same direction, selects it and returns
    /// it. Null when <paramref name="end"/> is not an end of a line, the line has no direction there (its last two
    /// points are at one place) or vertices cannot be added. A ring has no end.
    /// </summary>
    public Locateable? ExtendLineAt(Locateable end)
    {
        if (!CanInsertVertices || _webMercatorGeometry.IsRingBase() || end is null || !_addresses.TryGetValue(end, out var address))
            return null;

        if (address.Part.Geometry.Points is not { Count: >= 2 } points)
            return null;

        if (address.Index != 0 && address.Index != points.Count - 1)
            return null;

        var tip = points[address.Index];

        var neighbour = points[address.Index == 0 ? 1 : points.Count - 2];

        if (tip.X == neighbour.X && tip.Y == neighbour.Y)
            return null;

        return ExtendLineAt(end, new Point(2 * tip.X - neighbour.X, 2 * tip.Y - neighbour.Y));
    }

    /// <summary>
    /// Makes a line longer at one of its ends by a vertex at <paramref name="at"/> (Web Mercator): before its first
    /// vertex or after its last one, whichever <paramref name="end"/> is. Selects the new vertex and returns it, or
    /// null when <paramref name="end"/> is not an end of a line or vertices cannot be added.
    /// </summary>
    public Locateable? ExtendLineAt(Locateable end, Point at)
    {
        if (!CanInsertVertices || _webMercatorGeometry.IsRingBase() || end is null || at.IsNaN() || !_addresses.TryGetValue(end, out var address))
            return null;

        if (address.Part.Geometry.Points is not { Count: >= 2 } points)
            return null;

        if (address.Index != 0 && address.Index != points.Count - 1)
            return null;

        // on the end itself it would be the same point twice
        if (points[address.Index].X == at.X && points[address.Index].Y == at.Y)
            return null;

        return InsertVertexAt(address.Part, points, address.Index == 0 ? 0 : points.Count, at);
    }

    /// <summary>
    /// Which end of which line <paramref name="vertex"/> is: the index of its part and whether it is the part's first
    /// vertex. Null when it is not an end of a line that can be made longer (a ring, a sketch, a vertex in between).
    /// </summary>
    public (int Part, bool IsFirst)? LineEndOf(Locateable vertex)
    {
        if (!CanInsertVertices || _webMercatorGeometry.IsRingBase() || vertex is null || !_addresses.TryGetValue(vertex, out var address))
            return null;

        var count = address.Part.Geometry.Points?.Count ?? 0;

        if (count < 2 || (address.Index != 0 && address.Index != count - 1))
            return null;

        return (_parts.IndexOf(address.Part), address.Index == 0);
    }

    /// <summary>The first or the last vertex of the line that is part <paramref name="part"/>, as it is now, or null when there is no such line.</summary>
    public Locateable? GetLineEnd(int part, bool isFirst)
    {
        if (!CanInsertVertices || _webMercatorGeometry.IsRingBase() || part < 0 || part >= _parts.Count)
            return null;

        var vertices = _parts[part].Vertices;

        if (vertices.Count < 2 || vertices.Count != _parts[part].Geometry.Points?.Count)
            return null;

        return vertices[isFirst ? 0 : vertices.Count - 1];
    }

    /// <summary>
    /// Asked by "continue line" in the options of the first or the last vertex of a line: the map then adds a vertex
    /// at that end with every click (<see cref="ExtendLineAt(Locateable, Point)"/>). While it is not set the option
    /// is not offered.
    /// </summary>
    public Action<Locateable>? RequestContinueLine;

    /// <summary>How far beyond an end of a line, in pixels, its end handle is: on the line continued straight.</summary>
    public const double EndHandleOffset = 24;

    /// <summary>How near the end handle, in pixels, the pointer shows it and a press makes the line longer.</summary>
    public const double EndHandleReach = 12;

    /// <summary>An end of an edited line and the place of its end handle (Web Mercator).</summary>
    public readonly record struct LineEndHit(Locateable End, Point At, double Distance);

    /// <summary>
    /// The end of a line whose end handle is nearest to <paramref name="mapPoint"/> within <paramref name="reach"/>, or
    /// null. The handle of an end is <paramref name="offset"/> beyond it, on the line continued straight; an end
    /// whose last two points are at one place has none. Distances are in map units. A ring has no end.
    /// </summary>
    public LineEndHit? FindLineEnd(Point mapPoint, double offset, double reach)
    {
        if (!CanInsertVertices || _webMercatorGeometry.IsRingBase() || mapPoint.IsNaN())
            return null;

        LineEndHit? best = null;

        foreach (var part in _parts)
        {
            if (part.Geometry.Points is not { Count: >= 2 } points || part.Vertices.Count != points.Count)
                continue;

            foreach (var (tipIndex, neighbourIndex) in new[] { (0, 1), (points.Count - 1, points.Count - 2) })
            {
                var tip = points[tipIndex];

                var length = Distance(tip, points[neighbourIndex]);

                if (length == 0)
                    continue;

                var at = new Point(
                    tip.X + (tip.X - points[neighbourIndex].X) / length * offset,
                    tip.Y + (tip.Y - points[neighbourIndex].Y) / length * offset);

                var distance = Distance(at, mapPoint);

                if (distance <= reach && (best is null || distance < best.Value.Distance))
                    best = new LineEndHit(part.Vertices[tipIndex], at, distance);
            }
        }

        return best;
    }

    /// <summary>Adds a vertex at <paramref name="at"/> as point <paramref name="index"/> of <paramref name="part"/> (0 to the number of its points), selects it and returns it.</summary>
    private Locateable InsertVertexAt(EditedPart part, List<Point> points, int index, Point at)
    {
        RecordUndoPoint();

        var point = new Point(at.X, at.Y);

        // in place: one point, one vertex, one segment of the screen path; the map puts the vertex on itself
        // through the collection change (nothing is rebuilt, step 5 of the drawing and editing plan)
        points.Insert(index, point);

        var vertex = ToPrimaryLocateable(point);

        // the vertex that was the first of its part is not any more (the first one is drawn larger)
        if (index == 0 && part.Vertices.Count > 0 && part.Vertices[0].CreatedElement is VertexHandle wasFirst)
            wasFirst.IsFirst = false;

        part.Vertices.Insert(index, vertex);

        Readdress(part, index);

        _primaryVerticesLayer.Items.Insert(FlatIndex(part, index), vertex);

        if (part.Figure < _pathGeometry.Figures.Count)
        {
            var figure = _pathGeometry.Figures[part.Figure];

            var screenPoint = ToScreen(point.AsWpfPoint());

            // the first point is the start of the figure: what was the start becomes the end of a first segment
            if (index == 0)
            {
                figure.Segments.Insert(0, new LineSegment(figure.StartPoint, true));

                figure.StartPoint = screenPoint;
            }
            else
            {
                figure.Segments.Insert(index - 1, new LineSegment(screenPoint, true));
            }
        }

        AfterStructureChangeInPlace();

        _primaryVerticesLayer.SelectLocatable(vertex);

        return vertex;
    }

    /// <summary>
    /// Adds a vertex in the middle of the edge that starts at <paramref name="vertex"/> (the edge to the next vertex
    /// of its part; from a ring's last vertex, to its first), selects it and returns it. Null when no edge starts
    /// there (the last vertex of a line, a part of one point) or vertices cannot be added.
    /// </summary>
    public Locateable? InsertVertexAfter(Locateable vertex)
    {
        if (!CanInsertVertices || vertex is null || !_addresses.TryGetValue(vertex, out var address))
            return null;

        var part = _parts.IndexOf(address.Part);

        if (part < 0 || address.Part.Geometry.Points is not { } points || address.Index >= EdgeCount(address.Part))
            return null;

        var start = points[address.Index];

        var end = points[(address.Index + 1) % points.Count];

        var hit = new EdgeHit(part, address.Index, new Point(start.X, start.Y), new Point(end.X, end.Y), new Point(start.X, start.Y), 0);

        return InsertVertex(hit, hit.Middle);
    }

    /// <summary>The addresses of the vertices of <paramref name="part"/> from <paramref name="from"/> on, after one was added or removed there.</summary>
    private void Readdress(EditedPart part, int from)
    {
        for (int i = Math.Max(0, from); i < part.Vertices.Count; i++)
        {
            _addresses[part.Vertices[i]] = (part, i);
        }
    }

    // ---------------------------------------------------------------- trim and extend to an edge
    //
    // A line is made longer at an end until it meets an edge, or cut back to an edge it crosses. The edges are those
    // of the map (asked through RequestTrimExtendTargets: this layer does not know the map's layers) and the other
    // lines of the edited geometry itself. LineTrimExtend works the result out; here it is offered in the right-click
    // options and put into the geometry, each as one step of undo. Lines only: a ring has no end.

    /// <summary>
    /// Asked for what a line can be trimmed or extended to: the map's extent and the edges in it (Web Mercator), or
    /// null while they are not known. While it is not set, neither option is offered.
    /// </summary>
    public Func<(BoundingBox View, IReadOnlyList<(Point A, Point B)> Edges)?>? RequestTrimExtendTargets;

    /// <summary>
    /// Asked to show on the map what a trim or an extension would change while its option is offered: the points of
    /// the piece (Web Mercator) and whether it is taken away (true) or added. The map takes it away with the options.
    /// </summary>
    public Action<IReadOnlyList<Point>, bool>? RequestPreviewChange;

    // In map units (metres in Web Mercator): an edge this near an end is where the end already is.
    private const double TrimExtendTolerance = 1e-6;

    /// <summary>
    /// Where <paramref name="end"/> (the first or the last vertex of a line) goes when it is carried straight on to
    /// the first edge it meets inside the map's extent; null when it meets none there, it is not an end of a line,
    /// or the edges are not known.
    /// </summary>
    public LineExtension<Point>? FindExtension(Locateable end)
    {
        if (Options.IsMeasureMode || LineEndOf(end) is not { } address)
            return null;

        if (_parts[address.Part].Geometry.Points is not { Count: >= 2 } points || RequestTrimExtendTargets?.Invoke() is not { } targets)
            return null;

        var endSegment = address.IsFirst ? 0 : points.Count - 2;

        var edges = targets.Edges.Concat(OwnEdges(address.Part, endSegment));

        // no further than across the whole view
        var reach = Math.Sqrt(targets.View.Width * targets.View.Width + targets.View.Height * targets.View.Height);

        var extension = LineTrimExtend.Extend(points, address.IsFirst, edges, reach, TrimExtendTolerance);

        // an edge outside the view is not one the user can see the end go to
        return extension is not null && targets.View.Intersects(extension.To) ? extension : null;
    }

    /// <summary>Moves <paramref name="end"/> to where <paramref name="extension"/> says (one step of undo) and selects it. False when the end is not where the extension was worked out from any more.</summary>
    public bool TryExtendToEdge(Locateable end, LineExtension<Point> extension)
    {
        if (extension is null || LineEndOf(end) is null || end.X != extension.From.X || end.Y != extension.From.Y)
            return false;

        RecordUndoPoint();

        // as a typed coordinate moves a vertex: its point, the screen path and the labels follow in place
        end.MoveTo(extension.To.X, extension.To.Y);

        _primaryVerticesLayer.SelectLocatable(end);

        return true;
    }

    /// <summary>
    /// The line of <paramref name="hit"/> without the piece the hit is on, when that piece sticks out beyond an edge
    /// (it runs from a crossing with an edge to an end of the line); null otherwise, for a ring, or while the edges
    /// are not known. A crossing of the line with itself is not an edge here; another line of the same geometry is.
    /// </summary>
    public LineTrim<Point>? FindTrim(EdgeHit hit)
    {
        if (Options.IsMeasureMode || !CanInsertVertices || _webMercatorGeometry.IsRingBase())
            return null;

        if (hit.Part < 0 || hit.Part >= _parts.Count || _parts[hit.Part].Geometry.Points is not { Count: >= 2 } points || hit.Edge < 0 || hit.Edge > points.Count - 2)
            return null;

        if (RequestTrimExtendTargets?.Invoke() is not { } targets)
            return null;

        var dx = hit.End.X - hit.Start.X;
        var dy = hit.End.Y - hit.Start.Y;

        var lengthSquared = dx * dx + dy * dy;

        var fraction = lengthSquared == 0 ? 0 : ((hit.Point.X - hit.Start.X) * dx + (hit.Point.Y - hit.Start.Y) * dy) / lengthSquared;

        return LineTrimExtend.Trim(points, hit.Edge, fraction, targets.Edges.Concat(OwnEdges(hit.Part, null)), TrimExtendTolerance);
    }

    /// <summary>Puts the line of <paramref name="hit"/> as <paramref name="trim"/> leaves it (one step of undo) and selects its new end. False when the line is not there any more.</summary>
    public bool TryTrimToEdge(EdgeHit hit, LineTrim<Point> trim)
    {
        if (trim is null || !CanInsertVertices || _webMercatorGeometry.IsRingBase() || hit.Part < 0 || hit.Part >= _parts.Count || trim.Kept.Count < 2)
            return false;

        var kept = trim.Kept.Select(p => new Point(p.X, p.Y)).ToList();

        var changed = ChangeParts(new List<Geometry> { _parts[hit.Part].Geometry }, points =>
        {
            points.Clear();
            points.AddRange(kept);
        });

        if (!changed)
            return false;

        // the parts were built again, in the same order
        if (hit.Part < _parts.Count && _parts[hit.Part].Vertices is { Count: > 0 } vertices)
            _primaryVerticesLayer.SelectLocatable(vertices[trim.AtStart ? 0 : vertices.Count - 1]);

        return true;
    }

    /// <summary>
    /// The segments of the edited geometry a line of it can meet: every other part whole, and of
    /// <paramref name="part"/> itself, when <paramref name="endSegment"/> is given, the segments that are not that
    /// one or next to it (none of its own when it is null).
    /// </summary>
    private IEnumerable<(Point A, Point B)> OwnEdges(int part, int? endSegment)
    {
        for (int p = 0; p < _parts.Count; p++)
        {
            if (_parts[p].Geometry.Points is not { Count: >= 2 } points)
                continue;

            if (p == part && endSegment is null)
                continue;

            for (int i = 0; i + 1 < points.Count; i++)
            {
                if (p == part && Math.Abs(i - endSegment!.Value) <= 1)
                    continue;

                yield return (points[i], points[i + 1]);
            }
        }
    }

    // ---------------------------------------------------------------- split a line
    //
    // A line is cut in two at one of its inner vertices, or at a place on an edge. The two pieces stay in the edited
    // geometry as two lines (a single line becomes a multi-line), each with the place of the cut as an end, and are
    // edited on like any other part. What the pieces become when the edit is finished is the caller's business, so
    // it is offered only in an edit whose caller asked for it (CanSplit). LineSplit works the pieces out; here the
    // split is offered in the right-click options and put into the geometry, as one step of undo.

    /// <summary>
    /// True when the edit may cut a line in two: the caller then gets a geometry with more lines than it gave. Set
    /// by the map from what started the edit; false by default.
    /// </summary>
    public bool CanSplit
    {
        get => _canSplit;
        set
        {
            _canSplit = value;

            UpdatePieces();
        }
    }

    private bool _canSplit;

    /// <summary>The symbol of "split here" in the right-click options and on the position box.</summary>
    public const MahApps.Metro.IconPacks.PackIconMaterialKind SplitIcon = MahApps.Metro.IconPacks.PackIconMaterialKind.ArrowSplitVertical;

    private bool CanSplitLines =>CanSplit && !Options.IsMeasureMode && CanInsertVertices && !_webMercatorGeometry.IsRingBase();

    /// <summary>True when the line of <paramref name="vertex"/> can be cut in two there: an inner vertex of a line, in an edit that may split.</summary>
    public bool CanSplitAt(Locateable vertex)
    {
        if (!CanSplitLines || vertex is null || !_addresses.TryGetValue(vertex, out var address))
            return false;

        return address.Index > 0 && address.Index < (address.Part.Geometry.Points?.Count ?? 0) - 1;
    }

    /// <summary>
    /// Cuts the line of <paramref name="vertex"/> in two at that vertex (one step of undo) and selects the start
    /// of the second piece. The two sides stay parts of one feature, or, with <paramref name="intoFeatures"/>,
    /// become two features (EditableFeatureLayer.Pieces.cs).
    /// </summary>
    public bool TrySplitAt(Locateable vertex, bool intoFeatures = false)
    {
        if (!CanSplitAt(vertex) || !_addresses.TryGetValue(vertex, out var address))
            return false;

        return SplitPart(_parts.IndexOf(address.Part), LineSplit.AtVertex(address.Part.Geometry.Points, address.Index), intoFeatures);
    }

    /// <summary>True when the line of <paramref name="hit"/> can be cut in two on that edge, in an edit that may split.</summary>
    public bool CanSplitAt(EdgeHit hit)
        => CanSplitLines && hit.Part >= 0 && hit.Part < _parts.Count && SplitOf(hit) is not null;

    /// <summary>
    /// Cuts the line of <paramref name="hit"/> in two at the hit's point on its edge (one step of undo: the new
    /// point and the cut together) and selects the start of the second piece. Into parts of one feature, or,
    /// with <paramref name="intoFeatures"/>, into two features.
    /// </summary>
    public bool TrySplitAt(EdgeHit hit, bool intoFeatures = false)
    {
        if (!CanSplitLines || hit.Part < 0 || hit.Part >= _parts.Count)
            return false;

        return SplitPart(hit.Part, SplitOf(hit), intoFeatures);
    }

    private LineSplitResult<Point>? SplitOf(EdgeHit hit)
        => _parts[hit.Part].Geometry.Points is { } points
            ? LineSplit.AtPoint(points, hit.Edge, hit.Point, TrimExtendTolerance)
            : null;

    private bool SplitPart(int partIndex, LineSplitResult<Point>? split, bool intoFeatures)
    {
        if (split is null || partIndex < 0 || partIndex >= _parts.Count)
            return false;

        var srid = _webMercatorGeometry.Srid;

        var first = Geometry.Create(split.First.ToList(), GeometryType.LineString, srid);
        var second = Geometry.Create(split.Second.ToList(), GeometryType.LineString, srid);

        var whole = _parts[partIndex].Geometry;

        RecordUndoPoint();

        if (ReferenceEquals(whole, _webMercatorGeometry))
        {
            // a single line: the two pieces are the lines of a multi-line
            _webMercatorGeometry = Geometry.Create(new List<Geometry> { first, second }, GeometryType.MultiLineString, srid);
        }
        else if (_webMercatorGeometry.Geometries is { } lines && lines.IndexOf(whole) is var at && at >= 0)
        {
            lines[at] = first;
            lines.Insert(at + 1, second);
        }
        else
        {
            // nothing was changed: the step kept for undo is not one
            _undo.RemoveAt(_undo.Count - 1);

            return false;
        }

        // before the parts are built again: the two halves take the place of the part in the features
        FeaturesAfterCut(partIndex, intoFeatures, firstIsLonger: LengthOf(first.Points) >= LengthOf(second.Points));

        MakePathGeometry();

        ReconstructLocateables();

        RequestRefresh?.Invoke(this);

        // the parts were built again, in the order of the lines: the second piece follows the first
        if (partIndex + 1 < _parts.Count && _parts[partIndex + 1].Vertices is { Count: > 0 } vertices)
            _primaryVerticesLayer.SelectLocatable(vertices[0]);

        return true;
    }

    // ---------------------------------------------------------------- a vertex placed along its line
    //
    // A vertex that lies on the straight line between its two neighbours (one just added to an edge, for example)
    // can be put at a distance along that edge, or along the whole line, without changing the line's shape. This
    // layer says where the vertex is and moves it; the distance is typed and worked out elsewhere (it asks for that
    // through RequestPositionOnLine: it does not know the map's controls).

    /// <summary>
    /// Asked to let the user place <paramref name="vertex"/> by a distance along its line: after "Add point" in the
    /// right-click options of an edge, and by "Position on line" in the options of a vertex. While it is not set,
    /// neither happens.
    /// </summary>
    public Action<Locateable>? RequestPositionOnLine;

    // In map units: a vertex this near the straight line between its neighbours is on it.
    private const double StraightLineTolerance = 1e-3;

    /// <summary>
    /// The vertices before and after <paramref name="vertex"/> in its line or ring, as copies; null when it has not
    /// both (an end of a line, a part of fewer than three points) or the edit cannot have vertices placed.
    /// </summary>
    public (Point Previous, Point Next)? GetNeighbours(Locateable vertex)
    {
        if (Options.IsMeasureMode || !CanInsertVertices || vertex is null || !_addresses.TryGetValue(vertex, out var address))
            return null;

        if (address.Part.Geometry.Points is not { Count: >= 3 } points)
            return null;

        var isRing = _webMercatorGeometry.IsRingBase();

        if (!isRing && (address.Index == 0 || address.Index == points.Count - 1))
            return null;

        var previous = points[(address.Index - 1 + points.Count) % points.Count];
        var next = points[(address.Index + 1) % points.Count];

        return (new Point(previous.X, previous.Y), new Point(next.X, next.Y));
    }

    /// <summary>True when <paramref name="vertex"/> has two neighbours that are apart and lies on the straight line between them.</summary>
    public bool IsOnStraightLine(Locateable vertex)
    {
        if (GetNeighbours(vertex) is not { } around)
            return false;

        if (Distance(around.Previous, around.Next) <= StraightLineTolerance)
            return false;

        var at = new Point(vertex.X, vertex.Y);

        var nearest = NearestOnSegment(around.Previous, around.Next, at);

        return Distance(nearest, at) <= StraightLineTolerance &&
               Distance(nearest, around.Previous) > 0 && Distance(nearest, around.Next) > 0;
    }

    /// <summary>
    /// The line of <paramref name="vertex"/> without that vertex, as copies, and the segment of it the vertex is on
    /// (from point <c>Segment</c> to the next one); null when the vertex is not an inner vertex of a line (a ring has
    /// no first point to measure from).
    /// </summary>
    public (IReadOnlyList<Point> Line, int Segment)? GetLineWithout(Locateable vertex)
    {
        if (_webMercatorGeometry.IsRingBase() || GetNeighbours(vertex) is null || !_addresses.TryGetValue(vertex, out var address))
            return null;

        var points = address.Part.Geometry.Points;

        var line = new List<Point>(points.Count - 1);

        for (int i = 0; i < points.Count; i++)
        {
            if (i != address.Index)
                line.Add(new Point(points[i].X, points[i].Y));
        }

        return (line, address.Index - 1);
    }

    /// <summary>
    /// Moves <paramref name="vertex"/> to <paramref name="at"/> (Web Mercator), a place between its two neighbours
    /// (one step of undo), and selects it. False when it has not two neighbours, or the place is one of them.
    /// </summary>
    public bool TryPlaceBetweenNeighbours(Locateable vertex, Point at)
    {
        if (at is null || at.IsNaN() || GetNeighbours(vertex) is not { } around)
            return false;

        if (Distance(at, around.Previous) <= TrimExtendTolerance || Distance(at, around.Next) <= TrimExtendTolerance)
            return false;

        RecordUndoPoint();

        // as a typed coordinate moves a vertex: its point, the screen path and the labels follow in place
        vertex.MoveTo(at.X, at.Y);

        _primaryVerticesLayer.SelectLocatable(vertex);

        return true;
    }

    /// <summary>
    /// Takes <paramref name="vertex"/> out of its line and puts it at <paramref name="at"/> (Web Mercator) on
    /// segment <paramref name="segment"/> of the line without it (<see cref="GetLineWithout"/>), as one step of
    /// undo. Returns the vertex at the new place, selected (the same one when it stays on its segment), or null when
    /// it cannot be placed there.
    /// </summary>
    public Locateable? TryPlaceOnLine(Locateable vertex, int segment, Point at)
    {
        if (at is null || at.IsNaN() || GetLineWithout(vertex) is not { } without || segment < 0 || segment > without.Line.Count - 2)
            return null;

        if (segment == without.Segment)
            return TryPlaceBetweenNeighbours(vertex, at) ? vertex : null;

        if (Distance(at, without.Line[segment]) <= TrimExtendTolerance || Distance(at, without.Line[segment + 1]) <= TrimExtendTolerance)
            return null;

        if (!_addresses.TryGetValue(vertex, out var address))
            return null;

        var part = _parts.IndexOf(address.Part);

        var index = address.Index;

        var changed = ChangeParts(new List<Geometry> { address.Part.Geometry }, points =>
        {
            points.RemoveAt(index);
            points.Insert(segment + 1, new Point(at.X, at.Y));
        });

        // the parts were built again, in the same order
        if (!changed || part < 0 || part >= _parts.Count || segment + 1 >= _parts[part].Vertices.Count)
            return null;

        var placed = _parts[part].Vertices[segment + 1];

        _primaryVerticesLayer.SelectLocatable(placed);

        return placed;
    }

    // ---------------------------------------------------------------- undo and redo (step 8, decided 2026-11-28)
    //
    // Before each change the user makes, the geometry as it is is kept; undo puts it back and keeps the present one
    // for redo. One step is one whole change: a vertex drag, an insert (with the drag of the inserted vertex), a
    // delete, a typed coordinate, a placed point. While drawing, the history covers the points of the part being
    // drawn; finishing a part starts it again. Finishing or cancelling ends the layer and its history.

    private const int MaxUndoSteps = 100;

    private readonly List<Geometry> _undo = new();

    private readonly List<Geometry> _redo = new();

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>Keeps the geometry as it is now, before a change: one step of undo. Whatever could be redone is dropped.</summary>
    public void RecordUndoPoint()
    {
        if (_webMercatorGeometry is null)
            return;

        var snapshot = _webMercatorGeometry.Clone();

        _undo.Add(snapshot);

        // which feature each part is in goes back with the geometry
        RememberPieces(snapshot);

        if (_undo.Count > MaxUndoSteps)
            _undo.RemoveAt(0);

        _redo.Clear();
    }

    public bool TryUndo() => TryRestore(_undo, _redo);

    public bool TryRedo() => TryRestore(_redo, _undo);

    private void ClearUndoHistory()
    {
        _undo.Clear();
        _redo.Clear();
    }

    private bool TryRestore(List<Geometry> from, List<Geometry> to)
    {
        if (from.Count == 0 || _webMercatorGeometry is null)
            return false;

        var selected = _primaryVerticesLayer.FindSelectedLocatableIndex();

        var current = _webMercatorGeometry.Clone();

        to.Add(current);

        RememberPieces(current);

        _webMercatorGeometry = from[from.Count - 1];

        from.RemoveAt(from.Count - 1);

        RecallPieces(_webMercatorGeometry);

        // built again from the geometry put back; the map follows through the collection changes
        MakePathGeometry();

        ReconstructLocateables();

        UpdateRubberBand();

        var count = _primaryVerticesLayer.Items.Count;

        if (count > 0)
            SelectPoint(Math.Max(0, Math.Min(selected, count - 1)));

        return true;
    }

    /// <summary>
    /// Removes the last placed vertex of the part being drawn (Backspace while drawing). False when that part has
    /// fewer than two vertices: the sketch is then cancelled by the map instead. A sketch only.
    /// </summary>
    public bool TryRemoveLastPlacedVertex()
    {
        if (!Options.IsNewDrawing || _parts.Count == 0)
            return false;

        var part = _parts[_parts.Count - 1];

        if (part.Geometry.Points is not { Count: >= 2 } points || part.Vertices.Count != points.Count)
            return false;

        var index = points.Count - 1;

        var vertex = part.Vertices[index];

        RecordUndoPoint();

        points.RemoveAt(index);

        part.Vertices.RemoveAt(index);

        _addresses.Remove(vertex);

        _primaryVerticesLayer.Items.Remove(vertex);

        vertex.Detach();

        if (part.Figure < _pathGeometry.Figures.Count && _pathGeometry.Figures[part.Figure].Segments is { Count: > 0 } segments)
            segments.RemoveAt(segments.Count - 1);

        AfterStructureChangeInPlace();

        UpdateRubberBand();

        return true;
    }

    /// <summary>The place of the vertex at <paramref name="index"/> of <paramref name="part"/> among all vertices of the geometry.</summary>
    private int FlatIndex(EditedPart part, int index)
    {
        var before = 0;

        foreach (var other in _parts)
        {
            if (ReferenceEquals(other, part))
                break;

            before += other.Vertices.Count;
        }

        return before + index;
    }

    /// <summary>What follows a vertex added or removed in place: the labels, the measures and the notifications.</summary>
    private void AfterStructureChangeInPlace()
    {
        InvalidateMeasures();

        UpdateEdgeLabels();

        HasChanges = true;

        LocateablesReconstructed?.Invoke();

        OnGeometryChanged?.Invoke();
    }

    /// <summary>A point of the screen path (in the path's own units) as a map point (Web Mercator).</summary>
    private Point PathToMap(WpfPoint pathPoint)
    {
        var map = _toScreen.Inverse?.Transform(pathPoint) ?? new WpfPoint(double.NaN, double.NaN);

        return new Point(map.X, map.Y);
    }

    private static double Distance(IPoint first, IPoint second)
        => Math.Sqrt((first.X - second.X) * (first.X - second.X) + (first.Y - second.Y) * (first.Y - second.Y));

    private static Point NearestOnSegment(IPoint start, IPoint end, IPoint point)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;

        var lengthSquared = dx * dx + dy * dy;

        var t = lengthSquared == 0 ? 0 : ((point.X - start.X) * dx + (point.Y - start.Y) * dy) / lengthSquared;

        t = Math.Max(0, Math.Min(1, t));

        return new Point(start.X + t * dx, start.Y + t * dy);
    }

    /// <summary>
    /// Deletes <paramref name="vertex"/> from its part. False when it is not a vertex of the geometry or the part
    /// cannot lose a point (a line of two points, a ring of three).
    /// </summary>
    private bool TryDeleteVertex(Locateable vertex)
    {
        if (!_addresses.TryGetValue(vertex, out var address))
            return false;

        var points = address.Part.Geometry.Points;

        var minimumPoints = _webMercatorGeometry.IsRingBase() ? 3 : 2;

        if (points is null || points.Count <= minimumPoints || address.Index >= points.Count)
            return false;

        RecordUndoPoint();

        var part = address.Part;

        var index = address.Index;

        // by its place in the part: another vertex at the same coordinates is another point; in place, as an insert
        points.RemoveAt(index);

        // the next vertex becomes the first of its part
        if (index == 0 && part.Vertices.Count > 1 && part.Vertices[1].CreatedElement is VertexHandle next)
            next.IsFirst = true;

        part.Vertices.RemoveAt(index);

        _addresses.Remove(vertex);

        Readdress(part, index);

        _primaryVerticesLayer.Items.Remove(vertex);

        _primaryVerticesLabelLayer.Remove(vertex.Id);

        vertex.Detach();

        if (part.Figure < _pathGeometry.Figures.Count)
        {
            var figure = _pathGeometry.Figures[part.Figure];

            // the first point is the start of the figure: the next point takes its place
            if (index == 0)
            {
                if (figure.Segments.Count > 0 && figure.Segments[0] is LineSegment first)
                {
                    figure.StartPoint = first.Point;

                    figure.Segments.RemoveAt(0);
                }
            }
            else if (index - 1 < figure.Segments.Count)
            {
                figure.Segments.RemoveAt(index - 1);
            }
        }

        AfterStructureChangeInPlace();

        return true;
    }

    /// <summary>Puts the point of the screen path that stands for the vertex at <paramref name="index"/> where the vertex is now.</summary>
    private void UpdatePathPoint(EditedPart part, int index, Locateable vertex)
    {
        if (part.Figure >= _pathGeometry.Figures.Count)
            return;

        var figure = _pathGeometry.Figures[part.Figure];

        var screenPoint = ToScreen(new WpfPoint(vertex.X, vertex.Y));

        // the first point of a part is the start of its figure, every other one the end of a segment
        if (index == 0)
        {
            figure.StartPoint = screenPoint;
        }
        else if (index - 1 < figure.Segments.Count && figure.Segments[index - 1] is LineSegment segment)
        {
            segment.Point = screenPoint;
        }

        // and the same point of the band, when the part is highlighted
        if (_highlightFigures.TryGetValue(part.Geometry, out var band))
        {
            if (index == 0)
                band.StartPoint = screenPoint;

            else if (index - 1 < band.Segments.Count && band.Segments[index - 1] is LineSegment bandSegment)
                bandSegment.Point = screenPoint;
        }
    }

    //probably this method can be better
    private Locateable? AddVertex(Point webMercatorPoint, Geometry geometry, RecursiveCollection<Locateable> primaryCollection)
    {
        if (geometry.Points != null)
        {
            //var point = this.ToScreen(webMercatorPoint.AsWpfPoint());

            var locateable = ToPrimaryLocateable(webMercatorPoint);

            //geometry.Points.Count > 0, is to see if it is not going to add first point of a new part
            if (geometry.Points.Count > 0 && geometry.Points.Last().AreExactlyTheSame(webMercatorPoint) == true)
                return null;

            RecordUndoPoint();

            geometry.InsertLastPoint(webMercatorPoint);

            primaryCollection.Values.Add(locateable);

            var part = _parts.FirstOrDefault(p => ReferenceEquals(p.Geometry, geometry));

            if (part is not null)
                _addresses[locateable] = (part, geometry.Points.Count - 1);

            InvalidateMeasures();

            // among the vertices of all parts, at the end of its own part: the items are in the order of the
            // geometry's points (a vertex is selected by its place in that order). The end of the list only when
            // the part is the last one, as it always is while a sketch is drawn.
            if (part is not null)
                _primaryVerticesLayer.Items.Insert(FlatIndex(part, geometry.Points.Count - 1), locateable);
            else
                _primaryVerticesLayer.Items.Add(locateable);

            // Update path geometry to reflect the new point immediately
            MakePathGeometry();

            if (geometry.Points.Count > 1 && Options.IsEdgeLabelVisible)
            {
                _edgeLabelLayer.Items.Add(ToEdgeLengthLocatable(geometry.Points[geometry.Points.Count - 2], webMercatorPoint));

                // added outside UpdateEdgeLabels: the next vertex move builds the labels again
                _edgeLabelsInSync = false;
            }

            UpdateRubberBand();

            // Incremental add bypasses ReconstructLocateables, so notify here.
            OnGeometryChanged?.Invoke();

            return locateable;
        }
        else
        {
            return AddVertex(webMercatorPoint, geometry.Geometries.Last(), primaryCollection.Collections.Last());
        }
    }

    private Locateable ToEdgeLengthLocatable(Point first, Point second)
    {
        var edge = new LineSegment<Point>(first, second);

        var label = new EdgeLabel { X = edge.Middle.X, Y = edge.Middle.Y, Text = EdgeLengthLabel(first, second), Start = first, End = second };

        // made when the label goes on the map, with the text it has then
        label.CreateElement = () => new RectangleLabelMarker(label.Text);

        return label;
    }

    /// <summary>The label of an edge: its text is kept here, so it can change before the label's control is made.</summary>
    private sealed class EdgeLabel : Locateable
    {
        public EdgeLabel() : base(AnchorFunctionHandlers.BottomCenter)
        {
        }

        public string Text = string.Empty;

        // the points of the geometry the edge runs between (moved in place with their vertices)
        public Point Start = null!;

        public Point End = null!;

        public double ScreenLength(Func<double, double> screenToMap)
        {
            var onePixel = screenToMap(1);

            if (Start is null || End is null || !(onePixel > 0))
                return double.PositiveInfinity;

            return Math.Sqrt((End.X - Start.X) * (End.X - Start.X) + (End.Y - Start.Y) * (End.Y - Start.Y)) / onePixel;
        }
    }

    private static string EdgeLengthLabel(Point first, Point second)
        => SpatialUtility.GetLengthLabel(new LineSegment<Point>(first, second), p => MapProjects.WebMercatorToGeodeticWgs84(p));

    #endregion


    #region Measures

    // The measure properties below are read together after every change (the measure panel binds to them). The
    // geometry is transformed once per change for all of them, not once per property.
    private Geometry? _wgs84ForMeasures;

    private Geometry? _utmForMeasures;

    private void InvalidateMeasures()
    {
        _wgs84ForMeasures = null;

        _utmForMeasures = null;
    }

    private Geometry Wgs84ForMeasures() => _wgs84ForMeasures ??= GetGeodeticWgs84Geometry();

    private Geometry UtmForMeasures() => _utmForMeasures ??= ToUtm(Wgs84ForMeasures());


    public double MeasureValue => SpatialUtility.GetEllipsoidMeasure(_webMercatorGeometry, MapProjects.WebMercatorToGeodeticWgs84);

    public string MeasureLabel => SpatialUtility.GetEllipsoidMeasureLabel(_webMercatorGeometry, MapProjects.WebMercatorToGeodeticWgs84);

    public string AreaLabel => UnitHelper.GetAreaLabel(SpatialUtility.GetEllipsoidalArea(_webMercatorGeometry, MapProjects.WebMercatorToGeodeticWgs84));

    public string LengthLabel => UnitHelper.GetLengthLabel(Wgs84ForMeasures().GetEllipsoidalLength(/*MapProjects.WebMercatorToGeodeticWgs84*/));


    public double ScaleFactor => MapProjects.CalculateUTMScaleFactor(Wgs84ForMeasures().GetCentroidPlus().AsPoint());


    public double EuclideanLengthInUtm => UtmForMeasures().GetEuclideanLength();

    public double EuclideanLengthInUtm_Refined => EuclideanLengthInUtm * (1.0 / ScaleFactor) * (1.0 + Height / WebMercatorUtility.EarthRadius);

    public double SphericalLength => Wgs84ForMeasures().GetSphericalLength();

    public double EllipsoidalLength => Wgs84ForMeasures().GetEllipsoidalLength();

    public double GroundLength => EllipsoidalLength * (1.0 + Height / WebMercatorUtility.EarthRadius);


    public double EuclideanArea => UtmForMeasures().EuclideanArea;

    public double EllipsoidalArea => SpatialUtility.GetEllipsoidalArea(Wgs84ForMeasures());

    public double AuthalicSphereArea => SpatialUtility.GetAreaOnAuthalicSphere(Wgs84ForMeasures());

    public double KarneyArea => SpatialUtility.GetKarneyArea(Wgs84ForMeasures());

    //public double GroundArea => EllipsoidalArea * (1.0 + 2 * Height / WebMercatorUtility.EarthRadius);
    public double GroundArea => SpatialUtility.GetGroundArea(Wgs84ForMeasures(), Height);

    #endregion


    #region Public Methods

    public Geometry GetGeodeticWgs84Geometry() => _webMercatorGeometry.Transform(MapProjects.WebMercatorToGeodeticWgs84, SridHelper.GeodeticWGS84);

    public Geometry GetUtmGeometry() => ToUtm(GetGeodeticWgs84Geometry());

    private static Geometry ToUtm(Geometry geography)
    {
        var boundary = geography.GetBoundingBox();

        var zone = MapProjects.FindUtmZone(boundary.MiddleBottom.X);

        return geography.Transform(p => MapProjects.GeodeticToUTM(p, Ellipsoids.WGS84, zone, boundary.YMin > 0), SridHelper.GetUtmSrid(zone));
    }

    public bool HasAnyPoint() => _webMercatorGeometry != null && _webMercatorGeometry.HasAnyPoint();

    public Path GetPath(Transform transform)
    {
        _toScreen = transform;

        MakePathGeometry();

        UpdateRubberBand();

        return _feature;
    }

    public SpecialPointLayer GetVertices() => _primaryVerticesLayer;

    /// <summary>
    /// The edge labels and the label of the whole. They are kept between calls (the map asks for them on every pan
    /// and zoom), so a label the user dragged stays where it was put; they are built only when they are not up to date.
    /// </summary>
    public SpecialPointLayer GetEdgeLengths()
    {
        if (!_edgeLabelsInSync)
            UpdateEdgeLabels();

        return _edgeLabelLayer;
    }

    public SpecialPointLayer GetPrimaryVerticesLabels() => _primaryVerticesLabelLayer;

    /// <summary>
    /// The placed vertices of the part being drawn, in order (Web Mercator). The vertex that follows the mouse is not
    /// among them: it exists only in the screen path until it is clicked.
    /// </summary>
    public IReadOnlyList<Point> GetCurrentPartPoints()
        => _webMercatorGeometry?.GetLastPart() is { } points ? points : Array.Empty<Point>();

    /// <summary>The points of every line and ring of the geometry as they are now (Web Mercator), in the order of its parts: the lists themselves, not copies.</summary>
    public IReadOnlyList<IReadOnlyList<Point>> GetPartsPoints()
        => _parts.Where(p => p.Geometry.Points is not null).Select(p => (IReadOnlyList<Point>)p.Geometry.Points).ToList();

    /// <summary>
    /// The vertices around <paramref name="vertex"/> in its part, as points (Web Mercator): the one before it and
    /// the one before that, the one after it and the one after that. A ring goes round; a line stops at its ends.
    /// Null where there is none, and never the vertex itself.
    /// </summary>
    public (Point? BeforePrevious, Point? Previous, Point? Next, Point? AfterNext) GetVertexNeighbours(Locateable vertex)
    {
        var isRing = _webMercatorGeometry?.IsRingBase() == true;

        foreach (var part in GetPartsLocateables())
        {
            var index = part.IndexOf(vertex);

            if (index >= 0)
                return NeighboursOf(part.Select(l => new Point(l.X, l.Y)).ToList(), index, isRing);
        }

        return (null, null, null, null);
    }

    /// <summary>
    /// The points around the one at <paramref name="index"/> in <paramref name="points"/>: the one before it and the
    /// one before that, the one after it and the one after that. A ring goes round; a line stops at its ends. Null
    /// where there is none, and never the point itself.
    /// </summary>
    public static (Point? BeforePrevious, Point? Previous, Point? Next, Point? AfterNext) NeighboursOf(IReadOnlyList<Point> points, int index, bool isRing)
    {
        if (points is null || index < 0 || index >= points.Count)
            return (null, null, null, null);

        Point? At(int offset)
        {
            var i = index + offset;

            if (isRing)
                i = ((i % points.Count) + points.Count) % points.Count;

            // going round a small ring comes back to the point itself: not a neighbour
            if (i < 0 || i >= points.Count || i == index)
                return null;

            return new Point(points[i].X, points[i].Y);
        }

        return (At(-2), At(-1), At(1), At(2));
    }

    public Geometry GetLastGeometry()
    {
        if (_webMercatorGeometry.Type == GeometryType.MultiPolygon)
        {
            var rings = _webMercatorGeometry.Geometries?.SelectMany(g => g.Geometries).ToList();

            // should not fixOrientation is false to prevent early ring orientation change base on e.g. 3 points
            return Geometry<Point>.CreatePolygonOrMultiPolygon(rings, _webMercatorGeometry.Srid, fixOrientation: false);
        }

        return _webMercatorGeometry;
    }

    /// <summary>
    /// The geometry as it is being edited: the same object, with its parts and rings in the order the vertices are
    /// kept in. For reading only; what is shown beside the map (the coordinate grid) addresses the layer by it.
    /// </summary>
    public Geometry GetCurrentGeometry() => _webMercatorGeometry;

    /// <summary>
    /// The geometry as it would be saved: a polygon's rings turned the right way round. A copy when a ring could be
    /// turned, so the geometry being edited keeps the order of its points (its vertices are addressed by that order);
    /// the edited geometry itself is turned only when the edit is finished (<see cref="FinishEditing"/>).
    /// </summary>
    public Geometry GetFinalFixedGeometry()
    {
        var result = GetLastGeometry();

        if (result.IsRingBase())
        {
            result = result.Clone();

            result.FixPolygonRingOrientations();
        }

        return result;
    }

    public Locateable? AddVertex(Point webMercatorPoint)
    {
        return AddVertex(webMercatorPoint, _webMercatorGeometry, _vertices);
    }

    /// <summary>
    /// Adds a vertex to a specific part by part index
    /// </summary>
    /// <param name="webMercatorPoint">The point to add (in Web Mercator coordinates)</param>
    /// <param name="partIndex">The index of the part to add the vertex to</param>
    /// <returns>The newly created Locateable instance, or null if addition failed</returns>
    public Locateable? AddVertexToPart(Point webMercatorPoint, int? polygonIndex, int partIndex)
    {
        if (_webMercatorGeometry.Points != null)
        {
            return AddVertex(webMercatorPoint, _webMercatorGeometry, _vertices);
        }
        else if (polygonIndex >= 0)
        {
            return AddVertex(webMercatorPoint,
                            _webMercatorGeometry.Geometries[polygonIndex.Value].Geometries[partIndex],
                            _vertices.Collections[polygonIndex.Value].Collections[partIndex]);
        }
        else
        {
            return AddVertex(webMercatorPoint, _webMercatorGeometry.Geometries[partIndex], _vertices.Collections[partIndex]);
        }


        //if (_webMercatorGeometry == null)
        //    return null;

        //// Single-part geometry
        //if (_webMercatorGeometry.Points != null)
        //{
        //    if (partIndex != 0)
        //        return null;

        //    // Check if point already exists (avoid duplicates)
        //    if (_webMercatorGeometry.Points.Count > 0)
        //    {
        //        if (_webMercatorGeometry.Points.Last().AreExactlyTheSame(webMercatorPoint))
        //            return null;
        //    }

        //    // Directly add the point to the geometry
        //    _webMercatorGeometry.InsertLastPoint(webMercatorPoint);

        //}

        //// Multi-part geometry
        //if (_webMercatorGeometry.Geometries != null)
        //{
        //    if (partIndex < 0 || partIndex >= _webMercatorGeometry.Geometries.Count)
        //        return null;

        //    // Get the target part geometry
        //    var targetPart = _webMercatorGeometry.Type == GeometryType.MultiPolygon ?
        //                        _webMercatorGeometry?.Geometries[polygonIndex ?? 0]?.Geometries?[partIndex] :
        //                        _webMercatorGeometry.Geometries[partIndex];

        //    if (targetPart == null)
        //        return null;

        //    // Check if point already exists (avoid duplicates)
        //    if (targetPart.Points != null && targetPart.Points.Count > 0)
        //    {
        //        if (targetPart.Points.Last().AreExactlyTheSame(webMercatorPoint))
        //            return null;
        //    }

        //    // Directly add the point to the target part's geometry
        //    targetPart.InsertLastPoint(webMercatorPoint);

        //}

        //// Update path geometry
        //MakePathGeometry();

        //// Reconstruct locateables to sync with the updated geometry
        //// This ensures LocateablesReconstructed event fires and ViewModel gets updated
        //ReconstructLocateables();

        //// Find and return the newly created Locateable
        //var locateables = GetLocateablesForPart(polygonIndex, partIndex);

        //if (locateables.Count > 0)
        //{
        //    // Return the last point (the one we just added)
        //    return locateables[locateables.Count - 1];
        //}

        //return null;
    }

    /// <summary>The free end of the dashed segment of a sketch, or null when there is none.</summary>
    public Point? RubberBandEnd => _rubberPointer;

    /// <summary>Where the pointer is while a sketch is drawn: the end of the dashed segment from the last placed vertex.</summary>
    public void AddSemiVertex(Point webMercatorPoint)
    {
        _rubberPointer = new Point(webMercatorPoint.X, webMercatorPoint.Y);

        UpdateRubberBand();
    }

    public void UpdateLastSemiVertexLocation(Point newMercatorPoint) => AddSemiVertex(newMercatorPoint);

    public void FinishEditing()
    {
        RemoveMapOptions();

        _webMercatorGeometry.ClearEmptyGeometries();

        // only now, when nothing is addressed by the order of the points any more
        if (_webMercatorGeometry.IsRingBase())
            _webMercatorGeometry.FixPolygonRingOrientations();

        RequestFinishEditing?.Invoke(_webMercatorGeometry);
    }

    public void CancelEditing()
    {
        RemoveMapOptions();

        _edgeLabelLayer.Items.Clear();

        RequestCancelEditing?.Invoke(this);
    }

    private void GoToPreviousPoint() => _primaryVerticesLayer.SelectPreviousLocatable();

    private void GoToNextPoint() => _primaryVerticesLayer.SelectNextLocatable();

    public void TryDeleteCurrentPoint()
    {
        var locateable = _primaryVerticesLayer.FindSelectedLocatable();

        if (locateable == null)
            return;

        var index = _primaryVerticesLayer.FindSelectedLocatableIndex();

        // the selected vertex itself, in whatever part it is; when nothing is deleted (a line of two points, a
        // ring of three) the selection stays where it is
        if (!TryDeleteVertex(locateable))
            return;

        SelectPoint(Math.Max(0, index - 1));
    }

    private void ZoomToCurrentPoint()
    {
        var currentPoint = _primaryVerticesLayer.FindSelectedLocatable();

        if (currentPoint == null)
            return;

        RequestZoomToPoint?.Invoke(new Point(currentPoint.X, currentPoint.Y));
    }

    private void PanToCurrentPoint()
    {
        var currentPoint = _primaryVerticesLayer.FindSelectedLocatable();

        if (currentPoint == null)
            return;

        RequestPanToPoint?.Invoke(new Point(currentPoint.X, currentPoint.Y));
    }

    private void CopyCurrentPointCoordinateToClipboard(CoordinateDisplayMode mode)
    {
        var currentPoint = _primaryVerticesLayer.FindSelectedLocatable();

        if (currentPoint == null)
            return;

        Point point = new(currentPoint.X, currentPoint.Y);

        var mapSettings = RequestGetMapSettings?.Invoke() ?? MapSettings.Default;

        var options = CopyCoordinateOptions.Create(mapSettings.Clipboard_LatLongPrecision, mapSettings.Clipboard_XyPrecision);

        ClipboardHelper.CopyToClipboard(point, mode, options, mapSettings.Clipboard_IsLatitudeFirst/*null, null, null, null*/);

        //var format = CoordinateHelper.Format(point, mode, thousandSeparator: false, null, null, null, null);

        //if (mode == CoordinateDisplayMode.GeodeticDms || mode == CoordinateDisplayMode.GeodeticDecimal)
        //{
        //    Clipboard.SetDataObject($"{format.y};{format.x}");
        //}
        //else
        //{
        //    Clipboard.SetDataObject($"{format.x};{format.y}");
        //}

        //switch (spatialReferenceType)
        //{
        //    case CoordinateDisplayMode.UTM:
        //        var geodetic = MapProjects.WebMercatorToGeodeticWgs84(point);
        //        point = MapProjects.GeodeticToUTM(geodetic, geodetic.Y > 0);
        //        Clipboard.SetDataObject($"{point.X:#.##};{point.Y:#.##}");
        //        break;

        //    case CoordinateDisplayMode.WebMercator:
        //        Clipboard.SetDataObject($"{point.X:#.##};{point.Y:#.##}");
        //        break;

        //    case CoordinateDisplayMode.Geodetic:
        //    case CoordinateDisplayMode.None:
        //        point = MapProjects.WebMercatorToGeodeticWgs84(point);
        //        Clipboard.SetDataObject($"{point.Y:#.#####};{point.X:#.#####}");
        //        break;
        //    case CoordinateDisplayMode.AlbersEqualAreaConic:
        //    case CoordinateDisplayMode.CylindricalEqualArea:
        //    case CoordinateDisplayMode.LambertConformalConic:
        //    case CoordinateDisplayMode.Mercator:
        //    case CoordinateDisplayMode.TransverseMercator:
        //    default:
        //        throw new NotImplementedException("EditableFeatureLayer > CopyCurrentPointCoordinateToClipboard > unknown srs");
        //}

        //var geodetic = MapProjects.WebMercatorToGeodeticWgs84(new Point(currentPoint.X, currentPoint.Y));

        //Clipboard.SetDataObject($"{geodetic.X.ToString("n4")},{geodetic.Y.ToString("n4")}");

        //Clipboard.SetDataObject($"{point.X:n4};{point.Y:n4}");
    }

    private void DeleteCurrentPart()
    {
        var currentPoint = _primaryVerticesLayer.FindSelectedLocatable();

        if (currentPoint == null)
            return;

        RecordUndoPoint();

        _webMercatorGeometry.TryRemoveEntireRingOrLineString(currentPoint.X, currentPoint.Y);

        ReconstructLocateables();

        RequestRefresh?.Invoke(this);
    }

    private void ZoomToCurrentPart()
    {
        var currentPoint = _primaryVerticesLayer.FindSelectedLocatable();

        if (currentPoint == null)
            return;

        var part = _webMercatorGeometry.GetRingOrLineStringPassingPoint(currentPoint.X, currentPoint.Y);

        RequestZoomToGeometry?.Invoke(part);
    }

    private void PanToCurrentPart()
    {
        var currentPoint = _primaryVerticesLayer.FindSelectedLocatable();

        if (currentPoint == null)
            return;

        var part = _webMercatorGeometry.GetRingOrLineStringPassingPoint(currentPoint.X, currentPoint.Y);

        if (part == null)
            return;

        RequestPanToPoint?.Invoke(part.GetBoundingBox().Center);
    }

    // Flattens _vertices into the ordered list of parts (each part = its primary vertices).
    private List<List<Locateable>> GetPartsLocateables()
    {
        var result = new List<List<Locateable>>();

        if (_vertices != null)
            CollectParts(_vertices, result);

        return result;
    }

    private static void CollectParts(RecursiveCollection<Locateable> node, List<List<Locateable>> result)
    {
        if (node.Collections == null)
        {
            if (node.Values != null)
                result.Add(node.Values);
        }
        else
        {
            foreach (var child in node.Collections)
                CollectParts(child, result);
        }
    }

    private int FindCurrentPartIndex()
    {
        var selected = _primaryVerticesLayer.FindSelectedLocatable();

        if (selected == null)
            return -1;

        var parts = GetPartsLocateables();

        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i].Contains(selected))
                return i;
        }

        return -1;
    }

    private void GoToPart(int partIndex)
    {
        var parts = GetPartsLocateables();

        if (partIndex < 0 || partIndex >= parts.Count)
            return;

        var part = parts[partIndex];

        if (part.Count == 0)
            return;

        // Selecting the first vertex of the part makes it the "current part" for delete/zoom/measure.
        _primaryVerticesLayer.SelectLocatable(part[0]);
    }

    private void GoToPreviousPart()
    {
        var count = GetPartsLocateables().Count;

        if (count == 0)
            return;

        var current = FindCurrentPartIndex();

        if (current < 0)
            current = 0;

        GoToPart(current - 1 >= 0 ? current - 1 : count - 1);
    }

    private void GoToNextPart()
    {
        var count = GetPartsLocateables().Count;

        if (count == 0)
            return;

        var current = FindCurrentPartIndex();

        if (current < 0)
            current = 0;

        GoToPart(current + 1 < count ? current + 1 : 0);
    }

    public void FindNearestPoint(Point point)
    {
        var nearestPoint = _webMercatorGeometry.GetNearestPoint(point);

        _primaryVerticesLabelLayer.Items.Clear();

        _primaryVerticesLabelLayer.Items.Add(ToPrimaryLocateable(nearestPoint));
    }

    public void SelectPoint(int index)
    {
        _primaryVerticesLayer.SelectLocatable(index);
    }

    /// <summary>
    /// Gets the Locateable objects for a specific part index
    /// </summary>
    public List<Locateable> GetLocateablesForPart(int? polygonIndex, int partIndex)
    {
        if (_vertices == null)
            return new List<Locateable>();

        // Single-part geometry
        if (_vertices.Values != null)
            return partIndex == 0 ? _vertices.Values.ToList() : new List<Locateable>();

        // Multi-polygon geometry: a ring of that polygon, or nothing (never the part of the geometry at the ring's index)
        if (polygonIndex != null)
        {
            if (_vertices.Collections != null && polygonIndex >= 0 && polygonIndex < _vertices.Collections.Count)
            {
                var polygon = _vertices.Collections[polygonIndex.Value];

                if (polygon != null && partIndex >= 0 && partIndex < polygon.Collections?.Count)
                {
                    return polygon.Collections[partIndex].GetFlattenCollection();
                }
            }

            return new List<Locateable>();
        }

        // Multi-part geometry
        if (_vertices.Collections != null && partIndex >= 0 && partIndex < _vertices.Collections.Count)
        {
            return _vertices.Collections[partIndex].GetFlattenCollection();
        }

        return new List<Locateable>();
    }



    ///// <summary>
    ///// Inserts a vertex at the specified global index
    ///// </summary>
    ///// <param name="webMercatorPoint">The point to insert (in Web Mercator coordinates)</param>
    ///// <param name="globalIndex">The global index across all parts where the point should be inserted</param>
    ///// <returns>The newly created Locateable instance, or null if insertion failed</returns>
    //public Locateable? InsertVertexAt(Point webMercatorPoint, int globalIndex)
    //{
    //    if (_webMercatorGeometry == null)
    //        return null;

    //    // Single-part geometry
    //    if (_webMercatorGeometry.Points != null)
    //    {
    //        if (globalIndex < 0 || globalIndex > _webMercatorGeometry.Points.Count)
    //            return null;

    //        _webMercatorGeometry.InsertPoint(webMercatorPoint, globalIndex);
    //        ReconstructLocateables();

    //        // Find the newly inserted Locateable after reconstruction
    //        var locateables = GetLocateablesForPart(0);
    //        if (globalIndex >= 0 && globalIndex < locateables.Count)
    //        {
    //            return locateables[globalIndex];
    //        }
    //        return null;
    //    }

    //    // Multi-part geometry
    //    if (_webMercatorGeometry.Geometries != null)
    //    {
    //        // Find which part contains the global index
    //        int currentGlobalIndex = 0;
    //        for (int partIndex = 0; partIndex < _webMercatorGeometry.Geometries.Count; partIndex++)
    //        {
    //            var part = _webMercatorGeometry.Geometries[partIndex];
    //            int partPointCount = part.Points?.Count ?? 0;

    //            // Check if globalIndex falls within this part's range
    //            // Valid range: [currentGlobalIndex, currentGlobalIndex + partPointCount)
    //            // We use < instead of <= for the upper bound to ensure we don't match the start of the next part
    //            // Exception: if this is the last part, we can insert at the end (currentGlobalIndex + partPointCount)
    //            bool isLastPart = partIndex == _webMercatorGeometry.Geometries.Count - 1;
    //            bool isInRange = globalIndex >= currentGlobalIndex &&
    //                             (isLastPart ? globalIndex <= currentGlobalIndex + partPointCount
    //                                        : globalIndex < currentGlobalIndex + partPointCount);

    //            if (isInRange)
    //            {
    //                // Found the part - calculate local index
    //                int localIndex = globalIndex - currentGlobalIndex;

    //                // Validate local index: can insert at positions [0, partPointCount] (inclusive)
    //                // 0 = before first point, partPointCount = after last point
    //                if (part.Points != null && localIndex >= 0 && localIndex <= partPointCount)
    //                {
    //                    part.InsertPoint(webMercatorPoint, localIndex);
    //                    ReconstructLocateables();

    //                    // Find the newly inserted Locateable after reconstruction
    //                    var locateables = GetLocateablesForPart(partIndex);
    //                    if (localIndex >= 0 && localIndex < locateables.Count)
    //                    {
    //                        return locateables[localIndex];
    //                    }
    //                    return null;
    //                }
    //            }

    //            currentGlobalIndex += partPointCount;
    //        }
    //    }

    //    return null;
    //}

    /// <summary>
    /// Deletes a part (ring or line string) by its index
    /// </summary>
    /// <param name="partIndex">The index of the part to delete</param>
    /// <returns>True if the part was successfully deleted, false otherwise</returns>
    public bool TryDeletePartByIndex(int partIndex)
    {
        if (_webMercatorGeometry == null)
            return false;

        // Single-part geometry - cannot delete the only part
        if (_webMercatorGeometry.Points != null)
            return false;

        // Multi-part geometry
        if (_webMercatorGeometry.Geometries != null)
        {
            if (partIndex < 0 || partIndex >= _webMercatorGeometry.Geometries.Count)
                return false;

            var partToDelete = _webMercatorGeometry.Geometries[partIndex];

            RecordUndoPoint();

            if (_webMercatorGeometry.TryRemovePart(partToDelete))
            {
                MakePathGeometry();
                ReconstructLocateables();
                RequestRefresh?.Invoke(this);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Deletes one ring of one polygon of a multipolygon. (<see cref="TryDeletePartByIndex"/> deletes a part of the
    /// geometry itself: for a multipolygon that is a whole polygon.)
    /// </summary>
    public bool TryDeleteRing(int polygonIndex, int ringIndex)
    {
        if (_webMercatorGeometry?.Type != GeometryType.MultiPolygon)
            return false;

        if (polygonIndex < 0 || polygonIndex >= _webMercatorGeometry.NumberOfGeometries)
            return false;

        var polygon = _webMercatorGeometry.Geometries![polygonIndex];

        if (ringIndex < 0 || ringIndex >= polygon.NumberOfGeometries)
            return false;

        RecordUndoPoint();

        if (!polygon.TryRemovePart(polygon.Geometries![ringIndex]))
            return false;

        MakePathGeometry();
        ReconstructLocateables();
        RequestRefresh?.Invoke(this);

        return true;
    }

    #endregion


    #region Overrides

    public override Task<FeatureSet<Point>> GetFeatureSet(BoundingBox mapExtent, double mapScale)
    {
        var geometry = GetFinalFixedGeometry();
        if (geometry == null || geometry.IsNullOrEmpty())
            return Task.FromResult(FeatureSet<Point>.Empty);

        // Check if geometry intersects bounding box
        var extentGeometry = mapExtent.AsGeometry<Point>(SridHelper.WebMercator);

        if (!geometry.Intersects(extentGeometry))
            return Task.FromResult(FeatureSet<Point>.Empty);

        return Task.FromResult(FeatureSet<Point>.Create($"{nameof(EditableFeatureLayer)}-{LayerId}", [geometry.AsFeature()]));
        //return new List<Feature<Point>> { new Feature<Point>(geometry) };
    }

    #endregion


    #region Commands

    private RelayCommand? _finishEditingCommand;
    public RelayCommand FinishEditingCommand
    {
        get
        {
            if (_finishEditingCommand == null)
                _finishEditingCommand = new RelayCommand(param => FinishEditing());

            return _finishEditingCommand;
        }
    }


    private RelayCommand? _cancelEditingCommand;
    public RelayCommand CancelEditingCommand
    {
        get
        {
            if (_cancelEditingCommand == null)
                _cancelEditingCommand = new RelayCommand(param => RequestCancelEditing?.Invoke(this));

            return _cancelEditingCommand;
        }
    }


    private RelayCommand? _deleteCommand;
    public RelayCommand DeleteCommand
    {
        get
        {
            if (_deleteCommand == null)
                _deleteCommand = new RelayCommand(param =>
                {
                    CancelEditing();
                });

            return _deleteCommand;
        }
    }


    private RelayCommand? _cancelDrawingCommand;
    public RelayCommand CancelDrawingCommand
    {
        get
        {
            if (_cancelDrawingCommand == null)
                _cancelDrawingCommand = new RelayCommand(param => CancelDrawing());

            return _cancelDrawingCommand;
        }
    }


    private RelayCommand? _goToPreviousPointCommand;
    public RelayCommand GoToPreviousPointCommand
    {
        get
        {
            if (_goToPreviousPointCommand == null)
                _goToPreviousPointCommand = new RelayCommand(param => GoToPreviousPoint());

            return _goToPreviousPointCommand;
        }
    }


    private RelayCommand? _goToNextPointCommand;
    public RelayCommand GoToNextPointCommand
    {
        get
        {
            if (_goToNextPointCommand == null)
                _goToNextPointCommand = new RelayCommand(param => GoToNextPoint());

            return _goToNextPointCommand;
        }
    }


    private RelayCommand? _deleteCurrentPointCommand;
    public RelayCommand DeleteCurrentPointCommand
    {
        get
        {
            if (_deleteCurrentPointCommand == null)
                _deleteCurrentPointCommand = new RelayCommand(param => TryDeleteCurrentPoint());

            return _deleteCurrentPointCommand;
        }
    }


    private RelayCommand? _zoomToCurrentPointCommand;
    public RelayCommand ZoomToCurrentPointCommand
    {
        get
        {
            if (_zoomToCurrentPointCommand == null)
                _zoomToCurrentPointCommand = new RelayCommand(param => ZoomToCurrentPoint());

            return _zoomToCurrentPointCommand;
        }
    }


    private RelayCommand? _panToCurrentPointCommand;
    public RelayCommand PanToCurrentPointCommand
    {
        get
        {
            if (_panToCurrentPointCommand == null)
                _panToCurrentPointCommand = new RelayCommand(param => PanToCurrentPoint());

            return _panToCurrentPointCommand;
        }
    }


    private RelayCommand? _copyCurrentPointCommand;
    public RelayCommand CopyCurrentPointCommand
    {
        get
        {
            if (_copyCurrentPointCommand == null)
                _copyCurrentPointCommand = new RelayCommand(param => CopyCurrentPointCoordinateToClipboard((CoordinateDisplayMode)param));

            return _copyCurrentPointCommand;
        }
    }


    private RelayCommand? _deleteCurrentPartCommand;
    public RelayCommand DeleteCurrentPartCommand
    {
        get
        {
            if (_deleteCurrentPartCommand == null)
                _deleteCurrentPartCommand = new RelayCommand(param => DeleteCurrentPart(), _ => IsMultiPartGeometry);

            return _deleteCurrentPartCommand;
        }
    }


    private RelayCommand? _zoomToCurrentPartCommand;
    public RelayCommand ZoomToCurrentPartCommand
    {
        get
        {
            if (_zoomToCurrentPartCommand == null)
                _zoomToCurrentPartCommand = new RelayCommand(param => ZoomToCurrentPart());

            return _zoomToCurrentPartCommand;
        }
    }


    private RelayCommand? _panToCurrentPartCommand;
    public RelayCommand PanToCurrentPartCommand
    {
        get
        {
            if (_panToCurrentPartCommand == null)
                _panToCurrentPartCommand = new RelayCommand(param => PanToCurrentPart());

            return _panToCurrentPartCommand;
        }
    }


    private RelayCommand? _goToPreviousPartCommand;
    public RelayCommand GoToPreviousPartCommand
    {
        get
        {
            if (_goToPreviousPartCommand == null)
                _goToPreviousPartCommand = new RelayCommand(param => GoToPreviousPart(), _ => IsPreviousPartAvailable);

            return _goToPreviousPartCommand;
        }
    }


    private RelayCommand? _goToNextPartCommand;
    public RelayCommand GoToNextPartCommand
    {
        get
        {
            if (_goToNextPartCommand == null)
                _goToNextPartCommand = new RelayCommand(param => GoToNextPart(), _ => IsNextPartAvailable);

            return _goToNextPartCommand;
        }
    }



    private RelayCommand? _convertToDrawingItemCommand;
    public RelayCommand ConvertToDrawingItemCommand
    {
        get
        {
            if (_convertToDrawingItemCommand == null)
                _convertToDrawingItemCommand = new RelayCommand(param => RequestConvertToDrawingItem?.Invoke(_webMercatorGeometry));

            return _convertToDrawingItemCommand;
        }
    }




    private RelayCommand _showGeometryDetailsCommand;
    public RelayCommand ShowGeometryDetailsCommand
    {
        get
        {
            if (_showGeometryDetailsCommand == null)
            {
                _showGeometryDetailsCommand = new RelayCommand(param => RequestShowGeometryDetails?.Invoke(this));
            }
            return _showGeometryDetailsCommand;
        }
    }



    #endregion



    #region IDispose

    private bool _disposed = false;

    protected virtual void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            if (disposing)
            {
                this.RequestCancelDrawing = null;
                this.RequestCancelEditing = null;
                this.RequestChangeSymbology = null;
                this.RequestChangeVisibility = null;
                this.RequestClearSelectedLayer = null;
                this.RequestConvertToDrawingItem = null;
                this.RequestFinishEditing = null;
                this.RequestGetCoordinateDisplayMode = null;
                this.RequestGetMapSettings = null;
                this.RequestMoveLayerDown = null;
                this.RequestMoveLayerUp = null;
                this.RequestRefresh = null;
                this.RequestRemoveRightClickOptions = null;
                this.RequestRightClickOptions = null;

                this.RequestContinueLine = null;
                this.RequestPositionOnLine = null;
                this.RequestSaveChanges = null;
                this.RequestSelectedLocatableChanged = null;
                this.RequestShowGeometryDetails = null;
                this.RequestZoomToGeometry = null;
                this.RequestZoomToPoint = null;
                this.RequestPanToPoint = null;

                // Detach and release every locateable still held by the point layers so their
                // per-vertex handlers (wired in ToPrimaryLocateable) don't
                // outlive the layer. Detach must run *before* the items are cleared.
                foreach (var layer in new[] { _primaryVerticesLayer, _edgeLabelLayer, _primaryVerticesLabelLayer })
                {
                    if (layer?.Items is null)
                        continue;

                    foreach (var locateable in layer.Items)
                    {
                        locateable.Detach();
                    }

                    layer.Items.Clear();

                    // Release the closures captured by the renderer (MapViewer) and by this layer.
                    layer.HandleCollectionChanged = null;
                    layer.RequestSelectedLocatableChanged = null;
                }

                // Unsubscribe the path's right-click handler and drop the geometry it holds.
                if (_feature != null && _featureRightButtonUpHandler != null)
                {
                    _feature.MouseRightButtonUp -= _featureRightButtonUpHandler;
                }

                _featureRightButtonUpHandler = null;

                if (_feature != null)
                {
                    _feature.Data = null;
                }

                _pathGeometry?.Figures.Clear();

                // The shared/long-lived Options object would otherwise keep this layer alive.
                if (_options != null)
                {
                    _options.RequestHandleMeasureVisibilityChanged = null;
                }

                _vertices = null;

                _parts.Clear();

                _addresses.Clear();

                _totalLabel = null;

                this.LocateablesReconstructed = null;

                this.OnGeometryChanged = null;

            }

            // Dispose unmanaged resources here if any
            _disposed = true;
        }
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    #endregion
}
