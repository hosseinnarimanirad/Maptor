// BESMELLAHERAHMANERAHIM
// ALLAHOMAAJJELLEVALIEKALFARAJ

using System;
using System.Linq;
using System.Windows;
using System.Threading;
using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Collections.Generic;
using IRI.Maptor.Presentation.Wpf.Helpers;
using System.Collections.ObjectModel;
using System.Windows.Media.Animation;

using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Services;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Presentation.Wpf.Events;
using IRI.Maptor.Core.Spatial.Model;
using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.RasterDataSources;
using IRI.Maptor.Presentation.Wpf.Cartography;

using sb = IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Presentation.Wpf.Controls.Controls;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.ViewModels.CoordinateEditor;
using IRI.Maptor.Presentation.Wpf.ViewModels.Map;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Controls.Dialogs;
using IRI.Maptor.Presentation.Wpf.Controls.Identify;
using IRI.Maptor.Presentation.Wpf.ViewModels.Identify;
using IRI.Maptor.Presentation.Wpf.Controls.MapOptions;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Snapping;
using IRI.Maptor.Presentation.Wpf.Controls.MapMarkers;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Core.TileServices;

//using Geometry = IRI.Maptor.Core.Spatial.Primitives.Geometry<IRI.Maptor.Core.Common.Primitives.Point>;

namespace IRI.Maptor.Presentation.Wpf.Controls;

public partial class MapViewer : NotifiableUserControl
{
    //#region INotifyPropertyChanged

    //public event PropertyChangedEventHandler PropertyChanged;

    //protected void RaisePropertyChanged([CallerMemberName] string propertyName = "")
    //{
    //    PropertyChangedEventHandler handler = PropertyChanged;

    //    if (handler != null)
    //        handler(this, new PropertyChangedEventArgs(propertyName));
    //}

    //#endregion


    #region Debugging

    const string _eventEntered = "(MapViewer) - EVENT RAISE";
    const string _eventLeaved = "(MapViewer) - EVENT LEAVED";
    const string _eventEscaped = "(MapViewer) - EVENT ESCAPE";
    const string _methodBegins = "(MapViewer) - METHOD BEGINS";
    const string _methodFinished = "(MapViewer) - METHOD FINISHED";
    const string _methodEscaped = "(MapViewer) - METHOD ESCAPE";
    const string _refreshCalled = "(MapViewer) - REFRESH CALLED";
    const string _benchmarking = "(MapViewer) - BENCHMARKING";
    const string _info = "(MapViewer) - info";

    private void DebugWriteLine(string message)
    {
        Debug.WriteLine($"MapViewer; {DateTime.Now.ToLongTimeString()}; {message}");
    }

    #endregion


    #region Events

    public event MouseEventHandler OnMapMouseMove;

    public event EventHandler<ZoomEventArgs> OnZoomChanged;

    public event EventHandler<PointEventArgs> OnPointSelected;

    public EventHandler<PointEventArgs> CurrentEditingPointChanged;

    public event EventHandler<MapStatusEventArgs> OnMapStatusChanged;

    //public event EventHandler<MapActionEventArgs> OnMapActionChanged;

    public event EventHandler<bool> OnExtentChanged;

    //public event EventHandler<EditableFeatureLayer> OnEditableFeatureLayerChanged;

    #endregion


    #region Fields, Properties

    int minBoundingBoxSize = 10;


    ExtentManager extentManager = new ExtentManager();

    LayerManager _layerManager = new LayerManager();

    // the render work that is queued or running
    private readonly RenderJobQueue RenderJobs;

    //used to handle concurrent changes of zoomTransform.ScaleX/Y
    double _theScreenScale;

    public ObservableCollection<ILayer> Layers { get { return _layerManager.CurrentLayers; } }

    double baseScaleX, baseScaleY = -1;

    TransformGroup viewTransform = new TransformGroup();

    TranslateTransform panTransform = new TranslateTransform();

    ScaleTransform zoomTransform = new ScaleTransform();

    TranslateTransform panTransformForPoints = new TranslateTransform();

    // what is placed by map coordinates (layer pictures, tiles, tile borders) is drawn through this, not through
    // viewTransform: see MapPlacement for why. viewTransform stays the one for calculations.
    private MapPlacement _placement;

    //private System.Net.WebProxy? _proxy;

    //public System.Net.WebProxy? Proxy
    //{
    //    get { return _proxy; }
    //    set
    //    {
    //        _proxy = value;

    //        if (_proxy?.Address != null)
    //        {
    //            HttpClientHandler handler = new HttpClientHandler();
    //            handler.Proxy = _proxy;
    //            handler.UseProxy = true;
    //            HttpClient = new System.Net.Http.HttpClient(handler) { Timeout = new TimeSpan(0, 0, seconds: 10) };
    //            HttpClient.DefaultRequestHeaders.Add("User-Agent", "app!");
    //        }
    //        else
    //        {
    //            HttpClientHandler handler = new HttpClientHandler();
    //            handler.Proxy = null;
    //            handler.UseProxy = false;
    //            HttpClient = new System.Net.Http.HttpClient(handler) { Timeout = new TimeSpan(0, 0, seconds: 10) };
    //            HttpClient.DefaultRequestHeaders.Add("User-Agent", "app!");
    //        }

    //    }
    //}

    //public System.Net.Http.HttpClient HttpClient { get; set; }

    public double ScreenScale
    {
        //94.09.24: zoomTransform.ScaleX  may be at an animation
        //get { return this.zoomTransform.ScaleX * baseScaleX; }
        get { return this._theScreenScale * baseScaleX; }
    }

    private double _mapScale;
    public double MapScale
    {
        get => _mapScale;

        set
        {
            if (this._mapScale != value)
            {
                this._mapScale = value;

                RaisePropertyChanged();

                Zoom(value);
            }
        }
    }

    public double InverseMapScale => 1.0 / MapScale;

    public UIElementCollection Elements { get { return mapView.Children; } }


    public Cursor PanCursor { get; set; } = Cursors.Hand;
    public Cursor ZoomInCursor { get; set; } = Cursors.Cross;
    public Cursor ZoomOutCursor { get; set; } = Cursors.Cross;
    public Cursor ZoomInRectangleCursor { get; set; } = Cursors.Cross;
    public Cursor ZoomOutRectangleCursor { get; set; } = Cursors.Cross;
    public Cursor DrawPointCursor { get; set; } = Cursors.Cross;
    public Cursor DrawPolylineCursor { get; set; } = Cursors.Cross;
    public Cursor DrawPolygonCursor { get; set; } = Cursors.Cross;
    public Cursor DrawRectangleCursor { get; set; } = Cursors.Cross;
    public Cursor IdentifyCursor { get; set; } = Cursors.Cross/*Cursors.Arrow*/;
    public Cursor DrawTextCursor { get; set; } = Cursors.Cross;

    // Cursors for states that are not a MapAction (MapExtraCursor). Null keeps the older behaviour:
    // no change while dragging, and Measure shows the Polyline/Polygon draw cursor.
    public Cursor? PanDraggingCursor { get; set; }

    /// <summary>Over an edge of an edited geometry, where a press adds a vertex; the crosshair when not set.</summary>
    public Cursor? AddVertexCursor { get; set; }

    /// <summary>Over a vertex of an edited geometry, which a press moves; the four-arrow cursor of Windows when not set.</summary>
    public Cursor? MoveVertexCursor { get; set; }
    public Cursor? MeasureLengthCursor { get; set; }
    public Cursor? MeasureAreaCursor { get; set; }

    private Dictionary<MapAction, Cursor> CursorSettings;

    // The cursor last applied by SetCursor — the active interaction's cursor (draw/measure/identify),
    // which is NOT necessarily CursorSettings[MapAction] (e.g. Measure runs with MapAction == Pan).
    private Cursor _activeCursor = Cursors.Arrow;

    //private MapAction _currentMouseAction = MapAction.Pan;
    //public MapAction CurrentMouseAction
    //{
    //    get { return _currentMouseAction; }
    //    set
    //    {
    //        this.SetCursor(CursorSettings[value]);

    //        if (_currentMouseAction == value)
    //            return;

    //        _currentMouseAction = value;
    //        RaisePropertyChanged();

    //        this.OnMapActionChanged?.Invoke(null, new MapActionEventArgs(value));
    //    }
    //}

    public static readonly DependencyProperty MapActionProperty =
    DependencyProperty.Register(nameof(MapAction), typeof(MapAction), typeof(MapViewer),
        new PropertyMetadata(MapAction.Pan, OnMapActionChanged));

    public MapAction MapAction
    {
        get => (MapAction)GetValue(MapActionProperty);
        set => SetValue(MapActionProperty, value);
    }

    private static void OnMapActionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var viewer = (MapViewer)d;
        var newAction = (MapAction)e.NewValue;
        //viewer.SetCursor(viewer.CursorSettings[newAction]);
        viewer.UpdateMapCursor();

        // Change internal interaction mode without firing any event back
        viewer.SwitchToMode(newAction);

        TextboxMarker.IsOptionsEnabled = newAction == MapAction.Pan || newAction == MapAction.DrawText;
    }

    private void SwitchToMode(MapAction action)
    {
        // A genuine tool switch ends any in-progress modal edit session.
        // Editing coexists with Pan (MapAction stays Pan while editing) and is
        // driven by EditableFeatureLayer + moveable-item handlers rather than a
        // mouse-handler session, so it is cancelled here at the real MapAction
        // boundary — not in EndActiveInteraction(), which runs as a sub-step of
        // many operations that an active edit must survive (e.g. panning).
        if (_editingCancellationToken != null)
            CancelEditGeometry();

        // Each activator below calls EndActiveInteraction() itself.
        // For modes with no dedicated activator (Identify, DrawText, Draw*)
        // we end the current session here so handlers never leak.
        switch (action)
        {
            case MapAction.Pan:
                ActivatePanMode();
                break;
            case MapAction.ZoomInRectangle:
                ZoomIn();
                break;
            case MapAction.ZoomOut:
                ZoomOutPoint();
                break;
            default:
                // Identify, DrawText, DrawPoint/Polyline/Polygon/Rectangle:
                // input is driven by the VM async loop; no mode-level handlers here.
                EndActiveInteraction();
                break;
        }
    }

    private MapStatus _status;
    public MapStatus Status
    {
        get { return _status; }
        set
        {
            _status = value;
            RaisePropertyChanged();
            this.OnMapStatusChanged?.Invoke(null, new MapStatusEventArgs(value));
        }
    }

    public bool IsPanning { get; set; } = false;

    /// <summary>
    /// Based On Google Zoom Levels
    /// </summary>
    public int NearestGoogleZoomLevel => WebMercatorUtility.GetZoomLevel(this.MapScale);

    /// <summary>
    /// The google zoom level tiles are requested at, which is <see cref="NearestGoogleZoomLevel"/>
    /// capped at <see cref="IMapSettings.MaxTileZoomLevel"/>. Zooming deeper than the cap keeps
    /// requesting the capped level and lets those tiles scale up, instead of asking the provider
    /// for a level it has no imagery for and blanking the base map.
    /// <para>
    /// Base map tiles cost nothing to upscale - they are an ImageBrush stretched over the tile
    /// extent by wpf. Tiled vector layers rasterize at screen resolution rather than at 256 px, so
    /// they stay crisp above the cap and simply render as fewer, larger tiles.
    /// </para>
    /// <para>
    /// Deliberately not the same as <see cref="NearestGoogleZoomLevel"/>, which stays the true
    /// level and is what the scale readouts show.
    /// </para>
    /// </summary>
    public int TileZoomLevel
    {
        get
        {
            // UpdateTileInfos can run from the OnZoomChanged handler before Register assigns the presenter
            var maxTileZoomLevel = _presenter?.MapSettings?.MaxTileZoomLevel;

            return maxTileZoomLevel is null
                ? NearestGoogleZoomLevel
                : Math.Min(NearestGoogleZoomLevel, maxTileZoomLevel.Value);
        }
    }

    private void UpdateTileInfos()
    {
        this.CurrentTileInfos = WebMercatorUtility.WebMercatorBoundingBoxToGoogleTileRegions(this.CurrentExtent, this.TileZoomLevel);
    }

    private List<TileInfo> _currentTileInfos;

    public List<TileInfo> CurrentTileInfos
    {
        get { return _currentTileInfos; }
        set
        {
            _currentTileInfos = value;

            this.extentManager.Update(_currentTileInfos);
        }
    }

    private Point _currentEditingPoint;

    // in WebMercator
    public Point CurrentEditingPoint
    {
        get { return _currentEditingPoint; }
        set
        {
            _currentEditingPoint = value;
            RaisePropertyChanged();
            this.CurrentEditingPointChanged?.Invoke(null, new PointEventArgs(value));
        }
    }


    private Point _currentPoint;

    /// <summary>
    /// Current Mouse Position (longitude/Latitude) in decimal degree
    /// </summary>
    public Point CurrentPoint
    {
        get { return _currentPoint; }
        set
        {
            _currentPoint = value;
            RaisePropertyChanged();
        }
    }

    //public double CurrentPointScale { get; set; }
    //public double CurrentPointScale2 { get; set; }

    //public double CurrentPointGroundResolution { get; set; }

    public sb.BoundingBox CurrentExtent
    {
        get
        {
            if (this.mapView.ActualHeight == 0 || this.mapView.ActualWidth == 0)
            {
                return new sb.BoundingBox(0, 0, 0, 0);
            }

            Point p1 = new Point(0, 0);

            Point p2 = new Point(this.mapView.ActualWidth, this.mapView.ActualHeight);

            Point mapPoint1 = ScreenToMap(p1);

            Point mapPoint2 = ScreenToMap(p2);

            return new sb.BoundingBox(mapPoint1.X, mapPoint2.Y, mapPoint2.X, mapPoint1.Y);
        }
    }

    public sb.Point CurrentExtentCenterInWgs84
    {
        get
        {
            var extent = CurrentExtent;

            if (extent.IsValidPlus())
            {
                return MapProjects.WebMercatorToGeodeticWgs84(CurrentExtent.Center);
            }
            else
            {
                return null;
            }
        }
    }

    #region Drop files

    /// <summary>The item of a drag that would be added (see ImportFormatDetector.ChooseDroppedPath), or null.</summary>
    private string? GetDroppedPath(DragEventArgs e)
    {
        if (_presenter is null || _presenter.IsBusy || !e.Data.GetDataPresent(DataFormats.FileDrop))
            return null;

        return IRI.Maptor.Core.Persistence.Import.ImportFormatDetector.ChooseDroppedPath(e.Data.GetData(DataFormats.FileDrop) as string[]);
    }

    private void MapViewer_DragOverForFiles(object sender, DragEventArgs e)
    {
        // other drags (e.g. a legend row being moved, if one is hosted inside the map) are left to their own handlers
        if (e.Handled || !e.Data.GetDataPresent(DataFormats.FileDrop))
            return;

        // the copy cursor for anything that can be tried; the format is checked on drop, which gives the messages
        e.Effects = GetDroppedPath(e) is null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
    }

    private async void MapViewer_DropFiles(object sender, DragEventArgs e)
    {
        if (e.Handled)
            return;

        var path = GetDroppedPath(e);

        if (path is null)
            return;

        e.Handled = true;

        try
        {
            await _presenter.AddDataFromPath(path, Window.GetWindow(this));
        }
        catch (Exception ex)
        {
            // async void: an exception here would end the app
            Debug.WriteLine($"MapViewer drop: {ex}");
        }
    }

    #endregion

    public MapViewer()
    {
        RenderJobs = new RenderJobQueue(this.Dispatcher);

        InitializeComponent();

        this.CursorSettings = new Dictionary<MapAction, Cursor>() {
            { MapAction.Pan, PanCursor },
            { MapAction.ZoomIn, ZoomInCursor },
            { MapAction.ZoomOut, ZoomOutCursor },
            { MapAction.ZoomInRectangle, ZoomInRectangleCursor },
            { MapAction.DrawPoint, DrawPointCursor },
            { MapAction.DrawPolyline, DrawPolylineCursor },
            { MapAction.DrawPolygon, DrawPolygonCursor },
            { MapAction.DrawRectangle, DrawRectangleCursor },
            { MapAction.Identify, DrawPointCursor/*IdentifyCursor*/ },
            { MapAction.DrawText, DrawTextCursor },
            { MapAction.None, Cursors.Arrow },
        };

        this.RegisterRightClickOptions();

        // files and folders dropped from Explorer are added as "Add data" / "File geodatabase" add them
        this.AllowDrop = true;
        this.DragEnter += MapViewer_DragOverForFiles;
        this.DragOver += MapViewer_DragOverForFiles;
        this.Drop += MapViewer_DropFiles;

        this.mapView.PreviewMouseDown -= MapView_PreviewMouseDownForTextMarkerFocus;
        this.mapView.PreviewMouseDown += MapView_PreviewMouseDownForTextMarkerFocus;

        // the edge handle of an edited geometry: shown on a move, used on a press (see #region Edge handle)
        this.mapView.MouseMove += MapView_MouseMoveForEdgeHandle;
        // before the edge handle and the vertices: Ctrl, or "Select points", makes a press select vertices
        this.mapView.PreviewMouseLeftButtonDown += MapView_PreviewMouseDownForVertexSelect;
        this.mapView.PreviewMouseMove += MapView_PreviewMouseMoveForVertexSelect;
        this.mapView.PreviewMouseLeftButtonUp += MapView_PreviewMouseUpForVertexSelect;
        this.mapView.LostMouseCapture += MapView_LostMouseCaptureForVertexSelect;

        this.mapView.PreviewMouseLeftButtonDown += MapView_PreviewMouseDownForEdgeHandle;
        this.mapView.MouseLeave += MapView_MouseLeaveForEdgeHandle;

        // the map canvas never takes keyboard focus, so Esc is caught on the host window
        this.Loaded += (s, e) => { if (Window.GetWindow(this) is Window w) { w.KeyDown -= HostWindow_KeyDownForSketchBar; w.KeyDown += HostWindow_KeyDownForSketchBar; } };
        this.Unloaded += (s, e) => { if (Window.GetWindow(this) is Window w) w.KeyDown -= HostWindow_KeyDownForSketchBar; };

        // typing a length or an angle while drawing: on the way down, so a focused button does not take Enter first
        this.Loaded += (s, e) => { if (Window.GetWindow(this) is Window w) { w.PreviewKeyDown -= HostWindow_PreviewKeyDownForSegmentInput; w.PreviewKeyDown += HostWindow_PreviewKeyDownForSegmentInput; } };
        this.Unloaded += (s, e) => { if (Window.GetWindow(this) is Window w) w.PreviewKeyDown -= HostWindow_PreviewKeyDownForSegmentInput; };

        // Backspace, Enter and Delete while drawing or editing: after the typed values, which take them first
        this.Loaded += (s, e) => { if (Window.GetWindow(this) is Window w) { w.PreviewKeyDown -= HostWindow_PreviewKeyDownForSketchKeys; w.PreviewKeyDown += HostWindow_PreviewKeyDownForSketchKeys; } };
        this.Unloaded += (s, e) => { if (Window.GetWindow(this) is Window w) w.PreviewKeyDown -= HostWindow_PreviewKeyDownForSketchKeys; };

        _layerManager.RequestRefreshVisibility = RefreshLayerVisibility;

        this.extentManager.OnTilesAdded -= ExtentManager_OnTilesAdded;
        this.extentManager.OnTilesAdded += ExtentManager_OnTilesAdded;

        this.extentManager.OnTilesRemoved -= ExtentManager_OnTilesRemoved;
        this.extentManager.OnTilesRemoved += ExtentManager_OnTilesRemoved;

        baseScaleX = this.mapView.FlowDirection == FlowDirection.RightToLeft ? -1 : 1;

        this.zoomTransform.ScaleX = baseScaleX;
        this.zoomTransform.ScaleY = baseScaleY;

        this._theScreenScale = baseScaleX;

        this.viewTransform.Children.Add(panTransform);

        this.viewTransform.Children.Add(zoomTransform);

        _placement = new MapPlacement(panTransform, zoomTransform);

        this.mapView.MouseDown += MapView_MiddleButtonDown;

        this.mapView.MouseMove += (sender, e) =>
        {
            this.CurrentPoint = ScreenToGeodetic(e.GetPosition(this.mapView));

            //if (this.CurrentPoint != null && !double.IsNaN(this.CurrentPoint.Y))
            //{
            //    this.CurrentPointScale = WebMercatorUtility.CalculateMapScale(this.NearestGoogleZoomLevel, CurrentPoint.Y);
            //    this.CurrentPointScale2 = WebMercatorUtility.WebMercatorScaleToMapScale(this.MapScale, CurrentPoint.Y);

            //    this.CurrentPointGroundResolution = WebMercatorUtility.CalculateGroundResolution(this.NearestGoogleZoomLevel, CurrentPoint.Y);
            //    var currentPointGroundResolution = WebMercatorUtility.CalculateGroundResolution(CurrentPointScale);

            //    var theScale1_local = WebMercatorUtility.CalculateMapScale(this.NearestGoogleZoomLevel, CurrentPoint.Y);
            //    var theScale_equator = WebMercatorUtility.CalculateMapScale(this.NearestGoogleZoomLevel, 0);


            //    var groundRes = WebMercatorUtility.CalculateGroundResolution(theScale_equator);
            //    var groundRes2 = WebMercatorUtility.CalculateGroundResolution(this.NearestGoogleZoomLevel, 0);
            //}

            this.OnMapMouseMove?.Invoke(sender, e);
        };

        this.OnZoomChanged += (sender, e) =>
        {
            this._mapScale = this.ToMapScale(this.ScreenScale);

            RaisePropertyChanged(nameof(MapScale));

            RaisePropertyChanged(nameof(NearestGoogleZoomLevel));

            UpdateTileInfos();

            this._layerManager.UpdateIsInRange(InverseMapScale);

        };
    }

    MapViewModelBase _presenter;

    // snapping while drawing: created in Register (they need the presenter's sketch bar)
    private MapSnapper? _snapper;
    private SnapMarker? _snapMarker;

    // drawing aids on top of snapping: guides from the segment just drawn and the Shift angle steps
    private MapDrawingAids? _aids;
    private GuideOverlay? _guideOverlay;

    // the box beside the point being placed (length, angle, bearing) and the values typed into it
    private CursorBox? _cursorBox;
    private readonly SegmentInput _segmentInput = new();

    // the existing edge guides are drawn from while drawing (picked from the right-click options)
    private readonly ReferenceEdgePicker _referenceEdge = new();

    // the two drawing-aid choices of the map settings (the snapping pop-up); on when there are no settings
    private bool AreGuidesOn => _presenter?.MapSettings?.Snapping_ShowGuides ?? true;

    private bool IsCursorBoxOn => _presenter?.MapSettings?.Snapping_ShowCursorBox ?? true;

    #endregion

    public async Task Register(MapViewModelBase presenter,
                                List<IriProvince93>? provinces = null)
    {
        if (presenter == null)
            return;

        _presenter = presenter;

        // the guide line first, so the snap marker and its label draw above it
        _guideOverlay = new GuideOverlay(mapOverlay);

        _snapMarker = new SnapMarker(mapOverlay);

        _edgeHandleMarker = new EdgeHandleMarker(mapOverlay);

        _continueLineBand = new ContinueLineBand(mapOverlay);

        _changePreview = new ChangePreview(mapOverlay);

        _measuredPiece = new MeasuredPiece(mapOverlay);

        _pointerHint = new PointerHint(mapOverlay);

        _cursorBox = new CursorBox(mapOverlay);

        _drawingPickMarks = new DrawingPickMarks(mapOverlay);

        _editSketchMarks = new EditSketchMarks(mapOverlay);

        _traceMarks = new TraceMarks(mapOverlay);

        _changeMarks = new ShapeChangeMarks(mapOverlay);

        _editSketchNote = new MapNote(mapOverlay);

        presenter.RequestPickDrawingsToMerge = PickDrawingsToMerge;

        presenter.RequestPickNeighboursToAlign = PickNeighboursToAlign;

        // a new or dropped reference shows at once, without waiting for a mouse move
        _referenceEdge.Changed += RefreshDrawingAids;

        _snapper = new MapSnapper(
            presenter.SketchBar.Snapping,
            () => this.CurrentExtent,
            ScreenToMap,
            // every vector layer, searchable or not (being searchable is about search and identify)
            () => presenter.GetSnappableVectorLayers(this.Layers)
                           .Where(l => l.Type == LayerType.VectorLayer && l.Visibility == Visibility.Visible && l.IsInScaleRange),
            () => presenter.MapSettings?.Snapping_TolerancePixels ?? MapSnapper.DefaultTolerancePixels,
            () => presenter.MapSettings is { } settings
                ? new SnapOptions
                {
                    SnapToEnds = settings.Snapping_ToEnds,
                    SnapToVertices = settings.Snapping_ToVertices,
                    SnapToIntersections = settings.Snapping_ToIntersections,
                    SnapToMidpoints = settings.Snapping_ToMidpoints,
                    SnapToPerpendiculars = settings.Snapping_ToPerpendiculars,
                    SnapToEdges = settings.Snapping_ToEdges,
                }
                : SnapOptions.Default,
            // the user's drawings, as one group; text labels are not snap targets
            () => presenter.DrawingItems.Where(d => !d.IsTextLayer && d.Visibility == Visibility.Visible && d.Geometry is not null),
            // a map grid is snapped to as it is drawn at this scale
            () => this.MapScale);

        _snapper.OwnGeometries = OwnSnapGeometries;

        _aids = new MapDrawingAids(_snapper, () => AreGuidesOn);

        _layerManager.RequestUpdateLayerTocOrder = presenter.UpdateLayerCanMoveUpDown;

        presenter.RequestPrint = this.Print;

        //presenter.RequestGetAsDrawingVisual = this.GetAsDrawingVisual;

        //presenter.RequestCaptureThumbnailAsync = (ext, w, h) => this.CaptureThumbnailAsync(ext, w, h);

        presenter.RequestGetOrderedLayers = () => this._layerManager.GetOrderedLayers();

        presenter.RequestGetActualHeight = () => this.mapView.ActualHeight;

        presenter.RequestGetActualWidth = () => this.mapView.ActualWidth;

        presenter.RegisterAction = async (i) => { await this.Register(i); };

        presenter.RequestSetDefaultCursor = this.SetDefaultCursor;

        presenter.RequestApplyCursorSet = this.ApplyCursorSet;

        presenter.RequestApplyExtraCursorSet = this.ApplyExtraCursorSet;

        presenter.RequestUpdateMapCursor = this.UpdateMapCursor;

        presenter.RequestRefresh = this.Refresh;

        presenter.RequestRefreshLayerVisibility = this.RefreshLayerVisibility;

        presenter.RequestIranExtent = () => { this.ZoomToExtent(sb.BoundingBoxes.Mercator_Iran); };

        presenter.RequestFullExtent = this.FullExtent;

        //presenter.RequestEnableRectangleZoom = this.ZoomIn;

        //presenter.RequestEnableZoomOut = this.ZoomOutPoint;

        presenter.FireIsMouseWheelZoomEnabledChanged = e =>
        {
            if (e)
                this.EnableZoomingOnMouseWheel();

            else
                this.DisableZoomingOnMouseWheel();
        };

        presenter.FireIsDoubleClickZoomEnabledChanged = e =>
        {
            if (e)
                this.EnableZoomOnDoubleClick();

            else
                this.DisableZoomOnDoubleClick();
        };

        presenter.Layers = this.Layers;

        presenter.RequestSetConnectedState = this.SetConnectionState;

        presenter.RequestRefreshBaseMaps = this.RefreshBaseMaps;

        presenter.RequestSetTileService = (iMapProvider, isCachEnabled, cacheDirectory, isOffline, getlocalFileName, opacity) =>
        {
            this.UnSetTileServices();

            this.SetTileService(iMapProvider, isCachEnabled, cacheDirectory, isOffline, getlocalFileName, opacity);

            this.RefreshBaseMaps();
        };

        presenter.RequestMapScale = () => { return this.MapScale; };

        //presenter.RequestCurrentPointGroundResolution = () => { return this.CurrentPointGroundResolution; };

        //presenter.RequestCurrentPointScale = () => { return this.CurrentPointScale; };
        //presenter.RequestCurrentPointScale2 = () => { return this.CurrentPointScale2; };

        presenter.RequestCurrentExtent = () => { return this.CurrentExtent; };

        //presenter.RequestCurrentZoomLevel = () => { return this.CurrentZoomLevel; };

        // -=/+= named handlers rather than += lambdas: Register runs again whenever
        // presenter.RegisterAction fires (the re-login path), and with += alone every one of these
        // fired once per past registration while each superseded presenter stayed pinned by its
        // closure. The handlers read _presenter at fire time, so re-registering with a different
        // presenter routes to the new one.
        this.OnMapMouseMove -= MapViewer_OnMapMouseMove;
        this.OnMapMouseMove += MapViewer_OnMapMouseMove;

        this.OnZoomChanged -= MapViewer_OnZoomChanged;
        this.OnZoomChanged += MapViewer_OnZoomChanged;

        this.OnExtentChanged -= MapViewer_OnExtentChanged;
        this.OnExtentChanged += MapViewer_OnExtentChanged;

        this.MouseUp -= MapViewer_MouseUp;
        this.MouseUp += MapViewer_MouseUp;

        this.CurrentEditingPointChanged -= MapViewer_CurrentEditingPointChanged;
        this.CurrentEditingPointChanged += MapViewer_CurrentEditingPointChanged;

        this.OnMapStatusChanged -= MapViewer_OnMapStatusChanged;
        this.OnMapStatusChanged += MapViewer_OnMapStatusChanged;

        //this.OnMapActionChanged += (sender, e) => presenter.MapAction = e.Action;

        //this.OnEditableFeatureLayerChanged += (sender, e) => { presenter.CurrentEditingLayer = e; };

        presenter.RequestZoomToPoint = (center, mapScale) => this.ZoomAndCenter(mapScale, center);

        presenter.RequestZoomToScale = mapScale => this.ZoomAndCenter(mapScale, this.CurrentExtent.Center);

        presenter.RequestZoomAtViewCenter = zoomIn => this.ZoomAtViewCenter(zoomIn);

        presenter.RequestZoomAndCenterToGoogleZoomLevel = this.ZoomAndCenterToGoogleZoomLevel;

        presenter.RequestRegisterMapOptions = (arg) => { this.RegisterRightClickContextOptions(arg.View, arg.DataContext); };

        presenter.RequestRemoveMapOptions = this.RemoveRightClickOptions;

        presenter.RequestUnregisterMapOptions = this.UnregisterRightClickContextOptions;

        presenter.RequestPanTo = (point, callback) => { this.PanTo(point.X, point.Y, callback); };

        presenter.RequestFlashPoints = Flash;

        presenter.RequestFlashPoint = Flash;

        presenter.RequestZoomToExtent = (boundingBox, isExactExtent, isNewExtent, callback) => { _ = this.ZoomToExtent(boundingBox, false, isExactExtent, isNewExtent, callback); };

        presenter.RequestAddPointToNewDrawing = p =>
        {
            AddPointToNewDrawing((sb.Point)p);
        };

        presenter.RequestUpdateZIndex = l => UpdateZIndex(l);

        presenter.RequestUpdateZIndexes = layers => UpdateZIndexes(layers);

        presenter.RequestRearrangeLayerOrders = () =>
        {
            _layerManager.RearrangeZIndexes();

            UpdateZIndexes(_layerManager.GetOrderedLayers());
        };

        presenter.RequestGetDrawingAsync = (mode, continuousDrawing) => GetDrawingAsync(mode, continuousDrawing);

        presenter.RequestSelectPointAsync = () => SelectPointAsync(continuousMode: true);

        presenter.RequestCancelSelectPoint = CancelSelectPoint;

        presenter.RequestCancelNewDrawing = CancelDrawing;

        presenter.RequestFinishDrawingPart = FinishDrawingPart;

        presenter.RequestFinishNewDrawing = FinishDrawing;

        presenter.RequestCancelEdit = CancelEditGeometry;

        presenter.RequestFinishEdit = FinishEditing;

        presenter.RequestMeasure = MeasureAsync;

        presenter.RequestCancelMeasure = this.CancelMeasure;

        presenter.RequestGetBezier = GetBezierAsync;

        presenter.RequestEdit = this.EditGeometryAsync;

        presenter.RequestAddSpecialPointLayer = this.AddSpecialPointLayerToMap;

        presenter.RequestSetLayer = this.SetLayer;

        presenter.RequestRemoveLayer = this.RemoveLayer;

        presenter.RequestAddLayer = (l) =>
        {
            this.SetLayer(l);
            _layerManager._loadCancellationToken = presenter.LoadCancellationToken;
            this.AddLayer(l);
        };

        presenter.RequestTransformScreenGeometryToWebMercatorGeometry = (screenGeo) =>
        {
            var mapGeo = screenGeo.Transform(p => ScreenToMap(p.AsWpfPoint()).AsPoint(), SridHelper.WebMercator);

            return mapGeo;
        };

        presenter.RequestRemovePolyBezierLayers = RemovePolyBezierLayers;

        presenter.RequestAddPolyBezier = (name, points, geometry, showSymbolOnly, decorationVisuals) =>
          {
              var layer = PolyBezierLayer.Create(name, points, this.viewTransform, geometry, decorationVisuals);

              layer.IsControlsShown = !showSymbolOnly;

              layer.IsDecorated = showSymbolOnly;

              layer.IsBezierShown = !showSymbolOnly;

              RegisterPolyBezierLayer(layer);

              this.SetLayer(layer);

              this.AddPolyBezierLayer(layer);
          };

        presenter.RequestAddGeometries = this.DrawGeometriesAsync;

        presenter.RequestHighlightGeometries = this.HighlightGeometries;

        presenter.RequestSelectGeometries = SelectGeometriesAsync;

        presenter.RequestClearLayer = (layer, remove, forceRemove, keepEmptyParentGroup) => ClearLayer(layer, remove, forceRemove, keepEmptyParentGroup);

        presenter.RequestClearLayerByCriteria = this.Clear;

        presenter.RequestClearLayerByTag = this.Clear;

        //presenter.RequestPan = this.Pan;

        presenter.RequestZoomToFeature = this.ZoomToFeature;

        // wrapped rather than assigned as a method group: the delegate is an Action, the method now returns Task
        presenter.RequestShowGeometryComparison = (oldGeometry, newGeometry) => _ = this.ShowGeometryComparison(oldGeometry, newGeometry);
        presenter.RequestClearGeometryComparison = this.ClearGeometryComparison;
        presenter.RequestShowFeatureChangesDialog = this.ShowFeatureChangesDialog;

        presenter.RequestShowIdentifyResults = this.ShowIdentifyResults;

        //presenter.RequestIdentify = (point, options) => new ObservableCollection<FeatureSet<sb.Point>>(this.GetFeatures(point, options));

        //presenter.RequestSearch = searchText => new ObservableCollection<FeatureSet<sb.Point>>(this.GetFeatures(searchText));

        presenter.RequestGetPoint = () => SelectPointAsync();

        presenter.RequestMapDistanceToScreenDistance = this.MapToScreen;

        presenter.RequestScreenDistanceMapDistance = this.ScreenToMap;

        presenter.RequestGetMapToScreenMatrix = () => this.viewTransform.Value;

        presenter.RequestGetScreenToMapMatrix = () =>
        {
            var matrix = this.viewTransform.Value;

            if (matrix.HasInverse)
            {
                matrix.Invert();

                return matrix;
            }

            return null;
        };

        presenter.PredefinedExtents.CollectionChanged -= PredefinedExtents_CollectionChanged;
        presenter.PredefinedExtents.CollectionChanged += PredefinedExtents_CollectionChanged;

        var ostanha = EnvelopeMarkupLabelTriple.GetProvinces93Wm();

        //var ostanha = EnvelopeMarkupLabelTriple.GetProvinces93Wm(a =>
        //{
        //    //this.ZoomToExtent(IriProvinces93WmEnvelopes.ToBoundingBox(a.Province));
        //    this.ZoomToExtent(a.WebMercatorExtent);
        //});

        var predefinedExtents = provinces is null ? ostanha : ostanha.Where(o => o.Province.HasValue && provinces.Contains(o.Province.Value)).ToList();

        // Register can run again against the same presenter, which otherwise appends a second copy
        // of every province and bookmark. Reset does not report OldItems, so detach before clearing.
        foreach (var item in presenter.PredefinedExtents)
        {
            item.RequestRaiseSelected = null;
        }

        presenter.PredefinedExtents.Clear();

        foreach (var item in predefinedExtents)
        {
            presenter.PredefinedExtents.Add(item);
        }

        foreach (var item in presenter.MapExtentPanel.Bookmarks)
        {
            presenter.PredefinedExtents.Add(new EnvelopeMarkupLabelTriple(item));
        }

        presenter.Pan();

        presenter.SetMapCursors();

        await presenter.InitializeAsync();

        presenter.RegisterMapOptions();

        ActivatePanMode();

        // The base map layer is only ever created through RequestSetTileService, assigned above.
        // InitializeSettings assigns SelectedMapProvider before the view exists, and the resulting
        // SetTileService awaits a connectivity probe before invoking, so that invoke can land while
        // the delegate is still null and is then dropped with no retry — leaving the map with no
        // base map for the whole session. Re-apply here so the base map no longer depends on which
        // of the two wins. Going through the presenter (rather than invoking the delegate directly)
        // keeps the offline flag accurate, and RequestSetTileService is idempotent: it unsets the
        // existing base map tile layers before adding this one, and AddTileServiceLayerAsync drops
        // tiles of a layer that is no longer in the layer manager, so applying twice is harmless.
        if (presenter.SelectedMapProvider is not null && presenter.BaseMapSettings is not null)
        {
            // GetLocalFileName is optional all the way down to the TileServiceLayer ctor; only the
            // MapViewModelBase signature declares it non-nullable.
            _ = presenter.SetTileService(
                    presenter.SelectedMapProvider,
                    presenter.BaseMapSettings.BaseMapOpacity,
                    presenter.BaseMapSettings.GetLocalFileName!);
        }
    }

    // Presenter-facing event handlers. Named rather than lambdas so Register can -=/+= them and stay
    // idempotent; they read _presenter at fire time so they never pin a superseded presenter.
    private void MapViewer_OnMapMouseMove(object sender, MouseEventArgs e)
        => _presenter?.FireMouseMove(this.CurrentPoint);

    private void MapViewer_OnZoomChanged(object sender, ZoomEventArgs e)
        => _presenter?.FireZoomChanged(this.MapScale);

    private void MapViewer_OnExtentChanged(object sender, bool e)
    {
        // the snap marker and the guide are drawn in screen coordinates: after a pan or zoom they are in the wrong
        // place until the next mouse move redraws them
        HideDrawingAids();

        _presenter?.FireMapExtentChanged(this.CurrentExtent, e);
    }

    private void MapViewer_MouseUp(object sender, MouseButtonEventArgs e)
        => _presenter?.FireMapMouseUp(this.CurrentPoint);

    private void MapViewer_CurrentEditingPointChanged(object sender, PointEventArgs e)
        => _presenter?.UpdateCurrentEditingPoint(e.Point.AsPoint());

    private void MapViewer_OnMapStatusChanged(object sender, MapStatusEventArgs e)
    {
        if (_presenter != null)
            _presenter.MapStatus = e.Status;
    }

    private void ZoomToPredefinedExtent(EnvelopeMarkupLabelTriple extent)
        => this.ZoomToExtent(extent.WebMercatorExtent);

    private void PredefinedExtents_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        var newItems = e.NewItems?.Cast<EnvelopeMarkupLabelTriple>()?.ToList();

        if (!newItems.IsNullOrEmpty())
        {
            foreach (var item in newItems)
            {
                item.RequestRaiseSelected = ZoomToPredefinedExtent;
            }
        }

        var oldItems = e.OldItems?.Cast<EnvelopeMarkupLabelTriple>()?.ToList();

        if (!oldItems.IsNullOrEmpty())
        {
            foreach (var item in oldItems)
            {
                item.RequestRaiseSelected = null;
            }
        }
    }

    #region Conversions

    private double? _unitDistance;

    /// <summary>
    /// Size of each pixel (in meter)
    /// </summary>
    /// <returns></returns>
    private double GetUnitDistance()
    {
        if (_unitDistance == null || double.IsNaN(_unitDistance.Value))
        {
            PresentationSource source = PresentationSource.FromVisual(this.mapView);

            if (source == null)
                return 1;

            double dpiX = 96.0 * source.CompositionTarget.TransformToDevice.M11;
            double dpiY = 96.0 * source.CompositionTarget.TransformToDevice.M22;

            if (dpiX != dpiY)
            {

            }

            //size of each pixel (in meter)
            _unitDistance = IRI.Maptor.Core.Common.Helpers.ConversionHelper.InchToMeterFactor / dpiX;
        }

        return _unitDistance.Value;
    }

    /// <summary>
    /// Per monitor dpi: dragging the window to a monitor with a different dpi changes the physical
    /// size of a pixel, so the cached <see cref="GetUnitDistance"/> value has to be dropped.
    /// Keeping it silently corrupted every ToScreenScale/ToMapScale conversion, the reported map
    /// scale and every measurement for as long as the control lived.
    /// </summary>
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);

        _unitDistance = null;

        // this can fire before the control has been laid out; there is nothing to recompute yet and
        // GetUnitDistance picks the new dpi up on its next call anyway
        if (this.mapView.ActualWidth <= 0 || this.mapView.ActualHeight <= 0)
            return;

        // MapScale is derived from ScreenScale through the pixel size, so it genuinely changed.
        // Raising OnZoomChanged is how that whole derived set (MapScale, NearestGoogleZoomLevel,
        // tile infos, layer scale ranges) is recomputed everywhere else.
        this.OnZoomChanged?.Invoke(null, ZoomEventArgs.EmptyArg);

        Refresh(isNewExtent: true);
    }

    public double PixelSize => GetUnitDistance();

    private double ToScreenScale(double mapScale) => mapScale / GetUnitDistance();

    private double ToMapScale(double screenScale) => screenScale * GetUnitDistance();

    // Screen => Map (WebMercator) => Geodetic (Wgs84)

    public Point ScreenToMap(Point point) => this.viewTransform.Inverse.Transform(point);
    public Point MapToScreen(Point point) => this.viewTransform.Transform(point);

    public Point MapToGeodetic(Point point) => this.WebMercatorToGeodetic(point);
    public Point GeodeticToMap(Point point) => MapProjects.GeodeticWgs84ToWebMercator(point.AsPoint()).AsWpfPoint();

    public Point ScreenToGeodetic(Point point) => MapToGeodetic(ScreenToMap(point));
    public Point GeodeticToScreen(Point point) => MapToScreen(GeodeticToMap(point));

    /// <summary>
    /// WebMercator distance in Meter
    /// </summary>
    /// <param name="webMercatorDistance"></param>
    /// <returns>Screen distance in pixel</returns>
    public double MapToScreen(double webMercatorDistance) => webMercatorDistance * MapScale / GetUnitDistance();
    public double ScreenToMap(double screenDistance) => screenDistance * GetUnitDistance() / MapScale;

    private Point WebMercatorToGeodetic(Point point)
    {
        try
        {
            return MapProjects.WebMercatorToGeodeticWgs84(point.AsPoint()).AsWpfPoint();
        }
        catch (Exception)
        {
            return new Point(double.NaN, double.NaN);
        }
    }

    #endregion


    #region Public Layer Management

    public void SetClusteredLayer(string layerName, ScaleInterval scaleInterval, string imageDirectory, Func<string, FrameworkElement> viewMaker, Action<object> mouseDownHandler = null)
    {
        var layer = ClusteredPointLayer.Create(imageDirectory, viewMaker);

        if (mouseDownHandler != null)
        {
            layer.OnMouseDown += (sender, e) => mouseDownHandler(sender);
        }

        layer.LayerName = layerName;

        layer.VisibleRange = scaleInterval;

        this._layerManager.Add(_presenter.LegendViewModel, layer, InverseMapScale);

        this.AddComplexLayer(layer.GetLayer(MapScale), true);
    }

    //public void SetRasterLayer(string layerName, ScaleInterval scaleInterval, IDataSource dataSource, double opacity, bool isBaseMap = false, bool isPyramid = false, RenderMode rendering = RenderMode.Default)
    //{
    //    if (dataSource == null)
    //    {
    //        return;
    //    }
    //    this._layerManager.Add(new RasterLayer(dataSource, layerName, scaleInterval, isBaseMap, isPyramid, Visibility.Visible, opacity, rendering), 1.0 / _mapScale);
    //}

    public void SetTileService(TileMapProvider mapProvider, bool isCachEnabled = false, string? cacheDirectory = null, bool isOffline = false, Func<TileInfo, string>? getFileName = null, double opacity = 1)
    {
        if (mapProvider is null)
            return;

        var layer = new TileServiceLayer(mapProvider, opacity, getFileName) { VisibleRange = ScaleInterval.All };

        if (isCachEnabled && IOHelper.TryCreateDirectory(cacheDirectory))
        {
            layer.EnableCaching(cacheDirectory);
        }

        layer.IsOffline = isOffline;

        this._layerManager.Add(_presenter.LegendViewModel, layer, InverseMapScale);
    }

    public void UnSetTileService(string providerFullName)
    {
        this._layerManager.RemoveTile(providerFullName, forceRemove: true);
    }

    public void UnSetTileServices(int groupId = 1)
    {
        this._layerManager.Remove(layer => layer.Type == LayerType.BaseMap && layer is TileServiceLayer && (layer as TileServiceLayer).GroupId == groupId,
                                    forceRemove: true,
                                    keepEmptyParentGroup: false);
    }

    public void SetLayer(ILayer layer)
    {
        ConfigureLayer(layer);

        this._layerManager.Add(_presenter.LegendViewModel, layer, InverseMapScale);
    }

    private void ConfigureLayer(ILayer layer)
    {
        if (layer.RequestChangeVisibility is null)
            layer.RequestChangeVisibility = RefreshLayerVisibility;

        if (layer is IWpfLayer wpfLayer)
        {
            if (wpfLayer.RequestMoveLayerUp is null)
                wpfLayer.RequestMoveLayerUp = (l, cv) => _presenter.MoveLayerUp(l, cv);

            if (wpfLayer.RequestMoveLayerDown is null)
                wpfLayer.RequestMoveLayerDown = (l, cv) => _presenter.MoveLayerDown(l, cv);
        }

        if (!layer.SubLayers.IsNullOrEmpty())
        {
            foreach (var sublayer in layer.SubLayers)
            {
                ConfigureLayer(sublayer);
            }
        }
    }

    private void UpdateZIndex(ILayer layer)
    {
        for (int i = 0; i < this.mapView.Children.Count; i++)
        {
            var child = this.mapView.Children[i];

            var tag = ((FrameworkElement)child).Tag as LayerTag;

            if (tag == null)
                continue;

            if (tag.Layer == layer)
            {
                Canvas.SetZIndex(child, layer.ZIndex);
            }
        }
    }

    /// <summary>
    /// Applies the current ZIndex of every given layer to its canvas elements in a single
    /// scan of the children, instead of one scan per layer. Elements tagged with a layer
    /// outside the set keep their z-index untouched — notably the inner SpecialPointLayer
    /// elements of complex items, whose z-index is set at add time only; a blanket sweep
    /// over all tagged elements would overwrite their always-on-top value.
    /// </summary>
    private void UpdateZIndexes(IEnumerable<ILayer> layers)
    {
        var targets = new HashSet<ILayer>(layers);

        for (int i = 0; i < this.mapView.Children.Count; i++)
        {
            var child = this.mapView.Children[i];

            var tag = ((FrameworkElement)child).Tag as LayerTag;

            if (tag?.Layer is not null && targets.Contains(tag.Layer))
            {
                Canvas.SetZIndex(child, tag.Layer.ZIndex);
            }
        }
    }

    public void RemoveLayer(ILayer layer)
    {
        this._layerManager.Remove(layer, forceRemove: true, keepEmptyParentGroup: false);
    }

    public void SetSpecialPointLayer(string layerName, ScaleInterval scaleInterval, List<Locateable> items, double opacity = 1)
    {
        this._layerManager.Add(_presenter.LegendViewModel, new SpecialPointLayer(layerName, items, opacity, scaleInterval, LayerType.Complex), InverseMapScale);
    }

    public void AddSpecialPointLayerToMap(string layerName, ScaleInterval scaleInterval, List<Locateable> items)
    {
        var specialLayer = new SpecialPointLayer(layerName, items, visibleRange: scaleInterval);

        this.SetLayer(specialLayer);

        this.AddComplexLayer(specialLayer);
    }

    public void AddSpecialPointLayerToMap(SpecialPointLayer layer)
    {
        this.SetLayer(layer);

        if (layer.VisibleRange.IsInRange(1.0 / this.MapScale))
        {
            this.AddComplexLayer(layer);
        }
    }

    public void AddSpecialLineLayerToMap(SpecialLineLayer layer)
    {
        this.SetLayer(layer);

        this.AddSpecialLineLayer(layer, null);
    }

    public void AddPolyBezierLayer(PolyBezierLayer layer)
    {
        if (!layer.IsBezierShown && !layer.IsDecorated)
        {
            throw new NotImplementedException();
        }

        layer.Redraw(this.viewTransform);

        if (layer.IsBezierShown)
        {
            var path = layer.GetMainPath();

            AddPannablePathToMapView(path);

            Canvas.SetZIndex(path, layer.ZIndex);

            AddComplexLayer(layer.GetMainPointLayer(), false);

            var controlPath = layer.GetControlPath();

            controlPath.Visibility = layer.IsControlsShown ? Visibility.Visible : Visibility.Collapsed;

            AddPannablePathToMapView(controlPath);

            //98.01.20
            //Canvas.SetZIndex(controlPath, layer.ZIndex + 1);
            Canvas.SetZIndex(controlPath, int.MaxValue);

            if (layer.IsControlsShown)
            {
                AddComplexLayer(layer.GetControlPointLayer(), false);
            }
        }
    }

    public void AddLayer(ILayer layer)
    {
        if (layer.IsGroupLayer)
        {
            foreach (var item in layer.SubLayers)
            {
                AddLayer(item);
            }

            return;
        }

        var mapScale = this.MapScale;

        // 1401.12.20
        //if (layer.VisualParameters == null || layer.VisualParameters.Visibility != Visibility.Visible)
        if (!layer.CanRenderLayer(mapScale))
        {
            if (layer is IWpfLayer wl1) wl1.Element = null;

            return;
        }

        if (layer.RenderMode == RenderMode.Tiled)
            return;

        if (layer is ClusteredPointLayer)
        {
            Action action = () =>
            {
                AddComplexLayer((layer as ClusteredPointLayer).GetLayer(mapScale));
            };

            RenderJobs.Enqueue(new LayerTag(mapScale) { LayerType = LayerType.Complex, Tile = null }, action);
        }
        // لایه‌ای که عارضه زمان
        // انجام عملیات ترسیم 
        // نمایش می ده و مدیریت می‌کنه
        else if (layer is DrawingLayer)
        {
            //Action action = () =>
            //{
            AddEditableFeatureLayer((layer as DrawingLayer).GetLayer());
            //};
            //Task.Run(() => this.jobs.Add(new Job(new LayerTag(mapScale) { LayerType = LayerType.Drawing, Tile = null },
            //    Dispatcher.BeginInvoke(action, DispatcherPriority.Background, null))));
        }
        else if (layer is EditableFeatureLayer)
        {
            AddEditableFeatureLayer(layer as EditableFeatureLayer);
        }
        else if (layer is PolyBezierLayer)
        {
            AddPolyBezierLayer(layer as PolyBezierLayer);
        }
        else if (layer is SpecialLineLayer)
        {
            AddSpecialLineLayer(layer as SpecialLineLayer, null);
        }
        else if (layer is GridLayer)
        {
            // not cancelled through the token: a grid is cheap, and a grid layer need not be one that Refresh queues again
            Func<CancellationToken, Task> action = async _ =>
            {
                await AddGridLayer(layer as GridLayer);
            };

            var extent = this.CurrentExtent;

            RenderJobs.Enqueue(new LayerTag(mapScale) { LayerType = LayerType.VectorLayer, BoundingBox = extent }, action);
        }
        else if (layer.Type == LayerType.Complex /*|| layer.Type == LayerType.MoveableItem*/)
        {
            SpecialPointLayer? specialPointLayer = null;

            if (layer is SpecialPointLayer)
            {
                specialPointLayer = (SpecialPointLayer)layer;
            }
            else
            {
                // in the case of text layer
                specialPointLayer = ((DrawingItemLayer)layer).SpecialPointLayer;
            }

            if (specialPointLayer is not null)
            {
                Action action = () => AddComplexLayer(specialPointLayer);

                RenderJobs.Enqueue(new LayerTag(mapScale) { LayerType = LayerType.Complex, Tile = null }, action);
            }
        }
        else if (layer is TileServiceLayer)
        {
            //their Rendering property must be Tiled and caught by the first `if`
            throw new NotImplementedException();

            //They are handled when UpdateTileInfos is fired
            //continue;
        }
        else if (layer.Type != LayerType.Raster && layer.Type != LayerType.BaseMap && layer.Type != LayerType.ImagePyramid)
        {
            VectorLayer vectorLayer = (VectorLayer)layer;

            // cancelled by the Refresh that queues this layer again (StopUnnecessaryJobs): the render then stops early
            Func<CancellationToken, Task> action = async cancellationToken =>
            {
                //AddTiledLayer(vectorLayer);
                await AddNonTiledLayer(vectorLayer, cancellationToken);
                //ClearBasemap();
            };

            var extent = this.CurrentExtent;

            RenderJobs.Enqueue(new LayerTag(mapScale) { LayerType = LayerType.VectorLayer, BoundingBox = extent }, action);

        }
        else if (layer.Type != LayerType.Label)
        {
            if (layer.RenderMode == RenderMode.Default)
            {
                var extent = this.CurrentExtent;

                Action action = () =>
                {
                    var rasterLayer = layer as RasterLayer;

                    if (rasterLayer == null)
                    {
                        return;
                    }

                    if (!layer.Extent.Intersects(this.CurrentExtent) && layer.Type != LayerType.BaseMap && !(rasterLayer.DataSource is OfflineGoogleMapDataSource))
                    {
                        System.Diagnostics.Debug.WriteLine($"raster layer escaped!");
                        return;
                    }

                    _ = AddLayer((RasterLayer)layer, extent);

                    //Remove Old base maps
                    ClearOutOfExtent(false);
                };

                RenderJobs.Enqueue(new LayerTag(mapScale) { LayerType = layer.Type, BoundingBox = extent }, action);
            }
        }
        else
        {
            throw new NotImplementedException();
        }
    }

    //consider removing GridLayer and use VectorLayer instead
    private async Task AddGridLayer(GridLayer gridLayer)
    {
        var extent = this.CurrentExtent;

        var mapScale = this.MapScale;

        //consider if layer was Labeled
        var lines = await gridLayer.GetLinesAsync(extent);

        if (lines.IsNullOrEmpty())
            return;

        VectorLayer layer = new VectorLayer(
            "temp grid",
            lines,
            VisualParameters.CreateNew(1),
            LayerType.VectorLayer,
            RenderMode.Default,
            RasterizationMethod.DrawingVisual,
            LegendViewModel.DefaultTocGroup);

        await this.AddNonTiledLayer(layer);
    }

    #endregion


    #region Private Layer Management

    private void AddTiledLayer(VectorLayer layer)
    {
        Debug.WriteLine($"AddTiledLayer; {DateTime.Now.ToLongTimeString()}; AddTiledLayer called LayerName: {layer.LayerName}");

        if (layer is null)
            return;

        // a newer pass of the layer replaces an older one (and hiding the layer ends it): it stops between two
        // tiles, and the tile it was drawing is finished by it, as the new pass skips a tile in progress
        RenderJobs.CancelWhere(job => IsTiledLayerPass(job, layer));

        var mapScale = MapScale;

        if (!layer.CanRenderLayer(mapScale))
        {
            layer.Element = null;

            return;
        }

        // Not cancelled by Refresh (StopUnnecessaryJobs): nothing queues it again, so a pass that had not
        // started left the layer undrawn until its tiles left the view and came back. It reads the tiles of the
        // view when it runs, and a tile that is already drawn is skipped, so running late does no harm.
        Func<CancellationToken, Task> action = async cancellationToken =>
        {
            var tiles = this.CurrentTileInfos;

            if (tiles is null || !layer.CanRenderLayer(this.MapScale))
                return;

            layer.TileManager.Update(tiles.Select(i => i.Parse()).ToList());

            foreach (var region in tiles)
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                await AddTiledLayerAsync(layer, region);
            }
        };

        var extent = this.CurrentExtent;

        RenderJobs.Enqueue(new LayerTag(mapScale) { Layer = layer, BoundingBox = extent }, action);
    }

    // the job of AddTiledLayer: the only job tagged with a layer and no tile
    private static bool IsTiledLayerPass(Job job, ILayer? layer = null)
        => job.Tag.Tile is null &&
           job.Tag.Layer is VectorLayer { RenderMode: RenderMode.Tiled } passLayer &&
           (layer is null || ReferenceEquals(passLayer, layer));

    // a picture of this tile of the layer is on the map (all of them are of the current drawing: an older one is
    // never added, and wiping the layer's tiles starts a new drawing)
    private bool HasTilePicture(VectorLayer layer, TileInfo tile)
    {
        foreach (var child in this.mapView.Children)
        {
            if (child is FrameworkElement { Tag: LayerTag tag } && ReferenceEquals(tag.Layer, layer) && tile.Equals(tag.Tile))
                return true;
        }

        return false;
    }


    // Bumped by ClearNonTiled / ClearTiled. Rasterization now runs off the ui thread, so
    // AddNonTiledLayer and AddTiledLayerAsync genuinely suspend and a render that was already
    // in flight when the canvas was wiped would otherwise append a stale, duplicate path.
    // The MapScale/CurrentExtent checks alone do not cover this: Refresh(false) re-renders at
    // the very same scale and extent (symbology change, visibility toggle, layer overrides).
    private int _nonTiledGeneration;

    private int _tiledGeneration;

    /// <summary>
    /// Projects the feature set to screen coordinates and rasterizes it, off the ui thread when
    /// the strategy allows it (see <see cref="RenderStrategy.CanRenderOffUiThread"/>).
    /// <para>
    /// Everything ui-affine must already be captured by the caller: <paramref name="mapToScreen"/>
    /// is a plain <see cref="Matrix"/> taken from <c>viewTransform.Value</c> rather than the live
    /// TransformGroup, and the screen size is passed in - so the worker never touches a
    /// DispatcherObject. This is what keeps the per-vertex projection, the GDI+ drawing and the
    /// png encode inside <see cref="ImageUtility.CreateBitmapImage(System.Drawing.Bitmap, System.Drawing.Imaging.ImageFormat)"/>
    /// off the ui thread.
    /// </para>
    /// </summary>
    private static Task<ImageBrush?> RenderToBrushAsync(
        RenderStrategy strategy,
        FeatureSet<sb.Point> featureSet,
        Matrix mapToScreen,
        double offsetX,
        double offsetY,
        int? newSrid,
        double mapScale,
        double screenWidth,
        double screenHeight,
        CancellationToken cancellationToken = default,
        Action<IEnumerable<Feature<sb.Point>>>? keepScreenFeatures = null)
    {
        // A cancelled render gives no brush, as an empty one does. The token is looked at before each
        // expensive part (the projection of every vertex, then the drawing) and inside the drawing.
        ImageBrush? Render()
        {
            if (cancellationToken.IsCancellationRequested)
                return null;

            Func<sb.Point, sb.Point> transform = p =>
            {
                var screen = mapToScreen.Transform(new Point(p.X - offsetX, p.Y - offsetY));

                return new sb.Point(screen.X, screen.Y);
            };

            var features = featureSet.Transform(transform, newSrid).Features;

            if (cancellationToken.IsCancellationRequested)
                return null;

            // for the label picture of the map, which is drawn from the same screen features
            keepScreenFeatures?.Invoke(features);

            return strategy.Render(features, mapScale, screenWidth, screenHeight, cancellationToken);
        }

        // TryPrepareForOffUiThread has to run here, on the ui thread, before any worker touches
        // the symbolizers' brushes
        var offUiThread = strategy.CanRenderOffUiThread && strategy.TryPrepareForOffUiThread();

        return offUiThread ? Task.Run(Render) : Task.FromResult(Render());
    }

    //This method should be improved. it is not working well
    private async Task AddTiledLayerAsync(VectorLayer layer, TileInfo tile)
    {
        var mapScale = MapScale;

        var totalExtent = this.CurrentExtent;

        var generation = _tiledGeneration;

        // plain Matrix rather than a TransformGroup clone: the render runs on a thread pool
        // thread and a TransformGroup is a DispatcherObject
        var _vt = viewTransform.Value;

        var layerTile = layer.TileManager.Find(tile);

        var drawGeneration = layer.TileManager.DrawGeneration;

        // the same picture is on its way (one of an older drawing is not: it will not be drawn)
        if (layerTile is null || (layerTile.IsProcessing && layerTile.ProcessingGeneration == drawGeneration))
            return;

        // nothing to do; the flag is left alone, as it may belong to a picture of an older drawing in progress
        if (tile.ZoomLevel != this.TileZoomLevel || HasTilePicture(layer, tile))
            return;

        layerTile.IsProcessing = true;

        layerTile.ProcessingGeneration = drawGeneration;

        try
        {
            var feature = await (layer.DataSource as IVectorDataSource)!.GetAsFeatureSetAsync(mapScale, tile.WebMercatorExtent);

            if (feature is null || feature.Features.IsNullOrEmpty())
                return;

            if (tile.ZoomLevel != this.TileZoomLevel || MapScale != mapScale)
                return;

            double tileScreenWidth = MapToScreen(tile.WebMercatorExtent.Width);

            double tileScreenHeight = MapToScreen(tile.WebMercatorExtent.Height);

            var area = ParseToRectangleGeometry(tile.WebMercatorExtent);

            var shiftX = tile.WebMercatorExtent.TopLeft.X - totalExtent.TopLeft.X;
            var shiftY = tile.WebMercatorExtent.TopLeft.Y - totalExtent.TopLeft.Y;

            var renderingStrategy = RenderStrategyContext.Create(layer);

            var imageBrush = await RenderToBrushAsync(
                renderingStrategy, feature, _vt, shiftX, shiftY, null, mapScale, tileScreenWidth, tileScreenHeight);

            // drawGeneration: the layer's tiles were wiped while this picture was made (restyle, new data, hidden);
            // HasTilePicture: another job drew this tile meanwhile (the pass of the layer and the job of the tile)
            if (drawGeneration != layer.TileManager.DrawGeneration || HasTilePicture(layer, tile))
                return;

            if (tile.ZoomLevel != this.TileZoomLevel || generation != _tiledGeneration)
            {
                Debug.Print($"MapViewer; {DateTime.Now.ToLongTimeString()}; AddTiledLayerAsync Layer escaped! ZoomLevel Conflict 3 {layer.LayerName} - {tile.ToShortString()} expected zoomLevel:{this.TileZoomLevel}");
                return;
            }

            if (imageBrush != null)
            {
                Path path = new Path()
                {
                    Data = area,
                    Tag = new LayerTag(mapScale) { Layer = layer, IsTiled = true, IsDrawn = true, IsNew = true, Tile = tile.Clone() },
                    Fill = imageBrush
                };

                layer.Element = path;

                this.mapView.Children.Add(path);

                Canvas.SetZIndex(path, layer.ZIndex);
            }
        }
        finally
        {
            // every exit has to clear this: the guard above skips a tile whose IsProcessing is
            // still set, so an early return used to leave that tile permanently unrenderable.
            // Unless a picture of a newer drawing has started meanwhile: the flag is that one's now.
            if (layerTile.ProcessingGeneration == drawGeneration)
                layerTile.IsProcessing = false;
        }
    }


    // todo: consider if layer was Labeled
    // cancellationToken: cancelled when the job of this render is no longer wanted. That happens only in
    // Refresh, which clears the non-tiled layers right after (a new generation), so a cancelled render is one
    // whose result would have been thrown away below anyway; the token only makes it stop sooner.
    private async Task AddNonTiledLayer(VectorLayer layer, CancellationToken cancellationToken = default)
    {
        try
        {
            if (this.CurrentTileInfos == null || cancellationToken.IsCancellationRequested)
                return;

            var extent = this.CurrentExtent;

            var mapScale = this.MapScale;

            var generation = _nonTiledGeneration;

            var feature = await (layer.DataSource as IVectorDataSource)!.GetAsFeatureSetAsync(mapScale, extent);

            if (feature is null || feature.Features.IsNullOrEmpty())
            {
                // nothing of the layer in this view: nothing of it to label either
                if (this.MapScale == mapScale && this.CurrentExtent == extent)
                    _labelBoard.Remove(layer);

                return;
            }

            if (cancellationToken.IsCancellationRequested || this.MapScale != mapScale || this.CurrentExtent != extent)
                return;

            // capture everything ui-affine before the render leaves the dispatcher: a plain
            // Matrix instead of this.MapToScreen (which reads the live TransformGroup) and the
            // canvas size instead of ActualWidth/ActualHeight
            var mapToScreen = this.viewTransform.Value;

            var screenWidth = this.mapView.ActualWidth;

            var screenHeight = this.mapView.ActualHeight;

            var renderingStrategy = RenderStrategyContext.Create(layer);

            // The labels of a layer of the map are not written into its own picture: those of all the layers
            // are placed together, in one picture above them (DrawLabelPictureAsync). A layer the map does not
            // manage (a temporary one) keeps its labels to itself, and so does one that asks to.
            var joinsLabelPicture = RenderStrategy.HasLabels(layer.Symbolizers, mapScale) && _layerManager.HasLayer(layer.LayerId) && !layer.WritesItsOwnLabels;

            renderingStrategy.LeaveLabelsOut = joinsLabelPicture;

            IEnumerable<Feature<sb.Point>>? screenFeatures = null;

            var imageBrush = await RenderToBrushAsync(
                renderingStrategy, feature, mapToScreen, 0, 0, 0, mapScale, screenWidth, screenHeight, cancellationToken,
                joinsLabelPicture ? features => screenFeatures = features : null);

            if (imageBrush is null || cancellationToken.IsCancellationRequested || this.MapScale != mapScale || this.CurrentExtent != extent || generation != _nonTiledGeneration)
                return;

            if (joinsLabelPicture && screenFeatures is not null)
            {
                _labelBoard.Set(layer, new LayerLabelSet(layer.Symbolizers, screenFeatures), mapScale, extent);

                WatchVisibilityForLabelPicture(layer);
            }
            else
                _labelBoard.Remove(layer);

            // built on the ui thread: it attaches the live viewTransform
            var area = ParseToRectangleGeometry(extent);

            Path path = new Path()
            {
                Data = area,
                Tag = new LayerTag(mapScale) { Layer = layer, IsTiled = false, IsDrawn = true, IsNew = true },
                Fill = imageBrush
            };

            layer.Element = path;

            this.mapView.Children.Add(path);

            Canvas.SetZIndex(path, layer.ZIndex);
        }
        catch (Exception ex)
        {
            // still swallowed so one bad layer cannot take the whole map down, but no longer
            // silent: a layer that fails here simply does not draw, which is otherwise
            // indistinguishable from an empty layer
            Debug.Print($"MapViewer; {DateTime.Now.ToLongTimeString()}; AddNonTiledLayer failed for {layer?.LayerName}: {ex}");
        }
        finally
        {
            // also when the layer drew nothing or was cancelled: the label picture is then decided by the
            // last layer render that ends
            RequestLabelPicture();
        }
    }

    #region The label picture (the labels of all the non-tiled layers, placed together)

    // the label sets of the layers drawn for the current view
    private readonly MapLabelBoard _labelBoard = new MapLabelBoard();

    private bool _isLabelPictureRequested;

    // a picture that was started before a newer one must not replace it
    private int _labelPictureVersion;

    // the layers whose visibility switch is listened to; weak, like the listening itself, so a removed layer is not kept
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ILayer, object> _labelWatchedLayers = new();

    /// <summary>
    /// Hiding a layer hides its picture through a binding, with no render: the label picture is in
    /// another element, so it has to be drawn again without the hidden layer (and with it when shown).
    /// </summary>
    private void WatchVisibilityForLabelPicture(ILayer layer)
    {
        if (_labelWatchedLayers.TryGetValue(layer, out _))
            return;

        _labelWatchedLayers.Add(layer, new object());

        System.ComponentModel.PropertyChangedEventManager.AddHandler(layer, LabelLayer_IsVisibleChanged, nameof(ILayer.IsVisible));
    }

    private void LabelLayer_IsVisibleChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => RequestLabelPicture();

    private static bool IsNonTiledLayerRender(Job job)
        => job.Tag.Tile is null && job.Tag.Layer is null && job.Tag.LayerType == LayerType.VectorLayer;

    private static bool IsLabelPicture(LayerTag tag) => tag.Layer is null && tag.Tile is null && tag.LayerType == LayerType.Label;

    /// <summary>
    /// Asks for the label picture to be drawn again. Asked many times in a row it is drawn once, and
    /// only when no layer render is queued or running: the last of them asks again when it ends, so
    /// the labels are placed once per refresh, with every layer known.
    /// </summary>
    private void RequestLabelPicture()
    {
        if (_isLabelPictureRequested)
            return;

        _isLabelPictureRequested = true;

        // below the priority of the render jobs: the job that asked has ended by the time this runs
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _isLabelPictureRequested = false;

            if (RenderJobs.Any(IsNonTiledLayerRender))
                return;

            _ = DrawLabelPictureAsync();
        }), DispatcherPriority.ContextIdle);
    }

    private async Task DrawLabelPictureAsync()
    {
        try
        {
            var version = ++_labelPictureVersion;

            if (this.CurrentTileInfos == null)
                return;

            var mapScale = this.MapScale;

            var extent = this.CurrentExtent;

            // the top layer first: it is labelled first and so takes the room it needs
            var layers = _labelBoard.GetSets(mapScale, extent)
                .Where(i => i.Key.CanRenderLayer(mapScale) && _layerManager.HasLayer(i.Key.LayerId))
                .OrderByDescending(i => i.Key.ZIndex)
                .ToList();

            if (layers.Count == 0)
            {
                RemoveLabelPicture();

                return;
            }

            var sets = layers.Select(i => i.Value).ToList();

            var screenWidth = this.mapView.ActualWidth;

            var screenHeight = this.mapView.ActualHeight;

            // here, on the ui thread, before a worker touches the symbolizers' brushes and fonts
            var offUiThread = true;

            foreach (var set in sets)
                offUiThread &= new GdiBitmapRenderStrategy(set.Symbolizers).TryPrepareForOffUiThread();

            ImageBrush? Render() => GdiBitmapRenderStrategy.RenderLabels(sets, mapScale, screenWidth, screenHeight);

            var imageBrush = offUiThread ? await Task.Run(Render) : Render();

            if (version != _labelPictureVersion || this.MapScale != mapScale || this.CurrentExtent != extent)
                return;

            RemoveLabelPicture();

            if (imageBrush is null)
                return;

            Path path = new Path()
            {
                Data = ParseToRectangleGeometry(extent),
                Tag = new LayerTag(mapScale) { LayerType = LayerType.Label, IsTiled = false, IsDrawn = true, IsNew = true },
                Fill = imageBrush,
                IsHitTestVisible = false,
            };

            this.mapView.Children.Add(path);

            // above every vector layer, labelled or not; added last, so also above the top one
            var top = layers[0].Key.ZIndex;

            foreach (var layer in _layerManager.GetOrderedLayers())
            {
                if (layer is VectorLayer)
                    top = Math.Max(top, layer.ZIndex);
            }

            Canvas.SetZIndex(path, top);
        }
        catch (Exception ex)
        {
            Debug.Print($"MapViewer; {DateTime.Now.ToLongTimeString()}; DrawLabelPictureAsync failed: {ex}");
        }
    }

    private void RemoveLabelPicture()
    {
        for (int i = this.mapView.Children.Count - 1; i >= 0; i--)
        {
            if (this.mapView.Children[i] is FrameworkElement { Tag: LayerTag tag } && IsLabelPicture(tag))
                this.mapView.Children.RemoveAt(i);
        }
    }

    #endregion

    /// <summary>The geometry that draws where the map shows <paramref name="mapBoundingBox"/>.</summary>
    private Geometry ParseToRectangleGeometry(sb.BoundingBox mapBoundingBox) => _placement.Place(mapBoundingBox);


    private void AddSpecialLineLayer(SpecialLineLayer layer, Action mouseDown = null)
    {
        var paths = layer.GetPaths(this.viewTransform, this.CurrentExtent, mouseDown);

        foreach (var item in paths)
        {
            (item.RenderTransform as TransformGroup).Children.Add(this.panTransformForPoints);

            item.Tag = new LayerTag(0) { IsTiled = false, Layer = layer, LayerType = LayerType.AnimatingItem };

            if (!this.mapView.Children.Contains(item))
            {
                this.mapView.Children.Add(item);

                //Canvas.SetZIndex(item, int.MaxValue);
                Canvas.SetZIndex(item, layer.ZIndex);
            }
        }

    }

    private void AddEditableFeatureLayer(EditableFeatureLayer layer)
    {
        var path = layer.GetPath(this.viewTransform);

        //path.RenderTransform = this.viewTransform;
        path.RenderTransform = this.panTransformForPoints;

        path.Tag = new LayerTag(0) { Layer = layer, IsTiled = false, LayerType = LayerType.EditableItem };

        this.mapView.Children.Add(path);

        Canvas.SetZIndex(path, layer.ZIndex);

        // each piece of a cut line in its own colour, over the edit's path (none unless the pieces are to become
        // separate features); they are made again each time, and go with the layer's other elements
        foreach (var piece in layer.GetPiecePaths())
        {
            piece.RenderTransform = this.panTransformForPoints;

            piece.Tag = new LayerTag(0) { Layer = layer, IsTiled = false, LayerType = LayerType.EditableItem };

            this.mapView.Children.Add(piece);

            Canvas.SetZIndex(piece, layer.ZIndex);
        }

        // the band of the part picked in the geometry details window: under the lines (empty when none is picked)
        var highlight = layer.GetHighlightPath();

        highlight.RenderTransform = this.panTransformForPoints;

        highlight.Tag = new LayerTag(0) { Layer = layer, IsTiled = false, LayerType = LayerType.EditableItem };

        if (!IsOnMapCanvas(highlight))
            this.mapView.Children.Add(highlight);

        Canvas.SetZIndex(highlight, layer.ZIndex - 1);

        foreach (var band in layer.GetSketchPaths())
        {
            band.RenderTransform = this.panTransformForPoints;

            band.Tag = new LayerTag(0) { Layer = layer, IsTiled = false, LayerType = LayerType.EditableItem };

            if (!IsOnMapCanvas(band))
                this.mapView.Children.Add(band);

            // a fill goes under the lines of the sketch
            Canvas.SetZIndex(band, band.Fill is null ? layer.ZIndex : layer.ZIndex - 1);
        }

        AddComplexLayer(layer.GetVertices(), false);

        //if (layer.Options.IsMeasureVisible)
        //{
        AddComplexLayer(layer.GetEdgeLengths(), true);
        //}

        AddComplexLayer(layer.GetPrimaryVerticesLabels(), true);

        // what each piece of a cut line becomes
        AddComplexLayer(layer.GetPieceTags(), false);
    }



    private async Task AddLayer(RasterLayer layer, sb.BoundingBox boundingBox)
    {
        var paths = await layer.ParseToPath(boundingBox, ParseToRectangleGeometry, this.MapScale, GetUnitDistance());

        foreach (var item in paths)
        {
            if (layer.Type == LayerType.BaseMap)
            {
                this.mapView.Children.Insert(0, item);
            }
            else
            {
                this.mapView.Children.Add(item);
            }
        }
    }

    // cancellationToken: cancelled when the tile left the view or the zoom level. The tile is reported
    // again (ExtentManager) and gets a new job when it comes back, so a cancelled one just stops: its
    // download is given up and nothing is drawn.
    private async Task AddTileServiceLayerAsync(TileServiceLayer layer, TileInfo tile, CancellationToken cancellationToken = default)
    {
        try
        {
            if (_presenter == null || cancellationToken.IsCancellationRequested)
                return;

            // HasLayer: a base map layer replaced by RequestSetTileService (which runs twice at
            // startup) keeps the same provider, so the provider check alone lets its queued and
            // in-flight tiles land on top of the new layer's; those orphans no longer follow the
            // ribbon's opacity because only layers still in the manager are updated.
            if (tile.ZoomLevel != TileZoomLevel || !layer.HasTheSameMapProvider(_presenter.SelectedMapProvider) || !_layerManager.HasLayer(layer.LayerId))
                return;

            // 1401.11.07
            var geoImage = await layer.GetTileAsync(tile, _presenter.HttpClient, cancellationToken);

            if (cancellationToken.IsCancellationRequested || tile.ZoomLevel != TileZoomLevel || !layer.HasTheSameMapProvider(this._presenter.SelectedMapProvider) || !_layerManager.HasLayer(layer.LayerId))
                return;

            var webMercatorExtent = geoImage.GeodeticWgs84BoundingBox.Transform(MapProjects.GeodeticWgs84ToWebMercator);

            //var tileWebMercatorExtent = tile.WebMercatorExtent;

            //if (webMercatorExtent != tileWebMercatorExtent)
            //{

            //}

            //var prevTileX = new TileInfo(tile.RowNumber, tile.ColumnNumber - 1, tile.ZoomLevel);
            //var nextTileX = new TileInfo(tile.RowNumber, tile.ColumnNumber + 1, tile.ZoomLevel);
            //var nextTileY = new TileInfo(tile.RowNumber + 1, tile.ColumnNumber, tile.ZoomLevel);

            //if (prevTileX.WebMercatorExtent.XMax != tile.WebMercatorExtent.XMin)
            //{

            //}
            //if (nextTileX.WebMercatorExtent.XMin != tile.WebMercatorExtent.XMax)
            //{// this break point never hit
            //}
            //if (nextTileY.WebMercatorExtent.YMax != tile.WebMercatorExtent.YMin)
            //{// this break point never hit

            //}

            //if (tile.ZoomLevel > 19)
            //{
            //    double overlapEpsilon = GetUnitDistance() / MapScale ;

            //    webMercatorExtent = webMercatorExtent.Extend(overlapEpsilon);
            //}

            var area = ParseToRectangleGeometry(webMercatorExtent);

            ImageBrush fill;

            try
            {
                fill = new ImageBrush(IRI.Maptor.Presentation.Wpf.Helpers.ImageUtility.CreateBitmapImage(geoImage.Image));
            }
            catch (Exception ex)
            {
                fill = new ImageBrush();
                Debug.WriteLine($"MapViewer; AddLayerAsync(TileServiceLayer) {ex.Message}");
            }

            Path path = new Path()
            {
                Fill = fill,
                //Data = geometry,
                Data = area,
                StrokeThickness = _presenter.MapSettings.ShowTileBorder ? 1 : 0,
                Stroke = Brushes.Gray,
                StrokeDashArray = [2, 3],
                Tag = new LayerTag(this.MapScale) { Layer = layer, Tile = tile },
                //ToolTip = $"XMin: {webMercatorExtent.XMin:G18}, XMax: {webMercatorExtent.XMax:G18}",
                //SnapsToDevicePixels = true,
                //UseLayoutRounding = true,
                //ClipToBounds = true,
            };

            layer.Element = path;

            if (layer.Type == LayerType.BaseMap)
            {
                this.mapView.Children.Insert(0, path);
            }
            else
            {
                this.mapView.Children.Add(path);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // the tile is no longer wanted: the expected end of a cancelled download
        }
        catch (Exception ex)
        {
            // still swallowed so one bad tile cannot take the whole map down, but no longer modal:
            // this runs once per failing tile, including during shutdown and sign-out churn, where a
            // message box per tile is unusable
            Debug.Print($"MapViewer; {DateTime.Now.ToLongTimeString()}; AddLayerAsync(RasterLayer) failed: {ex}");
        }
    }

    #endregion


    #region Refresh

    private void RefreshBaseMaps()
    {
        this.Clear(tag => (tag.IsTiled || tag.LayerType == LayerType.BaseMap), false);

        var tiles = this.CurrentTileInfos;

        if (tiles == null)
            return;

        // 1401.12.05
        IEnumerable<ILayer> infos = this._layerManager.UpdateAndGetLayers(InverseMapScale, RenderMode.Tiled).ToList();

        foreach (var tile in tiles)
        {
            RefreshTiles(infos, tile, layer => layer.RenderMode == RenderMode.Tiled && layer.Type == LayerType.BaseMap);
        }
    }

    public void RefreshTiles(IEnumerable<ILayer> infos, TileInfo tile, Func<ILayer, bool> criteria)
    {
        double mapScale = MapScale;

        // cancelled when the tile leaves the view or the zoom level (StopUnnecessaryJobs, ExtentManager_OnTilesRemoved)
        Func<CancellationToken, Task> action = async cancellationToken =>
        {
            var tasks = new List<Task>();

            foreach (ILayer item in infos)
            {
                if (!item.CanRenderLayer(mapScale))
                {
                    if (item is IWpfLayer wi1) wi1.Element = null;

                    continue;
                }

                if (this.CurrentTileInfos == null || !this.CurrentTileInfos.Contains(tile))
                    return;

                if (item.RenderMode != RenderMode.Tiled)
                    continue;

                //Do not draw if criteria not satisfied
                if (criteria(item))
                {
                    if (item is VectorLayer vectorLayer)
                    {
                        vectorLayer.TileManager.TryAdd(tile);

                        // without the token: when the tile comes back while this render is still running, the
                        // new job skips it (IsProcessing) and this one has to finish the drawing
                        tasks.Add(AddTiledLayerAsync(vectorLayer, tile));
                    }
                    else if (item is TileServiceLayer tileServiceLayer)
                    {
                        tasks.Add(AddTileServiceLayerAsync(tileServiceLayer, tile, cancellationToken));
                    }
                    else
                    {
                        //return;
                        throw new NotImplementedException();
                    }
                }
            }

            // Await all layers for this tile together instead of one-by-one so a slow
            // basemap download cannot block tiled vector layers from rendering.
            try
            {
                await Task.WhenAll(tasks);
            }
            catch (Exception ex)
            {
                Debug.Print($"MapViewer; {DateTime.Now.ToLongTimeString()}; RefreshTiles WhenAll failed: {ex}");
            }
        };

        RenderJobs.Enqueue(new LayerTag(mapScale) { LayerType = LayerType.None, Tile = tile }, action);

    }

    private void RefreshLayerVisibility(ILayer layer)
    {
        if (layer == null)
            return;

        //Clear current layer
        this.ClearLayer(layer, remove: false, forceRemove: false);

        if (layer.RenderMode == RenderMode.Tiled && layer is VectorLayer vectorLayer)
        {
            AddTiledLayer(vectorLayer);
        }
        else
        {
            AddLayer(layer);
        }
    }

    //POTENTIALLY ERROR PRONE; Check if exceptions are caught correctly; 
    //POTENTIALLY ERROR PRONE; Captured Variables
    //IMPROVEMENT; use vector approach for light vector layers instead of "AddLayerAsDrawing"
    public void Refresh(bool isNewExtent)
    {
        if (this.CurrentTileInfos == null)
            return;

        StopUnnecessaryJobs();

        ClearNonTiled();

        var mapScale = this.MapScale;

        IEnumerable<ILayer> infos = this._layerManager.UpdateAndGetLayers(1.0 / mapScale, RenderMode.Default);

        if (infos == null) return;

        foreach (ILayer item in infos)
        {
            if (!item.CanRenderLayer(mapScale))
            {
                if (item is IWpfLayer wi2) wi2.Element = null;

                continue;
            }

            if (MapScale != mapScale)
                return;

            if (item.RenderMode == RenderMode.Tiled)
                continue;

            AddLayer(item);
        }
        //****************************

        //ResetViewTransformForPoints();
        this.panTransformForPoints.X = 0;
        this.panTransformForPoints.Y = 0;

        this.OnExtentChanged?.Invoke(null, isNewExtent);
    }

    #endregion

    #region Edge handle

    // While a geometry is edited, a handle shows on the edge under the pointer (within EdgeHandleReach pixels of it,
    // and not near a vertex): a press there inserts a vertex and drags it, a click leaves it where it was inserted.
    // It replaces the mid-vertex circles (decided 2026-11-28).
    // When "midpoints" is on in snapping, near the middle of the edge the handle sits on the middle (decision D6).
    // The handle is the snap marker (a circle on the edge, the triangle on a middle); nothing is created per edge.

    //
    // A line has one more handle beyond each of its ends, on the line continued straight (EndHandleOffset pixels
    // from the end); it shows when the pointer is near that place. A press there makes the line longer by a vertex
    // and drags it, as a press on an edge handle does.

    private EditableFeatureLayer.EdgeHit? _edgeHandleHit;

    // true while the handle beyond an end of a line is shown
    private bool _isLineEndHandleShown;

    private EdgeHandleMarker? _edgeHandleMarker;

    // why a sketch cannot be finished yet, beside the pointer (step 7)
    private PointerHint? _pointerHint;

    private Cursor EdgeHandleCursor => AddVertexCursor ?? Cursors.Cross;

    // the edited layer while editing a line or a polygon, and only then
    private EditableFeatureLayer? EdgeHandleLayer
        => CurrentEditingLayer is { CanInsertVertices: true } layer && this.Status != MapStatus.Drawing && !itemIsMoving &&
           !IsContinuingLine && !IsEditSketching &&
           !_layersOverHandleLimit.Contains(layer.GetVertices())
            ? layer
            : null;

    /// <summary>The edge and the point of it a press at <paramref name="screenPoint"/> would insert a vertex at, or null.</summary>
    private (EditableFeatureLayer.EdgeHit Hit, sb.Point At, bool IsMiddle)? EdgeHandleAt(Point screenPoint, object? originalSource)
    {
        if (EdgeHandleLayer is not { } layer || this.viewTransform is null)
            return null;

        // over a marker of the map (a vertex, a label, a text, an option button): that one is meant
        if (IsOverMapMarker(originalSource))
            return null;

        var mapPoint = ScreenToMap(screenPoint).AsPoint();

        if (layer.FindEdge(mapPoint, ScreenToMap(EditableFeatureLayer.EdgeHandleReach), ScreenToMap(EditableFeatureLayer.VertexReach)) is not { } hit)
            return null;

        var settings = _presenter?.MapSettings;

        var snapToMiddle = _presenter?.SketchBar.Snapping.IsEnabled == true && settings?.Snapping_ToMidpoints == true;

        var tolerance = ScreenToMap(settings?.Snapping_TolerancePixels ?? MapSnapper.DefaultTolerancePixels);

        var middle = hit.Middle;

        if (snapToMiddle && Math.Sqrt(Math.Pow(mapPoint.X - middle.X, 2) + Math.Pow(mapPoint.Y - middle.Y, 2)) <= tolerance)
            return (hit, middle, true);

        return (hit, hit.Point, false);
    }

    /// <summary>The end of the edited line whose end handle a press at <paramref name="screenPoint"/> would make the line longer from, or null.</summary>
    private EditableFeatureLayer.LineEndHit? LineEndHandleAt(Point screenPoint, object? originalSource)
    {
        if (EdgeHandleLayer is not { } layer || this.viewTransform is null || IsOverMapMarker(originalSource))
            return null;

        return layer.FindLineEnd(
            ScreenToMap(screenPoint).AsPoint(),
            ScreenToMap(EditableFeatureLayer.EndHandleOffset),
            ScreenToMap(EditableFeatureLayer.EndHandleReach));
    }

    // true when the pointer is over a marker on the map canvas: something on it is meant, not the edge below
    private bool IsOverMapMarker(object? originalSource)
    {
        var node = originalSource as DependencyObject;

        while (node is not null && !ReferenceEquals(node, this.mapView))
        {
            if (node is FrameworkElement { Tag: LayerTag tag } && (tag.Layer is SpecialPointLayer || tag.LayerType == LayerType.RightClickOption))
                return true;

            node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        }

        return false;
    }

    private void MapView_MouseMoveForEdgeHandle(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed || e.RightButton == MouseButtonState.Pressed || e.MiddleButton == MouseButtonState.Pressed)
        {
            HideEdgeHandle();
            return;
        }

        // a line being edited can be trimmed or extended to the edges around it: they are loaded before the right
        // click that asks for them (snapping loads them only while a point is placed or dragged)
        if (EdgeHandleLayer is { HasArea: false, Options.IsMeasureMode: false })
            _snapper?.Prepare();

        if (EdgeHandleAt(e.GetPosition(this.mapView), e.OriginalSource) is not { } handle)
        {
            // not on an edge: the handle beyond an end of a line, when the pointer is near it
            if (LineEndHandleAt(e.GetPosition(this.mapView), e.OriginalSource) is { } end)
            {
                _edgeHandleHit = null;

                _isLineEndHandleShown = true;

                _snapMarker?.Hide();

                _edgeHandleMarker?.Show(MapToScreen(end.At.AsWpfPoint()));

                this.mapView.Cursor = EdgeHandleCursor;
            }
            else
            {
                HideEdgeHandle();
            }

            return;
        }

        _isLineEndHandleShown = false;

        _edgeHandleHit = handle.Hit;

        var screenPoint = MapToScreen(handle.At.AsWpfPoint());

        // the circle with a plus on an edge; on its middle the snap marker's triangle
        if (handle.IsMiddle)
        {
            _edgeHandleMarker?.Hide();
            _snapMarker?.Show(screenPoint, SnapKind.Midpoint);
        }
        else
        {
            _snapMarker?.Hide();
            _edgeHandleMarker?.Show(screenPoint);
        }

        this.mapView.Cursor = EdgeHandleCursor;
    }

    private void HideEdgeHandle()
    {
        if (_edgeHandleHit is null && !_isLineEndHandleShown)
            return;

        _edgeHandleHit = null;

        _isLineEndHandleShown = false;

        _snapMarker?.Hide();

        _edgeHandleMarker?.Hide();

        if (ReferenceEquals(this.mapView.Cursor, EdgeHandleCursor))
            this.mapView.Cursor = _activeCursor;
    }

    // a press on the handle: insert the vertex and start dragging it at once, as a press on a vertex does; a release
    // without a move leaves it where it was inserted (the click rule of vertices)
    private void MapView_PreviewMouseDownForEdgeHandle(object sender, MouseButtonEventArgs e)
    {
        // a press that selects vertices (MapViewer.VertexSelect.cs) is not one on an edge
        if (e.ChangedButton != MouseButton.Left || e.Handled)
            return;

        // a double click ends "continue line": its first click has added a point, its second one adds none (seen
        // here, before the vertex just added under the pointer takes the press)
        if (IsContinuingLine && e.ClickCount >= 2)
        {
            e.Handled = true;

            EndContinueLine();

            return;
        }

        // worked out again for this press: the handle shown may be from before a key, a zoom or a refresh
        var handle = EdgeHandleAt(e.GetPosition(this.mapView), e.OriginalSource);

        var lineEnd = handle is null ? LineEndHandleAt(e.GetPosition(this.mapView), e.OriginalSource) : null;

        HideEdgeHandle();

        if (EdgeHandleLayer is not { } layer || (handle is null && lineEnd is null))
            return;

        e.Handled = true;

        var inserted = handle is { } edge
            ? layer.InsertVertex(edge.Hit, edge.At)
            : layer.ExtendLineAt(lineEnd!.Value.End, lineEnd.Value.At);

        if (inserted is not { Element: { } element })
            return;

        // the layer was refreshed: the new vertex is on the map now, unless it is out of view
        if (!IsOnMapCanvas(element))
            return;

        // the insert was the step of undo: the drag that follows is part of it
        StartMoveableItemSession(element, e.GetPosition(this.mapView), recordsUndo: false);
    }

    private void MapView_MouseLeaveForEdgeHandle(object sender, MouseEventArgs e) => HideEdgeHandle();

    #endregion

    #region Continue line

    // While a line is edited, "continue line" in the options of its first or last vertex makes every click on the
    // map add a vertex at that end, snapped as a drawn point is, with a dashed segment from the end to the pointer.
    // Enter, Esc, a right click or a double click goes back to the plain edit; the edit itself goes on. Backspace
    // takes the last added point away. It is a draw phase (BeginDrawPhase) without a drawing layer, so no guides and
    // no typed values; the pan of the edit is put back when it ends.

    // the end being continued, by its part and side: the vertex itself changes with every point added and with undo
    private (int Part, bool IsFirst)? _continuedLineEnd;

    // the points added since "continue line" that are still there: what Backspace can take away
    private int _continuedPointCount;

    private ContinueLineBand? _continueLineBand;

    private bool IsContinuingLine => _continuedLineEnd is not null;

    // the vertex at the end being continued, as it is now
    private Locateable? ContinuedLineEnd
        => _continuedLineEnd is { } end ? CurrentEditingLayer?.GetLineEnd(end.Part, end.IsFirst) : null;

    private void BeginContinueLine(Locateable end)
    {
        if (CurrentEditingLayer is not { } layer || this.Status == MapStatus.Drawing || layer.LineEndOf(end) is not { } address)
            return;

        RemoveRightClickOptions();

        HideEdgeHandle();

        // the pan of the edit off: the draw phase pans by itself
        ResetMapViewEvents();

        SetCursor(this.CursorSettings[MapAction.DrawPolyline]);

        BeginDrawPhase(
            onConfirmedClick: AddPointToContinuedLine,
            onMove: ShowContinueLineBand,
            onAfterPan: ShowContinueLineBand,
            onDoubleClick: EndContinueLine);

        // after BeginDrawPhase: it ends the phase before it, and with it a line being continued
        _continuedLineEnd = address;

        _continuedPointCount = 0;
    }

    private void AddPointToContinuedLine(sb.Point point)
    {
        if (CurrentEditingLayer is not { } layer || ContinuedLineEnd is not { } end)
        {
            EndContinueLine();

            return;
        }

        if (layer.ExtendLineAt(end, point) is not null)
            _continuedPointCount++;

        ShowContinueLineBand(point);
    }

    private void ShowContinueLineBand(sb.Point point)
    {
        if (ContinuedLineEnd is not { } end || point.IsNaN())
        {
            _continueLineBand?.Hide();

            return;
        }

        _continueLineBand?.Show(MapToScreen(new Point(end.X, end.Y)), MapToScreen(point.AsWpfPoint()));
    }

    /// <summary>Back from "continue line" to the plain edit of the geometry, with its pan.</summary>
    private void EndContinueLine()
    {
        if (!IsContinuingLine)
            return;

        // ends the draw phase and, in it, the line being continued
        ActivatePanMode();

        UpdateMapCursor();
    }

    #endregion

    #region A line drawn in an edit

    // Cut polygon, Reshape, Add hole and Add part let the user draw a line (or a ring) in the edit; the edit does the
    // rest with it (EditableFeatureLayer.Shapes.cs). It is a draw phase, as "continue line" is, so a click is snapped
    // (also onto the edited shape itself), guides and typed values work from the last point, and a drag pans. A cut
    // or a new stretch ends by itself with a click on the outline; a ring with a click on its first point; any of
    // them with Enter or a double click. When the line makes nothing, a note says why and the drawing goes on.
    // Backspace (and Ctrl+Z) takes the last point away; Esc or a right click ends it with no change. While it is
    // drawn, what it would make is tinted under it.

    private EditSketchKind? _editSketchKind;

    private readonly List<sb.Point> _editSketchPoints = new();

    private EditSketchMarks? _editSketchMarks;

    private MapNote? _editSketchNote;

    // in pixels: a click this near the outline ends a cut or a new stretch there; this near the first point, a ring
    private const double OutlineReachPixels = 6;
    private const double CloseRingPixels = 8;

    private bool IsEditSketching => _editSketchKind is not null;

    /// <summary>What a line is being drawn for in the edit, or null; for tests.</summary>
    public EditSketchKind? EditSketchOnMap => _editSketchKind;

    /// <summary>The points of the line drawn in the edit so far (Web Mercator); for tests.</summary>
    public IReadOnlyList<sb.Point> EditSketchPoints => _editSketchPoints;

    /// <summary>The marks of the line drawn in the edit; for tests.</summary>
    public EditSketchMarks? EditSketchMarksOnMap => _editSketchMarks;

    /// <summary>The note at the top while a line is drawn in the edit; for tests.</summary>
    public MapNote? EditSketchNoteOnMap => _editSketchNote;

    private bool EditSketchClosesRing
        => _editSketchKind == EditSketchKind.AddHole || (_editSketchKind == EditSketchKind.AddPart && CurrentEditingLayer?.HasArea == true);

    private void BeginEditSketch(EditSketchKind kind, sb.Point? start)
    {
        if (CurrentEditingLayer is null || this.Status == MapStatus.Drawing)
            return;

        EndContinueLine();

        // the line drawn now has the map and its note
        EndVertexSelect();

        RemoveRightClickOptions();

        HideEdgeHandle();

        // the pan of the edit off: the draw phase pans by itself
        ResetMapViewEvents();

        SetCursor(this.CursorSettings[MapAction.DrawPolyline]);

        BeginDrawPhase(
            onConfirmedClick: AddEditSketchPoint,
            onMove: ShowEditSketch,
            onAfterPan: ShowEditSketch,
            onDoubleClick: () => FinishEditSketch());

        // after BeginDrawPhase: it ends the phase before it, and with it a line drawn before
        _editSketchKind = kind;

        // a click on a corner is a point of the line, not a press on the vertex
        CurrentEditingLayer.HandlesIgnoreClicks = true;

        _editSketchPoints.Clear();

        // an offset draws no line: the pointer gives its side and distance (MapViewer.Offset.cs)
        if (EditableFeatureLayer.IsOffset(kind))
        {
            BeginOffset(CurrentEditingLayer, start);

            return;
        }

        // nor does a move, a copy or a turn (MapViewer.Transform.cs)
        if (EditableFeatureLayer.IsTransform(kind))
        {
            BeginTransform(CurrentEditingLayer, kind, start);

            return;
        }

        if (start is { } from)
            _editSketchPoints.Add(new sb.Point(from.X, from.Y));

        var localization = IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance;

        var note = kind switch
        {
            EditSketchKind.Cut or EditSketchKind.CutIntoFeatures => "map_sketch_cutNote",
            EditSketchKind.Reshape => "map_sketch_reshapeNote",
            EditSketchKind.AddHole => "map_sketch_holeNote",
            _ => "map_sketch_partNote",
        };

        _editSketchNote?.Show(localization[note], localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);

        ShowEditSketch(sb.Point.NaN);
    }

    private void AddEditSketchPoint(sb.Point point)
    {
        if (CurrentEditingLayer is not { } layer || _editSketchKind is not { } kind)
        {
            EndEditSketch();

            return;
        }

        if (point.IsNaN())
            return;

        if (EditableFeatureLayer.IsOffset(kind))
        {
            ClickOffset(point);

            return;
        }

        if (EditableFeatureLayer.IsTransform(kind))
        {
            ClickTransform(point);

            return;
        }

        if (kind is EditSketchKind.AddHole or EditSketchKind.AddPart)
        {
            // a click on the first point closes the ring
            if (EditSketchClosesRing && _editSketchPoints.Count >= 3 &&
                (MapToScreen(_editSketchPoints[0].AsWpfPoint()) - MapToScreen(point.AsWpfPoint())).Length <= CloseRingPixels)
            {
                FinishEditSketch();

                return;
            }

            _editSketchPoints.Add(point);

            ShowEditSketch(point);

            return;
        }

        var reach = ScreenToMap(OutlineReachPixels);

        var onOutline = layer.NearestOnOutline(point, reach);

        // the first point of a new stretch or a cut started from the sketch bar: on the outline when near it
        if (_editSketchPoints.Count == 0)
        {
            _editSketchPoints.Add(onOutline ?? point);

            ShowEditSketch(point);

            return;
        }

        // back on the outline (not where the line just was): the cut or the stretch ends here
        if (onOutline is { } end && Distance(end, _editSketchPoints[_editSketchPoints.Count - 1]) > reach)
        {
            _editSketchPoints.Add(end);

            if (FinishEditSketch())
                return;

            // it made nothing: the point goes, the drawing goes on (the note says why)
            _editSketchPoints.RemoveAt(_editSketchPoints.Count - 1);

            ShowEditSketch(point);

            return;
        }

        _editSketchPoints.Add(point);

        ShowEditSketch(point);
    }

    private static double Distance(sb.Point p, sb.Point q) => Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y));

    /// <summary>Hands the line to the edit; true when it made a change (the drawing is then over), false with a note why not.</summary>
    private bool FinishEditSketch()
    {
        if (CurrentEditingLayer is not { } layer || _editSketchKind is not { } kind)
            return false;

        if (EditableFeatureLayer.IsOffset(kind))
            return PlaceOffset();

        if (EditableFeatureLayer.IsTransform(kind))
            return PlaceTransform();

        var points = _editSketchPoints.Select(p => new sb.Point(p.X, p.Y)).ToList();

        var done = kind switch
        {
            EditSketchKind.Cut => layer.TryCut(points, intoFeatures: false),
            EditSketchKind.CutIntoFeatures => layer.TryCut(points, intoFeatures: true),
            EditSketchKind.Reshape => layer.TryReshape(points),
            EditSketchKind.AddHole => layer.TryAddHole(points),
            _ => layer.TryAddPart(points),
        };

        if (done)
        {
            EndEditSketch();

            return true;
        }

        var localization = IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance;

        var why = kind switch
        {
            EditSketchKind.Cut or EditSketchKind.CutIntoFeatures => "map_sketch_cutNothing",
            EditSketchKind.Reshape => "map_sketch_reshapeNothing",
            EditSketchKind.AddHole => "map_sketch_holeNotInside",
            _ => layer.HasArea ? "map_sketch_partNotOutside" : null,
        };

        var text = why is null
            ? string.Format(localization["map_draw_notEnoughPoints"], IRI.Maptor.Presentation.Core.Localization.LocalizationManager.GetLocalizedNumberString(2))
            : localization[why];

        _pointerHint?.Show(Mouse.GetPosition(this.mapOverlay), text, localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);

        return false;
    }

    /// <summary>Back from the line drawn in the edit to the plain edit, with its pan; nothing is changed.</summary>
    private void EndEditSketch()
    {
        if (!IsEditSketching)
            return;

        // ends the draw phase and, in it, the line being drawn
        ActivatePanMode();

        UpdateMapCursor();
    }

    // Backspace and Ctrl+Z: the last point goes (a traced stretch whole); with none left to take, the drawing ends
    private void TakeBackEditSketchPoint()
    {
        if (IsOffsetting)
        {
            TakeBackOffset();

            return;
        }

        if (IsTransforming)
        {
            TakeBackTransform();

            return;
        }

        if (TryTakeBackTracedEditSketch())
        {
            _drawPhaseGesture?.RaiseHover();

            return;
        }

        if (_editSketchPoints.Count <= 1)
        {
            EndEditSketch();

            return;
        }

        _editSketchPoints.RemoveAt(_editSketchPoints.Count - 1);

        _drawPhaseGesture?.RaiseHover();
    }

    private void ShowEditSketch(sb.Point pointer)
    {
        if (_editSketchKind is not { } kind || CurrentEditingLayer is not { } layer || _editSketchMarks is null)
            return;

        if (EditableFeatureLayer.IsOffset(kind))
        {
            ShowOffset(pointer);

            return;
        }

        if (EditableFeatureLayer.IsTransform(kind))
        {
            ShowTransform(pointer);

            return;
        }

        var hasPointer = !pointer.IsNaN();

        // the points a click would trace go with the placed ones, so the line and what it would make follow them
        var traced = hasPointer && _traceWay is { Count: > 2 } way ? way.Skip(1).Take(way.Count - 2).ToList() : new List<sb.Point>();

        var placed = _editSketchPoints.Concat(traced).Select(p => MapToScreen(p.AsWpfPoint())).ToList();

        _editSketchMarks.ShowLine(placed, hasPointer ? MapToScreen(pointer.AsWpfPoint()) : null, EditSketchClosesRing);

        var areas = new List<(IReadOnlyList<IReadOnlyList<Point>> Rings, Color Colour, bool Outlined)>();

        // what the line would make if it ended at the pointer (on the outline when near it)
        var line = _editSketchPoints.Concat(traced).ToList();

        if (hasPointer)
            line.Add(layer.NearestOnOutline(pointer, ScreenToMap(OutlineReachPixels)) ?? pointer);

        if (kind is EditSketchKind.Cut or EditSketchKind.CutIntoFeatures && layer.CutPreview(line) is { } pieces)
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                var colour = (System.Windows.Application.Current?.TryFindResource(EditableFeatureLayer.PieceBrushKey(i + 1)) as SolidColorBrush)?.Color ?? Colors.SteelBlue;

                areas.Add((ScreenRings(pieces[i]), colour, false));
            }
        }
        else if (kind == EditSketchKind.Reshape && layer.HasArea && layer.ReshapePreview(line) is { } shape)
        {
            var old = layer.GetLastGeometry();

            // green what is added, red what is taken off
            if (PolygonBoolean.Difference(shape, old, false, 1e-6) is { } added)
                areas.Add((ScreenRings(added), Color.FromRgb(0x16, 0xA3, 0x4A), true));

            if (PolygonBoolean.Difference(old, shape, false, 1e-6) is { } removed)
                areas.Add((ScreenRings(removed), Color.FromRgb(0xDC, 0x26, 0x26), true));
        }

        _editSketchMarks.ShowAreas(areas);
    }

    // every ring of a polygon or a multipolygon, on the screen
    private IReadOnlyList<IReadOnlyList<Point>> ScreenRings(Geometry<sb.Point> geometry)
        => PolygonMeasure.PolygonsOf(geometry)
            .SelectMany(polygon => PolygonMeasure.RingsOf(polygon))
            .Select(ring => (IReadOnlyList<Point>)ring.Select(p => MapToScreen(new Point(p.X, p.Y))).ToList())
            .ToList();

    #endregion

    #region Moveable Item

    // Moveable-item handlers (vertex drag during edit/draw, draggable markers) are
    // attached per-element, independent of the MapAction interaction-session model,
    // and intentionally coexist with whatever gesture/interaction is active.
    // Coordination is via the `itemIsMoving` flag: while an element is being dragged,
    // ClickOrPanGesture (draw/select-point), pan, and rectangle handlers all early-return
    // on `itemIsMoving`, so a vertex drag never triggers a map pan or a stray click.
    // Element_MouseDownForMoveableItem also sets e.Handled so the gesture's MouseUp
    // skips its click/pan logic for that gesture stroke.
    bool itemIsMoving = false;

    FrameworkElement currentMoveableItem;


    // above this many items in one batch, per-item add/flash animations are skipped:
    // every animated element costs its own WPF animation clock for the duration
    private const int MaxItemsWithAnimation = 50;

    // The handles and labels of a geometry being drawn or edited (layers of type EditableItem) are put on the map only
    // when they are in view, and not at all while more than EditableFeatureLayer.MaxHandlesInView of them are
    // (decision D5): then the layer is in this set, and the map says once that zooming in shows them.
    private readonly HashSet<SpecialPointLayer> _layersOverHandleLimit = new();

    private bool _handleLimitNotified;

    //POTENTIALLY ERROR PRONE; What if the Element has no scaletransform
    private void AddComplexLayer(SpecialPointLayer specialPointLayer, bool withAnimation = true)
    {
        var onlyInView = specialPointLayer.Type == LayerType.EditableItem;

        specialPointLayer.HandleCollectionChanged = (e) =>
        {
            switch (e.Action)
            {
                case System.Collections.Specialized.NotifyCollectionChangedAction.Add:
                    addItems(e.NewItems);
                    break;

                case System.Collections.Specialized.NotifyCollectionChangedAction.Remove:
                    removeItems(e.OldItems);
                    break;

                case System.Collections.Specialized.NotifyCollectionChangedAction.Reset:
                    ClearLayer(specialPointLayer, remove: false, forceRemove: false);
                    break;

                case System.Collections.Specialized.NotifyCollectionChangedAction.Replace:
                    removeItems(e.OldItems);
                    addItems(e.NewItems);
                    break;

                // the order of the items is not the order on the canvas: nothing to do
                case System.Collections.Specialized.NotifyCollectionChangedAction.Move:
                default:
                    break;
            }
        };

        void addItems(System.Collections.IList newItems)
        {
            if (onlyInView && _layersOverHandleLimit.Contains(specialPointLayer))
                return;

            var extent = this.CurrentExtent;

            var animate = newItems.Count <= MaxItemsWithAnimation;

            foreach (var item in newItems)
            {
                var locateable = (Locateable)item;

                // one out of view is put on the map by the next refresh, if it comes into view
                if (onlyInView && !extent.Intersects(new sb.Point(locateable.X, locateable.Y)))
                    continue;

                if (specialPointLayer.ShowItem?.Invoke(locateable) == false)
                    continue;

                AddComplexLayerItem(specialPointLayer, locateable, withAnimation, animate);
            }
        }

        void removeItems(System.Collections.IList oldItems)
        {
            foreach (var item in oldItems)
            {
                // CreatedElement: an item never put on the map has no element, and must not get one now
                if ((item as Locateable)?.CreatedElement is { } element && IsOnMapCanvas(element))
                    this.mapView.Children.Remove(element);
            }
        }

        // read once rather than per item; CurrentExtent is a computed property
        var currentExtent = this.CurrentExtent;

        var items = specialPointLayer.Items
            .Where(i => currentExtent.Intersects(new sb.Point(i.X, i.Y)) && (specialPointLayer.ShowItem?.Invoke(i) ?? true))
            .ToList();

        if (onlyInView)
        {
            var overLimit = items.Count > EditableFeatureLayer.MaxHandlesInView;

            if (overLimit)
            {
                _layersOverHandleLimit.Add(specialPointLayer);

                items.Clear();
            }
            else
            {
                _layersOverHandleLimit.Remove(specialPointLayer);
            }

            if (ReferenceEquals(specialPointLayer, CurrentEditingLayer?.GetVertices()))
                NotifyHandleLimit(overLimit);
        }

        // animateBatch only suppresses the opacity animation for large batches; it must NOT
        // change which add-branch runs — the two branches apply different z-index policies
        var animateBatch = items.Count <= MaxItemsWithAnimation;

        foreach (var item in items)
        {
            AddComplexLayerItem(specialPointLayer, item, withAnimation, animateBatch);
        }
    }

    // once each time the vertices in view go over the limit; a later zoom out says it again
    private void NotifyHandleLimit(bool overLimit)
    {
        if (!overLimit)
        {
            _handleLimitNotified = false;
            return;
        }

        if (_handleLimitNotified)
            return;

        _handleLimitNotified = true;

        var message = string.Format(
            IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance["message_editVertices_zoomIn"],
            IRI.Maptor.Presentation.Core.Localization.LocalizationManager.GetLocalizedNumberString(EditableFeatureLayer.MaxHandlesInView));

        _presenter?.DialogService?.ShowNotification(message, Window.GetWindow(this));
    }

    // Whether the element is already a child of the map canvas: asked of the element itself. Scanning the canvas
    // children, or copying them into a set, for every added item made adding n items cost n times the canvas.
    private bool IsOnMapCanvas(UIElement element) => ReferenceEquals(VisualTreeHelper.GetParent(element), this.mapView);

    //POTENTIALLY ERROR PRONOUN
    private void AddComplexLayerItem(SpecialPointLayer specialPointLayer, Locateable item, bool withAnimation, bool animateBatch = true)
    {
        item.OnPositionChanged -= Item_OnPositionChanged;
        item.OnPositionChanged += Item_OnPositionChanged;

        var element = item.Element;

        if (IsOnMapCanvas(element))
            return;

        // a vertex of an edited geometry: a press moves it (a sketch's vertices keep the draw cursor: a click finishes)
        if (CurrentEditingLayer is { } edited && ReferenceEquals(specialPointLayer, edited.GetVertices()))
            element.Cursor = MoveVertexCursor ?? Cursors.SizeAll;

        //element.Opacity = specialPointLayer.Opacity;

        specialPointLayer.Element = element;

        var height = double.IsNaN(element.Height) ? element.ActualHeight : element.Height;
        var width = double.IsNaN(element.Width) ? element.ActualWidth : element.Width;

        // fresh elements without explicit Width/Height have had no layout pass yet
        // (ActualWidth/Height are 0), so anchor/origin would compute from zeros
        if (width == 0 || height == 0)
        {
            element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

            if (width == 0) width = element.DesiredSize.Width;
            if (height == 0) height = element.DesiredSize.Height;
        }

        var screenLocation = item.AnchorFunction(MapToScreen(new Point(item.X, item.Y)), width, height);

        if (height != 0 && width != 0)
        {
            var tempPoint = item.AnchorFunction(new Point(0, 0), width, height);

            element.RenderTransformOrigin = new Point(-tempPoint.X / width, -tempPoint.Y / height);
        }
        else
        {
            element.RenderTransformOrigin = new Point(0, 0);
        }

        if (element is ActiveExtentView activeExtentView)
        {
            var mapWidth = ScreenToMap(width);
            var mapHeight = ScreenToMap(height);

            var newExtent = new sb.BoundingBox(new sb.Point(item.X, item.Y), mapWidth, mapHeight);

            Canvas.SetLeft(activeExtentView, 0);
            Canvas.SetTop(activeExtentView, 0);

            (activeExtentView.DataContext as ActiveExtentViewModel)?.UpdateExtent(newExtent, true);

            //var testName = "#testB";
            //_presenter.RemoveDrawingItem(testName);
            //_presenter.AddDrawingItem(newExtent.AsGeometry<sb.Point>(SridHelper.WebMercator), testName, VisualParameters.Get(Colors.Red, Colors.Blue, 10, 0.9));
        }

        var scaleTransform = ((TransformGroup)(element.RenderTransform)).Children.First();

        var positionTransform = new TranslateTransform(screenLocation.X, screenLocation.Y);

        ((TransformGroup)(element.RenderTransform)).Children.Clear();

        ((TransformGroup)(element.RenderTransform)).Children.Add(scaleTransform);

        ((TransformGroup)(element.RenderTransform)).Children.Add(this.panTransformForPoints);

        ((TransformGroup)(element.RenderTransform)).Children.Add(positionTransform);

        //What about other types: RightClickOption, GridAndGraticule
        //if (specialPointLayer.Type == LayerType.MoveableItem)
        if (specialPointLayer.IsMovable)
        {
            element.Tag = new LayerTag(this.MapScale)
            {
                Layer = specialPointLayer,
                IsTiled = false,
                LayerType = specialPointLayer.Type,
                // in the case specialPointLayer is used in DrawingItemLayer to handle proper remove of element from canvas
                AncestorLayerId = specialPointLayer.ParentLayerId,
                PositionTransform = positionTransform,
                Locateable = item,
            };

            element.MouseLeftButtonDown -= Element_MouseDownForMoveableItem;
            element.MouseLeftButtonDown += Element_MouseDownForMoveableItem;

            // movable elements can change size while on the map (a TextboxMarker growing as
            // the user types); the anchored position must follow, see Element_SizeChangedForAnchor
            element.SizeChanged -= Element_SizeChangedForAnchor;
            element.SizeChanged += Element_SizeChangedForAnchor;
        }
        else if (specialPointLayer.Type == LayerType.Complex || specialPointLayer.Type == LayerType.EditableItem)
        {
            element.Tag = new LayerTag(this.MapScale)
            {
                Layer = specialPointLayer,
                IsTiled = false,
                LayerType = specialPointLayer.Type,
                AncestorLayerId = specialPointLayer.ParentLayerId,
                PositionTransform = positionTransform,
                Locateable = item,
            };
        }
        else
        {
            throw new NotImplementedException();
        }

        if (withAnimation)
        {
            AddToCanvasWithAnimation(element, element.Opacity, specialPointLayer, animateBatch);
        }
        else
        {
            this.mapView.Children.Add(element);

            if (specialPointLayer.AlwaysTop)
            {
                Canvas.SetZIndex(element, specialPointLayer.ZIndex);
            }

        }
    }

    private void AddToCanvasWithAnimation(FrameworkElement element, double finalOpacity, SpecialPointLayer specialPointLayer, bool animate = true)
    {
        if (IsOnMapCanvas(element))
            return;

        this.mapView.Children.Add(element);

        if (specialPointLayer.AlwaysTop)
        {
            Canvas.SetZIndex(element, int.MaxValue);
        }
        else
        {
            Canvas.SetZIndex(element, specialPointLayer.ZIndex);
        }

        // large batches skip only the opacity animation (one clock per element); the add and
        // z-index logic above must stay identical to the animated case
        if (!animate)
            return;

        DoubleAnimation animation = new DoubleAnimation()
        {
            From = 0,
            To = finalOpacity,
            Duration = new Duration(TimeSpan.FromMilliseconds(1000)),
            FillBehavior = FillBehavior.Stop,
            AccelerationRatio = .2,
            DecelerationRatio = .2
        };

        element.BeginAnimation(OpacityProperty, animation);
    }


    public void Element_MouseDownForMoveableItem(object sender, MouseButtonEventArgs e)
    {
        var element = sender as FrameworkElement;

        // a marker's popup (e.g. the TextboxMarker format popup) is a logical child, so its
        // mouse events bubble here — but popup content lives in its own visual tree
        // (PopupRoot). Only clicks on the element's own surface may start a move session;
        // a popup click starting one left itemIsMoving stuck and dragged the marker around.
        // Swallow the event (Handled) so it cannot bubble on into the map's click-or-pan
        // gesture either — a popup press must never register as a map press.
        if (GetNearestVisual(e.OriginalSource) is Visual sourceVisual
            && !ReferenceEquals(sourceVisual, element)
            && element?.IsAncestorOf(sourceVisual) == false)
        {
            e.Handled = true;
            return;
        }

        e.Handled = true;

        StartMoveableItemSession(element!, e.GetPosition(this.mapView));
    }

    /// <summary>
    /// Starts moving <paramref name="element"/>, a moveable item on the map, as if it had been pressed at
    /// <paramref name="pressLocation"/> (a point of the map canvas): it follows the pointer until the button is released.
    /// </summary>
    private void StartMoveableItemSession(FrameworkElement element, Point pressLocation, bool recordsUndo = true)
    {
        _vertexDragRecordsUndo = recordsUndo;

        HideEdgeHandle();

        itemIsMoving = true;

        this.currentMoveableItem = element;

        // if anything else steals the capture mid-session (a combo dropdown in a popup, a
        // context menu), end the session instead of leaving the move handler attached
        this.mapView.LostMouseCapture -= MapView_LostMouseCaptureForMoveableItem;
        this.mapView.LostMouseCapture += MapView_LostMouseCaptureForMoveableItem;

        this.mapView.CaptureMouse();

        this.mapView.MouseMove -= Element_MouseMoveForMoveableItem;
        this.mapView.MouseMove += Element_MouseMoveForMoveableItem;

        this.mapView.MouseUp -= Element_MouseUpForMoveableItem;
        this.mapView.MouseUp += Element_MouseUpForMoveableItem;


        this.prevMouseLocation = pressLocation;

        var layer = ((this.currentMoveableItem.Tag as LayerTag).Layer as SpecialPointLayer);

        layer.SelectLocatable(this.currentMoveableItem);

        // a vertex of the geometry being edited follows the pointer by position (so it can snap); every other moveable
        // item (text markers, Bezier points, ...) keeps moving by the mouse's steps
        var locateable = layer.Get(this.currentMoveableItem);

        _vertexDragOffset = locateable is { CanBeUsedAsEditingPoint: true } && ReferenceEquals(layer, CurrentEditingLayer?.GetVertices())
            ? new Point(locateable.X, locateable.Y) - ScreenToMap(this.prevMouseLocation)
            : null;

        _vertexDragSegment = _vertexDragOffset is null ? null : VertexDragSegment(CurrentEditingLayer!.GetVertexNeighbours(locateable!));

        _vertexPressLocation = this.prevMouseLocation;

        _vertexDragStarted = false;
    }

    // set while a vertex of the edited geometry is dragged: from the pointer (map units) to where the vertex was grabbed
    private Vector? _vertexDragOffset;

    // A press on a vertex of the edited geometry selects it; it is moved only once the pointer has left the press
    // point by more than the click threshold (or a value is typed for it). Without this a plain click moved the
    // vertex: its target is "pointer + snap", and a snap point or a guide near it is enough to pull it away.
    private Point _vertexPressLocation;

    private bool _vertexDragStarted;

    private bool HasVertexDragStarted(Point screenPoint)
    {
        if (!_vertexDragStarted)
        {
            _vertexDragStarted =
                Math.Abs(screenPoint.X - _vertexPressLocation.X) > _knownAsPanThreshold ||
                Math.Abs(screenPoint.Y - _vertexPressLocation.Y) > _knownAsPanThreshold;

            if (_vertexDragStarted)
                OnVertexDragStarted();
        }

        return _vertexDragStarted;
    }

    // a drag is one step of undo, kept when the vertex starts to move (a click moves nothing and keeps nothing); a
    // vertex just inserted from the edge handle is part of the insert's step
    private bool _vertexDragRecordsUndo = true;

    private void OnVertexDragStarted()
    {
        if (_vertexDragRecordsUndo)
            CurrentEditingLayer?.RecordUndoPoint();
    }

    // with it, the vertices around the dragged one, as the segment the aids work on: Last is the neighbour the
    // measured segment starts from (length, angle and typed values are of Last -> the vertex), Previous the one
    // before it; Next and AfterNext are the other side, which only gives guides
    private (sb.Point? Previous, sb.Point? Last, sb.Point? Next, sb.Point? AfterNext)? _vertexDragSegment;

    private static (sb.Point? Previous, sb.Point? Last, sb.Point? Next, sb.Point? AfterNext) VertexDragSegment(
        (sb.Point? BeforePrevious, sb.Point? Previous, sb.Point? Next, sb.Point? AfterNext) neighbours)
    {
        // the first vertex of a line has no vertex before it: its only neighbour is the one to measure from
        return neighbours.Previous is null
            ? (neighbours.AfterNext, neighbours.Next, null, null)
            : (neighbours.BeforePrevious, neighbours.Previous, neighbours.Next, neighbours.AfterNext);
    }

    /// <summary>Where a dragged vertex goes for the pointer at <paramref name="screenPoint"/>: under it, snapped when it can be.</summary>
    private Point VertexDragTarget(Point screenPoint)
    {
        var target = ScreenToMap(screenPoint) + _vertexDragOffset!.Value;

        return SnapForDrawing(new sb.Point(target.X, target.Y)).AsWpfPoint();
    }

    /// <summary>Puts the dragged vertex where the pointer is now; after a key changed what that place is.</summary>
    private void RefreshVertexDrag()
    {
        if (_vertexDragOffset is null || this.currentMoveableItem?.Tag is not LayerTag { Layer: SpecialPointLayer layer })
            return;

        if (layer.Get(this.currentMoveableItem) is not { } locateable)
            return;

        // before the pointer has moved, only a typed length or direction moves the vertex
        if (!_vertexDragStarted)
        {
            if (!_segmentInput.Constraint.IsActive)
                return;

            _vertexDragStarted = true;

            OnVertexDragStarted();
        }

        var target = VertexDragTarget(Mouse.GetPosition(this.mapView));

        locateable.MoveTo(target.X, target.Y);

        this.CurrentEditingPoint = target;
    }

    public void Element_MouseMoveForMoveableItem(object sender, MouseEventArgs e)
    {
        // capture can be lost without our cleanup running; never keep dragging while the
        // button is up
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            EndMoveableItemSession();
            return;
        }

        Point currentMouseLocation = (e.GetPosition(this.mapView));

        var currentMapLocation = ScreenToMap(currentMouseLocation);

        var prevMapLocation = ScreenToMap(prevMouseLocation);

        var layer = ((this.currentMoveableItem.Tag as LayerTag).Layer as SpecialPointLayer);

        var locateable = layer.Get(this.currentMoveableItem);

        if (locateable != null)
        {
            if (_vertexDragOffset is not null)
            {
                if (HasVertexDragStarted(currentMouseLocation))
                {
                    var target = VertexDragTarget(currentMouseLocation);

                    locateable.MoveTo(target.X, target.Y);
                }
            }
            else
            {
                locateable.MoveTo(
                    locateable.X + currentMapLocation.X - prevMapLocation.X,
                    locateable.Y + currentMapLocation.Y - prevMapLocation.Y);
            }

            if (locateable.CanBeUsedAsEditingPoint)
            {
                this.CurrentEditingPoint = new Point(locateable.X, locateable.Y);
            }
        }

        this.prevMouseLocation = currentMouseLocation;

    }

    public void Element_MouseUpForMoveableItem(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;

        Point currentMouseLocation = ScreenToMap((e.GetPosition(this.mapView)));

        var prevMapLocation = ScreenToMap(prevMouseLocation);

        var offset = new Point(currentMouseLocation.X - prevMapLocation.X, currentMouseLocation.Y - prevMapLocation.Y);

        var layer = ((this.currentMoveableItem.Tag as LayerTag).Layer as SpecialPointLayer);

        var locateable = layer.Get(this.currentMoveableItem);

        if (locateable != null)
        {
            if (_vertexDragOffset is not null)
            {
                // a click (no move, nothing typed) leaves the vertex where it is
                if (HasVertexDragStarted(e.GetPosition(this.mapView)))
                {
                    var target = VertexDragTarget(e.GetPosition(this.mapView));

                    locateable.MoveTo(target.X, target.Y);
                }
            }
            else
            {
                locateable.MoveTo(locateable.X + offset.X, locateable.Y + offset.Y);
            }

            if (locateable.CanBeUsedAsEditingPoint)
            {
                this.CurrentEditingPoint = new Point(locateable.X, locateable.Y);
            }

        }

        EndMoveableItemSession();

        this.mapView.ReleaseMouseCapture();

        locateable?.RaiseMouseUpEvent();
    }

    private void EndMoveableItemSession()
    {
        this.mapView.MouseMove -= Element_MouseMoveForMoveableItem;
        this.mapView.MouseUp -= Element_MouseUpForMoveableItem;
        this.mapView.LostMouseCapture -= MapView_LostMouseCaptureForMoveableItem;

        itemIsMoving = false;

        _vertexDragOffset = null;
        _vertexDragSegment = null;
        _vertexDragStarted = false;

        // typed values are for one move
        _segmentInput.Clear();

        HideDrawingAids();
    }

    private void MapView_LostMouseCaptureForMoveableItem(object sender, MouseEventArgs e)
        => EndMoveableItemSession();

    // OriginalSource can be a ContentElement (e.g. a text Run) that is not a Visual;
    // climb the logical tree until a Visual is found so IsAncestorOf can be used
    private static Visual? GetNearestVisual(object? source)
    {
        var node = source as DependencyObject;

        while (node is not null && node is not Visual)
        {
            node = LogicalTreeHelper.GetParent(node);
        }

        return node as Visual;
    }

    // a focused text-on-map TextBox keeps keyboard focus when the user clicks the map
    // itself (the canvas is not a focus scope), so the caret never goes away.
    // Clicks on the marker's own format popup never reach this handler (the popup is its
    // own top-level visual tree), so the popup keeps working while the text is focused.
    private void MapView_PreviewMouseDownForTextMarkerFocus(object sender, MouseButtonEventArgs e)
    {
        if (Keyboard.FocusedElement is not DependencyObject focused)
            return;

        var focusedMarker = FindAncestor<TextboxMarker>(focused);

        if (focusedMarker is null)
            return;

        if (e.OriginalSource is DependencyObject source && IsSelfOrDescendantOf(source, focusedMarker))
            return;

        Keyboard.ClearFocus();
    }

    private static T? FindAncestor<T>(DependencyObject? node) where T : DependencyObject
    {
        while (node is not null)
        {
            if (node is T match)
                return match;

            node = GetVisualOrLogicalParent(node);
        }

        return null;
    }

    private static bool IsSelfOrDescendantOf(DependencyObject? node, DependencyObject ancestor)
    {
        while (node is not null)
        {
            if (ReferenceEquals(node, ancestor))
                return true;

            node = GetVisualOrLogicalParent(node);
        }

        return false;
    }

    // logical parent first: popup content's visual tree dead-ends at its own PopupRoot,
    // but its logical chain (child → Popup → marker) crosses the boundary; template
    // internals and ContentElements have no logical parent and fall back to the visual tree
    private static DependencyObject? GetVisualOrLogicalParent(DependencyObject node)
        => LogicalTreeHelper.GetParent(node)
            ?? (node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : null);

    //POTENTIALLY ERROR PRONE; What if the Element has no scaletransform
    private void Item_OnPositionChanged(object? sender, EventArgs e)
    {
        if (sender is not Locateable item)
            return;

        UpdateAnchoredPosition(item);
    }

    // the anchor offset depends on the element's size (e.g. BottomCenter shifts by width/2
    // and height), so when a TextboxMarker grows as the user types, the stored position must
    // be recomputed — otherwise the next reposition (move, window resize) jumps by the delta
    private void Element_SizeChangedForAnchor(object sender, SizeChangedEventArgs e)
    {
        if (sender is not FrameworkElement element)
            return;

        if ((element.Tag as LayerTag)?.Locateable is Locateable item)
            UpdateAnchoredPosition(item);
    }

    private void UpdateAnchoredPosition(Locateable item)
    {
        var element = item.Element;

        var width = double.IsNaN(element.Width) ? element.ActualWidth : element.Width;
        var height = double.IsNaN(element.Height) ? element.ActualHeight : element.Height;

        var screenLocation = item.AnchorFunction(MapToScreen(new Point(item.X, item.Y)), width, height);

        // the transform stored by AddComplexLayerItem; indexing the TransformGroup is
        // fragile because other code appends to the same group pattern
        if ((element.Tag as LayerTag)?.PositionTransform is TranslateTransform positionTransform)
        {
            positionTransform.X = screenLocation.X;
            positionTransform.Y = screenLocation.Y;
        }
    }


    #endregion

    #region Others
    //POTENTIALLY ERROR PRONE; not sure everything is considered or not
    private void ResetMapViewEvents()
    {
        // End the current mode-level interaction session (pan/zoom/etc.)
        // and any in-progress draw sub-phase, rectangle, or select-point gesture.
        EndActiveInteraction();
    }

    public void ReleaseEvents()
    {
        this.ResetMapViewEvents();
    }

    public void SetDefaultCursor(MapAction action, Cursor cursor)
    {
        this.CursorSettings[action] = cursor;
        UpdateCursorProperty(action, cursor);
    }

    public void ApplyCursorSet(IReadOnlyDictionary<MapAction, Cursor> cursors)
    {
        foreach (var entry in cursors)
        {
            this.CursorSettings[entry.Key] = entry.Value;
            UpdateCursorProperty(entry.Key, entry.Value);
        }

        this.SetCursor(this.CursorSettings[this.MapAction]);
    }

    public void ApplyExtraCursorSet(IReadOnlyDictionary<MapExtraCursor, Cursor> cursors)
    {
        foreach (var entry in cursors)
        {
            switch (entry.Key)
            {
                case MapExtraCursor.PanDragging:
                    PanDraggingCursor = entry.Value;
                    break;
                case MapExtraCursor.MeasureLength:
                    MeasureLengthCursor = entry.Value;
                    break;
                case MapExtraCursor.MeasureArea:
                    MeasureAreaCursor = entry.Value;
                    break;
                case MapExtraCursor.AddVertex:
                    AddVertexCursor = entry.Value;
                    break;
                case MapExtraCursor.MoveVertex:
                    MoveVertexCursor = entry.Value;
                    break;
            }
        }
    }

    private void UpdateCursorProperty(MapAction action, Cursor cursor)
    {
        switch (action)
        {
            case MapAction.Pan:
                PanCursor = cursor;
                break;
            case MapAction.ZoomIn:
                ZoomInCursor = cursor;
                break;
            case MapAction.ZoomOut:
                ZoomOutCursor = cursor;
                break;
            case MapAction.ZoomInRectangle:
                ZoomInRectangleCursor = cursor;
                break;
            case MapAction.DrawPoint:
                DrawPointCursor = cursor;
                break;
            case MapAction.DrawPolyline:
                DrawPolylineCursor = cursor;
                break;
            case MapAction.DrawPolygon:
                DrawPolygonCursor = cursor;
                break;
            case MapAction.DrawRectangle:
                DrawRectangleCursor = cursor;
                break;
            case MapAction.Identify:
                IdentifyCursor = cursor;
                break;
            case MapAction.DrawText:
                DrawTextCursor = cursor;
                break;
        }
    }

    // While a geometry is edited the map tool is still Pan, but the open hand hides the vertex under it: the
    // plain arrow points at one. Dragging the map still shows the grabbing hand.
    public void UpdateMapCursor()
        => SetCursor(_currentEditingLayer is not null && this.MapAction == MapAction.Pan ? Cursors.Arrow : this.CursorSettings[this.MapAction]);

    public void SetCursor(Cursor cursor)
    {
        // Suppress cursor changes while any click-or-pan gesture is mid-pan
        // to prevent visual flicker on the drag stroke.
        if (_drawPhaseGesture?.IsPanning == true || _selectPointGesture?.IsPanning == true)
            return;

        _activeCursor = cursor;
        this.mapView.Cursor = cursor;
    }

    public void SetConnectionState(bool isConnectedToInternet)
    {
        foreach (var item in this.Layers)
        {
            if (item is TileServiceLayer)
            {
                ((TileServiceLayer)item).IsOffline = !isConnectedToInternet;
            }
        }
    }

    #endregion


    #region Clearing-Removing layers, Job Management

    private void CancelAsyncMapInteractions()
    {
        CancelDrawing();

        CancelEditGeometry();

        CancelGetBezier();

        // do not uncomment other wise may not measure at all
        //CancelMeasure();
    }

    private void StopUnnecessaryJobs()
    {
        var currentTiles = this.CurrentTileInfos;

        var tileZoomLevel = this.TileZoomLevel;

        // A tile job stays valid across free-scale zooming as long as its tile is
        // still wanted: tiles depend only on the zoom level, and the drawn Path is
        // positioned by the live viewTransform. The previous exact MapScale test
        // aborted every pending tile job on each wheel tick, and ExtentManager never
        // re-reports a tile it has already recorded as added (Update() diffs against
        // _currentTiles) - so fast zooming left permanent holes in the basemap until
        // a pan made the tile leave and re-enter the extent.
        // Jobs without a Tile (the non-tiled layer renders) are still always cancelled;
        // the Refresh that triggered this re-queues them right after.
        // The pass of a tiled layer (AddTiledLayer) is kept too: Refresh does not queue it again.
        RenderJobs.CancelWhere(job =>
            !IsTiledLayerPass(job) &&
            !(job.Tag.Tile != null
                && currentTiles?.Contains(job.Tag.Tile) == true
                && job.Tag.Tile.ZoomLevel == tileZoomLevel));
    }

    private void ClearOutOfExtent(bool justTiled)
    {
        // computed property (matrix inversion + 2 transforms); it does not depend on Children, so
        // read it once instead of up to 5 times per child on every pan/zoom
        var currentExtent = this.CurrentExtent;

        var tileZoomLevel = this.TileZoomLevel;

        for (int i = this.mapView.Children.Count - 1; i >= 0; i--)
        {
            //Complex layer items may not be Path, so use FrameworkElement.
            // A child with a missing or foreign Tag is skipped instead of throwing: this runs
            // inside ExtentManager.Update, so an exception here propagates through the
            // CurrentTileInfos setter and aborts the zoom mid-update, leaving the tile
            // bookkeeping mutated but never refreshed.
            if (this.mapView.Children[i] is not FrameworkElement { Tag: LayerTag tag })
                continue;

            if (justTiled && !tag.IsTiled)
                continue;

            if (tag.Tile != null && (tag.Tile.ZoomLevel != tileZoomLevel || !this.CurrentTileInfos.Contains(tag.Tile)))
            {
                this.mapView.Children.RemoveAt(i);

                continue;
            }

            if (this.CurrentTileInfos.Contains(tag.Tile) && tag.Tile.ZoomLevel == tileZoomLevel)// && tag.Scale == this.MapScale)
                continue;

            //Why checking both layer type and extent?
            if (tag.LayerType == LayerType.Raster && currentExtent.Intersects(tag.Layer.Extent))
                continue;

            //Why checking both layer type and extent?
            if (tag.LayerType == LayerType.ImagePyramid && currentExtent.Intersects(tag.Layer.Extent))
                continue;


            //1397.04.02 why not checking this first?
            //if (( tag.LayerType.HasFlag(LayerType.Feature) ||   tag.LayerType.HasFlag(LayerType.VectorLayer)) &&
            if ((tag.LayerType == LayerType.VectorLayer) &&
                currentExtent.Intersects(tag?.Layer?.Extent ?? sb.BoundingBox.NaN))
                continue;

            //if (tag.LayerType.HasFlag(LayerType.Drawing) && currentExtent.Intersects(tag?.Layer?.Extent ?? sb.BoundingBox.NaN))
            //    continue;

            //if (tag.LayerType.HasFlag(LayerType.MoveableItem) && currentExtent.Intersects(tag?.Layer?.Extent ?? sb.BoundingBox.NaN))
            //    continue;
            if (tag.LayerType == LayerType.Drawing && currentExtent.Intersects(tag?.Layer?.Extent ?? sb.BoundingBox.NaN))
                continue;

            if (tag.LayerType == LayerType.Complex /*LayerType.MoveableItem*/ && currentExtent.Intersects(tag?.Layer?.Extent ?? sb.BoundingBox.NaN))
                continue;


            this.mapView.Children.RemoveAt(i);
        }
    }

    public void ClearNonTiled()
    {
        _nonTiledGeneration++;

        Clear(tag => !tag.IsTiled && tag.LayerType != LayerType.BaseMap, remove: false, forceRemove: false);
    }

    public void ClearTiled()
    {
        _tiledGeneration++;

        Clear(tag => tag.IsTiled, remove: false, forceRemove: false);
    }

    public void Clear(Predicate<LayerTag> criteria, bool remove, bool forceRemove = false, bool keepEmptyParentGroup = false)
    {
        for (int i = this.mapView.Children.Count - 1; i >= 0; i--)
        {
            // one child with a missing or foreign Tag must not abandon the rest of the scan
            if (this.mapView.Children[i] is not FrameworkElement { Tag: LayerTag tag })
                continue;

            if (criteria(tag))
            {
                this.mapView.Children.RemoveAt(i);

                if (remove && tag.Layer != null)
                {
                    _layerManager.Remove(tag.Layer, forceRemove: forceRemove, keepEmptyParentGroup: keepEmptyParentGroup);
                }
            }
        }
    }

    public void Clear(Predicate<ILayer> criteria, bool remove, bool forceRemove = false, bool keepEmptyParentGroup = false)
    {
        for (int i = this.mapView.Children.Count - 1; i >= 0; i--)
        {
            //Complex layer items may not be Path, so use FrameworkElement
            if (this.mapView.Children[i] is not FrameworkElement { Tag: LayerTag tag })
                continue;

            if (tag.Layer != null && criteria(tag.Layer))
            {
                this.mapView.Children.RemoveAt(i);
            }
        }

        if (remove)
        {
            _layerManager.Remove(criteria, forceRemove: forceRemove, keepEmptyParentGroup: false);
        }
    }

    public void ClearLayer(LayerType type, bool remove, bool forceRemove = false)
    {
        //Clear(tag => tag.LayerType.HasFlag(type), remove, forceRemove);
        Clear(tag => tag.LayerType == (type), remove, forceRemove);
    }

    public void ClearLayer(ILayer layer, bool remove, bool forceRemove = false, bool keepEmptyParentGroup = false)
    {
        // a tile picture of this layer that is still being made belongs to what is wiped here
        if (layer is VectorLayer vectorLayer)
            vectorLayer.TileManager.StartNewDrawing();

        Clear(new Predicate<LayerTag>(tag => tag.Layer == layer), remove, forceRemove, keepEmptyParentGroup);

        // its labels go with it; when it is drawn again right after, the picture waits for that render
        if (_labelBoard.Remove(layer))
            RequestLabelPicture();

        //in the case of image pyramids, the actual layer will not be remove
        //"tag.AncestorLayerId == layer?.Id" is not a layer in layerManager
        //so _layerManager.Remove(layer, forceRemove) removes it from map layers and
        //ClearLayerByAncestor(layer) removes if from canvas
        ClearLayerByAncestor(layer);

        //97.08.17
        //In the case of DrawingLayer, it is not directly added to children of MapViewer
        //so in order to remove it, it should be done here
        if (remove)
        {
            _layerManager.Remove(layer, forceRemove, keepEmptyParentGroup);
        }
    }

    public void ClearLayerByAncestor(ILayer ancestorLayer)
    {
        Clear(new Predicate<LayerTag>(tag => tag.AncestorLayerId == ancestorLayer?.LayerId), false, false);
    }

    public void ClearLayer(string layerName, bool remove, bool forceRemove = false)
    {
        Clear(layer => layer.LayerName == layerName, remove, forceRemove);
    }

    public void RemovePolyBezierLayers()
    {
        for (int i = this.Layers.Count - 1; i >= 0; i--)
        {
            if (this.Layers[i] is PolyBezierLayer)
            {
                RemovePolyBezierLayer(this.Layers[i] as PolyBezierLayer);
            }
        }
    }

    public void RemoveGeometries()
    {
        ClearLayer(LayerType.Drawing, true);
    }

    public void RemoveEditableFeatureLayer(EditableFeatureLayer layer)
    {
        if (layer != null)
        {
            ClearLayer((ILayer)layer, remove: true, forceRemove: false);

            ClearLayer((ILayer)layer.GetVertices(), remove: true, forceRemove: false);

            ClearLayer((ILayer)layer.GetEdgeLengths(), remove: true, forceRemove: false);

            ClearLayer(layer.GetPrimaryVerticesLabels(), remove: true, forceRemove: false);

            ClearLayer(layer.GetPieceTags(), remove: true, forceRemove: false);
        }
    }

    public void RemovePolyBezierLayer(PolyBezierLayer layer)
    {
        ClearLayer(layer, remove: true, forceRemove: true);

        ClearLayer(layer.GetMainPointLayer(), remove: true, forceRemove: true);

        ClearLayer(layer.GetControlPointLayer(), remove: true, forceRemove: true);

        if (layer.IsDecorated)
        {
            ClearLayer(layer.GetDecorateLayer(), remove: true, forceRemove: true);
        }
    }

    #endregion


    #region RightClick Options

    FrameworkElement? rightClickOptions;

    ILocatable rightClickDataContext;

    public void RemoveRightClickOptions()
    {
        if (this.mapView.Children.Contains(rightClickOptions))
        {
            this.mapView.Children.Remove(rightClickOptions);
        }

        ClearLayer(LayerType.RightClickOption, true);

        // the menus of an edit, above the marks
        foreach (var menu in this.menuOverlay.Children.OfType<FrameworkElement>().Where(c => c.Tag is LayerTag { LayerType: LayerType.RightClickOption }).ToList())
            this.menuOverlay.Children.Remove(menu);

        // what an option would change is shown only while the option is there
        _changePreview?.Hide();
        _measuredPiece?.Hide();
    }

    /// <summary>
    /// A split is not an everyday change: the user is asked first, where the map has a dialog service (a bare map, as
    /// in the gallery and the checks, has none and splits without asking).
    /// </summary>
    private async Task<bool> ConfirmSplitAsync()
    {
        if (_presenter?.DialogService is not { } dialogs)
            return true;

        var message = IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance["mapPanel_edit_confirmSplit"];

        return await dialogs.ShowYesNoDialogAsync(message, Window.GetWindow(this)) == true;
    }

    // what "extend to edge" or "trim to edge" would change, while the options that offer it are on the map
    private ChangePreview? _changePreview;

    /// <summary>
    /// Shows the piece an offered trim or extension would take away or add (<see cref="ChangePreview"/>). Only with
    /// right-click options on the map: taking them away is what takes the piece away again.
    /// </summary>
    private void ShowChangePreview(IReadOnlyList<sb.Point> points, bool isRemoval)
    {
        var hasOptions = this.mapView.Children.OfType<FrameworkElement>().Concat(this.menuOverlay.Children.OfType<FrameworkElement>())
                                              .Any(c => c.Tag is LayerTag { LayerType: LayerType.RightClickOption });

        if (!hasOptions || points is null || points.Count < 2 || this.viewTransform is null)
        {
            _changePreview?.Hide();

            return;
        }

        _changePreview?.Show(points.Select(p => MapToScreen(p.AsWpfPoint())), isRemoval);
    }

    // ---------------------------------------------------------------- drawings clicked to merge into another
    //
    // After "Merge with…" on a line drawing, every click on another line drawing merges it into that one, until Esc,
    // a right click, or nothing is left to merge. A drag still pans. The merge itself is the view model's
    // (MergeDrawingItems); here the pointer is followed and the drawing under it is lit (DrawingPickMarks).

    private DrawingPickMarks? _drawingPickMarks;

    private DrawingItemLayer? _mergeTarget;

    private DrawingItemLayer? _mergeLit;

    private TaskCompletionSource? _mergeSession;

    private Point? _mergePressedAt;

    /// <summary>The drawing others are being merged into, while the user clicks them; for tests.</summary>
    public DrawingItemLayer? MergeTarget => _mergeTarget;

    /// <summary>The marks of the merge clicks; for tests.</summary>
    public DrawingPickMarks? DrawingPickMarksOnMap => _drawingPickMarks;

    private Task PickDrawingsToMerge(DrawingItemLayer target)
    {
        EndMergePick();

        _mergeTarget = target;

        _mergeSession = new TaskCompletionSource();

        var localization = IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance;

        _drawingPickMarks?.ShowNote(
            string.Format(localization["map_merge_pickHint"], target.LayerName),
            localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);

        PreviewMouseMove += MergePick_MouseMove;
        PreviewMouseLeftButtonDown += MergePick_LeftDown;
        PreviewMouseLeftButtonUp += MergePick_LeftUp;
        PreviewMouseRightButtonDown += MergePick_RightDown;
        PreviewMouseWheel += MergePick_Wheel;

        if (Window.GetWindow(this) is Window window)
            window.PreviewKeyDown += MergePick_KeyDown;

        _presenter.DrawingItems.CollectionChanged += MergePick_DrawingsChanged;

        return _mergeSession.Task;
    }

    private void EndMergePick()
    {
        if (_mergeTarget is null)
            return;

        PreviewMouseMove -= MergePick_MouseMove;
        PreviewMouseLeftButtonDown -= MergePick_LeftDown;
        PreviewMouseLeftButtonUp -= MergePick_LeftUp;
        PreviewMouseRightButtonDown -= MergePick_RightDown;
        PreviewMouseWheel -= MergePick_Wheel;

        if (Window.GetWindow(this) is Window window)
            window.PreviewKeyDown -= MergePick_KeyDown;

        _presenter.DrawingItems.CollectionChanged -= MergePick_DrawingsChanged;

        _drawingPickMarks?.Hide();

        _mergeTarget = null;
        _mergeLit = null;
        _mergePressedAt = null;

        var session = _mergeSession;

        _mergeSession = null;

        session?.TrySetResult();
    }

    // the line drawing under the pointer that can be merged into the target; null when there is none
    private DrawingItemLayer? MergeCandidateAt(Point onMap)
    {
        if (_mergeTarget is null || this.viewTransform is null)
            return null;

        var at = ScreenToMap(onMap).AsPoint();

        return _presenter.IdentifyDrawingItems(at, new IdentifyOptions { IncludeInvisibleLayers = false })
                         .FirstOrDefault(d => !ReferenceEquals(d, _mergeTarget) && ViewModels.MapViewModelBase.IsMergeableDrawing(d));
    }

    private void LightMergeCandidate(Point onMap)
    {
        _mergeLit = MergeCandidateAt(onMap);

        if (_mergeLit?.Geometry is not { } geometry)
        {
            _drawingPickMarks?.HideLit();

            return;
        }

        var lines = geometry.Type == GeometryType.LineString ? new[] { geometry } : geometry.Geometries.ToArray();

        var parts = lines
            .Select(l => (IReadOnlyList<Point>)l.Points.Select(p => MapToScreen(p.AsWpfPoint())).ToList())
            .ToList();

        var colour = (_mergeLit.GetMainOrDefaultSymbology().Stroke as SolidColorBrush)?.Color ?? Colors.DarkOrange;

        var localization = IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance;

        _drawingPickMarks?.ShowLit(
            parts,
            colour,
            string.Format(localization["map_merge_clickToMerge"], _mergeLit.LayerName),
            onMap,
            localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);
    }

    private void MergePick_MouseMove(object sender, MouseEventArgs e) => LightMergeCandidate(e.GetPosition(this.mapView));

    private void MergePick_LeftDown(object sender, MouseButtonEventArgs e) => _mergePressedAt = e.GetPosition(this.mapView);

    // a click, not the end of a pan: merges the lit drawing. The button is left to the map, so a pan ends as usual
    private void MergePick_LeftUp(object sender, MouseButtonEventArgs e)
    {
        var at = e.GetPosition(this.mapView);

        var wasClick = _mergePressedAt is { } pressed && (at - pressed).Length < 4;

        _mergePressedAt = null;

        if (!wasClick || _mergeTarget is not { } target || MergeCandidateAt(at) is not { } other)
            return;

        _presenter.MergeDrawingItems(target, other);

        if (!_presenter.CanMergeDrawingsInto(target))
        {
            EndMergePick();

            return;
        }

        LightMergeCandidate(at);
    }

    private void MergePick_RightDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;

        // the release of this right click ends the picking only: it opens no right-click options
        MouseButtonEventHandler? once = null;

        once = (s, up) =>
        {
            up.Handled = true;

            PreviewMouseRightButtonUp -= once;
        };

        PreviewMouseRightButtonUp += once;

        EndMergePick();
    }

    // the light is drawn in screen places: a zoom leaves it behind, so it goes until the pointer moves
    private void MergePick_Wheel(object sender, MouseWheelEventArgs e) => _drawingPickMarks?.HideLit();

    private void MergePick_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        e.Handled = true;

        EndMergePick();
    }

    // the drawing merged into was removed, or the list was emptied
    private void MergePick_DrawingsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (_mergeTarget is { } target && !_presenter.DrawingItems.Contains(target))
            EndMergePick();
    }

    // ---------------------------------------------------------------- the position box of a vertex on its line

    private PositionBox? _positionBox;

    // what the position box measures, while the box is on the map
    private MeasuredPiece? _measuredPiece;

    private EditMenuView? _editMenu;

    /// <summary>The right-click menu of the edit, while it is on the map (a click or a pan on the map takes it away).</summary>
    public EditMenuView? EditMenuOnMap
        => _editMenu is { } menu && this.menuOverlay.Children.Contains(menu) ? menu : null;

    /// <summary>
    /// Puts the menu of an edit beside the pointer: below it to the right, or on the other side where it would
    /// leave the map. It goes away like the other right-click options.
    /// </summary>
    private void ShowEditMenu(EditMenu menu, MouseButtonEventArgs e)
    {
        RemoveRightClickOptions();

        if (e.ChangedButton != MouseButton.Right || itemIsMoving)
            return;

        if (menu.Kind == EditMenuKind.Ring)
        {
            ShowRingMenu(menu, e);

            return;
        }

        var at = e.GetPosition(this.mapView);

        var view = new EditMenuView(menu);

        view.Closed = () =>
        {
            if (ReferenceEquals(EditMenuOnMap, view))
                RemoveRightClickOptions();
        };

        view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        const double offset = 10;

        var left = at.X + offset;
        var top = at.Y + offset;

        if (this.mapView.ActualWidth > 0 && left + view.DesiredSize.Width > this.mapView.ActualWidth)
            left = Math.Max(0, at.X - offset - view.DesiredSize.Width);

        if (this.mapView.ActualHeight > 0 && top + view.DesiredSize.Height > this.mapView.ActualHeight)
            top = Math.Max(0, at.Y - offset - view.DesiredSize.Height);

        var transform = new TransformGroup();

        transform.Children.Add(this.panTransformForPoints);
        transform.Children.Add(new TranslateTransform(left, top));

        view.RenderTransform = transform;

        Canvas.SetZIndex(view, int.MaxValue);

        view.Tag = new LayerTag(this.MapScale) { IsTiled = false, LayerType = LayerType.RightClickOption };

        _editMenu = view;

        // above the marks of the overlay (a trim preview, the edge marker), which are above the map
        this.menuOverlay.Children.Add(view);

        e.Handled = true;
    }

    private RingMenuView? _ringMenu;

    /// <summary>The ring menu of the edit, while it is on the map (a click or a pan on the map takes it away).</summary>
    public RingMenuView? RingMenuOnMap
        => _ringMenu is { } ring && this.menuOverlay.Children.Contains(ring) ? ring : null;

    /// <summary>
    /// Puts the ring menu of an edit around the place it is for (the vertex, or the point on the edge), so the place
    /// stays in view in its middle; near the edge of the map the ring opens out as a fan.
    /// </summary>
    private void ShowRingMenu(EditMenu menu, MouseButtonEventArgs e)
    {
        var at = e.GetPosition(this.mapView);

        // the place on the screen, by how far it is from where the pointer was
        if (menu.Anchor is { } anchor && this.viewTransform is not null)
            at += MapToScreen(anchor) - MapToScreen(ScreenToMap(at));

        var view = new RingMenuView(menu, at, new Size(this.mapView.ActualWidth, this.mapView.ActualHeight));

        view.Closed = () =>
        {
            if (ReferenceEquals(RingMenuOnMap, view))
                RemoveRightClickOptions();
        };

        var transform = new TransformGroup();

        transform.Children.Add(this.panTransformForPoints);
        transform.Children.Add(new TranslateTransform(at.X, at.Y));

        view.RenderTransform = transform;

        Canvas.SetZIndex(view, int.MaxValue);

        view.Tag = new LayerTag(this.MapScale) { IsTiled = false, LayerType = LayerType.RightClickOption };

        _ringMenu = view;

        // above the marks of the overlay (a trim preview, the edge marker), which are above the map
        this.menuOverlay.Children.Add(view);

        e.Handled = true;
    }

    // Esc with the ring on the map: one step back (the list of More, an open group), then the ring goes. True when
    // Esc was the ring's.
    private bool EscapeRingMenu()
    {
        if (RingMenuOnMap is not { } ring)
            return false;

        if (!ring.Back())
            RemoveRightClickOptions();

        return true;
    }

    /// <summary>The piece the position box measures, as drawn on the map; for tests.</summary>
    public MeasuredPiece? MeasuredPieceOnMap => _measuredPiece;

    /// <summary>The position box, while it is on the map (it goes with the right-click options: a click or a pan on the map takes it away).</summary>
    public PositionBox? PositionBoxOnMap
        => _positionBox is { } box && this.mapView.Children.Contains(box) ? box : null;

    /// <summary>
    /// Puts the position box beside <paramref name="vertex"/> of the edited geometry, a vertex between two others:
    /// its distance along the edge between them, or along the whole line, can be typed, and the line split there.
    /// The box only holds the values; here they are turned into a place on the line
    /// (<see cref="WebMercatorLinePosition"/>), shown before they are used, and given to the layer.
    /// </summary>
    private void ShowPositionBox(Locateable vertex)
    {
        RemoveRightClickOptions();

        if (CurrentEditingLayer is not { } layer || this.viewTransform is null || layer.GetNeighbours(vertex) is not { } around)
            return;

        IReadOnlyList<sb.Point> edge = new[] { around.Previous, around.Next };

        // null for a ring: it has no first point to measure a whole length from
        var whole = layer.GetLineWithout(vertex);

        IReadOnlyList<sb.Point> LineOf(bool wholeLine) => wholeLine && whole is { } all ? all.Line : edge;

        double Total(bool wholeLine) => WebMercatorLinePosition.Length(LineOf(wholeLine));

        double Current(bool wholeLine, bool fromEnd)
        {
            var at = new sb.Point(vertex.X, vertex.Y);

            var fromStart = wholeLine && whole is { } all
                ? WebMercatorLinePosition.LengthTo(all.Line, all.Segment) + WebMercatorGround.Length(all.Line[all.Segment], at)
                : WebMercatorGround.Length(around.Previous, at);

            return fromEnd ? Total(wholeLine) - fromStart : fromStart;
        }

        LinePlace<sb.Point>? PlaceOf(PositionRequest request)
        {
            var total = Total(request.WholeLine);

            var fromStart = request.FromEnd ? total - request.Metres : request.Metres;

            return fromStart > 0 && fromStart < total ? WebMercatorLinePosition.At(LineOf(request.WholeLine), fromStart) : null;
        }

        // the split from the box is one of the advanced edit tools
        var box = new PositionBox(layer.OffersAdvancedTools && layer.CanSplitAt(vertex), canUseWholeLine: whole is not null, Total, Current);

        // the piece that is measured: from the end the distance is taken from, along the line, to the place
        box.Changed = request =>
        {
            if (!ReferenceEquals(PositionBoxOnMap, box) || request is not { } asked || PlaceOf(asked) is not { } place)
            {
                _measuredPiece?.Hide();

                return;
            }

            var line = LineOf(asked.WholeLine);

            var piece = asked.FromEnd
                ? line.Skip(place.Segment + 1).Reverse().Append(place.Point)
                : line.Take(place.Segment + 1).Append(place.Point);

            _measuredPiece?.Show(
                piece.Select(p => MapToScreen(p.AsWpfPoint())).ToList(),
                string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.00} m", asked.Metres));
        };

        // null when the vertex could not be put there (the edit changed under the box)
        Locateable? Place(PositionRequest request)
        {
            if (PlaceOf(request) is not { } place || !ReferenceEquals(CurrentEditingLayer, layer))
                return null;

            if (request.WholeLine && whole is not null)
                return layer.TryPlaceOnLine(vertex, place.Segment, place.Point);

            return layer.TryPlaceBetweenNeighbours(vertex, place.Point) ? vertex : null;
        }

        box.Commit = request => Place(request) is not null;

        box.Split = (request, intoFeatures) =>
        {
            bool SplitNow()
            {
                var at = box.HasTyped ? Place(request) : vertex;
                return at is not null && ReferenceEquals(CurrentEditingLayer, layer) && layer.TrySplitAt(at, intoFeatures);
            }

            if (layer.RequestConfirmSplit is not { } ask)
                return SplitNow();

            // asked first, as from the right-click menu: the box stays until the answer, and goes with the split
            _ = SplitWhenSureAsync();

            return false;

            async Task SplitWhenSureAsync()
            {
                if (await ask() && SplitNow() && ReferenceEquals(PositionBoxOnMap, box))
                    RemoveRightClickOptions();
            }
        };

        box.Closed = () =>
        {
            if (ReferenceEquals(PositionBoxOnMap, box))
                RemoveRightClickOptions();
        };

        // beside the vertex, on the first of its four corners where the box is inside the map and off the edge
        // the vertex is on (the lower right when none is). It moves with a pan like the right-click options, and
        // goes away with them.
        var screen = MapToScreen(new Point(vertex.X, vertex.Y));

        box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        var (left, top) = PlaceBeside(screen, box.DesiredSize,
            MapToScreen(around.Previous.AsWpfPoint()), MapToScreen(around.Next.AsWpfPoint()));

        // the map is always left to right; the box reads in the language's direction from its own corner
        var transform = new TransformGroup();

        transform.Children.Add(this.panTransformForPoints);
        // on whole pixels: the text of the box stays sharp
        transform.Children.Add(new TranslateTransform(Math.Round(left), Math.Round(top)));

        // where the user drags the box to
        transform.Children.Add(box.DragOffset);

        box.RenderTransform = transform;

        Canvas.SetZIndex(box, int.MaxValue);

        box.Tag = new LayerTag(this.MapScale) { IsTiled = false, LayerType = LayerType.RightClickOption };

        _positionBox = box;

        this.mapView.Children.Add(box);

        // what is measured shows from the start, before anything is typed
        box.Changed(box.Request);
    }

    /// <summary>
    /// The top-left corner for a box of <paramref name="size"/> beside <paramref name="anchor"/> on the map view:
    /// below it to the right, to the left, above it to the right, to the left, the first where the box is inside
    /// the view and clear of the two segments from the anchor to <paramref name="previous"/> and
    /// <paramref name="next"/>; without one, the first that is inside the view; else below to the right.
    /// </summary>
    private (double Left, double Top) PlaceBeside(Point anchor, Size size, Point previous, Point next)
    {
        const double offset = 16;

        // how near the box may come to the line
        const double clearance = 8;

        var corners = new[]
        {
            (Left: anchor.X + offset, Top: anchor.Y + offset),
            (Left: anchor.X - offset - size.Width, Top: anchor.Y + offset),
            (Left: anchor.X + offset, Top: anchor.Y - offset - size.Height),
            (Left: anchor.X - offset - size.Width, Top: anchor.Y - offset - size.Height),
        };

        bool IsInside((double Left, double Top) corner)
            => corner.Left >= 0 && corner.Top >= 0 &&
               (this.mapView.ActualWidth <= 0 || corner.Left + size.Width <= this.mapView.ActualWidth) &&
               (this.mapView.ActualHeight <= 0 || corner.Top + size.Height <= this.mapView.ActualHeight);

        bool IsClear((double Left, double Top) corner)
        {
            var area = new Rect(corner.Left - clearance, corner.Top - clearance, size.Width + 2 * clearance, size.Height + 2 * clearance);

            // points along the two segments, a few pixels apart, as far as the box could reach
            foreach (var end in new[] { previous, next })
            {
                var length = (end - anchor).Length;

                var reach = Math.Min(length, size.Width + size.Height + 4 * offset);

                for (double along = 0; along <= reach; along += 4)
                {
                    if (length > 0 && area.Contains(anchor + (end - anchor) * (along / length)))
                        return false;
                }
            }

            return true;
        }

        foreach (var corner in corners)
        {
            if (IsInside(corner) && IsClear(corner))
                return corner;
        }

        foreach (var corner in corners)
        {
            if (IsInside(corner))
                return corner;
        }

        return corners[0];
    }

    public void RegisterRightClickOptions()
    {
        this.MouseUp -= mapView_MouseUpForRightClickOptions;
        this.MouseUp += mapView_MouseUpForRightClickOptions;
    }

    public void RegisterRightClickContextOptions<T>(ILocatable context) where T : FrameworkElement, new()
    {
        this.MouseUp -= mapView_MouseUpForRightClickOptions;
        this.MouseUp += mapView_MouseUpForRightClickOptions;

        this.rightClickOptions = new T();

        this.rightClickDataContext = context;

        this.rightClickOptions.DataContext = context;
    }

    public void RegisterRightClickContextOptions(FrameworkElement view, ILocatable context)
    {
        this.MouseUp -= mapView_MouseUpForRightClickOptions;
        this.MouseUp += mapView_MouseUpForRightClickOptions;

        this.rightClickOptions = view;

        this.rightClickDataContext = context;

        this.rightClickOptions.DataContext = context;
    }


    public void UnregisterRightClickContextOptions()
    {
        this.rightClickOptions = null;

        this.MouseUp -= mapView_MouseUpForRightClickOptions;
    }

    void mapView_MouseUpForRightClickOptions(object sender, MouseButtonEventArgs e)
    {
        //if (sender != this)
        //{

        //}
        //Do not raise when other options are available
        //if (e.OriginalSource != this.mapView && this.Status != MapStatus.Drawing)
        //{
        //    return;
        //}

        //if (this.MapAction != MapAction.Pan &&
        //    this.MapAction != MapAction.ZoomIn &&
        //    this.MapAction != MapAction.ZoomInRectangle &&
        //    this.MapAction != MapAction.ZoomOut)
        //    return;

        RemoveRightClickOptions();

        if (e.ChangedButton != MouseButton.Right || itemIsMoving)
            return;

        if (_inMiddleOfDrawingRectangle)
            return;

        // a right click on the map ends "continue line", and a line drawn in the edit
        if (IsContinuingLine)
        {
            EndContinueLine();

            return;
        }

        if (IsEditSketching)
        {
            EndEditSketch();

            return;
        }

        var screenLocation = e.GetPosition(this.mapView);

        // beside the line of an edited geometry, within reach of the edge handle: its own options, with "Add point"
        // (a right click on the line itself is handled by the line; a measurement has no such options). When the edit
        // has nothing for the place, the map's own options are shown.
        if (EdgeHandleLayer is { Options.IsMeasureMode: false } edited && EdgeHandleAt(screenLocation, e.OriginalSource) is not null &&
            edited.ShowEditOptions(e, ScreenToMap(screenLocation).AsPoint()))
        {
            return;
        }

        FrameworkElement? view = null;

        if (this.Status != MapStatus.Drawing && GetRightClickOptionsForEditGuide(ScreenToMap(screenLocation).AsPoint()) is { } editOptions)
        {
            var context = (ILocatable)editOptions.DataContext;

            context.Location = ScreenToMap(screenLocation).AsPoint();

            view = editOptions;
        }
        else if (this.Status == MapStatus.Drawing && this.MapAction != MapAction.DrawRectangle)
        {
            view = GetRightClickOptionsForDraw(ScreenToMap(screenLocation).AsPoint());

            var context = (ILocatable)view.DataContext;

            context.Location = ScreenToMap(screenLocation).AsPoint();

            view = (FrameworkElement)Activator.CreateInstance(view.GetType());

            view.DataContext = context;
        }
        else if (rightClickOptions != null)
        {
            view = (FrameworkElement)Activator.CreateInstance(rightClickOptions.GetType());

            this.rightClickDataContext.Location = ScreenToMap(screenLocation).AsPoint();

            view.DataContext = this.rightClickDataContext;

        }

        if (view == null)
            return;

        view.RenderTransformOrigin = new Point(view.Width / 2, -view.Height);

        var scaleTransform = ((TransformGroup)(view.RenderTransform)).Children.First();
        ((TransformGroup)(view.RenderTransform)).Children.Clear();

        ((TransformGroup)(view.RenderTransform)).Children.Add(scaleTransform);

        ((TransformGroup)(view.RenderTransform)).Children.Add(this.panTransformForPoints);

        ((TransformGroup)(view.RenderTransform)).Children.Add(
            new TranslateTransform(
                screenLocation.X - view.Width / 2,
                screenLocation.Y - view.Height / 2));

        Canvas.SetZIndex(view, int.MaxValue);

        view.Tag = new LayerTag(this.MapScale) { IsTiled = false, LayerType = LayerType.RightClickOption };

        this.mapView.Children.Add(view);

    }

    public void AddRightClickOptions(FrameworkElement options, MouseButtonEventArgs e, ILocatable context)
    {
        RemoveRightClickOptions();

        if (e.ChangedButton != MouseButton.Right || itemIsMoving)
        {
            return;
        }

        var screenLocation = e.GetPosition(this.mapView);

        var rightClickOptions = options;// (FrameworkElement)Activator.CreateInstance(options.GetType());

        context.Location = ScreenToMap(screenLocation).AsPoint();

        rightClickOptions.DataContext = context;

        rightClickOptions.RenderTransformOrigin = new Point(rightClickOptions.Width / 2, -rightClickOptions.Height);

        var scaleTransform = ((TransformGroup)(rightClickOptions.RenderTransform)).Children.First();
        ((TransformGroup)(rightClickOptions.RenderTransform)).Children.Clear();

        ((TransformGroup)(rightClickOptions.RenderTransform)).Children.Add(scaleTransform);

        ((TransformGroup)(rightClickOptions.RenderTransform)).Children.Add(this.panTransformForPoints);

        ((TransformGroup)(rightClickOptions.RenderTransform)).Children.Add(
            new TranslateTransform(
                screenLocation.X - rightClickOptions.Width / 2,
                screenLocation.Y - rightClickOptions.Height / 2));

        Canvas.SetZIndex(rightClickOptions, int.MaxValue);

        rightClickOptions.Tag = new LayerTag(this.MapScale) { IsTiled = false, LayerType = LayerType.RightClickOption };

        this.mapView.Children.Add(rightClickOptions);

        e.Handled = true;

    }

    #endregion


    #region DrawGeometries & Anot

    public void Flash(List<IRI.Maptor.Core.Common.Primitives.Point> points)
    {
        //ClearAnimatingItems();
        ClearLayer(LayerType.AnimatingItem, false);

        if (points == null)
            return;

        // each flash costs three animation clocks (opacity + scale X/Y) with 5x repeat;
        // above the threshold, add the markers static — same end state, no pulsing
        var withAnimation = points.Count <= MaxItemsWithAnimation;

        foreach (var item in points)
        {
            AddFlash(item, withAnimation);
        }
    }

    public void Flash(IRI.Maptor.Core.Common.Primitives.Point mapPoint)
    {
        //ClearAnimatingItems();
        ClearLayer(LayerType.AnimatingItem, false);

        AddFlash(mapPoint);
    }

    private void AddFlash(IRI.Maptor.Core.Common.Primitives.Point mapPoint, bool withAnimation = true)
    {
        if (mapPoint == null || mapPoint.IsNaN())
        {
            return;
        }

        Point point = this.panTransformForPoints.Inverse.Transform(this.viewTransform.Transform(mapPoint.AsWpfPoint()));

        EllipseGeometry geo = new EllipseGeometry(point, 8, 8);

        geo.Transform = this.panTransformForPoints;

        Path path = new Path()
        {
            Data = geo,
            Fill = new SolidColorBrush(Colors.Yellow),
            StrokeThickness = 2,
            Stroke = new SolidColorBrush(Colors.DarkGray),
            Tag = new LayerTag(MapScale) { LayerType = LayerType.AnimatingItem, IsTiled = false },// "anot",
            Opacity = .8
        };

        Point center = this.panTransformForPoints.Transform(point);

        ScaleTransform s = new ScaleTransform(1, 1, center.X, center.Y);

        path.RenderTransform = s;

        this.mapView.Children.Add(path);

        Canvas.SetZIndex(path, int.MaxValue);

        if (!withAnimation)
            return;

        DoubleAnimation animation = new DoubleAnimation()
        {
            RepeatBehavior = new RepeatBehavior(5),
            AccelerationRatio = .2,
            DecelerationRatio = .8,
            FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop,
            From = 1,
            To = 0,
            Duration = new Duration(TimeSpan.FromMilliseconds(1000))
        };
        DoubleAnimation scaleAnimation = new DoubleAnimation()
        {
            RepeatBehavior = new RepeatBehavior(5),
            AccelerationRatio = .2,
            DecelerationRatio = .8,
            FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop,
            From = 1,
            To = 1.5,
            Duration = new Duration(TimeSpan.FromMilliseconds(1000))
        };

        path.BeginAnimation(Path.OpacityProperty, animation);
        s.BeginAnimation(ScaleTransform.ScaleXProperty, scaleAnimation);
        s.BeginAnimation(ScaleTransform.ScaleYProperty, scaleAnimation);
    }

    private async Task DrawGeometriesAsync(string layerName, LayerType layerType, List<Geometry<sb.Point>> geometries, VisualParameters visualParams)
    {
        if (geometries.IsNullOrEmpty())
            return;

        if (layerType != LayerType.Drawing && layerType != LayerType.Selection && layerType != LayerType.Highlight)
            throw new ArgumentOutOfRangeException("MapViewer > DrawGeometriesAsync > wrong layerType");

        var source = new MemoryDataSource(geometries);

        var layer = new VectorLayer(
            layerName,
            source,
            [new SimpleSymbolizer(visualParams)],
            layerType,
            RenderMode.Default,
            RasterizationMethod.DrawingVisual,
            ScaleInterval.All,
            LegendViewModel.DefaultTocGroup);

        this._layerManager.Add(_presenter.LegendViewModel, layer, InverseMapScale);

        //AddTiledLayer(layer);
        await AddNonTiledLayer(layer);
    }


    //Get the FontFamily in method parameters
    public async Task DrawGeometriesAsync(string layerName, List<Geometry<sb.Point>> geometries, VisualParameters visualParams)
    {
        await DrawGeometriesAsync(layerName, LayerType.Drawing, geometries, visualParams);

    }

    public async Task HighlightGeometries(string layerName, List<Geometry<sb.Point>> geometries, VisualParameters visualParams)
    {
        await DrawGeometriesAsync(layerName, LayerType.Highlight, geometries, visualParams);
    }

    public async Task SelectGeometriesAsync(string layerName, List<Geometry<sb.Point>> geometries, VisualParameters visualParams)
    {
        ClearLayer(LayerType.Selection, true);

        await DrawGeometriesAsync(layerName, LayerType.Selection, geometries, visualParams);
    }

    #endregion


    #region Print

    public void Print()
    {
        //IRI.Maptor.Presentation.Wpf.Helpers.PrintHelper.Print(this.mapView);
        IRI.Maptor.Presentation.Wpf.Helpers.PrintHelper.Print(this);
    }

    #endregion


    #region Interaction Sessions

    // ── Abstraction ──────────────────────────────────────────────────────────
    // Each MapAction that needs mouse handlers owns one IMapInteraction instance.
    // SwitchToMode ends the current session via EndActiveInteraction() before
    // activating the new one, so handlers from the previous mode can never leak.

    private interface IMapInteraction
    {
        void Attach();
        void Detach();
    }

    private IMapInteraction? _activeInteraction;

    /// <summary>
    /// Idempotent teardown: detaches the current interaction's handlers,
    /// clears the field, and also ends any draw-phase, rectangle-draw, or
    /// select-point gesture that may be running inside an async operation.
    /// </summary>
    private void EndActiveInteraction()
    {
        _activeInteraction?.Detach();
        _activeInteraction = null;

        // End click-or-pan gesture sessions managed by the async pipelines.
        _selectPointGesture?.End();
        _selectPointGesture = null;

        EndDrawPhase();
        Unsubscribe_DrawingEvents_StartRectangleDrawing();
    }

    // ── Interaction implementations ───────────────────────────────────────────

    private sealed class PanInteraction : IMapInteraction
    {
        private readonly MapViewer _v;
        internal PanInteraction(MapViewer v) => _v = v;

        public void Attach()
        {
            _v.mapView.MouseDown -= _v.mapView_MouseDownForPan;
            _v.mapView.MouseDown += _v.mapView_MouseDownForPan;
        }

        public void Detach()
        {
            _v.mapView.MouseDown -= _v.mapView_MouseDownForPan;
            _v.mapView.MouseMove -= _v.mapView_MouseMoveForPan;
            _v.mapView.MouseUp -= _v.mapView_MouseUpForPan;
            _v.mapView.LostMouseCapture -= _v.mapView_LostMouseCaptureForPan;
            _v.IsPanning = false;
            _v.RestoreCursorAfterPanDrag();
        }
    }

    private sealed class ZoomRectangleInteraction : IMapInteraction
    {
        private readonly MapViewer _v;
        internal ZoomRectangleInteraction(MapViewer v) => _v = v;

        public void Attach()
        {
            _v.mapView.MouseDown -= _v.mapView_MouseDownForZoom;
            _v.mapView.MouseDown += _v.mapView_MouseDownForZoom;
        }

        public void Detach()
        {
            _v.mapView.MouseDown -= _v.mapView_MouseDownForZoom;
            _v.mapView.MouseMove -= _v.mapView_MouseMoveForZoom;
            _v.mapView.MouseUp -= _v.mapView_MouseUpForZoom;
            if (_v.mapView.IsMouseCaptured)
                _v.mapView.ReleaseMouseCapture();
        }
    }

    private sealed class ZoomOutInteraction : IMapInteraction
    {
        private readonly MapViewer _v;
        internal ZoomOutInteraction(MapViewer v) => _v = v;

        public void Attach()
        {
            _v.mapView.MouseUp -= _v.mapView_MouseUpForZoomOut;
            _v.mapView.MouseUp += _v.mapView_MouseUpForZoomOut;
        }

        public void Detach()
        {
            _v.mapView.MouseUp -= _v.mapView_MouseUpForZoomOut;
        }
    }

    // ── Shared click-or-pan gesture primitive ────────────────────────────────
    // Used by both the draw-phase input loop and select-point (identify/text).
    // Owns named MouseDown/Move/Up handlers so it can always be fully detached.
    // On pan: refreshes and stays subscribed (no remove/re-subscribe needed).
    // On click: fires onClick with a WebMercator sb.Point and stays subscribed;
    //           caller is responsible for calling End() if it wants to stop.

    private ClickOrPanGesture? _selectPointGesture;
    private ClickOrPanGesture? _drawPhaseGesture;

    private sealed class ClickOrPanGesture
    {
        private readonly MapViewer _v;
        private readonly Action<sb.Point> _onClick;
        private readonly Action<sb.Point>? _onHover;
        private readonly Action<sb.Point>? _onAfterPan;
        private readonly Action<sb.Point>? _onAnyMove;
        private readonly Action<sb.Point>? _onDoubleClick;
        private bool _wasPanning;

        // the press being released is the second of a double click
        private bool _isDoubleClick;

        // the last map point the pointer was seen at, for acting again without a mouse move (a key changed what
        // the point should be, or Enter places it)
        private sb.Point? _lastMapPoint;

        // True once this gesture instance has observed the left-button MouseDown of
        // the current press. A MouseUp is only treated as a click/pan-end when its
        // matching press was seen by THIS gesture (prevents an orphan MouseUp — e.g.
        // from a vertex click that finished the previous drawing — leaking in as a point).
        private bool _leftButtonDownObserved;

        // true while this gesture holds the mouse capture for a pan, so the release is seen wherever it happens
        private bool _hasCapture;

        public bool IsPanning => _wasPanning;

        /// <summary>
        /// Belt-and-suspenders guard against a late, already-queued mouse event
        /// firing after this gesture has been superseded or torn down. When set,
        /// handlers no-op unless this returns true (e.g. the gesture is still the
        /// one installed on the viewer).
        /// </summary>
        public Func<bool>? IsActive { get; set; }

        internal ClickOrPanGesture(
            MapViewer v,
            Action<sb.Point> onClick,
            Action<sb.Point>? onHover = null,
            Action<sb.Point>? onAfterPan = null,
            Action<sb.Point>? onAnyMove = null,
            Action<sb.Point>? onDoubleClick = null)
        {
            _v = v;
            _onClick = onClick;
            _onHover = onHover;
            _onAfterPan = onAfterPan;
            _onAnyMove = onAnyMove;
            _onDoubleClick = onDoubleClick;
        }

        private bool Stale => IsActive != null && !IsActive();

        /// <summary>Runs the move callbacks again for where the pointer is. False when it cannot (superseded, panning).</summary>
        public bool RaiseHover()
        {
            if (Stale || _wasPanning || Mouse.LeftButton == MouseButtonState.Pressed)
                return false;

            var mapPt = CurrentMapPoint();

            _onAnyMove?.Invoke(mapPt);
            _onHover?.Invoke(mapPt);

            return true;
        }

        /// <summary>Acts as a click where the pointer is. False when it cannot (superseded, panning).</summary>
        public bool RaiseClick()
        {
            if (Stale || _wasPanning || Mouse.LeftButton == MouseButtonState.Pressed)
                return false;

            _onClick(CurrentMapPoint());

            return true;
        }

        // where the pointer last was over the map; before its first move, where it is now
        private sb.Point CurrentMapPoint()
            => _lastMapPoint ?? _v.ScreenToMap(Mouse.GetPosition(_v.mapView)).AsPoint();

        public void Begin()
        {
            End();
            _lastMapPoint = null;
            _wasPanning = false;
            _leftButtonDownObserved = false;
            _v.mapView.MouseDown += OnMouseDown;
            _v.mapView.MouseMove += OnMouseMove;
            _v.mapView.MouseUp += OnMouseUp;
            _v.mapView.LostMouseCapture += OnLostMouseCapture;
        }

        public void End()
        {
            _wasPanning = false;
            _leftButtonDownObserved = false;
            _v.mapView.MouseDown -= OnMouseDown;
            _v.mapView.MouseMove -= OnMouseMove;
            _v.mapView.MouseUp -= OnMouseUp;
            _v.mapView.LostMouseCapture -= OnLostMouseCapture;

            ReleaseCapture();
        }

        private void ReleaseCapture()
        {
            if (!_hasCapture)
                return;

            // cleared first: releasing raises LostMouseCapture, which must see this as our own release
            _hasCapture = false;

            if (_v.mapView.IsMouseCaptured)
                _v.mapView.ReleaseMouseCapture();
        }

        // The capture went away without a mouse-up reaching the map (Alt+Tab, a dialog): the pan is over, so the
        // map is refreshed here; otherwise it would stay panned and un-rendered until the next action.
        private void OnLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (!_hasCapture)
                return;

            _hasCapture = false;
            _leftButtonDownObserved = false;

            if (Stale || !_wasPanning)
                return;

            EndPan(Mouse.GetPosition(_v.mapView));
        }

        private void EndPan(Point screenPoint)
        {
            _wasPanning = false;
            _v.Refresh(isNewExtent: true);
            // Restore the active interaction's cursor (set by GetDrawing/SelectThePoint), NOT
            // CursorSettings[MapAction] — during Measure MapAction is Pan, which would wrongly snap to Hand.
            _v.SetCursor(_v._activeCursor);
            _onAfterPan?.Invoke(_v.ScreenToMap(screenPoint).AsPoint());
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (Stale)
                return;

            if (e.ChangedButton != MouseButton.Left)
                return;

            _leftButtonDownObserved = true;
            e.Handled = true;
            _wasPanning = false;
            _isDoubleClick = e.ClickCount >= 2;
            _v.prevMouseLocation = e.GetPosition(_v.mapView);
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (Stale)
                return;

            var loc = e.GetPosition(_v.mapView);
            var mapPt = _v.ScreenToMap(loc).AsPoint();

            _lastMapPoint = mapPt;

            _onAnyMove?.Invoke(mapPt);

            // _leftButtonDownObserved: same orphan-press rule as OnMouseUp. A press consumed
            // elsewhere (a combo in a marker's popup, the marker itself) never updated
            // prevMouseLocation, so treating its moves as a pan applies a bogus offset from
            // the stale location — panning the map and leaving panTransformForPoints
            // desynced (no pan-end Refresh either, since the matching MouseUp is consumed
            // too): every complex element added afterwards showed shifted by that offset.
            if (e.LeftButton == MouseButtonState.Pressed && _leftButtonDownObserved && !_v.itemIsMoving)
            {
                double dx = loc.X - _v.prevMouseLocation.X;
                double dy = loc.Y - _v.prevMouseLocation.Y;

                if (Math.Abs(dx) > _v._knownAsPanThreshold || Math.Abs(dy) > _v._knownAsPanThreshold)
                {
                    _v.ApplyPanOffset(dx, dy);
                    _v.prevMouseLocation = loc;

                    // hold the mouse for the pan: its release must be seen even outside the map
                    if (!_wasPanning)
                        _hasCapture = _v.mapView.CaptureMouse();

                    _wasPanning = true;
                }
            }
            else if (e.MiddleButton != MouseButtonState.Pressed)
            {
                // not during a pan with the wheel: until that pan ends, a point of the screen is read
                // against the map as it was before it, so the rubber band would jump away from the pointer
                _onHover?.Invoke(mapPt);
            }
            else
            {
                // read during the pan, so not where the pointer is once it ends: read it again then
                _lastMapPoint = null;
            }
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (Stale)
                return;

            // A click/pan-end is only valid if THIS gesture observed the matching
            // left-button press. Ignore an "orphan" MouseUp from a click whose
            // MouseDown was consumed elsewhere (e.g. a vertex click that finished the
            // previous drawing) — otherwise that click leaks in as the first point.
            bool downObserved = _leftButtonDownObserved;
            _leftButtonDownObserved = false;
            if (!downObserved)
                return;

            if (_v.itemIsMoving)
                return;

            if (_wasPanning)
            {
                ReleaseCapture();
                EndPan(e.GetPosition(_v.mapView));
                return;
            }

            if (e.ChangedButton != MouseButton.Left)
                return;

            _v.prevMouseLocation = e.GetPosition(_v.mapView);

            if (_isDoubleClick && _onDoubleClick is not null)
            {
                _isDoubleClick = false;
                _onDoubleClick(_v.ScreenToMap(_v.prevMouseLocation).AsPoint());
                return;
            }

            _onClick(_v.ScreenToMap(_v.prevMouseLocation).AsPoint());
        }
    }

    #endregion


    #region Pan

    Point prevMouseLocation;
    bool shouldRefreshOnPanMouseUp = false;
    //bool isPanEnabled = false;

    private void ActivatePanMode()
    {
        EndActiveInteraction();
        _activeInteraction = new PanInteraction(this);
        _activeInteraction.Attach();
    }

    /// <summary>
    /// Ends the grabbing hand of a pan drag: back to the tool's cursor, but only while the grabbing
    /// hand is still showing (a tool switched mid-drag has already set its own cursor).
    /// </summary>
    private void RestoreCursorAfterPanDrag()
    {
        if (PanDraggingCursor != null && ReferenceEquals(this.mapView.Cursor, PanDraggingCursor))
            this.mapView.Cursor = _activeCursor;
    }

    public void ReleasePanMode()
    {
        //this.CurrentMouseAction = MapAction.None;
        this._presenter.MapAction = MapAction.None;

        ResetMapViewEvents();

        this.mapView.MouseDown -= mapView_MouseDownForPan;
    }

    private void mapView_MouseDownForPan(object sender, MouseButtonEventArgs e)
    {
        //Debug.WriteLine(new StackTrace().GetFrame(0).GetMethod().Name, _eventEntered);

        if (this.viewTransform == null || itemIsMoving)
        {
            //Debug.WriteLine(new StackTrace().GetFrame(0).GetMethod().Name, _eventEscaped);

            return;
        }

        if (e.ChangedButton != MouseButton.Left)
            return;

        this.IsPanning = true;
        //Abort();

        // Grabbing hand while the map is held. Set on mapView directly, not through SetCursor, so
        // _activeCursor keeps the tool's cursor for RestoreCursorAfterPanDrag.
        if (PanDraggingCursor != null)
            this.mapView.Cursor = PanDraggingCursor;

        Mouse.Capture(this.mapView);

        //ClearAnimatingItems();
        ClearLayer(LayerType.AnimatingItem, false);

        ClearLayer(LayerType.RightClickOption, false);

        // the options go with a pan, and with them what one of them would change
        _changePreview?.Hide();
        _measuredPiece?.Hide();

        this.prevMouseLocation = e.GetPosition(this.mapView);

        this.mapView.MouseMove -= mapView_MouseMoveForPan;
        this.mapView.MouseMove += mapView_MouseMoveForPan;

        this.mapView.MouseUp -= mapView_MouseUpForPan;
        this.mapView.MouseUp += mapView_MouseUpForPan;

        // the button may be released where the map never sees it (another window, Alt+Tab, a dialog taking
        // capture): end the drag when the capture goes, or the handlers and the closed hand would stay
        this.mapView.LostMouseCapture -= mapView_LostMouseCaptureForPan;
        this.mapView.LostMouseCapture += mapView_LostMouseCaptureForPan;
    }

    private void mapView_LostMouseCaptureForPan(object sender, MouseEventArgs e) => EndPanDrag();

    private void mapView_MouseMoveForPan(object sender, MouseEventArgs e)
    {
        Point currentMouseLocation = e.GetPosition(this.mapView);

        double xOffset = currentMouseLocation.X - this.prevMouseLocation.X;

        double yOffset = currentMouseLocation.Y - this.prevMouseLocation.Y;

        if (Math.Abs(xOffset) > 2 || Math.Abs(yOffset) > 2)
        {
            ApplyPanOffset(xOffset, yOffset);

            this.prevMouseLocation = currentMouseLocation;

            shouldRefreshOnPanMouseUp = true;
        }
    }

    private void mapView_MouseUpForPan(object sender, MouseButtonEventArgs e) => EndPanDrag();

    // Ends a pan drag, from the mouse-up or from a lost capture; safe to call twice (releasing the capture below
    // raises LostMouseCapture, whose handler is detached first).
    private void EndPanDrag()
    {
        this.mapView.LostMouseCapture -= mapView_LostMouseCaptureForPan;

        this.mapView.MouseMove -= mapView_MouseMoveForPan;

        this.mapView.MouseUp -= mapView_MouseUpForPan;

        this.IsPanning = false;

        if (this.mapView.IsMouseCaptured)
            this.mapView.ReleaseMouseCapture();

        RestoreCursorAfterPanDrag();

        if (shouldRefreshOnPanMouseUp)
        {
            shouldRefreshOnPanMouseUp = false;

            Refresh(isNewExtent: true);
        }
    }



    private void Unsubscribe_Pan()
    {
        this.mapView.MouseDown -= mapView_MouseDownForPan;
        this.mapView.MouseMove -= mapView_MouseMoveForPan;
        this.mapView.MouseUp -= mapView_MouseUpForPan;
        this.mapView.LostMouseCapture -= mapView_LostMouseCaptureForPan;
    }

    /// <summary>
    /// Applies a screen-space drag offset to both transforms that represent the map pan.
    /// All pan operations funnel through here so the logic stays in one place.
    /// </summary>
    private void ApplyPanOffset(double dx, double dy)
    {
        this.panTransform.X += dx / this.zoomTransform.ScaleX;
        this.panTransform.Y += dy / this.zoomTransform.ScaleY;
        this.panTransformForPoints.X += dx;
        this.panTransformForPoints.Y += dy;
        UpdateTileInfos();
    }

    // Middle-button pan — active in every mode (handlers are registered once at init and never removed).

    private void MapView_MiddleButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle)
            return;

        Mouse.Capture(this.mapView);

        this.prevMouseLocation = e.GetPosition(this.mapView);

        this.mapView.MouseMove -= MapView_MiddleButtonMove;
        this.mapView.MouseMove += MapView_MiddleButtonMove;

        this.mapView.MouseUp -= MapView_MiddleButtonUp;
        this.mapView.MouseUp += MapView_MiddleButtonUp;
    }

    private void MapView_MiddleButtonMove(object sender, MouseEventArgs e)
    {
        if (e.MiddleButton != MouseButtonState.Pressed)
            return;

        Point current = e.GetPosition(this.mapView);

        double dx = current.X - this.prevMouseLocation.X;
        double dy = current.Y - this.prevMouseLocation.Y;

        if (Math.Abs(dx) > 1 || Math.Abs(dy) > 1)
        {
            ApplyPanOffset(dx, dy);

            this.prevMouseLocation = current;
        }
    }

    private void MapView_MiddleButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle)
            return;

        this.mapView.MouseMove -= MapView_MiddleButtonMove;
        this.mapView.MouseUp -= MapView_MiddleButtonUp;

        this.mapView.ReleaseMouseCapture();

        Refresh(isNewExtent: true);

        // a sketch follows the pointer again, from where it is on the panned map
        _drawPhaseGesture?.RaiseHover();
    }


    private void ExtentManager_OnTilesRemoved(object sender, CustomEventArgs<List<TileInfo>> e)
    {
        var currentTiles = this.CurrentTileInfos;

        RenderJobs.CancelWhere(job => e.Arg.Contains(job.Tag.Tile) && currentTiles?.Contains(job.Tag.Tile) != true);

        ClearOutOfExtent(true);
    }

    private void ExtentManager_OnTilesAdded(object sender, CustomEventArgs<List<TileInfo>> e)
    {
        // 1401.12.05
        IEnumerable<ILayer> infos = this._layerManager.UpdateAndGetLayers(InverseMapScale, RenderMode.Tiled).ToList();

        foreach (var item in e.Arg)
        {
            if (item.ZoomLevel != this.TileZoomLevel)
                continue;

            if (!CurrentTileInfos.Contains(item))
                continue;

            RefreshTiles(infos, item, l => true);
        }
    }

    Path GetTileBorder(TileInfo tile, bool isNew, bool isOld, bool isDefault)
    {
        var geometry = ParseToRectangleGeometry(tile.WebMercatorExtent);

        SolidColorBrush stroke;

        if (isNew)
        {
            stroke = new SolidColorBrush(Colors.Green);
        }
        else if (isOld)
        {
            stroke = new SolidColorBrush(Colors.Red);
        }
        else if (isDefault)
        {
            stroke = new SolidColorBrush(Colors.Gray);
        }
        else
        {
            throw new NotImplementedException();
        }

        Path path = new Path()
        {
            Data = geometry,
            Fill = new SolidColorBrush(Colors.Transparent),
            StrokeThickness = 1,
            Stroke = stroke,
            Tag = new LayerTag(this.MapScale) { Tile = tile, IsTiled = true, IsNew = true, LayerType = LayerType.GridAndGraticule }

        };

        return path;
    }

    private void ClearTileBorder(TileInfo tile)
    {
        for (int i = this.mapView.Children.Count - 1; i >= 0; i--)
        {
            Shape temp = this.mapView.Children[i] as Shape;

            if (temp != null)
            {
                var tag = temp.Tag as LayerTag;

                if (tag != null && tag.LayerType != LayerType.BaseMap)
                {
                    // Tile is null on every non-tile element, so it cannot be dereferenced blindly
                    if (tag.Tile?.Equals(tile) == true)
                    {
                        this.mapView.Children.RemoveAt(i);
                    }
                }
            }
        }
    }

    //Consider removing checking Tag is LayerTag, All children should have a LayerTag as Tag
    private List<Path> Find(TileInfo tile)
    {
        List<Path> result = new List<Path>();

        foreach (var item in mapView.Children)
        {
            if (item is Path)
            {
                if ((item as Path).Tag is LayerTag)
                {
                    if (tile.Equals(((item as Path).Tag as LayerTag).Tile))
                    {
                        result.Add(item as Path);
                    }
                }
            }
        }

        return result;
    }

    //It has animation
    public void Pan(double xOffset, double yOffset, Action? callback = null)
    {
        // fire and forget: faults surface as UnobservedTaskException rather than killing the
        // process the way an async void continuation on the dispatcher would
        _ = PanCoreAsync(xOffset, yOffset, callback);
    }

    private async Task PanCoreAsync(double xOffset, double yOffset, Action? callback)
    {
        ClearLayer(LayerType.AnimatingItem, false);

        if (double.IsNaN(xOffset + yOffset))
            return;

        if (Math.Abs(xOffset) <= 2 && Math.Abs(yOffset) <= 2)
        {
            if (callback != null)
            {
                _ = Dispatcher.BeginInvoke(callback, DispatcherPriority.Background, null);
            }

            return;
        }

        try
        {
            var duration = new Duration(TimeSpan.FromMilliseconds(100));

            var fillBehavior = FillBehavior.Stop;

            // one DoubleAnimation per target property: they must be distinct instances so each
            // completion is awaited on its own, instead of one shared instance whose single
            // Completed handler was counted with fields also used by ZoomToExtent
            var animationPanX = new DoubleAnimation(this.panTransform.X + xOffset * 1.0 / this.zoomTransform.ScaleX, duration, fillBehavior);
            var t1 = AnimateAsync(() => { this.panTransform.BeginAnimation(TranslateTransform.XProperty, animationPanX); }, animationPanX);

            var animationPanY = new DoubleAnimation(this.panTransform.Y + yOffset * 1.0 / this.zoomTransform.ScaleY, duration, fillBehavior);
            var t2 = AnimateAsync(() => { this.panTransform.BeginAnimation(TranslateTransform.YProperty, animationPanY); }, animationPanY);

            var animationPanPX = new DoubleAnimation(this.panTransformForPoints.X + xOffset, duration, fillBehavior);
            var t3 = AnimateAsync(() => { this.panTransformForPoints.BeginAnimation(TranslateTransform.XProperty, animationPanPX); }, animationPanPX);

            var animationPanPY = new DoubleAnimation(this.panTransformForPoints.Y + yOffset, duration, fillBehavior);
            var t4 = AnimateAsync(() => { this.panTransformForPoints.BeginAnimation(TranslateTransform.YProperty, animationPanPY); }, animationPanPY);

            this.panTransform.X += xOffset * 1.0 / this.zoomTransform.ScaleX;
            this.panTransform.Y += yOffset * 1.0 / this.zoomTransform.ScaleY;
            this.panTransformForPoints.X = this.panTransformForPoints.X + xOffset;
            this.panTransformForPoints.Y = this.panTransformForPoints.Y + yOffset;

            await Task.WhenAll(t1, t2, t3, t4);
        }
        catch (Exception ex)
        {
            Debug.Print($"MapViewer; {DateTime.Now.ToLongTimeString()}; Pan animation failed: {ex}");
        }

        UpdateTileInfos();

        Refresh(isNewExtent: true);

        if (callback != null)
        {
            _ = Dispatcher.BeginInvoke(callback, DispatcherPriority.Background, null);
        }
    }

    public void PanTo(double x, double y, Action callback)
    {
        double screenY = this.mapView.ActualHeight / 2.0;

        double screenX = this.mapView.ActualWidth / 2.0;

        Point center = MapToScreen(new Point(x, y));

        this.Pan(screenX - center.X, screenY - center.Y, callback);
    }

    #endregion


    #region Zoom

    Point firstZoomBound;

    Rectangle zoomRectangle = null;

    //Rectangle rectangle = new Rectangle()
    //{
    //    Stroke = new SolidColorBrush(new Color() { R = 255, G = 200, B = 0, A = 255 }),
    //    StrokeThickness = 2,
    //    Fill = new SolidColorBrush(new Color() { R = 255, G = 240, B = 0, A = 40 }),
    //    Tag = new LayerTag(-1) { IsTiled = false, LayerType = LayerType.Drawing }
    //};

    public void EnableZoomOnDoubleClick()
    {
        this.mapView.MouseDown -= MapView_MouseDownForDoubleClickZoom;
        this.mapView.MouseDown += MapView_MouseDownForDoubleClickZoom;
    }

    public void DisableZoomOnDoubleClick()
    {
        this.mapView.MouseDown -= MapView_MouseDownForDoubleClickZoom;
    }

    public void EnableZoomingOnMouseWheel()
    {
        this.mapView.MouseWheel -= mapView_MouseWheel;
        this.mapView.MouseWheel += mapView_MouseWheel;
    }

    public void DisableZoomingOnMouseWheel()
    {
        this.mapView.MouseWheel -= mapView_MouseWheel;
    }


    public void FullExtent()
    {
        _ = ZoomToExtent(this._layerManager.CalculateMapExtent(), false);
    }

    public void ZoomIn()
    {
        EndActiveInteraction();
        _activeInteraction = new ZoomRectangleInteraction(this);
        _activeInteraction.Attach();
    }

    public void ZoomOutPoint()
    {
        EndActiveInteraction();
        _activeInteraction = new ZoomOutInteraction(this);
        _activeInteraction.Attach();
    }


    private void MapView_MouseDownForDoubleClickZoom(object sender, MouseButtonEventArgs e)
    {
        // while drawing a double click finishes the sketch (D3); it zooms everywhere else, an edit included
        if (this.Status == MapStatus.Drawing)
            return;

        if (e.ClickCount > 1)
            ZoomWheelAtWindowPoint(true, e.GetPosition(this.mapView));
    }

    private void mapView_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        ZoomWheelAtWindowPoint(e.Delta > 0, e.GetPosition(this.mapView));
    }


    private void mapView_MouseDownForZoom(object sender, MouseButtonEventArgs e)
    {
        if (this.viewTransform == null)
            return;

        Mouse.Capture(this.mapView);

        this.firstZoomBound = e.GetPosition(this.mapView);


        var visual = EditableFeatureLayerOptions.CreateDefaultForDrawing(false, false, false).Visual;

        this.zoomRectangle = new Rectangle()
        {
            Stroke = visual.Stroke,
            StrokeThickness = visual.StrokeThickness,
            Fill = visual.Fill,
            StrokeDashArray = visual.DashStyle.Dashes,
            Tag = new LayerTag(-1) { IsTiled = false, LayerType = LayerType.Drawing }
        };

        zoomRectangle.Width = 0; zoomRectangle.Height = 0;

        zoomRectangle.Fill!.Freeze();

        this.mapView.Children.Add(zoomRectangle);

        Canvas.SetZIndex(zoomRectangle, int.MaxValue);

        this.mapView.MouseUp -= mapView_MouseUpForZoom;
        this.mapView.MouseUp += mapView_MouseUpForZoom;

        this.mapView.MouseMove -= mapView_MouseMoveForZoom;
        this.mapView.MouseMove += mapView_MouseMoveForZoom;
    }

    private void mapView_MouseMoveForZoom(object sender, MouseEventArgs e)
    {
        // in order to let the right click options on map work
        if (e.LeftButton != MouseButtonState.Pressed)
            return;

        Point currMouseLocation = e.GetPosition(this.mapView);

        double xOffset = currMouseLocation.X - this.prevMouseLocation.X;

        double yOffset = currMouseLocation.Y - this.prevMouseLocation.Y;

        Rect rect = new Rect(this.firstZoomBound, currMouseLocation);

        zoomRectangle.Width = rect.Width; zoomRectangle.Height = rect.Height;

        Canvas.SetTop(zoomRectangle, rect.Top);

        Canvas.SetLeft(zoomRectangle, rect.Left);
    }

    private void mapView_MouseUpForZoom(object sender, MouseButtonEventArgs e)
    {
        this.mapView.MouseUp -= mapView_MouseUpForZoom;
        this.mapView.MouseMove -= mapView_MouseMoveForZoom;

        this.mapView.Children.Remove(zoomRectangle);

        Point currMouseLocation = e.GetPosition(this.mapView);

        Rect rect = new Rect(ScreenToMap(firstZoomBound), ScreenToMap(currMouseLocation));

        var boundingBox = sb.BoundingBox.Create(ScreenToMap(firstZoomBound).AsPoint(), ScreenToMap(currMouseLocation).AsPoint());

        this.mapView.ReleaseMouseCapture();

        // in order to let the right click options on map work
        if (e.ChangedButton != MouseButton.Left)
            return;

        _ = ZoomToExtent(boundingBox, true);
    }

    private void mapView_MouseUpForZoomOut(object sender, MouseButtonEventArgs e)
    {
        Point canvasPosition = e.GetPosition(this.mapView);

        ZoomInPlaceAtWindowPoint(false, canvasPosition);
    }


    public void Zoom(double mapScale)
    {
        this.ZoomAndCenter(mapScale, CurrentExtent.Center);
    }

    public void ZoomAndCenterToGoogleZoomLevel(int googleZoomLevel, sb.Point mapCenter, Action callback, bool withAnimation = true)
    {
        //var wgs84Center = MapProjects.WebMercatorToGeodeticWgs84(mapCenter);

        var mapScale = WebMercatorUtility.GetGoogleMapScale(CheckGoogleZoomLevel(googleZoomLevel)/*, wgs84Center?.Y*/);

        ZoomAndCenter(mapScale, mapCenter, callback, withAnimation);
    }

    public void ZoomAndCenter(double mapScale, sb.Point mapCenter, Action? callback = null, bool withAnimation = true)
    {
        double scale = ToScreenScale(mapScale);

        double width = this.mapView.ActualWidth / scale;

        double height = this.mapView.ActualHeight / scale;

        sb.BoundingBox boundingBox =
            new sb.BoundingBox(mapCenter.X - width / 2.0, mapCenter.Y - height / 2.0, mapCenter.X + width / 2.0, mapCenter.Y + height / 2.0);

        _ = ZoomToExtent(boundingBox, false, true, true, callback, withAnimation);
    }

    private void ZoomToFeature(Geometry<sb.Point> geometry)
    {
        if (geometry.IsNullOrEmpty())
            return;

        if (geometry.Type == GeometryType.Point)
        {
            //98.01.18. consider using
            this.ZoomAndCenter(WebMercatorUtility.GetGoogleMapScale(13), geometry.AsPoint());
        }
        else
        {
            this.ZoomToExtent(geometry.GetBoundingBox());
        }
    }


    public void ZoomToExtent(sb.BoundingBox boundingBox)
    {
        _ = ZoomToExtent(boundingBox, false, true);
    }

    /// <summary>
    /// Wheel-style zoom step at a window (pixel) point — same behavior as mouse wheel.
    /// </summary>
    public void ZoomAtWindowPoint(bool zoomIn, Point windowPoint)
    {
        ZoomWheelAtWindowPoint(zoomIn, windowPoint);
    }

    /// <summary>
    /// Wheel-style zoom at the center of the map view.
    /// </summary>
    public void ZoomAtViewCenter(bool zoomIn)
    {
        if (this.mapView.ActualWidth <= 0 || this.mapView.ActualHeight <= 0)
            return;

        ZoomWheelAtWindowPoint(zoomIn, new Point(this.mapView.ActualWidth / 2.0, this.mapView.ActualHeight / 2.0));
    }

    private void ZoomWheelAtWindowPoint(bool zoomIn, Point windowPoint)
    {
        ZoomInPlaceAtWindowPoint(zoomIn, windowPoint);
    }

    /// <summary>
    /// Zooms in or out keeping <paramref name="windowPoint"/> fixed on screen.
    /// The map coordinate under the mouse stays at exactly the same pixel position after the zoom.
    /// Math: newPanX = (windowPoint.X - cx) / Sx_new + cx - mapUnderMouse.X
    /// </summary>
    private void ZoomInPlaceAtWindowPoint(bool zoomIn, Point windowPoint)
    {
        if (this.mapView.ActualWidth <= 0 || this.mapView.ActualHeight <= 0)
            return;

        double newScreenScale = GetSteppedScreenScale(zoomIn);

        // already sitting on the Min/Max zoom level bound; don't churn the transform or refresh tiles
        if (newScreenScale <= 0 || Math.Abs(newScreenScale / this.ScreenScale - 1.0) < 1e-9)
            return;

        double cx = this.mapView.ActualWidth / 2.0;
        double cy = this.mapView.ActualHeight / 2.0;
        double Sx = newScreenScale * baseScaleX;
        double Sy = newScreenScale * baseScaleY;

        // Capture the map coordinate under the cursor BEFORE changing any transform.
        Point mapUnderMouse = ScreenToMap(windowPoint);

        // Adjust pan so that mapUnderMouse ends up back at windowPoint after the scale change.
        this.panTransform.X = (windowPoint.X - cx) / Sx + cx - mapUnderMouse.X;
        this.panTransform.Y = (windowPoint.Y - cy) / Sy + cy - mapUnderMouse.Y;

        this.panTransformForPoints.X = 0;
        this.panTransformForPoints.Y = 0;

        this.zoomTransform.CenterX = cx;
        this.zoomTransform.CenterY = cy;
        this.zoomTransform.ScaleX = Sx;
        this.zoomTransform.ScaleY = Sy;
        this._theScreenScale = Sx;

        this.OnZoomChanged?.Invoke(null, ZoomEventArgs.EmptyArg);

        Refresh(isNewExtent: true);
    }

    //It has animation
    private async Task ZoomToExtent(sb.BoundingBox mapBoundingBox, bool canChangeToPointZoom, bool isExactExtent = true, bool isNewExtent = true, Action? callback = null, bool withAnimation = true)
    {
        if (mapBoundingBox.IsNaN()/* double.IsNaN(mapBoundingBox.Width + mapBoundingBox.Height)*/)
            return;

        var mapCenter = mapBoundingBox.Center;

        // the bounding box collapsed to a point, so treat it as a click: take a single zoom step
        if (mapBoundingBox.Width + mapBoundingBox.Height < minBoundingBoxSize)
        {
            this.ZoomAndCenter(ToMapScale(GetSteppedScreenScale(zoomIn: true)), mapCenter, callback);

            return;
        }

        ClearLayer(LayerType.AnimatingItem, false);

        ClearLayer(LayerType.Complex, false);

        ClearLayer(LayerType.EditableItem, false);

        // a drag rectangle this small is a click, so take a single zoom step at the clicked point
        if (mapBoundingBox.GetDiagonalLength() < 15 && canChangeToPointZoom)
        {
            ZoomInPlaceAtWindowPoint(true, MapToScreen(mapBoundingBox.TopLeft.AsWpfPoint()));

            return;
        }

        //Point intermediateExtentCenter = new Point((mapBoundingBox.Left + mapBoundingBox.Right) / 2.0,
        //                                            (mapBoundingBox.Top + mapBoundingBox.Bottom) / 2.0);
        var intermediateExtentCenter = mapCenter.AsWpfPoint();

        Point windowCenter = new Point(this.mapView.ActualWidth / 2.0, this.mapView.ActualHeight / 2.0);

        Point screenExtentCenter = MapToScreen(intermediateExtentCenter);

        double xScale = (isExactExtent ? this.mapView.ActualWidth : this.mapView.ActualWidth - 20) / mapBoundingBox.Width;

        double yScale = (isExactExtent ? this.mapView.ActualHeight : this.mapView.ActualHeight - 20) / mapBoundingBox.Height;

        // free scale: zooming to a region frames the box itself and is deliberately not snapped to
        // the zoom step grid. It is only bounded, so a tiny box cannot zoom past the levels that
        // have tiles.
        double scale = ClampScreenScale(xScale > yScale ? yScale : xScale);

        if (double.IsNaN(scale))
            return;

        double pointScale = ToMapScale(scale) / this.MapScale;

        if (withAnimation)
        {
            try
            {
                var duration = new Duration(TimeSpan.FromMilliseconds(100));

                var fillBehavior = FillBehavior.Stop;

                DoubleAnimation animationPanX = new DoubleAnimation(windowCenter.X - intermediateExtentCenter.X, duration, fillBehavior);
                var t1 = AnimateAsync(() => { this.panTransform.BeginAnimation(TranslateTransform.XProperty, animationPanX); }, animationPanX);

                DoubleAnimation animationPanY = new DoubleAnimation(windowCenter.Y - intermediateExtentCenter.Y, duration, fillBehavior);
                var t2 = AnimateAsync(() => { this.panTransform.BeginAnimation(TranslateTransform.YProperty, animationPanY); }, animationPanY);

                DoubleAnimation animationPanPX = new DoubleAnimation(windowCenter.X - screenExtentCenter.X, duration, fillBehavior);
                var t3 = AnimateAsync(() => { this.panTransformForPoints.BeginAnimation(TranslateTransform.XProperty, animationPanPX); }, animationPanPX);

                DoubleAnimation animationPanPY = new DoubleAnimation(windowCenter.Y - screenExtentCenter.Y, duration, fillBehavior);
                var t4 = AnimateAsync(() => { this.panTransformForPoints.BeginAnimation(TranslateTransform.YProperty, animationPanPY); }, animationPanPY);


                DoubleAnimation animationZoomX = new DoubleAnimation(this.mapView.ActualWidth / 2.0, duration, fillBehavior);
                var t5 = AnimateAsync(() => { this.zoomTransform.BeginAnimation(ScaleTransform.CenterXProperty, animationZoomX); }, animationZoomX);

                DoubleAnimation animationZoomY = new DoubleAnimation(this.mapView.ActualHeight / 2.0, duration, fillBehavior);
                var t6 = AnimateAsync(() => { this.zoomTransform.BeginAnimation(ScaleTransform.CenterYProperty, animationZoomY); }, animationZoomY);

                DoubleAnimation animationZoomSX = new DoubleAnimation(scale * baseScaleX, duration, fillBehavior);
                var t7 = AnimateAsync(() => { this.zoomTransform.BeginAnimation(ScaleTransform.ScaleXProperty, animationZoomSX); }, animationZoomSX);

                DoubleAnimation animationZoomSY = new DoubleAnimation(scale * baseScaleY, duration, fillBehavior);
                var t8 = AnimateAsync(() => { this.zoomTransform.BeginAnimation(ScaleTransform.ScaleYProperty, animationZoomSY); }, animationZoomSY);

                await Task.WhenAll(t1, t2, t3, t4, t5, t6, t7, t8);

            }
            catch (Exception ex)
            {
                // must not rethrow: this used to propagate out of an async void continuation on the
                // dispatcher, which is an uncatchable process kill. The transforms are hard-set
                // below regardless, so a failed animation degrades to an instant jump.
                Debug.Print($"MapViewer; {DateTime.Now.ToLongTimeString()}; ZoomToExtent animation failed: {ex}");
            }
        }

        this.panTransform.X = windowCenter.X - intermediateExtentCenter.X;
        this.panTransform.Y = windowCenter.Y - intermediateExtentCenter.Y;

        this.panTransformForPoints.X = 0;
        this.panTransformForPoints.Y = 0;

        this.zoomTransform.CenterX = this.mapView.ActualWidth / 2.0;

        this.zoomTransform.CenterY = this.mapView.ActualHeight / 2.0;

        this.zoomTransform.ScaleX = scale * baseScaleX;

        this.zoomTransform.ScaleY = scale * baseScaleY;

        this._theScreenScale = scale * baseScaleX;

        this.OnZoomChanged?.Invoke(null, ZoomEventArgs.EmptyArg);

        Refresh(isNewExtent);

        if (callback != null)
        {
            await Dispatcher.BeginInvoke(callback, DispatcherPriority.Background, null);
        }


    }

    private Task AnimateAsync(Action action, DoubleAnimation animation)
    {
        TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>();

        animation.Completed += (s, e) => { tcs.SetResult(true); };

        action();

        return tcs.Task;
    }

    /// <summary>
    /// Bounds a screen scale to Min/MaxGoogleZoomLevel *without* snapping it to the step grid.
    /// Zooming to a region keeps its free scale; it just cannot run past the levels the basemap
    /// has tiles for, where the pan/zoom transforms also start losing double precision.
    /// </summary>
    private double ClampScreenScale(double screenScale)
    {
        if (screenScale <= 0 || double.IsNaN(screenScale))
            return screenScale;

        var level = WebMercatorUtility.GetFractionalZoomLevel(ToMapScale(screenScale));

        var clampedLevel = Math.Clamp(level, _presenter.MapSettings.MinGoogleZoomLevel, _presenter.MapSettings.MaxGoogleZoomLevel);

        if (Math.Abs(clampedLevel - level) < 1e-9)
            return screenScale;

        return ToScreenScale(WebMercatorUtility.GetMapScaleAtFractionalLevel(clampedLevel));
    }

    /// <summary>
    /// The screen scale one configured zoom step away from the current one. The step grid subdivides
    /// each google zoom level into <see cref="IMapSettings.ZoomStepsPerGoogleLevel"/> equal steps, so
    /// 1 snaps every step to a google zoom level and higher values give a softer zoom. A scale that is
    /// off the grid (as a zoom to a region leaves behind) snaps onto the grid on the first step.
    /// The result is clamped to Min/MaxGoogleZoomLevel.
    /// </summary>
    private double GetSteppedScreenScale(bool zoomIn)
    {
        var currentLevel = WebMercatorUtility.GetFractionalZoomLevel(this.MapScale);

        var newLevel = WebMercatorUtility.GetSteppedZoomLevel(currentLevel, zoomIn, _presenter.MapSettings.ZoomStepsPerGoogleLevel);

        newLevel = Math.Clamp(newLevel, _presenter.MapSettings.MinGoogleZoomLevel, _presenter.MapSettings.MaxGoogleZoomLevel);

        return ToScreenScale(WebMercatorUtility.GetMapScaleAtFractionalLevel(newLevel));
    }

    private int CheckGoogleZoomLevel(int googleZoomLevel)
    {
        return Math.Clamp(googleZoomLevel, _presenter.MapSettings.MinGoogleZoomLevel, _presenter.MapSettings.MaxGoogleZoomLevel);

        //if (googleZoomLevel < _presenter.MapSettings.MinGoogleZoomLevel)
        //{
        //    return _presenter.MapSettings.MinGoogleZoomLevel;
        //}
        //else if (googleZoomLevel > _presenter.MapSettings.MaxGoogleZoomLevel)
        //{
        //    return _presenter.MapSettings.MaxGoogleZoomLevel;
        //}

        //return googleZoomLevel;
    }

    #endregion



    #region Feature Changes and Geometry Comparison

    private const string GeometryComparisonLayerName = "__FeatureChanges_GeometryComparison";

    private void ShowFeatureChangesDialog(IRI.Maptor.Core.Spatial.Primitives.Feature<sb.Point> feature, List<sb.Field>? fields)
    {
        var vm = new IRI.Maptor.Presentation.Wpf.ViewModels.Map.FeatureChangesViewModel(feature, fields);
        vm.RequestZoomToFeature = g => this.ZoomToFeature(g);
        vm.RequestShowGeometryComparison = (oldGeo, newGeo) => _presenter.RequestShowGeometryComparison?.Invoke(oldGeo, newGeo);
        vm.RequestZoomToExtent = (bbox, isExact, isNew, callback) => _ = this.ZoomToExtent(bbox, false, isExact, isNew, callback);

        var dialog = new FeatureChangesDialogView
        {
            Owner = Window.GetWindow(this),
            DataContext = vm
        };
        dialog.Closed += (s, e) => _presenter.RequestClearGeometryComparison?.Invoke();
        dialog.ShowDialog();
    }

    #region Identify results window

    private IdentifyResultsWindow? _identifyResultsWindow;

    // where the user left the window when they last closed it; null until then
    private Rect? _identifyResultsWindowBounds;

    /// <summary>
    /// Keeps one modeless results window per map. The view model is already refreshed when
    /// this is called, so an open window needs nothing; a closed one is (re)created. No
    /// Activate() on purpose: the user is clicking the map and focus should stay there.
    /// </summary>
    private void ShowIdentifyResults(IdentifyResultsViewModel viewModel)
    {
        if (_identifyResultsWindow is not null)
        {
            if (_identifyResultsWindow.WindowState == WindowState.Minimized)
                _identifyResultsWindow.WindowState = WindowState.Normal;

            return;
        }

        var window = new IdentifyResultsWindow
        {
            Owner = Window.GetWindow(this),
            DataContext = viewModel,
        };

        if (_identifyResultsWindowBounds is Rect bounds)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = bounds.Left;
            window.Top = bounds.Top;
            window.Width = bounds.Width;
            window.Height = bounds.Height;
        }

        window.Closed += (s, e) =>
        {
            _identifyResultsWindowBounds = window.WindowState == WindowState.Normal
                                                ? new Rect(window.Left, window.Top, window.Width, window.Height)
                                                : window.RestoreBounds;

            _identifyResultsWindow = null;

            // drops the results and, through the view model's delegate, the map highlight
            viewModel.Clear();
        };

        _identifyResultsWindow = window;

        window.Show();
    }

    #endregion

    private async Task ShowGeometryComparison(Geometry<sb.Point>? oldGeometry, Geometry<sb.Point>? newGeometry)
    {
        ClearGeometryComparison();

        var boxes = new List<sb.BoundingBox>();
        if (oldGeometry != null && !oldGeometry.IsNullOrEmpty())
        {
            var oldGeo = oldGeometry.Srid != SridHelper.WebMercator
                ? oldGeometry.Project(SrsBases.WebMercator)
                : oldGeometry;
            var oldParams = new VisualParameters(null, new SolidColorBrush(Colors.Gray), 3, 0.8)
            { DashStyle = new System.Windows.Media.DashStyle([4, 4], 0) };
            await DrawGeometriesAsync(GeometryComparisonLayerName + "_Old", [oldGeo], oldParams);
            boxes.Add(oldGeo.GetBoundingBox());
        }
        if (newGeometry != null && !newGeometry.IsNullOrEmpty())
        {
            var newGeo = newGeometry.Srid != SridHelper.WebMercator
                ? newGeometry.Project(SrsBases.WebMercator)
                : newGeometry;
            var newParams = VisualParameters.GetDefaultForHighlight(3);
            await DrawGeometriesAsync(GeometryComparisonLayerName + "_New", [newGeo], newParams);
            boxes.Add(newGeo.GetBoundingBox());
        }
        if (boxes.Count > 0)
        {
            var merged = sb.BoundingBox.GetMergedBoundingBox(boxes);
            this.ZoomToExtent(merged);
        }
    }

    private void ClearGeometryComparison()
    {
        ClearLayer(GeometryComparisonLayerName + "_Old", true);
        ClearLayer(GeometryComparisonLayerName + "_New", true);
    }

    #endregion


    #region Draw Shapes

    DrawingLayer? drawingLayer;

    DrawMode drawMode;

    bool _continuousDrawing = false;

    Action<Point>? onMoveForDrawAction = null;

    // Draw-phase input is managed by the shared ClickOrPanGesture (_drawPhaseGesture)
    // declared in #region Interaction Sessions.

    CancellationTokenSource? _drawingCancellationToken;

    TaskCompletionSource<Response<Geometry<sb.Point>>>? drawingTcs;


    // Rectangle used for drag-based rectangle drawing (DrawMode.Rectangle)
    Rectangle drawingRectangle;

    Point rectangleFirstScreenPoint;

    sb.Point rectangleFirstMapPoint;

    bool _inMiddleOfDrawingRectangle = false;

    private CancellationTokenSource GetNewDrawingToken()
    {
        var old = Interlocked.Exchange(ref _drawingCancellationToken, null);

        old?.Cancel();

        old?.Dispose();

        var newToken = new CancellationTokenSource();

        _drawingCancellationToken = newToken;

        return newToken;
    }

    public Task<Response<Geometry<sb.Point>>> GetDrawingAsync(DrawMode mode, bool continuousDrawing = false)
        => GetDrawingAsync(mode, continuousDrawing, cursor: null);

    // cursor: null = the draw tool's cursor for the mode; Measure passes its own
    private async Task<Response<Geometry<sb.Point>>> GetDrawingAsync(DrawMode mode, bool continuousDrawing, Cursor? cursor)
    {
        this._continuousDrawing = continuousDrawing;

        // This call's session identity. A newer GetDrawing installs a different token
        // (via GetNewDrawingToken), so a superseded call can detect it is no longer current
        // and must not clobber shared state (Status / drawingLayer) in its finally.
        CancellationTokenSource? myToken = null;

        try
        {
            if (continuousDrawing)
            {
                CancelEditGeometry();
                CancelGetBezier();
            }
            else
                CancelAsyncMapInteractions();

            this.Status = MapStatus.Drawing;

            // The draw session owns its panel visibility: shown for vertex-based draw/measure, hidden
            // for the drag-based Rectangle. Set here (after Status, as the new session's final setup) so
            // it wins over a superseded interaction's transient Idle -> ShowMapInfoPanel=false during a
            // tool switch (e.g. Measure Length -> Measure Area).
            this._presenter.ShowMapInfoPanel = mode != DrawMode.Rectangle;

            var task = GetDrawing(mode, cursor);     // synchronously assigns _drawingCancellationToken

            myToken = _drawingCancellationToken;   // capture this session's token (reference only)

            var result = await task;

            //this.Status = MapStatus.Idle;

            if (result.HasNotNullResult())
            {
                return ResponseFactory.Create(result.Result);
            }
            else
            {
                return Response<Geometry<sb.Point>>.Empty;
            }
        }
        catch (TaskCanceledException)
        {
            if (_drawingCancellationToken == null)
            {
                //this.Status = MapStatus.Idle;

                RestoreNavigationAfterDrawing();
            }

            return Response<Geometry<sb.Point>>.CreateCanceled();//new Response<Geometry<sb.Point>>() { IsCanceled = true };
        }
        catch (Exception ex)
        {
            //this.Status = MapStatus.Idle;

            drawingTcs = null;

            //_drawingCancellationToken = null;
            var token = Interlocked.Exchange(ref _drawingCancellationToken, null);

            token?.Dispose();

            RestoreNavigationAfterDrawing();

            throw;
        }
        finally
        {
            // Only tear down if this call is still the current session (its token is still
            // installed) or no session is current (ended normally / by user-cancel → null).
            // A superseded call (a newer draw installed a different token) must not run, or it
            // would reset Status to Idle / dispose the new session's layer.
            if (_drawingCancellationToken == null || ReferenceEquals(_drawingCancellationToken, myToken))
            {
                if (drawingLayer != null)
                {
                    drawingLayer.Dispose();
                    drawingLayer = null;
                }

                // Only return to Idle if this draw is still the active interaction. A newer Edit
                // (e.g. editing a feature while the continuous draw loop is running) uses a different
                // token field and already moved Status to Editing; resetting to Idle here would clobber
                // it -> ShowMapInfoPanel=false. Mirrors EditGeometryAsync's `Status == Editing` guard.
                if (this.Status == MapStatus.Drawing)
                    this.Status = MapStatus.Idle;
            }
        }
    }

    private void RestoreNavigationAfterDrawing()
    {
        if (_continuousDrawing)
        {
            // In continuous mode the loop's finally block handles the MapAction transition.
            return;
        }

        // A modal draw session tore down the active interaction. If MapAction is
        // already Pan, the VM setter is idempotent and would NOT re-run SwitchToMode,
        // leaving no active pan handler — so re-attach pan directly in that case.
        if (this._presenter.MapAction == MapAction.Pan)
        {
            ActivatePanMode();
            UpdateMapCursor();
        }
        else
            this._presenter.MapAction = MapAction.Pan;
    }

    public void CancelDrawing()
    {
        bool hadStarted = drawingLayer != null;

        //_drawingCancellationToken?.Cancel();
        var token = Interlocked.Exchange(ref _drawingCancellationToken, null);

        token?.Cancel();

        token?.Dispose();

        if (!hadStarted)
        {
            _presenter.ExitDrawMode();
        }
    }


    private Task<Response<Geometry<sb.Point>>> GetDrawing(DrawMode mode, Cursor? cursor)
    {
        drawingTcs = new TaskCompletionSource<Response<Geometry<sb.Point>>>();

        // New session: nothing drawn yet -> Finish / Finish-part start disabled.
        UpdateFinishDrawingCommandStates();

        //_drawingCancellationToken = new CancellationTokenSource();
        var cts = GetNewDrawingToken(); // atomically replaces and returns new token

        this.CurrentEditingLayer = null;

        var currentExtextCenterInWebMercator = this.CurrentExtent.Center;

        this.CurrentEditingPoint = new Point(currentExtextCenterInWebMercator.X, currentExtextCenterInWebMercator.Y);

        this.drawMode = mode;

        if (this.viewTransform == null || drawMode == DrawMode.Freehand)
        {
            drawingTcs.TrySetCanceled();

            return drawingTcs.Task;
        }

        ResetMapViewEvents();

        //this.SetCursor(this.CursorSettings[this.MapAction]);

        MapAction mapAction = mode switch
        {
            DrawMode.Point => MapAction.DrawPoint,
            DrawMode.Polyline => MapAction.DrawPolyline,
            DrawMode.Polygon => MapAction.DrawPolygon,
            DrawMode.Rectangle => MapAction.DrawRectangle,
            _ => MapAction.DrawPolygon
        };

        this.SetCursor(cursor ?? this.CursorSettings[mapAction]);

        cts.Token.Register(() =>
        {
            drawingTcs.TrySetCanceled();

            EndDrawPhase();

            Unsubscribe_DrawingEvents_StartRectangleDrawing();

            if (drawingRectangle != null)
                this.mapView.Children.Remove(drawingRectangle);

            if (drawingLayer != null)
            {
                this.ClearLayer(drawingLayer, remove: true, forceRemove: true);

                RemoveEditableFeatureLayer(drawingLayer.GetLayer());

                drawingLayer.Dispose();   // dispose here since the (now session-guarded) finally may skip it
                drawingLayer = null;
            }

            // Drawing torn down -> disable Finish / Finish-part.
            UpdateFinishDrawingCommandStates();

            // Atomically nullify field only if it still points to this token
            Interlocked.CompareExchange(ref _drawingCancellationToken, null, cts);

            drawingTcs = null;

            cts.Dispose(); // dispose after cancellation
            //_drawingCancellationToken = null;

            // removes from mapView.Children and clears layers, so it must run on the ui thread
            // however the cancel was raised (same reason as the Measure token below)
        }, useSynchronizationContext: true);

        if (this.drawMode == DrawMode.Rectangle)
        {
            // Drag-based axis-aligned rectangle drawing (not snapped)
            Subscribe_DrawingEvents_StartRectangleDrawing();
        }
        else
        {
            // a new session reads the layers again, so features saved since the last drawing can be snapped to
            _snapper?.BeginSession();

            // a reference edge is for one drawing
            _referenceEdge.Clear();

            // Waiting for user's first click
            BeginDrawPhase(onConfirmedClick: AddFirstPointForNewDrawing);
        }

        return drawingTcs.Task;
    }

    // *********************** Unified Draw-Phase Event Handlers ***********************
    // All drawing phases (waiting for first click, placing vertices, waiting for a
    // new-part click) share the same click-or-pan logic via ClickOrPanGesture.
    // BeginDrawPhase creates and starts a gesture with phase-specific callbacks;
    // EndDrawPhase ends and clears it. On pan the gesture refreshes and stays
    // subscribed — no remove-and-re-arm cycle is needed.

    private void BeginDrawPhase(
        Action<sb.Point> onConfirmedClick,
        Action<sb.Point>? onMove = null,
        Action<sb.Point>? onAfterPan = null,
        Action? onDoubleClick = null)
    {
        // a double click while the points of a sketch are placed finishes it (D3, 2026-11-28): its first click has
        // placed a point, its second one places none. Mostly the second click lands on that point and finishes
        // through it; this is for when snapping put the point away from the pointer.
        EndDrawPhase();

        // a phase that places a vertex has a move callback (the rubber band); only there do guides apply: while
        // waiting for the first point of a drawing or of a new part there is no segment to guide
        var withGuides = onMove is not null;

        _isPlacingVertex = withGuides;

        // One mouse move reaches the gesture's two move callbacks, one after the other, with the same point. The
        // point is resolved (snap query, guides, overlay) in the first and handed to the second; it is good for
        // that one hand-over only, so anything later (a click, a key) resolves again.
        sb.Point? resolvedFrom = null;
        sb.Point? resolved = null;

        // every point of a draw phase goes through snapping; panning (left button down) never snaps
        var gesture = new ClickOrPanGesture(
            this,
            onClick: pt =>
            {
                var point = SnapForDrawing(pt, withGuides);

                // with Trace on, a click on an edge places the points along the edges from the last one
                // (MapViewer.Trace.cs); otherwise the one point
                if (!withGuides || !TryPlaceTrace(pt, onConfirmedClick))
                    onConfirmedClick(point);

                // typed values are for one segment
                _segmentInput.Clear();
            },
            onHover: onMove is null ? null : pt =>
            {
                var point = resolved is not null && ReferenceEquals(resolvedFrom, pt) ? resolved : SnapForDrawing(pt, withGuides);

                resolvedFrom = null;
                resolved = null;

                onMove(ShowTrace(pt, point));
            },
            onAfterPan: onAfterPan is null ? null : pt => onAfterPan(SnapForDrawing(pt, withGuides)),
            onDoubleClick: onDoubleClick is not null ? _ => onDoubleClick() : withGuides ? _ => TryFinishDrawingFromUser() : null,
            onAnyMove: mapPt =>
            {
                // the wheel held down pans too
                var panning = Mouse.LeftButton == MouseButtonState.Pressed || Mouse.MiddleButton == MouseButtonState.Pressed;

                // the band of a line being continued is on the overlay, which a pan does not move
                if (panning)
                {
                    _continueLineBand?.Hide();
                    _editSketchMarks?.Hide();
                    _changeMarks?.Hide();
                    HideTrace();
                }

                var point = panning ? HideSnapMarker(mapPt) : SnapForDrawing(mapPt, withGuides);

                resolvedFrom = panning ? null : mapPt;
                resolved = panning ? null : point;

                if (_presenter.SketchBar.Options.IsLinkedToMouseMove)
                    CurrentEditingPoint = point.AsWpfPoint();
            });
        // Only act while this exact gesture is still the installed draw-phase gesture.
        gesture.IsActive = () => ReferenceEquals(_drawPhaseGesture, gesture);
        _drawPhaseGesture = gesture;
        _drawPhaseGesture.Begin();
    }

    private void EndDrawPhase()
    {
        _drawPhaseGesture?.End();
        _drawPhaseGesture = null;

        _isPlacingVertex = false;
        _segmentInput.Clear();

        HideDrawingAids();

        // the traced stretches belong to the points of this phase
        HideTrace();
        _tracedStretches.Clear();
        _tracer.OtherWay = false;

        // a line being continued is a draw phase: over with it
        _continuedLineEnd = null;
        _continuedPointCount = 0;
        _continueLineBand?.Hide();

        // so is a line drawn in an edit
        if (_editSketchKind is not null && CurrentEditingLayer is { } sketched)
            sketched.HandlesIgnoreClicks = false;

        _editSketchKind = null;
        _editSketchPoints.Clear();
        ForgetOffset();
        ForgetTransform();
        _editSketchMarks?.Hide();
        _editSketchNote?.Hide();
    }

    // true while the draw phase places a vertex of the sketch (not while it waits for the first point of a drawing
    // or of a new part): guides, the cursor box and typed values apply
    private bool _isPlacingVertex;

    /// <summary>
    /// The point to use for <paramref name="mapPoint"/> while drawing or dragging a vertex: snapped, or on a guide,
    /// when it can be, with the marker, the guide and the label shown or hidden to match.
    /// </summary>
    /// <param name="mapPoint">The map point under the pointer.</param>
    /// <param name="withGuides">True while a vertex of the sketch is being placed: guides from the segment just drawn apply.</param>
    private sb.Point SnapForDrawing(sb.Point mapPoint, bool withGuides = false)
    {
        if (mapPoint.IsNaN() || _aids is null)
            return HideSnapMarker(mapPoint);

        // the segment the aids work on: while a vertex of an edited geometry is dragged, the one from its
        // neighbour; while a vertex of a sketch is placed, the one from the last placed vertex
        sb.Point? previous = null, last = null, next = null, afterNext = null;

        if (_vertexDragSegment is { } dragged)
            (previous, last, next, afterNext) = dragged;
        else if (withGuides)
            (previous, last) = SketchEnds();

        // a reference edge belongs to a draw phase or to the drag of a vertex
        var isDrawPhase = _drawPhaseGesture is not null || _vertexDragSegment is not null;

        // with guides switched off an edge picked earlier is dropped, not kept for when they come back
        if (!AreGuidesOn)
            _referenceEdge.Clear();

        var reference = isDrawPhase ? _referenceEdge.Reference : null;

        // typed values belong to the cursor box: with the box switched off there are none
        if (!IsCursorBoxOn)
            _segmentInput.Clear();

        // the perpendicular snap is for a new point (a sketch, a line being continued), measured from the point its
        // segment starts at; not for an existing vertex being moved
        sb.Point? perpendicularFrom = null;

        if (_vertexDragSegment is null && withGuides)
            perpendicularFrom = last ?? (ContinuedLineEnd is { } continued ? new sb.Point(continued.X, continued.Y) : null);

        var result = _aids.Resolve(mapPoint, previous, last, lockToSteps: (Keyboard.Modifiers & ModifierKeys.Shift) != 0,
                                   typed: last is null ? null : _segmentInput.Constraint,
                                   reference: reference,
                                   next: next, afterNext: afterNext,
                                   perpendicularFrom: perpendicularFrom);

        if (reference is not null)
            _guideOverlay?.ShowReference(MapToScreen(reference.Start.AsWpfPoint()), MapToScreen(reference.End.AsWpfPoint()));
        else
            _guideOverlay?.HideReference();

        var localization = IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance;
        var direction = localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        var screen = MapToScreen(result.Point.AsWpfPoint());

        // with a segment being drawn the cursor box is at the point: what the point is on goes into its heading,
        // not beside the marker
        var hasBox = last is not null && _cursorBox is not null && IsCursorBoxOn;

        string? label = null;

        if (result.IsTyped)
        {
            _snapMarker?.Hide();

            if (result.IsDirectionFixed && last is not null)
                ShowDirection(last, result.Point);
            else
                _guideOverlay?.Hide();
        }
        else if (result.Guide is { } guide)
        {
            // a crossing with an edge is shown with the intersection marker; a plain point on the guide with the
            // guide's own diamond and the label alone
            var isCrossing = guide.Hit == GuideHit.Crossing;

            // an angle step's label is its angle, which the cursor box shows anyway
            label = hasBox && guide.Guide.Kind == GuideKind.AngleStep && !isCrossing ? null : GuideLabel(guide, previous, last);

            ShowGuide(guide.Guide, result.Point, showMark: !isCrossing);

            _snapMarker?.Show(screen, isCrossing ? SnapKind.Intersection : null, hasBox ? null : label, direction);
        }
        else if (result.Snap is { } snap)
        {
            label = SnapLabel(snap);

            _guideOverlay?.Hide();

            _snapMarker?.Show(screen, snap.Kind, hasBox ? null : label, direction);
        }
        else
        {
            _snapMarker?.Hide();
            _guideOverlay?.Hide();
        }

        if (hasBox)
            ShowCursorBox(screen, label, direction, previous, last!, result.Point);
        else
            _cursorBox?.Hide();

        return result.Point;
    }

    /// <summary>
    /// The cursor box for the segment <paramref name="last"/>→<paramref name="point"/>: its ground length, its turn
    /// from the previous segment (none for the first segment of a part) and its bearing; a value being typed, or
    /// typed and in force, shows as typed.
    /// </summary>
    private void ShowCursorBox(Point screen, string? header, FlowDirection headerDirection, sb.Point? previous, sb.Point last, sb.Point point)
    {
        var hasLength = point.X != last.X || point.Y != last.Y;

        var turnAvailable = previous is not null && (previous.X != last.X || previous.Y != last.Y);

        CursorBoxValue? Value(SegmentField field, string unit, Func<string> live, bool isAvailable)
        {
            var text = _segmentInput.TextOf(field);

            if (_segmentInput.Editing == field)
                return new CursorBoxValue(text, CursorBoxState.Editing);

            if (text.Length > 0)
                return new CursorBoxValue(text + unit, CursorBoxState.Fixed);

            return isAvailable ? new CursorBoxValue(live()) : null;
        }

        // rounded first, and a zero without its sign: a tiny negative turn would read "-0.0"
        static string Degrees(double value)
        {
            var rounded = Math.Round(value, 1, MidpointRounding.AwayFromZero);

            if (rounded == 0)
                rounded = 0;

            return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0}°", rounded);
        }

        var length = Value(SegmentField.Length, " m", () => IRI.Maptor.Core.Common.Helpers.UnitHelper.GetLengthLabel(WebMercatorGround.Length(last, point)), isAvailable: true)!.Value;

        var angle = Value(SegmentField.Angle, "°", () => Degrees(WebMercatorGround.TurnAngle(previous!, last, point)), turnAvailable && hasLength);

        var bearing = Value(SegmentField.Bearing, "°", () => Degrees(WebMercatorGround.Bearing(last, point)), hasLength);

        _cursorBox?.Show(screen, header, length, angle, bearing, headerDirection);
    }

    /// <summary>Draws the direction a typed value holds: a dashed ray from <paramref name="last"/> through <paramref name="point"/>.</summary>
    private void ShowDirection(sb.Point last, sb.Point point)
    {
        var dx = point.X - last.X;
        var dy = point.Y - last.Y;

        var norm = Math.Sqrt(dx * dx + dy * dy);

        if (norm <= 0)
        {
            _guideOverlay?.Hide();
            return;
        }

        var reach = 3 * Math.Max(CurrentExtent.Width, CurrentExtent.Height);

        var far = new Point(last.X + reach * dx / norm, last.Y + reach * dy / norm);

        _guideOverlay?.Show(MapToScreen(last.AsWpfPoint()), MapToScreen(far), MapToScreen(point.AsWpfPoint()), showMark: true);
    }

    // Typing a length or an angle for the segment being drawn (while a vertex is being placed):
    //  - L starts the length (ground metres), A the turn from the previous segment (degrees, right is positive),
    //    B the bearing from north; then digits, a decimal point, a leading minus for A, Backspace.
    //  - Tab moves between the length and the direction, keeping both.
    //  - Enter places the point; a click does too. Either way the typed values end with that segment.
    //  - Esc drops what is typed (the next Esc is the usual Cancel).
    // Keys are read by position (Key), so the digits and letters work whatever the keyboard language is.
    // Not while typing in a text box, and not with Ctrl or Alt (shortcuts stay shortcuts).
    private void HostWindow_PreviewKeyDownForSegmentInput(object sender, KeyEventArgs e)
    {
        // while a vertex of an edited geometry is dragged the same keys type the length and direction of the
        // segment from its neighbour; releasing the mouse places it (Enter does nothing there)
        var isDragging = _vertexDragSegment is not null;

        if (e.Handled || (_drawPhaseGesture is null && CurrentEditingLayer is null) || _presenter is null ||
            Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase || MapKeyScope.IsFocusInOwnScope ||
            (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0)
            return;

        // Esc, in order: the ring menu, what is typed, then the reference edge, then the usual Cancel
        if (e.Key == Key.Escape && EscapeRingMenu())
        {
            e.Handled = true;

            return;
        }

        if (e.Key == Key.Escape && !_segmentInput.IsActive && _referenceEdge.Clear())
        {
            e.Handled = true;

            return;
        }

        if ((!_isPlacingVertex && !isDragging) || !IsCursorBoxOn)
            return;

        var (previous, last) = _vertexDragSegment is { } dragged ? (dragged.Previous, dragged.Last) : SketchEnds();

        if (last is null)
            return;

        var turnAvailable = previous is not null && (previous.X != last.X || previous.Y != last.Y);

        var isEditing = _segmentInput.Editing is not null;

        switch (e.Key)
        {
            case Key.L:
                _segmentInput.Begin(SegmentField.Length);
                break;

            case Key.A:
                _segmentInput.Begin(turnAvailable ? SegmentField.Angle : SegmentField.Bearing);
                break;

            case Key.B:
                _segmentInput.Begin(SegmentField.Bearing);
                break;

            case Key.Escape when _segmentInput.IsActive:
                _segmentInput.Clear();
                break;

            case Key.Tab when isEditing:
                _segmentInput.Next(turnAvailable);
                break;

            case Key.Back when isEditing:
                _segmentInput.Backspace();
                break;

            case Key.Enter when isDragging && _segmentInput.IsActive:
                break;

            case Key.Enter when _segmentInput.Constraint.IsActive:
                e.Handled = true;

                // the click callback places the point the typed values give and drops them
                if (_drawPhaseGesture?.RaiseClick() == true)
                    _drawPhaseGesture?.RaiseHover();

                return;

            case Key.Enter when isEditing:
                // nothing valid typed yet: Enter has nothing to place, and must not reach a focused button
                break;

            default:
                if (!isEditing || SegmentInputCharacter(e.Key) is not { } character)
                    return;

                _segmentInput.Type(character);
                break;
        }

        e.Handled = true;

        RefreshDrawingAids();
    }

    /// <summary>Works the point out again where the pointer is, without a mouse move: a key or the reference edge changed it.</summary>
    private void RefreshDrawingAids()
    {
        if (_vertexDragSegment is not null)
            RefreshVertexDrag();
        else
            _drawPhaseGesture?.RaiseHover();
    }

    // Step 7 of the drawing and editing plan (decided 2026-11-28):
    //  - drawing: Backspace removes the last placed point (the last one left cancels the sketch), Enter finishes a
    //    valid sketch or says why it cannot be finished yet;
    //  - editing (not a measurement): Enter finishes the edit, Delete removes the selected vertex.
    // Not while typing in a text box, not with Ctrl or Alt, not during a vertex drag; typed lengths and angles take
    // Backspace and Enter first (HostWindow_PreviewKeyDownForSegmentInput).
    private void HostWindow_PreviewKeyDownForSketchKeys(object sender, KeyEventArgs e)
    {
        // Ctrl+Z undoes, Ctrl+Y and Ctrl+Shift+Z redo, in the sketch being drawn or the geometry being edited
        // (step 8). Not in a text box, which has its own undo, and not in the middle of a drag.
        if (!e.Handled && _presenter is not null && !itemIsMoving &&
            Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase && !MapKeyScope.IsFocusInOwnScope &&
            (Keyboard.Modifiers & ModifierKeys.Control) != 0 && (Keyboard.Modifiers & ModifierKeys.Alt) == 0 &&
            (e.Key == Key.Z || e.Key == Key.Y))
        {
            var target = this.Status == MapStatus.Drawing ? drawingLayer?.GetLayer() : CurrentEditingLayer;

            if (target is null)
                return;

            // a line drawn in the edit: Ctrl+Z takes its last point away; the edit is not changed yet
            if (IsEditSketching)
            {
                e.Handled = true;

                if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                    TakeBackEditSketchPoint();

                return;
            }

            var redo = e.Key == Key.Y || (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

            e.Handled = true;

            if (redo ? target.TryRedo() : target.TryUndo())
            {
                HideEdgeHandle();

                // a traced stretch undone whole: Backspace must not take back a run that is gone
                if (this.Status == MapStatus.Drawing && drawingLayer is not null)
                    _tracedStretches.Forget(drawingLayer.GetLayer().GetCurrentPartPoints().Count);

                // of a line being continued: one point fewer, or one more, for Backspace to take away
                if (IsContinuingLine)
                    _continuedPointCount = Math.Max(0, _continuedPointCount + (redo ? 1 : -1));

                // the dashed segment and the aids follow the restored sketch
                _drawPhaseGesture?.RaiseHover();
            }

            return;
        }

        if (e.Handled || _presenter is null || itemIsMoving ||
            Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase || MapKeyScope.IsFocusInOwnScope ||
            (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0)
            return;

        // T: Trace on or off; Tab: the other way round (MapViewer.Trace.cs)
        if (HandleTraceKey(e.Key))
        {
            e.Handled = true;

            return;
        }

        if (this.Status == MapStatus.Drawing && drawingLayer is not null && _drawPhaseGesture is not null)
        {
            switch (e.Key)
            {
                case Key.Back:
                    e.Handled = true;

                    // a traced stretch goes whole
                    if (TryTakeBackTracedDrawing() || drawingLayer.GetLayer().TryRemoveLastPlacedVertex())
                        _drawPhaseGesture?.RaiseHover();
                    else if (drawingLayer.GetLayer().GetVertices().Items.Count == 1)
                        CancelDrawing();

                    return;

                case Key.Enter:
                    e.Handled = true;

                    TryFinishDrawingFromUser();

                    return;
            }

            return;
        }

        // an offset or a turn being set: digits type its distance or its angle in its box
        if (HandleOffsetKey(e.Key) || HandleTransformKey(e.Key))
        {
            e.Handled = true;

            return;
        }

        // a line being continued: Enter goes back to the plain edit, Backspace takes the last added point away
        if (IsContinuingLine && e.Key is Key.Enter or Key.Back)
        {
            e.Handled = true;

            if (e.Key == Key.Enter)
            {
                EndContinueLine();
            }
            else if (_continuedPointCount > 0 && CurrentEditingLayer?.TryUndo() == true)
            {
                _continuedPointCount--;

                _drawPhaseGesture?.RaiseHover();
            }

            return;
        }

        // a line drawn in the edit: Enter hands it over, Backspace takes the last point away
        if (IsEditSketching && e.Key is Key.Enter or Key.Back)
        {
            e.Handled = true;

            if (e.Key == Key.Enter)
                FinishEditSketch();
            else
                TakeBackEditSketchPoint();

            return;
        }

        // a digit while the position box is open and the focus is still on the map: typing starts in the box
        if (PositionBoxOnMap is { } positionBox && SegmentInputCharacter(e.Key) is { } digit && digit != '-')
        {
            e.Handled = true;

            positionBox.Refresh();

            positionBox.BeginTyping(digit);

            return;
        }

        if (this.Status != MapStatus.Drawing && CurrentEditingLayer is { } editing && drawingLayer is null)
        {
            switch (e.Key)
            {
                case Key.Enter when !editing.Options.IsMeasureMode:
                    e.Handled = true;

                    editing.FinishEditing();

                    return;

                case Key.Delete:
                    e.Handled = true;

                    // the vertices selected together, when there are any; else the current one
                    if (editing.SelectedVertexCount > 0)
                        editing.DeleteSelectedVertices();
                    else
                        editing.TryDeleteCurrentPoint();

                    return;
            }
        }
    }

    /// <summary>
    /// Finishes the sketch when it is valid; else says beside the pointer how many points it needs. For what the
    /// user does to finish (Enter, a double click, a click on a placed point), not for the Finish button, which is
    /// disabled while the sketch is not valid.
    /// </summary>
    private void TryFinishDrawingFromUser()
    {
        if (drawingLayer is null)
            return;

        if (drawingLayer.GetLastGeometry()?.IsValid() == true)
        {
            FinishDrawing();
            return;
        }

        var geometry = drawingLayer.GetLastGeometry();

        var needed = geometry?.IsRingBase() == true ? 3 : 2;

        var localization = IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance;

        var text = string.Format(localization["map_draw_notEnoughPoints"], IRI.Maptor.Presentation.Core.Localization.LocalizationManager.GetLocalizedNumberString(needed));

        _pointerHint?.Show(Mouse.GetPosition(this.mapOverlay), text, localization.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);
    }

    private static char? SegmentInputCharacter(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => (char)('0' + (key - Key.D0)),
        >= Key.NumPad0 and <= Key.NumPad9 => (char)('0' + (key - Key.NumPad0)),
        Key.OemPeriod or Key.Decimal => '.',
        Key.OemMinus or Key.Subtract => '-',
        _ => null,
    };

    /// <summary>What the pointer snapped to, for the label beside the marker: the kind and the layer, e.g. "Vertex — Towers".</summary>
    private string SnapLabel(SnapResult<sb.Point> snap)
    {
        var localization = IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance;

        var kind = localization[snap.Kind switch
        {
            SnapKind.End => "sketchBar_snapping_kind_end",
            SnapKind.Vertex => "sketchBar_snapping_kind_vertex",
            SnapKind.Intersection => "sketchBar_snapping_kind_intersection",
            SnapKind.Midpoint => "sketchBar_snapping_kind_midpoint",
            SnapKind.Perpendicular => "sketchBar_snapping_kind_perpendicular",
            _ => "sketchBar_snapping_kind_edge",
        }];

        var source = _snapper?.SourceOf(snap) switch
        {
            DrawingItemLayer => localization["common_header_drawingLegend"],
            { } layer => layer.LayerName,
            null => null,
        };

        return string.IsNullOrEmpty(source) ? kind : $"{kind} — {source}";
    }

    private sb.Point HideSnapMarker(sb.Point mapPoint)
    {
        HideDrawingAids();

        return mapPoint;
    }

    private void HideDrawingAids()
    {
        _snapMarker?.Hide();
        _guideOverlay?.Hide();
        _guideOverlay?.HideReference();
        _cursorBox?.Hide();
        _changePreview?.Hide();
        _measuredPiece?.Hide();
    }

    /// <summary>
    /// What the geometry being drawn, or the line being continued, offers to the snapping of its own next point
    /// (<see cref="OwnSnapTargets"/>); null when no new point is being placed. Not while a vertex is moved.
    /// </summary>
    private IReadOnlyList<Geometry<sb.Point>>? OwnSnapGeometries()
    {
        if (_vertexDragSegment is not null)
            return null;

        if (_continuedLineEnd is { } end && CurrentEditingLayer is { } edited)
            return OwnSnapTargets.Of(edited.GetPartsPoints(), end.Part, end.IsFirst);

        // a line drawn in the edit snaps to the edited shape, rings all round, and to its own points
        if (IsEditSketching && !IsOffsetting && CurrentEditingLayer is { } shaped)
        {
            var outlines = shaped.GetPartsPoints()
                .Select(part => (IReadOnlyList<sb.Point>)(shaped.HasArea && part.Count >= 3 ? part.Concat(new[] { part[0] }).ToList() : part.ToList()))
                .ToList();

            if (_editSketchPoints.Count >= 2)
                outlines.Add(_editSketchPoints.Take(_editSketchPoints.Count - 1).ToList());

            return OwnSnapTargets.Of(outlines, -1, growsAtStart: false);
        }

        if (this.Status == MapStatus.Drawing && drawingLayer?.GetLayer() is { } sketch)
        {
            var parts = sketch.GetPartsPoints();

            // while the first point of a new part is waited for, every part is whole
            return OwnSnapTargets.Of(parts, _isPlacingVertex ? parts.Count - 1 : -1, growsAtStart: false);
        }

        return null;
    }

    /// <summary>The placed vertex the segment being drawn starts from, and the one before it (null when there is none).</summary>
    private (sb.Point? Previous, sb.Point? Last) SketchEnds()
    {
        // a line drawn in an edit: its own last points
        if (IsEditSketching)
        {
            var count = _editSketchPoints.Count;

            return count == 0 ? (null, null) : (count > 1 ? _editSketchPoints[count - 2] : null, _editSketchPoints[count - 1]);
        }

        var points = drawingLayer?.GetLayer().GetCurrentPartPoints();

        if (points is null || points.Count == 0)
            return (null, null);

        return (points.Count > 1 ? points[points.Count - 2] : null, points[points.Count - 1]);
    }

    /// <summary>Draws the guide the point is on, across the map, with the diamond where the point sits unless a snap marker shows it.</summary>
    private void ShowGuide(GuideLine<sb.Point> guide, sb.Point point, bool showMark)
    {
        // far beyond the view in both directions; the overlay clips it
        var reach = 3 * Math.Max(CurrentExtent.Width, CurrentExtent.Height);

        var from = guide.IsRay ? guide.Origin : guide.At(-reach);

        _guideOverlay?.Show(MapToScreen(from.AsWpfPoint()), MapToScreen(guide.At(reach).AsWpfPoint()), MapToScreen(point.AsWpfPoint()), showMark);
    }

    /// <summary>The label for a point on a guide: the guide's name (an angle for a step), and for a crossing the crossed layer too.</summary>
    private string GuideLabel(GuideResult<sb.Point> result, sb.Point? previous, sb.Point? last)
    {
        var localization = IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance;

        string name;

        if (result.Guide.Kind == GuideKind.AngleStep && last is not null)
        {
            // the turn from the previous segment; for the first segment of a part, the bearing from north
            var angle = previous is null
                ? WebMercatorGround.Bearing(last, result.Location)
                : WebMercatorGround.TurnAngle(previous, last, result.Location);

            name = $"{Math.Round(angle):0}°";
        }
        else
        {
            name = localization[result.Guide.Kind switch
            {
                GuideKind.Perpendicular => "sketchBar_guide_perpendicular",
                GuideKind.Parallel => "sketchBar_guide_parallel",
                _ => "sketchBar_guide_extension",
            }];
        }

        if (result.Hit != GuideHit.Crossing)
            return name;

        var source = _snapper?.SourceOf(result.GeometryIndex) switch
        {
            DrawingItemLayer => localization["common_header_drawingLegend"],
            { } layer => layer.LayerName,
            null => null,
        };

        return string.IsNullOrEmpty(source) ? name : $"{name} — {source}";
    }

    // *********************** Rectangle Drawing Events *********************** 
    private void MapView_MouseDownForRectangleDrawing(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;

        if (this.viewTransform == null)
            return;

        e.Handled = true;

        this.rectangleFirstScreenPoint = e.GetPosition(this.mapView);

        this.rectangleFirstMapPoint = ScreenToMap(this.rectangleFirstScreenPoint).AsPoint();

        var visual = EditableFeatureLayerOptions.CreateDefaultForDrawing(false, false, false).Visual;

        this.drawingRectangle = new Rectangle()
        {
            Stroke = visual.Stroke,
            StrokeThickness = visual.StrokeThickness,
            Fill = visual.Fill,
            StrokeDashArray = visual.DashStyle.Dashes,
            Tag = new LayerTag(-1) { IsTiled = false, LayerType = LayerType.Drawing }
        };

        if (this.rectangleFirstMapPoint.IsNaN())
            return;

        _rectanglePressObserved = true;

        // the button may be released where the map never sees it (Alt+Tab, a dialog): drop the rectangle then
        this.mapView.LostMouseCapture -= MapView_LostMouseCaptureForRectangleDrawing;
        this.mapView.LostMouseCapture += MapView_LostMouseCaptureForRectangleDrawing;

        Mouse.Capture(this.mapView);

        drawingRectangle.Width = 0;
        drawingRectangle.Height = 0;

        if (!this.mapView.Children.Contains(drawingRectangle))
        {
            this.mapView.Children.Add(drawingRectangle);
            Canvas.SetZIndex(drawingRectangle, int.MaxValue);
        }
    }

    // true between the press that starts a rectangle and its release (or the loss of the capture)
    private bool _rectanglePressObserved;

    // The drag ended without a mouse-up: remove the dashed rectangle and wait for the next press. The tool stays on.
    private void MapView_LostMouseCaptureForRectangleDrawing(object sender, MouseEventArgs e)
    {
        this.mapView.LostMouseCapture -= MapView_LostMouseCaptureForRectangleDrawing;

        _rectanglePressObserved = false;

        _inMiddleOfDrawingRectangle = false;

        if (drawingRectangle != null)
            this.mapView.Children.Remove(drawingRectangle);
    }

    private void MapView_MouseMoveForRectangleDrawing(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || !_rectanglePressObserved)
            return;

        _inMiddleOfDrawingRectangle = true;

        Point currentMouseLocation = e.GetPosition(this.mapView);

        Rect rect = new Rect(this.rectangleFirstScreenPoint, currentMouseLocation);

        drawingRectangle.Width = rect.Width;
        drawingRectangle.Height = rect.Height;

        Canvas.SetTop(drawingRectangle, rect.Top);
        Canvas.SetLeft(drawingRectangle, rect.Left);
    }

    private void MapView_MouseUpForRectangleDrawing(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;

        // a release whose press this drawing did not see (it was lost, or made elsewhere) is not a rectangle
        if (!_rectanglePressObserved)
            return;

        _rectanglePressObserved = false;

        // detaches the lost-capture handler too, before the capture is released below
        Unsubscribe_DrawingEvents_StartRectangleDrawing();

        _inMiddleOfDrawingRectangle = false;

        if (drawingRectangle != null)
            this.mapView.Children.Remove(drawingRectangle);

        this.mapView.ReleaseMouseCapture();

        Point secondScreenPoint = e.GetPosition(this.mapView);

        var secondMapPoint = ScreenToMap(secondScreenPoint).AsPoint();

        if (secondMapPoint.IsNaN())
        {
            drawingTcs.TrySetCanceled();
            return;
        }

        var bbox = sb.BoundingBox.Create(this.rectangleFirstMapPoint, secondMapPoint);

        if (bbox.Width == 0 || bbox.Height == 0)
        {
            Subscribe_DrawingEvents_StartRectangleDrawing();

            return;
        }

        var p1 = bbox.TopLeft;
        var p2 = bbox.TopRight;
        var p3 = bbox.BottomRight;
        var p4 = bbox.BottomLeft;

        var ringPoints = new List<sb.Point> { p1, p2, p3, p4 };

        var polygon = Geometry<sb.Point>.CreatePolygon(ringPoints, SridHelper.WebMercator);

        //_drawingCancellationToken = null;
        var token = Interlocked.Exchange(ref _drawingCancellationToken, null);

        token?.Dispose();

        // The result is handed over last: the code awaiting it runs at once, and whatever it starts (the next
        // drawing, an edit) must not be hit by clean-up still to come.
        var tcs = drawingTcs;

        RestoreNavigationAfterDrawing();

        tcs.SetResult(ResponseFactory.Create(polygon));
    }

    private void Subscribe_DrawingEvents_StartRectangleDrawing()
    {
        this.mapView.MouseDown -= MapView_MouseDownForRectangleDrawing;
        this.mapView.MouseDown += MapView_MouseDownForRectangleDrawing;

        this.mapView.MouseMove -= MapView_MouseMoveForRectangleDrawing;
        this.mapView.MouseMove += MapView_MouseMoveForRectangleDrawing;

        this.mapView.MouseUp -= MapView_MouseUpForRectangleDrawing;
        this.mapView.MouseUp += MapView_MouseUpForRectangleDrawing;
    }

    private void Unsubscribe_DrawingEvents_StartRectangleDrawing()
    {
        this.mapView.MouseDown -= MapView_MouseDownForRectangleDrawing;
        this.mapView.MouseMove -= MapView_MouseMoveForRectangleDrawing;
        this.mapView.MouseUp -= MapView_MouseUpForRectangleDrawing;
        this.mapView.LostMouseCapture -= MapView_LostMouseCaptureForRectangleDrawing;
    }


    private void AddFirstPointForNewDrawing(sb.Point webMercatorPoint)
    {
        if (webMercatorPoint.IsNaN())
            return;

        EndDrawPhase();

        if (drawingLayer != null)
        {
            this.ClearLayer(drawingLayer, remove: true, forceRemove: true);
            drawingLayer.Dispose();
        }

        this.drawingLayer = new DrawingLayer(
            this.drawMode,
            this.viewTransform,
            ScreenToMap,
            webMercatorPoint,
            _presenter.RequestSelectedLocatableChanged,
            _presenter.SketchBar.Options);

        // A click on a placed vertex finishes the sketch. While the sketch is not valid yet (a line of one point, a
        // polygon of two) the click does nothing: FinishDrawing would throw the sketch away.
        this.drawingLayer.OnRequestFinishDrawing += (s, arg) => TryFinishDrawingFromUser();

        // The layer owns geometry-change detection; recompute Finish/Finish-part state on its signal.
        this.drawingLayer.OnGeometryChanged += UpdateFinishDrawingCommandStates;

        this.drawingLayer.RequestCancelDrawing = () => this.CancelDrawing();

        this.SetLayer(drawingLayer);

        this.AddEditableFeatureLayer(drawingLayer.GetLayer());

        if (this.drawMode == DrawMode.Point)
        {
            FinishDrawing();
        }
        else
        {
            BeginDrawPhase(
                onConfirmedClick: AddPointForNewDrawing,
                onMove: pt => { drawingLayer.UpdateLastVertexLocation(pt); onMoveForDrawAction?.Invoke(pt.AsWpfPoint()); },
                onAfterPan: pt => drawingLayer.AddSemiVertex(pt));
        }
    }

    private void AddPointToNewDrawing(sb.Point webMercatorPoint)
    {
        if (drawingLayer == null)
        {
            AddFirstPointForNewDrawing(webMercatorPoint);
        }
        else
        {
            drawingLayer.UpdateLastVertexLocation(webMercatorPoint);
            onMoveForDrawAction?.Invoke(webMercatorPoint.AsWpfPoint());
            AddPointForNewDrawing(webMercatorPoint);
        }
    }


    private void FinishDrawingPart()
    {
        if (drawingLayer != null && drawingLayer.TryFinishDrawingPart())
        {
            BeginDrawPhase(onConfirmedClick: StartNewPartAt);
        }
    }

    private void FinishDrawing()
    {
        var geometry = drawingLayer?.GetFinalFixedGeometry();

        if (geometry?.IsValid() != true)
        {
            CancelDrawing();   // or show validation feedback before cancelling
            return;
        }

        EndDrawPhase();

        ResetMapViewEvents();

        this.ClearLayer(drawingLayer, remove: true, forceRemove: true);

        this.RemoveEditableFeatureLayer(drawingLayer.GetLayer());

        drawingLayer = null;

        // Drawing completed -> disable Finish / Finish-part until the next session.
        UpdateFinishDrawingCommandStates();

        //_drawingCancellationToken = null;
        var token = Interlocked.Exchange(ref _drawingCancellationToken, null);

        token?.Dispose();

        // The result is handed over last: the code awaiting it runs at once, and whatever it starts (the next
        // drawing, an edit of the new feature) must not be hit by clean-up still to come.
        var tcs = drawingTcs;

        RestoreNavigationAfterDrawing();

        tcs.SetResult(ResponseFactory.Create(geometry));
    }

    private void StartNewPartAt(sb.Point pt)
    {
        if (drawMode == DrawMode.Point)
        {
            FinishDrawing();
        }
        else
        {
            drawingLayer.StartNewPart(pt);
            BeginDrawPhase(
                onConfirmedClick: AddPointForNewDrawing,
                onMove: pt2 => { drawingLayer.UpdateLastVertexLocation(pt2); onMoveForDrawAction?.Invoke(pt2.AsWpfPoint()); },
                onAfterPan: pt2 => drawingLayer.AddSemiVertex(pt2));
        }
    }

    private void AddPointForNewDrawing(sb.Point pt)
    {
        this.drawingLayer.AddVertex(pt);
        this.drawingLayer.AddSemiVertex(pt);
    }

    /// <summary>
    /// Pushes the current drawing-validity state to the presenter so the Finish / Finish-part
    /// commands can re-evaluate CanExecute. Validity uses <see cref="Geometry.IsValid"/> (orientation
    /// independent), so the cheaper <c>GetLastGeometry()</c> is used for both. Call this only when the
    /// confirmed vertex/part count actually changes — not on every WPF requery.
    /// </summary>
    private void UpdateFinishDrawingCommandStates()
    {
        if (_presenter == null)
            return;

        var isValid = drawingLayer?.GetLastGeometry()?.IsValid() == true;

        _presenter.CanFinishNewDrawing = isValid;
        _presenter.CanFinishDrawingPart = isValid;
    }


    /// <summary>
    /// D4 (2026-11-28): while a geometry is edited, a right click on an edge of another feature (one that can be
    /// snapped to) offers guides from that edge, which the drag of a vertex then follows; while there is such an edge,
    /// a right click elsewhere offers to remove it. With the edit's own Cancel and Finish. Null otherwise (the map's
    /// usual options then). Not for a measurement, which has no edit options.
    /// </summary>
    private FrameworkElement? GetRightClickOptionsForEditGuide(sb.Point mapPoint)
    {
        if (CurrentEditingLayer is not { Options.IsMeasureMode: false } editing || drawingLayer is not null || !AreGuidesOn)
            return null;

        var edge = _snapper?.EdgeAt(mapPoint);
        var current = _referenceEdge.Reference;

        if (edge is null && current is null)
            return null;

        var isNew = edge is not null && !edge.SameAs(current);

        var presenter = new MapOptionsViewModel(
            leftToolTip: IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_edit_cancel,
            rightToolTip: IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_edit_finish,
            middleToolTip: isNew
                ? IRI.Maptor.Presentation.Core.Properties.Resources.map_draw_guidesFromEdge
                : IRI.Maptor.Presentation.Core.Properties.Resources.map_draw_removeGuideEdge,

            leftSymbol: MapOptionsIcon.FromMaterial(MahApps.Metro.IconPacks.PackIconMaterialKind.CloseThick),
            rightSymbol: MapOptionsIcon.FromMaterial(MahApps.Metro.IconPacks.PackIconMaterialKind.CheckBold),
            middleSymbol: MapOptionsIcon.FromMaterial(isNew
                ? MahApps.Metro.IconPacks.PackIconMaterialKind.AngleRight
                : MahApps.Metro.IconPacks.PackIconMaterialKind.VectorPolylineRemove));

        presenter.LeftCommandAction = i =>
        {
            this.RemoveRightClickOptions();

            editing.CancelEditingCommand.Execute(null);
        };

        presenter.RightCommandAction = i =>
        {
            this.RemoveRightClickOptions();

            editing.FinishEditing();
        };

        presenter.MiddleCommandAction = i =>
        {
            if (isNew)
            {
                _referenceEdge.Set(edge!);

                // shown at once, so it is clear which edge was taken; the drag of a vertex shows it again
                _guideOverlay?.ShowReference(MapToScreen(edge!.Start.AsWpfPoint()), MapToScreen(edge.End.AsWpfPoint()));
            }
            else
            {
                _referenceEdge.Clear();

                _guideOverlay?.HideReference();
            }

            this.RemoveRightClickOptions();
        };

        return new MapThreeOptions(true) { DataContext = presenter };
    }

    /// <param name="mapPoint">Where the right click was: on an edge that can be snapped to, the options offer guides from it.</param>
    private FrameworkElement GetRightClickOptionsForDraw(sb.Point mapPoint)
    {
        //IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_currentPoint_copyCoordinate
        //leftToolTip: IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_edit_cancel,
        //rightToolTip: IRI.Maptor.Presentation.Core.Properties.Resources.mapPanel_edit_finish,

        var presenter = new MapOptionsViewModel(
            rightToolTip: IRI.Maptor.Presentation.Core.Properties.Resources.map_draw_finishDrawing,        //"تکمیل",
            leftToolTip: IRI.Maptor.Presentation.Core.Properties.Resources.map_draw_cancelDrawing,         // "لغو",
            middleToolTip: IRI.Maptor.Presentation.Core.Properties.Resources.map_draw_finishDrawingPart,   // "تکمیل تکه‌جاری",

            rightSymbol: MapOptionsIcon.FromMaterial(MahApps.Metro.IconPacks.PackIconMaterialKind.CheckBold),
            leftSymbol: MapOptionsIcon.FromMaterial(MahApps.Metro.IconPacks.PackIconMaterialKind.CloseThick),
            middleSymbol: MapOptionsIcon.FromPhosphorIcons(MahApps.Metro.IconPacks.PackIconPhosphorIconsKind.CirclesThreePlusFill));

        presenter.LeftCommandAction = i =>
        {
            this.CancelDrawing();
            this.RemoveRightClickOptions();
        };
        presenter.RightCommandAction = i =>
        {
            this.FinishDrawing();
            this.RemoveRightClickOptions();
        };

        presenter.CanExecuteRightCommandAction = i => _presenter.CanFinishNewDrawing;

        presenter.MiddleCommandAction = i =>
        {
            this.FinishDrawingPart();
            this.RemoveRightClickOptions();
        };

        presenter.CanExecuteMiddleCommandAction = i => _presenter.CanFinishDrawingPart;

        // On an edge that can be snapped to: a fourth option, guides from that edge (its extension, the
        // perpendicular and the parallel to it). On the reference edge itself, or anywhere else while there is one:
        // remove it.
        var edge = AreGuidesOn ? _snapper?.EdgeAt(mapPoint) : null;
        var current = AreGuidesOn ? _referenceEdge.Reference : null;

        if (edge is null && current is null)
        {
            var view = new MapThreeOptions(true);

            view.DataContext = presenter;

            return view;
        }

        var isNew = edge is not null && !edge.SameAs(current);

        // the four-option layout has no middle slot: finish-part moves to the upper left
        presenter.UpperLeftToolTip = presenter.MiddleToolTip;
        presenter.UpperLeftSymbol = presenter.MiddleSymbol;
        presenter.UpperLeftCommandAction = presenter.MiddleCommandAction;
        presenter.CanExecuteUpperLeftCommandAction = presenter.CanExecuteMiddleCommandAction;

        presenter.UpperRightToolTip = isNew
            ? IRI.Maptor.Presentation.Core.Properties.Resources.map_draw_guidesFromEdge
            : IRI.Maptor.Presentation.Core.Properties.Resources.map_draw_removeGuideEdge;

        presenter.UpperRightSymbol = MapOptionsIcon.FromMaterial(isNew
            ? MahApps.Metro.IconPacks.PackIconMaterialKind.AngleRight
            : MahApps.Metro.IconPacks.PackIconMaterialKind.VectorPolylineRemove);

        presenter.UpperRightCommandAction = i =>
        {
            if (isNew)
                _referenceEdge.Set(edge!);
            else
                _referenceEdge.Clear();

            this.RemoveRightClickOptions();
        };

        var fourOptions = new MapFourOptions();

        fourOptions.DataContext = presenter;

        return fourOptions;
    }


    #endregion


    #region SelectPoint

    double _knownAsPanThreshold = 3;

    CancellationTokenSource? _selectPointCancellationToken;

    private CancellationTokenSource GetNewSelectPointToken()
    {
        // Exchange the field with null, get the old token
        var old = Interlocked.Exchange(ref _selectPointCancellationToken, null);

        if (old != null)
        {
            old.Cancel();
            old.Dispose();
        }

        // Create new token and assign it back to the field
        var newToken = new CancellationTokenSource();

        _selectPointCancellationToken = newToken;

        return newToken;
    }

    /// <summary>
    /// Returns the point selected by the user in WGS84.
    /// </summary>
    public async Task<Response<sb.Point>> SelectPointAsync(bool continuousMode = false)
    {
        // This call's select-point session identity (see GetDrawingAsync's myToken). A superseded
        // session can detect it is no longer current and must not clobber shared state in its finally.
        CancellationTokenSource? myToken = null;

        try
        {
            // Cancel any ongoing selection and safely replace the token
            var oldToken = Interlocked.Exchange(ref _selectPointCancellationToken, null);

            if (oldToken != null)
            {
                await oldToken.CancelAsync();
                oldToken.Dispose();
            }

            //if (_selectPointCancellationToken != null)
            //{
            //    await _selectPointCancellationToken.CancelAsync();
            //}

            // continuousMode = the Identify / Add-text tool loops: show that tool's cursor. A one-off
            // point pick (RequestGetPoint) keeps the Draw-point crosshair.
            var cursor = !continuousMode ? this.DrawPointCursor : this._presenter.MapAction switch
            {
                MapAction.Identify => this.IdentifyCursor,
                MapAction.DrawText => this.DrawTextCursor,
                _ => this.DrawPointCursor,
            };

            var task = SelectThePoint(cursor);        // synchronously installs _selectPointCancellationToken

            myToken = _selectPointCancellationToken;  // capture this session's token (reference only)

            var result = await task;

            return ResponseFactory.Create(result);
        }
        catch (TaskCanceledException)
        {
            // todo: check this uncomment has any side effects
            //if (selectPointCancelationToken == null)
            //{
            //    //this.Status = MapStatus.Idle;

            //    if (!continuousMode)
            //        this._presenter.MapAction = MapAction.Pan;
            //}
            return Response<sb.Point>.CreateCanceled();
        }
        catch (Exception ex)
        {
            //this.Status = MapStatus.Idle;

            //_selectPointCancellationToken = null;

            //if (!continuousMode)
            //    this._presenter.MapAction = MapAction.Pan;

            var token = Interlocked.Exchange(ref _selectPointCancellationToken, null);

            token?.Dispose();

            throw;
        }
        finally
        {
            // Only this call, while it is still the installed select-point session, may reset shared
            // state. A superseded/cancelled session (its token was nulled or replaced — e.g. the user
            // switched from Identify to a Draw tool) must NOT reset Status/MapAction, or it would
            // clobber the newly-started interaction (flip Status from Drawing back to Idle, hiding
            // MapInfoView).
            if (ReferenceEquals(_selectPointCancellationToken, myToken))
            {
                this.Status = MapStatus.Idle;

                if (!continuousMode)
                    this._presenter.MapAction = MapAction.Pan;
            }
        }
    }

    /// <summary>
    /// Returns the point selected by the user in WGS84.
    /// Uses ClickOrPanGesture so all handlers are named and fully removable;
    /// no anonymous closure can survive a MapAction switch.
    /// </summary>
    private Task<sb.Point> SelectThePoint(Cursor cursor)
    {
        //_selectPointCancelationToken = new CancellationTokenSource();
        var cts = GetNewSelectPointToken();
        var tcs = new TaskCompletionSource<sb.Point>();

        ResetMapViewEvents();

        this.SetCursor(cursor);

        var gesture = new ClickOrPanGesture(
            this,
            onClick: mapPt =>
            {
                // Detach gesture before completing the task so no stale handler
                // can fire if the caller immediately starts another interaction.
                _selectPointGesture?.End();
                _selectPointGesture = null;
                tcs.TrySetResult(MapToGeodetic(mapPt.AsWpfPoint()).AsPoint());
            });
        // Only act while this exact gesture is still the installed select-point gesture.
        gesture.IsActive = () => ReferenceEquals(_selectPointGesture, gesture);
        _selectPointGesture = gesture;

        cts.Token.Register(() =>
        {
            // Atomically nullify the field only if it still points to this token
            Interlocked.CompareExchange(ref _selectPointCancellationToken, null, cts);
            _selectPointGesture?.End();
            _selectPointGesture = null;
            tcs.TrySetCanceled();
            // Dispose the token after cancellation (safe because it won't be used again)
            cts.Dispose();

            // gesture.End() detaches mouse handlers from mapView, so this must run on the ui thread
        }, useSynchronizationContext: true);

        _selectPointGesture.Begin();

        return tcs.Task;
    }

    public void CancelSelectPoint()
    {
        //_selectPointCancellationToken?.Cancel();
        var token = Interlocked.Exchange(ref _selectPointCancellationToken, null);

        token?.Cancel();

        token?.Dispose();
    }

    #endregion


    #region Edit

    CancellationTokenSource? _editingCancellationToken;

    private EditableFeatureLayer? _currentEditingLayer;

    public EditableFeatureLayer? CurrentEditingLayer
    {
        get { return _currentEditingLayer; }
        set
        {
            var editingChanged = (_currentEditingLayer is null) != (value is null);

            if (value is null)
            {
                // the edit is over (finished, cancelled, replaced) while its line was being continued or drawn in
                EndContinueLine();

                EndEditSketch();

                HideEdgeHandle();

                _layersOverHandleLimit.Clear();

                _handleLimitNotified = false;

                // a reference edge is for one edit
                _referenceEdge.Clear();

                _guideOverlay?.HideReference();
            }

            _currentEditingLayer = value;

            // an edit begins or ends: the arrow instead of the pan hand, and back
            if (editingChanged)
                UpdateMapCursor();

            RaisePropertyChanged();

            if (_presenter != null)
                _presenter.CurrentEditingLayer = value;
        }
    }

    /// <summary>
    /// Helper: atomically replaces the editing cancellation token.
    /// Cancels and disposes the old token, then creates and returns a new one.
    /// </summary>
    private CancellationTokenSource GetNewEditingToken()
    {
        var old = Interlocked.Exchange(ref _editingCancellationToken, null);
        if (old != null)
        {
            old.Cancel();
            old.Dispose();
        }
        var newToken = new CancellationTokenSource();

        _editingCancellationToken = newToken;

        return newToken;
    }

    // The geometry details of the current edit: their view model is the map view model's CurrentGeometryDetails while
    // they are open. The application shows them where it wants, in a GeometryDetailsPane bound to that property (for
    // example under the map); an application that does not (ShowsGeometryDetailsWindow, the default) gets the same
    // pane in a window of its own.
    private GeometryDetailsViewModel? _geometryDetails;

    private GeometryDetailsWindow? _geometryDetailsWindow;

    public static readonly DependencyProperty ShowsGeometryDetailsWindowProperty = DependencyProperty.Register(
        nameof(ShowsGeometryDetailsWindow), typeof(bool), typeof(MapViewer), new PropertyMetadata(true));

    /// <summary>
    /// True (the default): the geometry details of an edit open in a window of their own. False: the application
    /// shows them itself, in a <see cref="GeometryDetailsPane"/> bound to the map view model's
    /// <c>CurrentGeometryDetails</c> (shown while it is not null).
    /// </summary>
    public bool ShowsGeometryDetailsWindow
    {
        get => (bool)GetValue(ShowsGeometryDetailsWindowProperty);
        set => SetValue(ShowsGeometryDetailsWindowProperty, value);
    }

    private void ShowGeometryDetails(EditableFeatureLayer editableFeatureLayer)
    {
        // the button is hidden then; this keeps every other way to ask closed too
        if (!this._presenter.Capabilities.Has(MapCapability.GeometryDetails))
            return;

        // one for an edit: asked for again, the open one stays as it is (its window comes to the front)
        if (_geometryDetails is not null)
        {
            _geometryDetailsWindow?.Activate();

            return;
        }

        var details = new GeometryDetailsViewModel(editableFeatureLayer, this._presenter.DialogService, this._presenter.CurrentEditSubject);

        _geometryDetails = details;

        // their close button, Save and Cancel (Save and Cancel end the edit, which closes them too: twice does nothing)
        details.RequestClose += CloseGeometryDetails;

        // open details go when they stop being offered (the simple interface, another user)
        this._presenter.Capabilities.PropertyChanged += CloseGeometryDetailsWhenNotOffered;

        this._presenter.CurrentGeometryDetails = details;

        if (ShowsGeometryDetailsWindow)
        {
            _geometryDetailsWindow = new GeometryDetailsWindow { Owner = Window.GetWindow(this), DataContext = details };

            // closed by its own title bar: the details close, the edit goes on
            _geometryDetailsWindow.Closed += (s, e) =>
            {
                if (ReferenceEquals(_geometryDetailsWindow, s))
                    CloseGeometryDetails();
            };

            _geometryDetailsWindow.Show();
        }
    }

    /// <summary>
    /// Closes the geometry details: with their edit (they show, and change, the layer of that edit only), by their
    /// close button, or by their own Save and Cancel. The edit goes on when only the details are closed.
    /// </summary>
    private void CloseGeometryDetails()
    {
        var details = _geometryDetails;

        var window = _geometryDetailsWindow;

        _geometryDetails = null;

        _geometryDetailsWindow = null;

        if (details is not null)
        {
            details.RequestClose -= CloseGeometryDetails;

            details.OnClosed();
        }

        _presenter.Capabilities.PropertyChanged -= CloseGeometryDetailsWhenNotOffered;

        _presenter.CurrentGeometryDetails = null;

        window?.Close();
    }

    private void CloseGeometryDetailsWhenNotOffered(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!_presenter.Capabilities.Has(MapCapability.GeometryDetails))
            CloseGeometryDetails();
    }

    private Task<Response<Geometry<sb.Point>>> EditGeometry(Geometry<sb.Point> geometry)
    {
        //_editingCancellationToken = new CancellationTokenSource();
        var cts = GetNewEditingToken();

        var tcs = new TaskCompletionSource<Response<Geometry<sb.Point>>>();

        if (CurrentEditingLayer != null)
        {
            CloseGeometryDetails();

            this.RemoveEditableFeatureLayer(CurrentEditingLayer);

            CurrentEditingLayer.Dispose();

            CurrentEditingLayer = null;
        }

        //options.IsNewDrawing = false;

        // dragged vertices snap; the stored copy of this geometry in its layer is left out of the candidates
        _snapper?.BeginSession(edited: geometry);

        // a reference edge is for one edit
        _referenceEdge.Clear();

        CurrentEditingLayer = new EditableFeatureLayer(
            "edit",
            geometry.Clone(),
            this.viewTransform,
            ScreenToMap,
            _presenter.RequestSelectedLocatableChanged,
            _presenter.SketchBar.Options)
        {
            ZIndex = int.MaxValue
        };

        CurrentEditingLayer.RequestRightClickOptions = this.AddRightClickOptions;

        CurrentEditingLayer.RequestRemoveRightClickOptions = this.RemoveRightClickOptions;

        CurrentEditingLayer.RequestEditMenu = this.ShowEditMenu;

        CurrentEditingLayer.RequestConfirmSplit = this.ConfirmSplitAsync;

        CurrentEditingLayer.RequestContinueLine = BeginContinueLine;

        CurrentEditingLayer.RequestEditSketch = BeginEditSketch;

        CurrentEditingLayer.RequestFinishEditSketch = () => IsEditSketching ? FinishEditSketch() : null;

        // trim and extend go to the edges snapping knows in the view, whether snapping is switched on or not
        CurrentEditingLayer.RequestTrimExtendTargets = () => _snapper?.EdgesInView();

        CurrentEditingLayer.RequestPreviewChange = ShowChangePreview;

        // a line is cut in two only in an edit whose caller takes the pieces; the tag of the piece that stays the
        // feature names its ID
        CurrentEditingLayer.PieceOwnerId = _presenter.CurrentEditSubject?.FeatureId;

        CurrentEditingLayer.CanSplit = _presenter.CurrentEditSubject?.CanSplit == true;

        CurrentEditingLayer.RequestPositionOnLine = ShowPositionBox;

        // several vertices selected together: the note at the top counts them, a refused delete says why
        CurrentEditingLayer.PropertyChanged += EditingLayer_VertexSelectionChanged;

        CurrentEditingLayer.RequestPointerNote = ShowEditPointerNote;

        CurrentEditingLayer.RequestRefresh = l =>
        {
            this.RemoveEditableFeatureLayer(l);

            this.SetLayer(l);

            AddEditableFeatureLayer(l);
        };

        CurrentEditingLayer.RequestFinishEditing = (g) =>
        {
            CloseGeometryDetails();

            this.RemoveEditableFeatureLayer(CurrentEditingLayer);

            CurrentEditingLayer?.Dispose();

            CurrentEditingLayer = null;

            // Token already disposed via GetNewEditingToken, but nullify field
            Interlocked.Exchange(ref _editingCancellationToken, null)?.Dispose();
            //_editingCancellationToken = null;

            // The result is handed over last: the code awaiting it runs at once, and an edit it starts must not be
            // removed by the clean-up of this one.
            tcs.SetResult(ResponseFactory.Create(g));
        };

        CurrentEditingLayer.RequestConvertToDrawingItem = (g) =>
        {
            _presenter.AddDrawingItem(g);
        };

        CurrentEditingLayer.RequestShowGeometryDetails = ShowGeometryDetails;

        CurrentEditingLayer.RequestCancelEditing = (g) =>
        {
            CloseGeometryDetails();

            this.RemoveEditableFeatureLayer(CurrentEditingLayer);

            CurrentEditingLayer?.Dispose();
            CurrentEditingLayer = null;

            Interlocked.Exchange(ref _editingCancellationToken, null)?.Dispose();
            //_editingCancellationToken = null;

            // last, as in RequestFinishEditing
            tcs?.TrySetCanceled();
        };


        this.SetLayer(CurrentEditingLayer);

        AddEditableFeatureLayer(CurrentEditingLayer);

        // Allow the user to pan the map (left-drag on an empty area) while editing
        // the geometry. Vertex / mid-vertex markers are moveable items that take
        // priority via itemIsMoving + e.Handled, so PanInteraction only kicks in on
        // empty areas and never interferes with add/remove/move vertex operations.
        ActivatePanMode();

        cts.Token.Register(() =>
        {
            Interlocked.CompareExchange(ref _editingCancellationToken, null, cts);

            tcs.TrySetCanceled();

            //this.SetCursor(CursorSettings[_currentMouseAction]);

            //options.RequestHandleMeasureVisibilityChanged = null;

            CloseGeometryDetails();

            this.RemoveEditableFeatureLayer(CurrentEditingLayer);

            CurrentEditingLayer?.Dispose();
            CurrentEditingLayer = null;
            cts.Dispose();

            // removes the editable feature layer from the visual tree, so it must run on the ui thread
        }, useSynchronizationContext: true);

        return tcs.Task;
    }

    public async Task<Response<Geometry<sb.Point>>> EditGeometryAsync(Geometry<sb.Point> originalGeometry)
    {
        // This call's edit-session identity (see GetDrawingAsync's myToken). A superseded session can
        // detect it is no longer current and must not clobber shared state in its finally.
        CancellationTokenSource? myToken = null;

        try
        {
            //Geometry<sb.Point> originalClone = originalGeometry.Clone();

            // Cancel any ongoing edit and replace token
            var oldToken = Interlocked.Exchange(ref _editingCancellationToken, null);

            if (oldToken != null)
            {
                await oldToken.CancelAsync(); // stay on UI thread

                oldToken.Dispose();
            }

            //if (editingCancellationToken != null)
            //{
            //    editingCancellationToken.Cancel();
            //}
            CancelAsyncMapInteractions();

            this.Status = MapStatus.Editing;

            var task = EditGeometry(originalGeometry/*, options*/);   // synchronously installs _editingCancellationToken

            myToken = _editingCancellationToken;                       // capture this session's token (reference only)

            var result = await task;

            //this.Status = MapStatus.Idle;

            return result;
        }
        catch (TaskCanceledException)
        {
            // todo: check if commenting this line has any side effects
            //if (editingCancellationToken == null)
            //{
            //    this.Status = MapStatus.Idle;
            //}

            //97 04 27
            //return originalGeometry;
            return Response<Geometry<sb.Point>>.CreateCanceled(originalGeometry);
        }
        catch (Exception ex)
        {
            var token = Interlocked.Exchange(ref _editingCancellationToken, null);

            token?.Dispose();

            throw;
        }
        finally
        {
            // Edit is the sole owner of its Editing->Idle reset (no inner method does it), but a
            // superseding interaction (Edit->Draw / Edit->Measure / Edit->Edit) cancels this edit's
            // token WITHOUT this session knowing. Guard so a superseded edit cannot clobber the new
            // session:
            //  - Status must still be Editing (a newer Draw/Measure already moved it to Drawing -> skip).
            //  - and no *different* edit must have taken over (null = finished/cancelled as the current
            //    session; == myToken = still us; a different non-null token = Edit->Edit -> skip).
            if (this.Status == MapStatus.Editing &&
                (_editingCancellationToken == null || ReferenceEquals(_editingCancellationToken, myToken)))
            {
                this.Status = MapStatus.Idle;
            }
        }
    }

    // Esc (2026-11-11, user decision): ends what is going on, then the tool, back to Pan.
    //  - Draw line / polygon / rectangle (the ribbon tools, which loop): TWO steps. With a sketch in progress, Esc is
    //    the sketch bar's Cancel (asks first) and the tool stays armed for the next feature; with nothing in
    //    progress, Esc leaves the tool (Pan). Draw point finishes on its click, so for it Esc always leaves the tool.
    //  - Identify, zoom in/out/rectangle, add text: ONE step, back to Pan.
    //  - A measurement: Cancel while drawing it, Delete once drawn (Measure is a one-shot command, the map is in Pan).
    //  - Editing a geometry: the sketch bar's Cancel (asks first when there are changes).
    // Not while typing (a text box, including a text on the map, keeps Esc for itself).
    private async void HostWindow_KeyDownForSketchBar(object sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Escape || _presenter == null || Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase ||
            MapKeyScope.IsFocusInOwnScope)
            return;

        // the ring menu of an edit: Esc closes it, not the edit
        if (EscapeRingMenu())
        {
            e.Handled = true;

            return;
        }

        // a line being continued: Esc goes back to the plain edit, which goes on
        if (IsContinuingLine)
        {
            e.Handled = true;

            EndContinueLine();

            return;
        }

        // so does a line drawn in the edit, with no change
        if (IsEditSketching)
        {
            e.Handled = true;

            EndEditSketch();

            return;
        }

        // vertices selected together, or "Select points" on: Esc ends that, not the edit
        if (EndVertexSelect())
        {
            e.Handled = true;

            return;
        }

        var isMeasure = _presenter.SketchBar.Options?.IsMeasureMode == true;

        ICommand? command;
        bool hasChanges;

        if (_presenter.IsDrawMode)
        {
            // second step of a draw tool: armed, nothing drawn yet -> leave the tool
            if (drawingLayer == null && !isMeasure && _presenter.MapAction.IsDrawAction())
            {
                e.Handled = true;

                _presenter.MapAction = MapAction.Pan;

                return;
            }

            command = _presenter.CancelNewDrawingCommand;
            hasChanges = drawingLayer != null;
        }
        else if (CurrentEditingLayer != null)
        {
            command = isMeasure ? CurrentEditingLayer.DeleteCommand : CurrentEditingLayer.CancelEditingCommand;
            hasChanges = CurrentEditingLayer.HasChanges;
        }
        else if (_presenter.MapAction is not (MapAction.Pan or MapAction.None))
        {
            // identify, zoom, add text (or a draw tool between two sketches): one step, back to Pan
            e.Handled = true;

            _presenter.MapAction = MapAction.Pan;

            return;
        }
        else
        {
            return;
        }

        e.Handled = true;

        if (hasChanges && !isMeasure &&
            await _presenter.DialogService.ShowYesNoDialogAsync(IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance["serverLayerSettings_confirmDiscard"],Window.GetWindow(this)) != true)
            return;

        command.Execute(null);
    }

    public void CancelEditGeometry()
    {
        var token = Interlocked.Exchange(ref _editingCancellationToken, null);

        token?.Cancel();

        token?.Dispose();

        //if (_editingCancellationToken != null)
        //{
        //    _editingCancellationToken.Cancel();
        //}
    }

    public void FinishEditing()
    {
        CurrentEditingLayer?.FinishEditing();
    }

    #endregion


    #region Measure Area/Distance

    const string measureLayerName = "_@measureLayer";

    SpecialPointLayer measureLayer;

    CancellationTokenSource? _measureCancellationToken;

    /// <summary>
    /// Helper: atomically replaces the measure cancellation token.
    /// </summary>
    private CancellationTokenSource GetNewMeasureToken()
    {
        var old = Interlocked.Exchange(ref _measureCancellationToken, null);

        old?.Cancel();

        old?.Dispose();

        var newToken = new CancellationTokenSource();

        _measureCancellationToken = newToken;

        return newToken;
    }

    public async Task<Response<Geometry<sb.Point>>> MeasureAsync(DrawMode mode, Action action)
    {
        // This call's measure-session identity. A newer MeasureAsync installs a different token
        // (via GetNewMeasureToken inside Measure), so a superseded call detects it is no longer
        // current and must not reset Status in its finally.
        CancellationTokenSource? myToken = null;

        try
        {
            // Cancel any ongoing measure operation. Awaiting the old token's
            // cancellation here (before starting the next session) is what lets
            // Measure rely purely on token identity for staleness — the old
            // session's Register cleanup runs to completion before the new one
            // mutates any shared state.
            var oldToken = Interlocked.Exchange(ref _measureCancellationToken, null);

            if (oldToken != null)
            {
                await oldToken.CancelAsync();

                oldToken.Dispose();
            }

            CancelAsyncMapInteractions();

            CancelMeasure();

            var task = Measure(mode, action);       // synchronously installs _measureCancellationToken

            myToken = _measureCancellationToken;     // capture this session's token (reference only)

            return await task;
        }
        catch (TaskCanceledException)
        {
            //this.Status = MapStatus.Idle;

            return Response<Geometry<sb.Point>>.CreateCanceled();
        }
        catch (Exception ex)
        {
            var token = Interlocked.Exchange(ref _measureCancellationToken, null);

            token?.Dispose();

            //this._measureCancellationToken = null;

            //this.Status = MapStatus.Idle;

            throw;
        }
        finally
        {
            // Only this call, while it is still the installed measure session, may reset Status.
            // A superseded session (user switched to another Measure tool) must NOT reset Status to
            // Idle — that clobbers the new session's Drawing status, hiding the measure panel and
            // dropping back to Pan. On a legitimate end the inner GetDrawingAsync / EditGeometryAsync
            // already drive Status to Idle, so this is only the current session's safety net.
            if (ReferenceEquals(_measureCancellationToken, myToken))
                this.Status = MapStatus.Idle;
        }
    }

    // todo: validation on geometry
    private async Task<Response<Geometry<sb.Point>>> Measure(DrawMode mode, Action action)
    {
        //this._measureCancellationToken = new CancellationTokenSource();
        var cts = GetNewMeasureToken();

        cts.Token.Register(() =>
        {
            // A cancelled measure session cleans up its own state. A superseding
            // MeasureAsync awaits this (await oldToken.CancelAsync()) BEFORE starting
            // the next session, so measureLayer/onMoveForDrawAction still belong to
            // THIS session here — the cleanup is unconditional, mirroring GetDrawing.
            onMoveForDrawAction = null;

            this.ClearLayer(measureLayer, remove: true, forceRemove: true);

            CancelDrawing();

            CancelEditGeometry();

            Interlocked.CompareExchange(ref _measureCancellationToken, null, cts);

            cts.Dispose();
        }, useSynchronizationContext: true); // prevent non UI thread access to ClearLayer method that cause exception

        this.ClearLayer(measureLayer, remove: true, forceRemove: true);

        var measureLocatable = new Locateable(new sb.Point(0, 0), AnchorFunctionHandlers.BottomCenter)
        {
            Element = new IRI.Maptor.Presentation.Wpf.Controls.MapMarkers.LabelMarker(string.Empty)
        };

        measureLayer = new SpecialPointLayer(measureLayerName, measureLocatable, 1, ScaleInterval.All, LayerType.Complex);

        this.SetLayer(measureLayer);

        onMoveForDrawAction = p =>
        {
            // Ignore late callbacks once this session is no longer the current one.
            if (!ReferenceEquals(_measureCancellationToken, cts)) return;

            if (measureLayer == null || measureLayer.Items.Count == 0) return;

            this.AddComplexLayer(measureLayer, true);

            var offsetOnMap = ScreenToMap(20);

            //measureLayer.Items.First().X = p.X;
            //measureLayer.Items.First().Y = p.Y + offsetOnMap;
            var firstItem = measureLayer.Items.First();
            firstItem.MoveTo(p.X, p.Y + offsetOnMap);

            //var marker = (measureLayer.Items.First().Element as IRI.Maptor.Presentation.Wpf.Controls.MapMarkers.LabelMarker);
            var marker = firstItem.Element as LabelMarker;
            if (marker == null || drawingLayer == null) return;

            try
            {
                // should not change the ring orientation here!
                // so use GetLastGeometry
                var geo = drawingLayer.GetLastGeometry().Clone();

                geo.InsertLastPoint(p.AsPoint());

                var measureValue = SpatialUtility.GetEllipsoidMeasureLabel(geo, MapProjects.WebMercatorToGeodeticWgs84);

                marker.ToolTip = SpatialUtility.GetEllipsoidMeasure(geo, MapProjects.WebMercatorToGeodeticWgs84);

                marker.LabelValue = measureValue;
            }
            catch (Exception ex)
            {
                marker.LabelValue = "عارضه نامعتبر";
            }
        };

        try
        {
            // same Polyline = length / otherwise area split as the view model's Measure
            var result = await GetDrawingAsync(mode, continuousDrawing: false,
                cursor: mode == DrawMode.Polyline ? MeasureLengthCursor : MeasureAreaCursor);

            return result;
        }
        //catch (Exception)
        //{

        //    throw;
        //}
        finally
        {
            // Only the current (non-superseded) session may clear the measure layer
            // and reset the cursor. CompareExchange returns the prior field value: if
            // it equals cts this is the live session (normal completion) — claim it
            // (null) and clean up; otherwise a newer Measure owns the state, so do
            // nothing. This prevents a stale session from snapping the cursor back to
            // Pan/Hand mid-measure.
            if (ReferenceEquals(Interlocked.CompareExchange(ref _measureCancellationToken, null, cts), cts))
            {
                ClearLayer(measureLayer, remove: true, forceRemove: true);

                onMoveForDrawAction = null;

                cts.Dispose();

                UpdateMapCursor();
            }
        }
    }

    public void CancelMeasure()
    {
        var token = Interlocked.Exchange(ref _measureCancellationToken, null);

        token?.Cancel();

        token?.Dispose();

        //if (_measureCancellationToken != null)
        //{
        //    _measureCancellationToken.Cancel();
        //}
    }

    #endregion


    #region Pannable Path

    private void AddPannablePathToMapView(Path path)
    {
        if (!this.mapView.Children.Contains(path))
        {
            path.RenderTransform = this.panTransformForPoints;

            this.mapView.Children.Add(path);
        }
    }

    private void RemovePathFromMapView(Path path)
    {
        if (this.mapView.Children.Contains(path))
        {
            this.mapView.Children.Remove(path);
        }
    }

    #endregion


    #region Bezier

    private CancellationTokenSource? _bezierCancellationToken;

    /// <summary>
    /// Helper: atomically replaces the bezier cancellation token.
    /// </summary>
    private CancellationTokenSource GetNewBezierToken()
    {
        var old = Interlocked.Exchange(ref _bezierCancellationToken, null);

        old?.Cancel();

        old?.Dispose();

        var newToken = new CancellationTokenSource();

        _bezierCancellationToken = newToken;

        return newToken;
    }

    private void RegisterPolyBezierLayer(PolyBezierLayer layer)
    {
        layer.RequestRightClickOptions = this.AddRightClickOptions;

        layer.RequestRemoveRightClickOptions = this.RemoveRightClickOptions;

        layer.RequestRefresh = l =>
        {
            this.ClearLayer(l, remove: true, forceRemove: true);

            this.SetLayer(l);

            AddPolyBezierLayer(l);
        };

        layer.RequestAddLayer = l =>
        {
            if (l is SpecialLineLayer)
            {
                AddSpecialLineLayer(l as SpecialLineLayer, () =>
                {
                    layer.IsBezierShown = !layer.IsBezierShown;

                    if (layer.IsBezierShown)
                    {
                        AddComplexLayer(layer.GetMainPointLayer());

                        AddComplexLayer(layer.GetControlPointLayer());

                        AddPannablePathToMapView(layer.GetMainPath());

                        AddPannablePathToMapView(layer.GetControlPath());
                    }
                    else
                    {
                        ClearLayer(layer.GetMainPointLayer(), remove: true, forceRemove: true);

                        ClearLayer(layer.GetControlPointLayer(), remove: true, forceRemove: true);

                        RemovePathFromMapView(layer.GetMainPath());

                        RemovePathFromMapView(layer.GetControlPath());
                    }
                });
            }
            else if (l is SpecialPointLayer)
            {
                AddComplexLayer(l as SpecialPointLayer);
            }
        };

        layer.RequestRemoveLayer = l => this.ClearLayer(l, remove: true, forceRemove: true);

    }

    private async Task<Response<PolyBezierLayer>> GetBezier(Geometry decoration, VisualParameters decorationVisual)
    {
        //_bezierCancellationToken = new CancellationTokenSource();
        var cts = GetNewBezierToken();

        var tcs = new TaskCompletionSource<Response<PolyBezierLayer>>();

        cts.Token.Register(() =>
        {
            Interlocked.CompareExchange(ref _bezierCancellationToken, null, cts);

            tcs.TrySetCanceled();

            cts.Dispose();

            // deliberately false, unlike the drawing/select-point/editing/measure tokens: this
            // callback touches no visual tree and no layer, only thread safe state, so there is
            // nothing to marshal
        }, useSynchronizationContext: false);

        var drawingResult = await GetDrawingAsync(DrawMode.Polyline);

        if (!drawingResult.HasNotNullResult())
        {
            // Cancellation already handled via token; just return canceled response
            return Response<PolyBezierLayer>.CreateCanceled();
        }

        var polyline = drawingResult.Result.Points.Cast<sb.Point>().ToList();

        var layer = new PolyBezierLayer(polyline, this.viewTransform, decoration, decorationVisual);

        RegisterPolyBezierLayer(layer);

        layer.RequestFinishEditing = result =>
        {
            tcs.SetResult(ResponseFactory.Create<PolyBezierLayer>(result));
        };

        this.SetLayer(layer);

        this.AddPolyBezierLayer(layer);

        //if (!drawingResult.HasNotNullResult())
        //{
        //    _bezierCancellationToken.Cancel();
        //}
        //else
        //{
        //    var polyline = drawingResult.Result.Points.Cast<sb.Point>().ToList();

        //    PolyBezierLayer layer = new PolyBezierLayer(polyline, this.viewTransform, decoration, decorationVisual);

        //    RegisterPolyBezierLayer(layer);

        //    layer.RequestFinishEditing = r =>
        //    {
        //        tcs.SetResult(ResponseFactory.Create<PolyBezierLayer>(r));
        //    };

        //    this.SetLayer(layer);

        //    this.AddPolyBezierLayer(layer);
        //}

        return await tcs.Task;
    }

    public async Task<Response<PolyBezierLayer>> GetBezierAsync(Geometry? decoration = null, VisualParameters? decorationVisual = null)
    {
        try
        {

            // Cancel any ongoing bezier operation

            var oldToken = Interlocked.Exchange(ref _bezierCancellationToken, null);

            if (oldToken != null)
            {
                await oldToken.CancelAsync(); // stay on UI thread
                oldToken.Dispose();
            }

            //if (_bezierCancellationToken != null)
            //{
            //    _bezierCancellationToken.Cancel();
            //}

            this.Status = MapStatus.Drawing;

            var result = await GetBezier(decoration, decorationVisual);

            //this.Status = MapStatus.Idle;

            if (result.HasNotNullResult())
            {
                RemovePolyBezierLayer(result.Result);
            }

            return result;
        }
        catch (TaskCanceledException)
        {
            //this.Status = MapStatus.Idle;

            return Response<PolyBezierLayer>.CreateCanceled();
        }
        catch (Exception ex)
        {
            var token = Interlocked.Exchange(ref _bezierCancellationToken, null);

            token?.Dispose();

            throw;
        }
        finally
        {
            this.Status = MapStatus.Idle;
        }
    }

    public void CancelGetBezier()
    {
        var token = Interlocked.Exchange(ref _bezierCancellationToken, null);

        token?.Cancel();

        token?.Dispose();

        //if (_bezierCancellationToken != null)
        //{
        //    _bezierCancellationToken.Cancel();
        //}
    }

    #endregion

}