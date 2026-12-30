using System;
using MaptorIconKind = IRI.Maptor.Presentation.Wpf.Controls.MaptorIconKind;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Input;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Media.Imaging;
using System.Collections.ObjectModel;
using WpfPoint = System.Windows.Point;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Pdf;
using IRI.Maptor.Core.Ogc.Kml;
using IRI.Maptor.Core.Spatial.Model;
using IRI.Maptor.Core.Spatial.IO.Dxf;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Spatial.IO.Gpx;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Services;
using IRI.Maptor.Core.Common.Exceptions;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Spatial.Validation;
using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Spatial.GeoJsonFormat;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Persistence.Import;
using IRI.Maptor.Core.FileGdb;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Persistence.RasterDataSources;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;

using IRI.Maptor.Infrastructure.GdiPlus;
using IRI.Maptor.Infrastructure.Sqlite.MbTiles;

using IRI.Maptor.Presentation.Wpf.Events;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.Models.Legend;
using IRI.Maptor.Presentation.Wpf.Models.FileGdb;
using IRI.Maptor.Presentation.Wpf.Models.Print;
using IRI.Maptor.Presentation.Wpf.ViewModels.Map;
using IRI.Maptor.Presentation.Wpf.Controls.MapMarkers;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Cartography;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Infrastructure.Sqlite.GeoPackage;
using IRI.Maptor.Presentation.Wpf.ViewModels.CoordinateEditor;
using IRI.Maptor.Presentation.Wpf.ViewModels.Identify;

// Disambiguate: the GeoPackage namespace also declares a TileInfo; this file uses the Spatial one.
using TileInfo = IRI.Maptor.Core.Spatial.Model.TileInfo;
using IRI.Maptor.Presentation.Wpf.Models.Settings;
using IRI.Maptor.Presentation.Wpf.Localization;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Services;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Core.Models.Project;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf.Services.Project;
using IRI.Maptor.Presentation.Core.TileServices;

namespace IRI.Maptor.Presentation.Wpf.ViewModels;

public abstract class MapViewModelBase : ViewModelBase
{
    #region Settings

    public IHttpProtocol HttpClient { get; set; } = new HttpProtocol(null);

    public Action<ProxySettingsModel>? FireProxySettingsChanged;

    public Action<bool>? FireIsDoubleClickZoomEnabledChanged;
    public Action<bool>? FireIsMouseWheelZoomEnabledChanged;

    private ProxySettingsModel _proxySettings;
    public ProxySettingsModel ProxySettings
    {
        get { return _proxySettings; }
        protected set
        {
            if (_proxySettings != null)
                _proxySettings.PropertyChanged -= ProxySettings_OnProxyChanged;

            _proxySettings = value ?? new ProxySettingsModel(Core.Data.ProxySettings.Default);

            RaisePropertyChanged();

            HttpClient?.ConfigHttpClient(value);

            _proxySettings.OnProxyChanged -= ProxySettings_OnProxyChanged;
            _proxySettings.OnProxyChanged += ProxySettings_OnProxyChanged;
        }
    }


    private BaseMapSettingsModel _baseMapSettings;
    public BaseMapSettingsModel BaseMapSettings
    {
        get => _baseMapSettings;
        set
        {
            if (_baseMapSettings != null)
            {
                _baseMapSettings.OnOpacityChanged -= BaseMapSettings_OnOpacityChanged;
                _baseMapSettings.OnBaseMapUrlChanged -= BaseMapSettings_OnBaseMapUrlChanged;
            }

            _baseMapSettings = value ?? new BaseMapSettingsModel(Core.Data.BaseMapSettings.Default/*, UpdateBaseMapOpacity*/);

            RaisePropertyChanged();

            _baseMapSettings.OnOpacityChanged -= BaseMapSettings_OnOpacityChanged;
            _baseMapSettings.OnOpacityChanged += BaseMapSettings_OnOpacityChanged;

            _baseMapSettings.OnBaseMapUrlChanged -= BaseMapSettings_OnBaseMapUrlChanged;
            _baseMapSettings.OnBaseMapUrlChanged += BaseMapSettings_OnBaseMapUrlChanged;
        }
    }


    private MapSettingsModel _mapSettings;
    public MapSettingsModel MapSettings
    {
        get => _mapSettings;
        private set
        {
            if (_mapSettings != null)
            {
                _mapSettings.OnIsDoubleClickZoomEnabledChanged -= MapSettings_OnIsDoubleClickZoomEnabledChanged;
                _mapSettings.OnIsMouseWheelZoomEnabledChanged -= MapSettings_OnIsMouseWheelZoomEnabledChanged;
            }

            _mapSettings = value;

            RaisePropertyChanged();

            _mapSettings.OnIsDoubleClickZoomEnabledChanged -= MapSettings_OnIsDoubleClickZoomEnabledChanged;
            _mapSettings.OnIsDoubleClickZoomEnabledChanged += MapSettings_OnIsDoubleClickZoomEnabledChanged;

            _mapSettings.OnIsMouseWheelZoomEnabledChanged -= MapSettings_OnIsMouseWheelZoomEnabledChanged;
            _mapSettings.OnIsMouseWheelZoomEnabledChanged += MapSettings_OnIsMouseWheelZoomEnabledChanged;
        }
    }


    private GeneralSettingsModel _generalSettings;
    public GeneralSettingsModel GeneralSettings
    {
        get { return _generalSettings; }
        private set
        {
            if (_generalSettings is not null)
                _generalSettings.PropertyChanged -= ApplyLanguageOnSettingsChange;

            _generalSettings = value ?? new GeneralSettingsModel(Core.Data.GeneralSettings.Default);

            _generalSettings.PropertyChanged += ApplyLanguageOnSettingsChange;

            RaisePropertyChanged();
        }
    }

    // The one place a language change reaches the UI culture; the apps only persist the setting.
    private void ApplyLanguageOnSettingsChange(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GeneralSettingsModel.CurrentLanguage))
            Localization.LanguageItem.ApplyCulture(_generalSettings.CurrentLanguage);
    }

    private async void ProxySettings_OnProxyChanged(object? sender, EventArgs e)
    {
        HttpClient.ConfigHttpClient(this.ProxySettings);

        this.FireProxySettingsChanged?.Invoke(this.ProxySettings);

        await CheckNetAccess();
    }

    private void BaseMapSettings_OnBaseMapUrlChanged(object? sender, EventArgs e) => UpdateTilesServices();

    private void BaseMapSettings_OnOpacityChanged(object? sender, double e) => UpdateBaseMapOpacity(e);

    private void MapSettings_OnIsDoubleClickZoomEnabledChanged(object? sender, bool e) => FireIsDoubleClickZoomEnabledChanged?.Invoke(e);

    private void MapSettings_OnIsMouseWheelZoomEnabledChanged(object? sender, bool e) => FireIsMouseWheelZoomEnabledChanged?.Invoke(e);


    #endregion


    #region Properties


    private LanguageSelectorViewModel? _languageSelector;
    public LanguageSelectorViewModel? LanguageSelector
    {
        get { return _languageSelector; }
        set
        {
            _languageSelector = value;
            RaisePropertyChanged();
        }
    }


    public List<GoogleScale> GoogleScales => GoogleScale.GoogleScales;


    private GoogleScale _selectedGoogleScale;
    public GoogleScale SelectedGoogleScale
    {
        get { return _selectedGoogleScale; }
        set
        {
            _selectedGoogleScale = value;
            RaisePropertyChanged();
        }
    }


    public List<ScaleModel> StandardScales => ScaleModel.Scales;

    private MapExtentPanelViewModel _mapExtentPanel;
    public MapExtentPanelViewModel MapExtentPanel
    {
        get { return _mapExtentPanel; }
        set
        {
            _mapExtentPanel = value;
            RaisePropertyChanged();
        }
    }


    private bool _isMapExtentPanelShown;
    public bool IsMapExtentPanelShown
    {
        get { return _isMapExtentPanelShown; }
        set
        {
            if (_isMapExtentPanelShown == value)
                return;

            _isMapExtentPanelShown = value;
            RaisePropertyChanged();

            OnMapExtentPanelShownChanged(value);
        }
    }

    /// <summary>
    /// Called after <see cref="IsMapExtentPanelShown"/> changes. An application that shows several
    /// side panels one at a time overrides it to close the others when this one opens.
    /// </summary>
    protected virtual void OnMapExtentPanelShownChanged(bool isShown) { }


    private SketchBarViewModel _sketchBar;
    public SketchBarViewModel SketchBar
    {
        get { return _sketchBar; }
        set
        {
            _sketchBar = value;
            RaisePropertyChanged();
        }
    }


    private LegendViewModel _legendViewModel;
    public LegendViewModel LegendViewModel
    {
        get { return _legendViewModel; }
        set
        {
            _legendViewModel = value;
            RaisePropertyChanged();

            _legendViewModel?.UpdateLayerCounts(Layers ?? Enumerable.Empty<ILayer>());
        }
    }



    private CoordinatePanelViewModel _coordinatePanel;
    public CoordinatePanelViewModel CoordinatePanel
    {
        get { return _coordinatePanel; }
        set
        {
            _coordinatePanel = value;
            RaisePropertyChanged();
        }
    }

    /// <summary>The overview map of this map: the data context of an <c>OverviewMapView</c> placed over it.</summary>
    public OverviewMapViewModel OverviewMap { get; private set; }



    private EditableFeatureLayer? _currentEditingLayer;
    public EditableFeatureLayer? CurrentEditingLayer
    {
        get { return _currentEditingLayer; }
        set
        {
            _currentEditingLayer = value;
            RaisePropertyChanged();

            if (_currentEditingLayer != null)
            {
                _currentEditingLayer.RequestSelectedLocatableChanged = this.RequestSelectedLocatableChanged;
                //    (l, index) =>
                //{
                //    if (l is null)
                //        return;

                //    UpdateCurrentEditingPoint(new Point(l.X, l.Y));

                //    if (CurrentGeometryDetails is not null)
                //    {
                //        CurrentGeometryDetails.GeometryEditor.UpdateSelectedPoint(l, index);
                //    }
                //}; 
                _currentEditingLayer.RequestZoomToPoint = (p) =>
                {
                    //Zoom(WebMercatorUtility.GetGoogleMapScale(14), p);
                    ZoomToExtent(p.AsGeometry(SridHelper.WebMercator).GetBoundingBox(), isExactExtent: false, isNewExtent: true);
                };

                _currentEditingLayer.RequestZoomToGeometry = g =>
                {
                    ZoomToExtent(g.GetBoundingBox(), isExactExtent: false, isNewExtent: true);
                };

                _currentEditingLayer.RequestPanToPoint = p => PanTo(p, null);

                _currentEditingLayer.RequestGetCoordinateDisplayMode = () => this.SketchBar.SpatialReference;

                _currentEditingLayer.RequestGetMapSettings = () => this.MapSettings;

                _currentEditingLayer.RequestHasCapability = this.Capabilities.Has;
            }

        }
    }


    /// <summary>
    /// What the map's own user interface may offer the current user. Everything, until the application gives its
    /// rule (<see cref="MapCapabilities.SetRule"/>): the map itself knows no users or permissions. The user's
    /// simple interface (<see cref="IMapSettings.IsSimpleMode"/>) leaves the advanced ones out.
    /// </summary>
    public MapCapabilities Capabilities { get; }

    private GeometryDetailsViewModel _currentGeometryDetails;

    /// <summary>
    /// The geometry details of the current edit while they are open, else null. The map sets it; an application that
    /// shows them itself binds a GeometryDetailsPane to it (shown while it is not null), see
    /// MapViewer.ShowsGeometryDetailsWindow.
    /// </summary>
    public GeometryDetailsViewModel CurrentGeometryDetails
    {
        get { return _currentGeometryDetails; }
        set
        {
            if (ReferenceEquals(_currentGeometryDetails, value))
                return;

            _currentGeometryDetails = value;

            RaisePropertyChanged();

            // Set the actions to handle coordinate editor requests
            if (_currentGeometryDetails != null)
            {
                _currentGeometryDetails.RequestUpdateCurrentEditingPoint = UpdateCurrentEditingPoint;

                // Wire up zoom, pan, and copy actions
                _currentGeometryDetails.RequestZoomToPoint = (point) =>
                {
                    Zoom(WebMercatorUtility.GetGoogleMapScale(14), point);
                };

                _currentGeometryDetails.RequestZoomToGeometry = geometry =>
                {
                    if (geometry is null)
                        return;

                    ZoomToExtent(geometry.GetBoundingBox(), false, true);
                };

                _currentGeometryDetails.RequestPanToPoint = (point) =>
                {
                    RequestPanTo?.Invoke(point, null);
                };

                // a polygon, ring or part picked in the window's list: the map goes to it only when none of it is
                // in view, at the scale it is at
                _currentGeometryDetails.RequestBringIntoView = geometry =>
                {
                    var extent = geometry.GetBoundingBox();

                    if (!extent.IsValid() || extent.Intersects(CurrentExtent))
                        return;

                    RequestPanTo?.Invoke(extent.Center, null);
                };

                _currentGeometryDetails.RequestCopyCoordinate = (locatable, mode) =>
                {
                    //var geodetic = MapProjects.WebMercatorToGeodeticWgs84(locatable);
                    //System.Windows.Clipboard.SetDataObject($"{geodetic.X.ToString("n4")},{geodetic.Y.ToString("n4")}");

                    Point point = new(locatable.X, locatable.Y);

                    var options = CopyCoordinateOptions.Create(this.MapSettings.Clipboard_LatLongPrecision, this.MapSettings.Clipboard_XyPrecision);

                    ClipboardHelper.CopyToClipboard(point, mode, options, this.MapSettings.Clipboard_IsLatitudeFirst/*null, null, null, null*/);
                };
            }

            RaisePropertyChanged();
        }
    }


    private ObservableCollection<SelectedLayer> _selectedLayers = new ObservableCollection<SelectedLayer>();
    public ObservableCollection<SelectedLayer> SelectedLayers
    {
        get { return _selectedLayers; }
        set
        {
            _selectedLayers = value;
            RaisePropertyChanged();
        }
    }


    private SelectedLayer _currentLayer;
    public SelectedLayer CurrentLayer
    {
        get { return _currentLayer; }
        set
        {
            _currentLayer = value;
            RaisePropertyChanged();

            _ = ShowCurrentLayerOnMapAsync(value);
        }
    }

    /// <summary>
    /// The map shows the selection and the highlighted rows of the current attribute-table tab only: what
    /// the tab before drew is removed, also when the new tab draws no selection (a layer's full table).
    /// </summary>
    private async Task ShowCurrentLayerOnMapAsync(SelectedLayer? layer)
    {
        if (layer is null)
        {
            ClearLayer("__$selection", true);
            ClearLayer("__$highlight", true);
            return;
        }

        // clears the selection and the highlight, then draws the selection (nothing for an empty list)
        await ShowSelectedFeatures(
            layer.ShowSelectedOnMap ? layer.GetSelectedFeatures() : Enumerable.Empty<Feature<Point>>(),
            layer.AssociatedLayer?.DefaultSymbology?.StrokeThickness);

        if (ReferenceEquals(_currentLayer, layer))
            await layer.RefreshHighlightedFeaturesOnMap(layer.HighlightedFeatures);
    }



    private ObservableCollection<ILayer> _layers;
    public ObservableCollection<ILayer> Layers
    {
        get { return _layers; }
        set
        {
            // Unsubscribe from old collection
            if (_layers != null)
            {
                _layers.CollectionChanged -= Layers_CollectionChanged;
            }

            _layers = value;
            RaisePropertyChanged();

            // Subscribe to new collection
            if (_layers != null)
            {
                _layers.CollectionChanged += Layers_CollectionChanged;
            }

            // Update AllNonGroupLayers
            UpdateAllNonGroupLayers();

            LegendViewModel?.UpdateLayerCounts(_layers ?? Enumerable.Empty<ILayer>());
        }
    }


    private ObservableCollection<ILayer> _allNonGroupLayers = new ObservableCollection<ILayer>();
    public ObservableCollection<ILayer> AllNonGroupLayers => _allNonGroupLayers;

    public bool HasPendingChanges => AllNonGroupLayers.Any(l => l.HasPendingChanges);

    private void Layers_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        UpdateAllNonGroupLayers();

        // per-kind counts behind the legend's layer-type filter (kinds with no layer are disabled there)
        LegendViewModel?.UpdateLayerCounts(Layers);

        // A grid or the MGRS overlay can leave the map by the legend as well as by its ribbon
        // control, and the control has to notice: both are user-deletable group layers, and a
        // toggle that kept claiming "on" after the layer was deleted would then remove nothing on
        // the next click. Reconciled here rather than by subscribing from the view models, because
        // Layers is replaced wholesale when the map view attaches and a subscription would be left
        // on the old collection.
        _mapGrids?.OnLayersChanged();

        ReconcileMgrsGridLayer();

        var newItems = e.NewItems?.OfType<ILayer>()?.Where(l => /*l.ShowInToc && */l.CanReorderInToc) ?? Enumerable.Empty<ILayer>();

        var oldItems = e.OldItems?.OfType<ILayer>()?.Where(l => /*l.ShowInToc && */l.CanReorderInToc) ?? Enumerable.Empty<ILayer>();

        var affectedGroups = newItems.Concat(oldItems)
                                     .Select(layer => layer.TocGroup)
                                     .Distinct()
                                     .ToList();

        foreach (var group in affectedGroups)
        {
            UpdateLayerCanMoveUpDown(Layers, group);
        }
    }

    public void UpdateLayerCanMoveUpDown(IEnumerable<ILayer> layers, string tocGroup)
    {
        var orderedLayers = layers.Where(l => l.CanReorderInToc && l.TocGroup == tocGroup /*&& LegendViewModel.IsFilterPassed(l)*/)
                                    .OrderByDescending(l => l.TocOrder)
                                    .ToList();

        // index is tracked rather than looked up: IndexOf inside the loop made this quadratic,
        // and it runs once per layer added
        for (int index = 0; index < orderedLayers.Count; index++)
        {
            var item = orderedLayers[index];

            item.CanMoveLayerDown = index < orderedLayers.Count - 1;
            item.CanMoveLayerUp = index > 0;

            if (item.IsGroupLayer)
            {
                UpdateLayerCanMoveUpDown(item.SubLayers, tocGroup);
            }
        }
    }

    private void UpdateAllNonGroupLayers()
    {
        var newLayers = GetAllLayers(Layers);

        _allNonGroupLayers.Clear();

        foreach (var layer in newLayers)
        {
            _allNonGroupLayers.Add(layer);
        }

        RaisePropertyChanged(nameof(AllNonGroupLayers));
        RaisePropertyChanged(nameof(HasPendingChanges));
        RaiseMapAttributionChanged();
    }

    //LegendCommand.CreateZoomToExtentCommand(this, layer),
    //                LegendCommand.CreateSelectByDrawing<T>(this, (VectorLayer) layer),
    //                LegendCommand.CreateShowAttributeTable<T>(this, (VectorLayer) layer),
    //                LegendCommand.CreateClearSelected(this, (VectorLayer) layer),
    //                LegendCommand.CreateRemoveLayer(this, layer),

    private List<Func<MapViewModelBase, IFeatureTableCommand>> _defaultVectorLayerFeatureTableCommands = FeatureTableCommands.GetDefaultVectorLayerCommands/*<Feature<Point>>*/();
    public List<Func<MapViewModelBase, IFeatureTableCommand>> DefaultVectorLayerFeatureTableCommands
    {
        get { return _defaultVectorLayerFeatureTableCommands; }
        set
        {
            _defaultVectorLayerFeatureTableCommands = value;
            RaisePropertyChanged();
        }
    }


    //private List<Func<MapPresenter, ILayer, ILegendCommand>> _defaultVectorLayerCommands = LegendCommand.GetDefaultVectorLayerCommands<Feature<Point>>();

    //public List<Func<MapPresenter, ILayer, ILegendCommand>> DefaultVectorLayerCommands
    //{
    //    get { return _defaultVectorLayerCommands; }
    //    set { value = _defaultVectorLayerCommands; }
    //}

    public ILayer GetSelectedLayerInToc()
    {
        // not SingleOrDefault: it throws if two layers are ever selected at once
        return Layers.FirstOrDefault(l => l.IsSelectedInToc);
    }

    private ObservableCollection<DrawingItemLayer> _drawingItems = new ObservableCollection<DrawingItemLayer>();
    public ObservableCollection<DrawingItemLayer> DrawingItems
    {
        get { return _drawingItems; }
        set
        {
            _drawingItems = value;
            RaisePropertyChanged();
        }
    }


    private DrawingItemLayer? _SelectedDrawingItem;
    public DrawingItemLayer? SelectedDrawingItem
    {
        get { return _SelectedDrawingItem; }
        set
        {
            _SelectedDrawingItem = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(CanMoveDrawingItemDown));
            RaisePropertyChanged(nameof(CanMoveDrawingItemUp));
        }
    }


    private BoundingBox _printArea = BoundingBox.NaN;

    // in map coordinates. determines the area used for save as png
    public BoundingBox PrintArea
    {
        get { return _printArea; }
        set
        {
            _printArea = value;
            RaisePropertyChanged();
        }
    }


    private Point _currentPoint;
    public Point CurrentPoint
    {
        get { return _currentPoint; }
        set
        {
            _currentPoint = value;
            RaisePropertyChanged();
        }
    }


    //#region BaseMap Mode

    //private string _localNetworkBaseMapBaseUrl;
    //public string LocalNetworkBaseMapBaseUrl
    //{
    //    get { return _localNetworkBaseMapBaseUrl; }
    //    set
    //    {
    //        _localNetworkBaseMapBaseUrl = value;
    //        RaisePropertyChanged();

    //        UpdateTilesServices();
    //    }
    //}

    //private string _proxyAppBaseMapBaseUrl;
    //public string ProxyAppBaseMapBaseUrl
    //{
    //    get { return _proxyAppBaseMapBaseUrl; }
    //    set
    //    {
    //        _proxyAppBaseMapBaseUrl = value;
    //        RaisePropertyChanged();

    //        UpdateTilesServices();
    //    }
    //}



    //private TileMapProviderMode _selectedTileMapProviderMode = TileMapProviderMode.Internet;
    //public virtual TileMapProviderMode SelectedTileMapAccessMode
    //{
    //    get { return _selectedTileMapProviderMode; }
    //    set
    //    {
    //        _selectedTileMapProviderMode = value;
    //        RaisePropertyChanged();

    //        UpdateTilesServices();
    //    }
    //}

    private void UpdateTilesServices()
    {
        foreach (var item in this.MapProviders)
        {
            item.ChangeMode(BaseMapSettings.SelectedTileMapAccessMode, BaseMapSettings.LocalNetworkUrl, BaseMapSettings.ProxyAppUrl, BaseMapSettings.LocalNetworkTileLayout);
        }

        // Swapping the url strategies only affects tiles fetched from here on, so without this the
        // tiles already on screen survive the switch and the new mode looks like it did nothing.
        // Null until the view registers, which makes the call from InitializeSettings a no-op.
        RequestRefreshBaseMaps?.Invoke();
    }

    //#endregion

    private List<TileMapProvider> _mapProviders = new List<TileMapProvider>();
    public List<TileMapProvider> MapProviders
    {
        get { return _mapProviders; }
        set
        {
            _mapProviders = value;
            RaisePropertyChanged();
        }
    }

    private TileMapProvider? _selectedMapProvider;
    public TileMapProvider? SelectedMapProvider
    {
        get { return _selectedMapProvider; }
        set
        {
            _selectedMapProvider = value;
            RaisePropertyChanged();
            RaiseMapAttributionChanged();

            if (value != null)
                BaseMapSettings.InitialBaseMap = value.Type;

            _ = SetTileService(value, BaseMapSettings.BaseMapOpacity, BaseMapSettings.GetLocalFileName);
        }
    }


    private async Task ChangeBaseMap(string? mapProviderFullName)
    {
        try
        {
            var provider = MapProviders.FirstOrDefault(m => m.Is(mapProviderFullName));

            SetTileBaseMap(provider/*, BaseMapOpacity*/);
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
            //Debug.WriteLine("exception at ChangeBaseMapCommand: " + ex);
        }
    }

    public void SetTileBaseMap(TileMapProvider? provider)
    {
        if (provider is null)
            return;

        if (provider == SelectedMapProvider)
            return;

        if (!MapProviders.Contains(provider))
            throw new MaptorMapProviderNotAvailableException();

        SelectedMapProvider = provider;
    }

    private bool _doNotCheckInternet = false;
    public bool DoNotCheckInternet
    {
        get { return _doNotCheckInternet; }
        set
        {
            _doNotCheckInternet = value;
            RaisePropertyChanged();
        }
    }


    private bool? _isConnected = null;
    public bool IsConnected
    {
        get => _isConnected == true;
        set
        {
            if (_isConnected == value)
                return;

            _isConnected = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(IsDisconnected));

            RequestSetConnectedState?.Invoke(value);
        }
    }

    /// <summary>
    /// True only once a check has reported no connection. Unlike <c>!IsConnected</c>, it stays false
    /// while no check has finished yet, so a "not connected" banner bound to it does not flash at start-up.
    /// </summary>
    public bool IsDisconnected => _isConnected == false;


    private MapStatus _mapStatus;
    public MapStatus MapStatus
    {
        get { return _mapStatus; }
        set
        {
            if (_mapStatus == value)
                return;

            _mapStatus = value;
            RaisePropertyChanged();

            IsDrawMode = _mapStatus == MapStatus.Drawing;
            IsEditMode = _mapStatus == MapStatus.Editing;

            // Panel visibility is driven solely by ShowMapInfoPanel. Idle hides it; entering Editing
            // shows it (editing always uses the SketchBar — this also keeps it visible across a
            // Measure's Drawing -> Idle -> Editing transition, whose edit phase enters via RequestEdit
            // and would otherwise leave the panel hidden). Drawing is left to GetDrawingAsync, which
            // sets it per mode (false for Rectangle).
            if (_mapStatus == MapStatus.Idle)
                ShowMapInfoPanel = false;
            else if (_mapStatus == MapStatus.Editing)
                ShowMapInfoPanel = true;

            //switch (_mapStatus)
            //{
            //    case MapStatus.Drawing:
            //        IsDrawMode = true;
            //        IsEditMode = false;
            //        break;
            //    case MapStatus.Editing:
            //        IsEditMode = true;
            //        IsDrawMode = false;
            //        break;
            //    //case MapStatus.Measuring:
            //    //    this.IsMeasureMode = true;
            //    //    break;
            //    case MapStatus.Idle:
            //        IsDrawMode = false;
            //        IsEditMode = false;
            //        break;
            //    default:
            //        break;
            //}
        }
    }


    private MapAction _mapAction;
    public MapAction MapAction
    {
        get { return _mapAction; }
        set
        {
            this.UpdateMapCursor();

            if (_mapAction == value)
                return;

            var previous = _mapAction;

            _mapAction = value;

            RaisePropertyChanged();
            RaisePropertyChanged(nameof(IsZoomInMode));
            RaisePropertyChanged(nameof(IsZoomOutMode));
            RaisePropertyChanged(nameof(IsZoomInRectangleMode));
            RaisePropertyChanged(nameof(IsDrawPointMode));
            RaisePropertyChanged(nameof(IsDrawPolylineMode));
            RaisePropertyChanged(nameof(IsDrawPolygonMode));
            RaisePropertyChanged(nameof(IsDrawRectangleMode));
            RaisePropertyChanged(nameof(IsDrawTextMode));
            RaisePropertyChanged(nameof(IsIdentifyMode));

            //RaiseMapActionModeProperties();

            if (previous.IsDrawAction())
                StopDrawModeLoop();

            if (previous.IsIdentifyAction())
                StopIdentifyModeLoop();

            if (previous == MapAction.DrawText)
                StopTextModeLoop();

            if (value.IsDrawAction())
            {
                // Leaving an in-progress measure for a draw tool: tear the measure down first so its
                // inner drawing token/layer are gone before the new draw's GetDrawing runs. Otherwise
                // the stale measure drawing token's inline cancel callback nulls the freshly-created
                // drawingTcs, throwing NRE in GetDrawing. No-op when no measure is active. Running this
                // BEFORE StartDrawModeLoop — while _drawModeCts is still null — also keeps
                // CancelDrawing's no-points ExitDrawMode path from clobbering the new draw back to Pan.
                RequestCancelMeasure?.Invoke();

                StartDrawModeLoop(value);
            }

            if (value.IsIdentifyAction())
                StartIdentifyModeLoop();

            if (value == MapAction.DrawText)
                StartTextModeLoop();

            //else if (value == MapAction.Pan)
            //    RequestPan?.Invoke();

            //else if (value == MapAction.ZoomIn || value == MapAction.ZoomInRectangle)
            //    RequestEnableRectangleZoom?.Invoke();

            //else if (value == MapAction.ZoomOut || value == MapAction.ZoomOutRectangle)
            //    RequestEnableZoomOut?.Invoke();

        }
    }

    private CancellationTokenSource? _drawModeCts;

    //private void RaiseMapActionModeProperties()
    //{
    //    RaisePropertyChanged(nameof(IsPanMode));
    //    RaisePropertyChanged(nameof(IsZoomInMode));
    //    RaisePropertyChanged(nameof(IsZoomOutMode));
    //    RaisePropertyChanged(nameof(IsDrawPointMode));
    //    RaisePropertyChanged(nameof(IsDrawPolylineMode));
    //    RaisePropertyChanged(nameof(IsDrawPolygonMode));
    //    RaisePropertyChanged(nameof(IsDrawRectangleMode));
    //}


    private bool _isBusy;
    public bool IsBusy
    {
        get { return _isBusy; }
        set
        {
            //SetIsBusy(value);
            _isBusy = value;
            RaisePropertyChanged();
        }
    }


    /// <summary>
    /// Current web mercator scale for the whole map
    /// </summary>
    public double MapScale => RequestMapScale?.Invoke() ?? 1;

    //public double InverseMapScale => 1.0 / MapScale;


    /// <summary>
    /// The actual ground scale at the point (latitude effect applied on web mercator scale)
    /// </summary>
    private double _mapScale_CurrentPoint;
    public double MapScale_CurrentPoint
    {
        get { return _mapScale_CurrentPoint; }
        set
        {
            _mapScale_CurrentPoint = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(InverseMapScale_CurrentPoint));
        }
    }


    // ****************** NearestGoogleZoomLevel *************************
    public int NearestGoogleZoomLevel => WebMercatorUtility.GetZoomLevel(this.MapScale);

    /// <summary>
    /// The google zoom level tiles are requested at: <see cref="NearestGoogleZoomLevel"/> capped at
    /// <see cref="IMapSettings.MaxTileZoomLevel"/>, matching the live map so exports and thumbnails
    /// do not ask the provider for a level it has no imagery for. The readouts keep using the
    /// uncapped <see cref="NearestGoogleZoomLevel"/>.
    /// </summary>
    public int TileZoomLevel => Math.Min(NearestGoogleZoomLevel, MapSettings?.MaxTileZoomLevel ?? NearestGoogleZoomLevel);

    /// <summary>
    /// Web Mercator scale for the nearest google zoom level
    /// </summary>
    public double MapScale_NearestGoogleZoomLevel => WebMercatorUtility.CalculateMapScale(NearestGoogleZoomLevel, 0);


    /// <summary>
    /// The actual ground scale for nearest google zoom level at the point
    /// </summary>
    private double _mapScale_NearestGoogleZoomLevel_CurrentPoint;
    public double MapScale_NearestGoogleZoomLevel_CurrentPoint
    {
        get { return _mapScale_NearestGoogleZoomLevel_CurrentPoint; }
        set
        {
            _mapScale_NearestGoogleZoomLevel_CurrentPoint = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(InverseMapScale_NearestGoogleZoomLevel_CurrentPoint));
        }
    }


    // ********************************************************************


    /// <summary>
    /// The ground distance for 1 pixel on the screen
    /// </summary>
    private double _currentPointGroundResolution;
    public double CurrentPointGroundResolution
    {
        get { return _currentPointGroundResolution; }
        set
        {
            _currentPointGroundResolution = Math.Round(value, 2);
            RaisePropertyChanged();
        }
    }


    // ground scale
    //public double CurrentPointInverseNearestGoogleScale => Math.Round(1.0 / CurrentPointNearestGoogleScale, 2);

    public string InverseMapScale_CurrentPoint => $"1:{Math.Round(1.0 / MapScale_CurrentPoint, 0)}";

    public string InverseMapScale_NearestGoogleZoomLevel => $"1:{Math.Round(1.0 / MapScale_NearestGoogleZoomLevel, 0)}";

    public string InverseMapScale_NearestGoogleZoomLevel_CurrentPoint => $"1:{Math.Round(1.0 / MapScale_NearestGoogleZoomLevel_CurrentPoint, 0)}";

    /// <summary>
    /// Current web mercator inverse scale for the whole map
    /// </summary>
    public string InverseMapScale => $"1:{Math.Round(1.0 / MapScale, 0)}";


    public BoundingBox CurrentExtent => RequestCurrentExtent?.Invoke() ?? BoundingBoxes.Mercator_Iran;


    public double ActualWidth => RequestGetActualWidth?.Invoke() ?? 1;


    public double ActualHeight => RequestGetActualHeight?.Invoke() ?? 1;


    private bool _isDrawMode;
    public bool IsDrawMode
    {
        get { return _isDrawMode; }
        set
        {
            _isDrawMode = value;
            RaisePropertyChanged();
        }
    }


    private bool _isEditMode;
    public bool IsEditMode
    {
        get { return _isEditMode; }
        set
        {
            _isEditMode = value;
            RaisePropertyChanged();
        }
    }


    public bool IsZoomInMode
    {
        get => MapAction == MapAction.ZoomIn;
        set
        {
            if (value)
            {
                MapAction = MapAction.ZoomIn;
            }
            else if (MapAction == MapAction.ZoomIn)
            {
                MapAction = MapAction.Pan;
            }
        }
    }

    public bool IsZoomOutMode
    {
        get => MapAction == MapAction.ZoomOut;
        set
        {
            if (value)
            {
                MapAction = MapAction.ZoomOut;
            }
            else if (MapAction == MapAction.ZoomOut)
            {
                MapAction = MapAction.Pan;
            }
        }
    }

    public bool IsZoomInRectangleMode
    {
        get => MapAction == MapAction.ZoomInRectangle;
        set
        {
            if (value)
            {
                MapAction = MapAction.ZoomInRectangle;
            }
            else if (MapAction == MapAction.ZoomInRectangle)
            {
                MapAction = MapAction.Pan;
            }
        }
    }

    public bool IsDrawPointMode
    {
        get => MapAction == MapAction.DrawPoint;
        set
        {
            if (value)
            {
                MapAction = MapAction.DrawPoint;
            }
            else if (MapAction == MapAction.DrawPoint)
            {
                MapAction = MapAction.Pan;
            }
        }
    }

    public bool IsDrawPolylineMode
    {
        get => MapAction == MapAction.DrawPolyline;
        set
        {
            if (value)
            {
                MapAction = MapAction.DrawPolyline;
            }
            else if (MapAction == MapAction.DrawPolyline)
            {
                MapAction = MapAction.Pan;
            }
        }
    }

    public bool IsDrawPolygonMode
    {
        get => MapAction == MapAction.DrawPolygon;
        set
        {
            if (value)
            {
                MapAction = MapAction.DrawPolygon;
            }
            else if (MapAction == MapAction.DrawPolygon)
            {
                MapAction = MapAction.Pan;
            }
        }
    }

    public bool IsDrawRectangleMode
    {
        get => MapAction == MapAction.DrawRectangle;
        set
        {
            if (value)
            {
                MapAction = MapAction.DrawRectangle;
            }
            else if (MapAction == MapAction.DrawRectangle)
            {
                MapAction = MapAction.Pan;
            }
        }
    }

    public bool IsDrawTextMode
    {
        get => MapAction == MapAction.DrawText;
        set
        {
            if (value)
            {
                MapAction = MapAction.DrawText;
            }
            else if (MapAction == MapAction.DrawText)
            {
                MapAction = MapAction.Pan;
            }
        }
    }

    public bool IsIdentifyMode
    {
        get => MapAction == MapAction.Identify;
        set
        {
            if (value)
            {
                MapAction = MapAction.Identify;
            }
            else if (MapAction == MapAction.Identify)
            {
                MapAction = MapAction.Pan;
            }
        }
    }



    //public bool IsZoomInMode
    //{
    //    get { return MapAction == MapAction.ZoomIn || MapAction == MapAction.ZoomInRectangle; }
    //    set
    //    {
    //        if (value)
    //        {
    //            this.MapAction = MapAction.ZoomInRectangle;
    //            //EnableRectangleZoomIn();
    //        }

    //        RaisePropertyChanged();
    //    }
    //}


    //public bool IsZoomOutMode
    //{
    //    get { return MapAction == MapAction.ZoomOut || MapAction == MapAction.ZoomOutRectangle; }
    //    set
    //    {
    //        if (value)
    //        {
    //            //EnableZoomOut();
    //            this.MapAction = MapAction.ZoomOut;
    //        }

    //        RaisePropertyChanged();
    //    }
    //}


    private bool _showAttributeTable = false;
    public bool ShowAttributeTable
    {
        get { return _showAttributeTable; }
        set
        {
            _showAttributeTable = value;
            RaisePropertyChanged();
        }
    }

    private bool _showFeatureTablesOptions;
    public bool ShowFeatureTablesOptions
    {
        get { return _showFeatureTablesOptions; }
        set
        {
            _showFeatureTablesOptions = value;
            RaisePropertyChanged();
        }
    }


    private bool _showMapInfoPanel;
    public bool ShowMapInfoPanel
    {
        get { return _showMapInfoPanel; }
        set
        {
            _showMapInfoPanel = value;
            RaisePropertyChanged();
        }
    }



    private double _currentHeight;
    public double CurrentHeight
    {
        get { return _currentHeight; }
        set
        {
            _currentHeight = value;
            RaisePropertyChanged();
        }
    }


    #endregion


    #region Extent Manager

    // extents used for fast zoom to extent by users. such as provinces etc.
    private ObservableCollection<EnvelopeMarkupLabelTriple> _predefinedExtents = new ObservableCollection<EnvelopeMarkupLabelTriple>();
    public ObservableCollection<EnvelopeMarkupLabelTriple> PredefinedExtents
    {
        get { return _predefinedExtents; }
        set
        {
            _predefinedExtents = value;
            RaisePropertyChanged();
        }
    }

    public void RemovePredefinedExtent(Guid id)
    {
        if (id == Guid.Empty)
            return;

        var item = PredefinedExtents.FirstOrDefault(p => p.Id == id);

        if (item is null || !item.IsUserDefined)
            return;

        PredefinedExtents.Remove(item);
    }

    public List<BoundingBox> MapExtentHistory { get; set; } = new List<BoundingBox>();

    public bool NextExtentEnabled => CurrentExtentIndex > 0;

    public bool PreviousExtentEnabled => CurrentExtentIndex < MapExtentHistory.Count - 1;

    public int ExtentHistoryLength => MapExtentHistory.Count;

    public int MaxExtentHistoryLength = 31;

    private int _currentExtentIndex = 0;
    public int CurrentExtentIndex
    {
        get { return _currentExtentIndex; }
        set
        {
            _currentExtentIndex = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(PreviousExtentEnabled));
            RaisePropertyChanged(nameof(NextExtentEnabled));
        }
    }


    public void GoToPreviousExtent()
    {
        CurrentExtentIndex = Math.Min(MapExtentHistory.Count - 1, CurrentExtentIndex + 1);

        ZoomToExtent(MapExtentHistory[CurrentExtentIndex], isExactExtent: true, isNewExtent: false);
    }

    public void GoToNextExtent()
    {
        CurrentExtentIndex = Math.Max(0, CurrentExtentIndex - 1);

        ZoomToExtent(MapExtentHistory[CurrentExtentIndex], isExactExtent: true, isNewExtent: false);
    }

    #endregion

    public MapViewModelBase()
    {
        // asked every time: the settings object is replaced when the application loads its saved settings
        Capabilities = new MapCapabilities(() => MapSettings?.IsSimpleMode == true);

        //HttpClient?.ConfigHttpClient(null);

        _drawingItems.CollectionChanged += (sender, e) =>
        {
            RaisePropertyChanged(nameof(CanMoveDrawingItemDown));
            RaisePropertyChanged(nameof(CanMoveDrawingItemUp));

            UpdateDrawingItems();
        };

        //MapProviders = TileMapProviderFactory.GetDefault();

        MapExtentPanel = new MapExtentPanelViewModel(this);

        LegendViewModel = new LegendViewModel();

        LegendViewModel.RequestNotifyFilterChanged = () => UpdateLayerCanMoveUpDown(Layers, LegendViewModel.TocGroup);

        SketchBar = new SketchBarViewModel();

        SketchBar.CurrentEditingPoint = new NotifiablePoint(0, 0, param =>
          {
              if (CurrentEditingLayer == null)
              {
                  Debug.WriteLine($"Exception at map presenter. current editing layer is null!");
                  return;
              }

              if (SketchBar.CurrentWebMercatorEditingPoint.IsNaN())
                  return;

              CurrentEditingLayer.ChangeCurrentEditingPoint(SketchBar.CurrentWebMercatorEditingPoint);

              if (CurrentGeometryDetails is not null)
                  CurrentGeometryDetails.ChangeCurrentEditingPoint(SketchBar.CurrentWebMercatorEditingPoint);
          });

        CoordinatePanel = new CoordinatePanelViewModel();

        OverviewMap = new OverviewMapViewModel(this);

        // The user's choice of coordinate system goes to the settings, which the host saves off
        // their PropertyChanged. GeneralSettings is read at the time of the change because
        // InitializeSettings replaces it.
        CoordinatePanel.PreferredModeChanged += mode =>
        {
            if (GeneralSettings is not null && GeneralSettings.CoordinatePanel_DisplayMode != mode)
                GeneralSettings.CoordinatePanel_DisplayMode = mode;
        };

        RequestSelectedLocatableChanged = (l, index) =>
        {
            if (l is null)
                return;

            UpdateCurrentEditingPoint(new Point(l.X, l.Y));

            if (CurrentGeometryDetails is not null)
            {
                CurrentGeometryDetails.GeometryEditor.UpdateSelectedPoint(l, index);
            }
        };
    }

    public virtual void InitializeSettings(
        IProxySettings? proxySettings,
        IBaseMapSettings? baseMapSettings,
        IMapSettings? mapSettings,
        IGeneralSettings? generalSettings)
    {
        this.ProxySettings = new ProxySettingsModel(proxySettings ?? Core.Data.ProxySettings.Default);

        this.BaseMapSettings = new BaseMapSettingsModel(baseMapSettings ?? Core.Data.BaseMapSettings.Default);

        this.MapSettings = new MapSettingsModel(mapSettings ?? Core.Data.MapSettings.Default);

        // The coordinate panel shows a position with the decimals it is copied with.
        this.MapSettings.PropertyChanged += (sender, e) =>
        {
            if (e.PropertyName is nameof(IMapSettings.Clipboard_LatLongPrecision) or nameof(IMapSettings.Clipboard_XyPrecision)
                && ReferenceEquals(sender, this.MapSettings))
            {
                this.CoordinatePanel.SetPrecision(this.MapSettings.Clipboard_LatLongPrecision, this.MapSettings.Clipboard_XyPrecision);
            }

            // The border is part of each tile's picture on the map: drawn again to show or hide it.
            if (e.PropertyName == nameof(IMapSettings.ShowTileBorder) && ReferenceEquals(sender, this.MapSettings))
                RefreshBaseMaps();

            // How the grids are drawn.
            if (e.PropertyName?.StartsWith("Grid_", StringComparison.Ordinal) == true && ReferenceEquals(sender, this.MapSettings))
                MapGrids.ApplySettings(this.MapSettings);

            // The simple interface leaves the advanced capabilities out.
            if (e.PropertyName == nameof(IMapSettings.IsSimpleMode) && ReferenceEquals(sender, this.MapSettings))
                Capabilities.Refresh();
        };

        // these settings may bring another interface mode
        Capabilities.Refresh();

        MapGrids.ApplySettings(this.MapSettings);

        this.CoordinatePanel.SetPrecision(this.MapSettings.Clipboard_LatLongPrecision, this.MapSettings.Clipboard_XyPrecision);

        this.GeneralSettings = new GeneralSettingsModel(generalSettings ?? Core.Data.GeneralSettings.Default);

        // The coordinate system picked last time. A host may add its extra systems after this
        // call: the panel switches to the stored one as soon as it is offered.
        this.CoordinatePanel.PreferredMode = this.GeneralSettings.CoordinatePanel_DisplayMode;

        this.MapProviders = BaseMapSettings.MapProviders;

        this.SelectedMapProvider = this.MapProviders?.FirstOrDefault(m => m.Type == BaseMapSettings.InitialBaseMap);

        this.LanguageSelector = new LanguageSelectorViewModel(
            this.GeneralSettings.AvailableLanguages,
            languageItem => { this.GeneralSettings.CurrentLanguage = languageItem.LanguageType; });

        this.UpdateTilesServices();
    }

    public virtual Task InitializeAsync() => Task.CompletedTask;

    public virtual void Initialize(
        IDialogService dialogService,
        Action<Point> requestShowGoToView,
        Action<ILayer> requestShowSymbologyView,
        Action<ILayer> requestShowLayerSettingsView)
    {
        this.DialogService = dialogService;

        this.RequestShowGoToView = requestShowGoToView;

        this.RequestShowSymbologyView = requestShowSymbologyView;

        this.RequestShowLayerSettingsView = requestShowLayerSettingsView;

        //this.RequestClearAll = this.ClearAll;

        //this.SetMapCursorSet1();

        //this.RegisterMapOptions();

        //this.IsPanMode = true; 
    }

    #region Actions & Funcs

    public Action RequestPrint;

    //public Func<BoundingBox, int, int, Task<List<DrawingVisual>>> RequestGetAsDrawingVisual;

    //public Func<BoundingBox, int, int, Task<BitmapSource?>> RequestCaptureThumbnailAsync;

    public Func<List<ILayer>> RequestGetOrderedLayers;

    public Action<MapAction, Cursor> RequestSetDefaultCursor;

    public Action<IReadOnlyDictionary<MapAction, Cursor>>? RequestApplyCursorSet;

    public Action<IReadOnlyDictionary<MapExtraCursor, Cursor>>? RequestApplyExtraCursorSet;

    public Action RequestUpdateMapCursor;

    public Func<double> RequestGetActualWidth;

    public Func<double> RequestGetActualHeight;

    public Action<MapViewModelBase> RegisterAction;

    public Action<bool> RequestSetConnectedState;

    public Action RequestRefreshBaseMaps;

    public Action<TileMapProvider, bool, string, bool, Func<TileInfo, string>, double> RequestSetTileService;

    public Func<double> RequestMapScale;

    //public Func<double> RequestCurrentPointScale;
    //public Func<double> RequestCurrentPointScale2;

    //public Func<double> RequestCurrentPointGroundResolution;

    //public Func<int> RequestCurrentZoomLevel;

    public Func<BoundingBox> RequestCurrentExtent;

    public Action<bool> RequestRefresh;

    public Action<ILayer> RequestRefreshLayerVisibility;

    public Action RequestIranExtent;

    public Action RequestFullExtent;

    public Action<double> RequestZoomToScale;

    /// <summary>Wheel-style zoom in/out at the center of the map view (see <see cref="ZoomInAtCenterCommand"/>).</summary>
    public Action<bool> RequestZoomAtViewCenter;

    public Action<Point, double> RequestZoomToPoint;

    public Action<int, Point, Action, bool> RequestZoomAndCenterToGoogleZoomLevel;

    //public Action<int> RequestZoomToGoogleZoomLevel;

    //  bool isExactExtent, bool isNewExtent
    public Action<BoundingBox, bool, bool, Action?> RequestZoomToExtent;

    public Action<Geometry<Point>> RequestZoomToFeature;

    public Action<Geometry<Point>?, Geometry<Point>?>? RequestShowGeometryComparison;

    public Action? RequestClearGeometryComparison;

    public Action<Feature<Point>, List<Field>?>? RequestShowFeatureChangesDialog;

    /// <summary>
    /// Asked after every identify click with the (already refreshed) results view model;
    /// the host shows its modeless results window or leaves the open one alone.
    /// </summary>
    public Action<IdentifyResultsViewModel>? RequestShowIdentifyResults;

    //public Action RequestEnableRectangleZoom;

    //public Action RequestEnableZoomOut;

    //public Action RequestPan;

    public Action<Point, Action?> RequestPanTo;

    //public Action<int, Point, Action, bool> RequestZoomToLevelAndCenter;

    public Action<MapOptionsEventArgs<System.Windows.FrameworkElement>> RequestRegisterMapOptions;

    public Action RequestUnregisterMapOptions;

    public Action RequestRemoveMapOptions;


    public Action RequestCopyCurrentLocationToClipboard;

    //public Action<ILayer, int> RequestChangeLayerZIndex;


    //presenter.RequestRemoveLayer = (layer, forceRemove) =>
    //{
    //   this.ClearLayer(layer, true, forceRemove);
    //};

    //presenter.RequestRemoveLayerByName = (i) =>
    //{
    //   this.ClearLayer(i, true);
    //};

    //public Action<ILayer, bool> RequestRemoveLayer;

    //public Action<string> RequestRemoveLayerByName;

    //public Action<LayerType, bool> RequestClearLayerByType;

    //public Action<string, bool> RequestClearLayerByName;

    public Action<ILayer, bool, bool, bool> RequestClearLayer;

    public Action<Predicate<ILayer>, bool, bool, bool> RequestClearLayerByCriteria;

    public Action<Predicate<LayerTag>, bool, bool, bool> RequestClearLayerByTag;

    public Action RequestRemovePolyBezierLayers;



    public Action<List<Point>> RequestFlashPoints;

    public Action<Point> RequestFlashPoint;


    public Func<string, List<Geometry<Point>>, VisualParameters, Task>? RequestSelectGeometries;

    public Func<string, List<Geometry<Point>>, VisualParameters, Task>? RequestAddGeometries;

    public Func<string, List<Geometry<Point>>, VisualParameters, Task>? RequestHighlightGeometries;

    public Action<SpecialPointLayer> RequestAddSpecialPointLayer;

    public Action<ILayer> RequestSetLayer;

    public Action<ILayer> RequestRemoveLayer;

    //public Action<string> RequestRemoveLayerByName;

    public Action<ILayer> RequestAddLayer;

    /// <summary>
    /// Optional. When set, passed to LayerManager for LoadAsync when adding layers. Used to cancel loads on sign out.
    /// </summary>
    public CancellationToken LoadCancellationToken { get; set; }

    public Func<Geometry<Point>, Geometry<Point>> RequestTransformScreenGeometryToWebMercatorGeometry;

    public Action<string, List<Point>, Geometry, bool, VisualParameters> RequestAddPolyBezier;

    public Func<DrawMode, bool, Task<Response<Geometry<Point>>>> RequestGetDrawingAsync;

    public Func<Task<Response<Point>>>? RequestSelectPointAsync;

    public Action? RequestCancelSelectPoint;

    //public Action RequestClearAll;

    public Action RequestCancelNewDrawing;

    public Action RequestFinishDrawingPart;

    public Action RequestFinishNewDrawing;

    private bool _canFinishNewDrawing;
    /// <summary>
    /// True when the in-progress geometry is valid enough to finish the whole drawing.
    /// Pushed from the view (MapViewer) whenever the confirmed vertices change.
    /// </summary>
    public bool CanFinishNewDrawing
    {
        get => _canFinishNewDrawing;
        set
        {
            if (_canFinishNewDrawing == value)
                return;

            _canFinishNewDrawing = value;
            RaisePropertyChanged();
            FinishNewDrawingCommand.RaiseCanExecuteChanged();
        }
    }

    private bool _canFinishDrawingPart;
    /// <summary>
    /// True when the current part is valid enough to close it and start a new part.
    /// Pushed from the view (MapViewer) whenever the confirmed vertices change.
    /// </summary>
    public bool CanFinishDrawingPart
    {
        get => _canFinishDrawingPart;
        set
        {
            if (_canFinishDrawingPart == value)
                return;

            _canFinishDrawingPart = value;
            RaisePropertyChanged();
            FinishNewDrawingPartCommand.RaiseCanExecuteChanged();
        }
    }

    public Action RequestCancelEdit;

    public Action RequestFinishEdit;

    public Action OnRequestShowAboutMe;

    public Func<DrawMode, /*EditableFeatureLayerOptions, EditableFeatureLayerOptions, */Action, Task<Response<Geometry<Point>>>> RequestMeasure;

    public Action RequestCancelMeasure;

    public Action<Point> RequestShowGoToView;

    /// <summary>
    /// Opens the MGRS panel. Assigned after <see cref="Initialize"/> rather than through it, so
    /// that adding it did not change a signature every application presenter overrides.
    /// </summary>
    public Action? RequestShowMgrsGoToView;

    public Action<ILayer> RequestShowSymbologyView;

    public Action<ILayer> RequestShowLayerSettingsView;

    public Action<IPoint> RequestAddPointToNewDrawing;

    public Action<ILayer>? RequestUpdateZIndex;

    /// <summary>
    /// Applies the given layers' current ZIndex to their canvas elements in a single pass.
    /// Prefer this over several <see cref="RequestUpdateZIndex"/> calls: each of those
    /// scans every canvas child (all tiles included) once per layer.
    /// </summary>
    public Action<IEnumerable<ILayer>>? RequestUpdateZIndexes;

    /// <summary>
    /// Re-derives every layer's ZIndex from its current TocOrder and pushes it to the canvas.
    /// Used when TocOrder is assigned directly instead of through a move up/down,
    /// e.g. when restoring layer order from a project file.
    /// </summary>
    public Action? RequestRearrangeLayerOrders;


    public Action<Locateable?, int> RequestSelectedLocatableChanged;


    public Func<Geometry<Point>, /*EditableFeatureLayerOptions, */Task<Response<Geometry<Point>>>> RequestEdit;

    public Func<Geometry, VisualParameters, Task<Response<PolyBezierLayer>>> RequestGetBezier;


    //public Func<Point, IdentifyOptions, ObservableCollection<FeatureSet<Point>>> RequestIdentify;

    //public Func<string, ObservableCollection<FeatureSet<Point>>> RequestSearch;

    public Func<Task<Response<Point>>> RequestGetPoint;

    public Func<Matrix> RequestGetMapToScreenMatrix;

    public Func<Matrix?> RequestGetScreenToMapMatrix;

    public Func<double, double> RequestMapDistanceToScreenDistance;

    public Func<double, double> RequestScreenDistanceMapDistance;


    #endregion


    public Func<Point, Point> CreateMapToScreenFunc()
    {
        var matrix = RequestGetMapToScreenMatrix?.Invoke();

        return CreateMapFunc(matrix);
        //var m11 = matrix.Value.M11;
        //var m12 = matrix.Value.M12;
        //var m21 = matrix.Value.M21;
        //var m22 = matrix.Value.M22;

        //return p => new Point(m11 * p.X + m12 * p.Y + matrix.Value.OffsetX, m21 * p.X + m22 * p.Y + matrix.Value.OffsetY);
    }

    public Func<Point, Point> CreateScreenToMapFunc()
    {
        var matrix = RequestGetScreenToMapMatrix?.Invoke();

        return CreateMapFunc(matrix);
    }

    private Func<Point, Point> CreateMapFunc(Matrix? matrix)
    {

        var m11 = matrix.Value.M11;
        var m12 = matrix.Value.M12;
        var m21 = matrix.Value.M21;
        var m22 = matrix.Value.M22;

        return p => new Point(m11 * p.X + m12 * p.Y + matrix.Value.OffsetX, m21 * p.X + m22 * p.Y + matrix.Value.OffsetY);
    }

    //*****************************************Map Providers & TileServices***********************************************
    #region Map Providers & TileServices            



    public void RemoveAllTileServices()
    {
        Clear(l => l.Type == LayerType.BaseMap, true, true);

        RefreshBaseMaps();
    }

    public void RefreshBaseMaps()
    {
        RequestRefreshBaseMaps?.Invoke();
    }

    public void AddProvider(TileMapProvider mapProvider)
    {
        //var nameInUpper = mapProviderFullName?.Provider?.EnglishTitle?.ToUpper();

        if (!MapProviders.Any(m => m == mapProvider))
        {
            MapProviders.Add(mapProvider);

            //this.MapProviders.Add(nameInUpper, t =>
            //{
            //    mapProvider.TileType = t;

            //    return mapProvider;
            //});
        }
    }

    /// <summary>
    /// The entries the data catalog dialog offers: the catalog shipped with the library. Apps override this to offer
    /// their own list.
    /// </summary>
    protected virtual IReadOnlyList<Core.DataCatalog.DataCatalogEntry> GetDataCatalogEntries() => Core.DataCatalog.DataCatalog.LoadBuiltIn();

    /// <summary>
    /// The folder the files downloaded from the data catalog are kept in: <c>%LOCALAPPDATA%\Maptor\DataLibrary</c>, per
    /// user and shared by the Maptor applications. Apps override this to keep them elsewhere.
    /// </summary>
    protected virtual string GetDataLibraryFolder() => Core.DataCatalog.LocalDataLibrary.DefaultRootFolder;

    /// <summary>
    /// The client the data catalog downloads with: through the proxy of <see cref="ProxySettings"/> when one is set,
    /// and without a time limit (a download ends when it is whole or cancelled).
    /// </summary>
    protected virtual System.Net.Http.HttpClient CreateDownloadHttpClient()
    {
        var proxy = ProxySettings?.GetProxy();

        var handler = new System.Net.Http.HttpClientHandler { Proxy = proxy?.Address != null ? proxy : null, UseProxy = proxy?.Address != null };

        var client = new System.Net.Http.HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };

        client.DefaultRequestHeaders.UserAgent.ParseAdd("Maptor-DataCatalog/1.0");

        return client;
    }

    /// <summary>
    /// Shows the data catalog and puts what the user picked on the map: a built-in base map as the base map, a
    /// downloaded file through "add data from file". The dialog offers the web page of the other entries.
    /// </summary>
    public virtual async Task ShowDataCatalog(object owner)
    {
        try
        {
            Dialogs.DataCatalogDialogViewModel.DataCatalogDialogResult? result;

            // the client lives as long as the dialog: its downloads end when the dialog closes
            using (var client = CreateDownloadHttpClient())
            {
                var viewModel = new Dialogs.DataCatalogDialogViewModel(
                    GetDataCatalogEntries(),
                    new Core.DataCatalog.LocalDataLibrary(GetDataLibraryFolder()),
                    new Core.DataCatalog.FileDownloader(client));

                result = await DialogService.ShowDataCatalogAsync(viewModel, owner);
            }

            if (result is null)
                return;

            if (result.FilePath is not null && result.Download is { IsFeed: true } feed)
                await AddDataFeed(result.Entry, feed, result.FilePath);

            // the catalog's files are offered by the application, so its size limit for picked files is not applied
            else if (result.FilePath is not null)
                await AddDataFromFile(result.FilePath, owner, ignoreSizeLimit: true);

            else if (result.Entry.BaseMap is { } baseMap)
                AddAndSelectBaseMap(baseMap);

            else if (result.Entry.Tiles is not null)
                SelectCatalogBaseMap(result.Entry.Id);
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
    }

    private readonly List<DataFeedRefresher> _dataFeedRefreshers = new();

    /// <summary>
    /// Puts a feed of the data catalog on the map as a layer that keeps itself current: it shows the copy in
    /// <paramref name="filePath"/> at once, and a <see cref="DataFeedRefresher"/> fetches the feed again every
    /// <see cref="Core.DataCatalog.DataCatalogDownload.RefreshMinutes"/> for as long as the layer is on the map.
    /// </summary>
    private async Task AddDataFeed(Core.DataCatalog.DataCatalogEntry entry, Core.DataCatalog.DataCatalogDownload feed, string filePath, string? layerName = null)
    {
        try
        {
            IsBusy = true;

            var dataSource = await GeoJsonFeedDataSource.CreateFromFileAsync(filePath);

            // a project gives the name the layer was saved under, whatever the language was then
            if (string.IsNullOrWhiteSpace(layerName))
                layerName = $"{entry.Title}: {feed.GetTitle(LocalizationManager.Instance.CurrentCulture)}";

            var layer = new VectorLayer(layerName, dataSource,
                [SimpleSymbolizer.Create(null, BrushHelper.PickBrush(), 3, 1)],
                LayerType.VectorLayer,
                RenderMode.Default,
                RasterizationMethod.GdiPlus,
                ScaleInterval.All,
                LegendViewModel.DefaultTocGroup)
            {
                IsSearchable = true
            };

            AddLayer(layer);

            _dataFeedRefreshers.RemoveAll(r => r.IsDisposed);

            var refresher = new DataFeedRefresher(
                dataSource, entry, feed,
                new Core.DataCatalog.LocalDataLibrary(GetDataLibraryFolder()),
                CreateDownloadHttpClient(),
                isOnMap: () => GetAllLayers(Layers).Any(l => ReferenceEquals(l, layer)),
                // the same in-place redraw as MapClockBinding: the layer keeps its place and its style
                redraw: () =>
                {
                    ClearLayer(layer, remove: false);

                    AddLayer(layer);
                });

            _dataFeedRefreshers.Add(refresher);

            refresher.Start();
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Makes <paramref name="baseMap"/> the base map, adding it to the offered base maps first when it is not among
    /// them. The added base map lasts until the application closes.
    /// </summary>
    private void AddAndSelectBaseMap(BaseMapType baseMap)
    {
        var provider = MapProviders.FirstOrDefault(m => m.Type == baseMap);

        if (provider is null)
        {
            provider = TileMapProviderFactory.GetAll().FirstOrDefault(m => m.Type == baseMap);

            if (provider is null)
                throw new MaptorMapProviderNotAvailableException();

            // the same access mode (internet, local network, proxy) as the base maps already offered
            provider.ChangeMode(BaseMapSettings.SelectedTileMapAccessMode, BaseMapSettings.LocalNetworkUrl, BaseMapSettings.ProxyAppUrl, BaseMapSettings.LocalNetworkTileLayout);

            // a new list, not Add: the base map pickers are bound to the list and only see a new one
            MapProviders = new List<TileMapProvider>(MapProviders) { provider };
        }

        SetTileBaseMap(provider);
    }

    /// <summary>
    /// Puts a feed of the data catalog on the map by its ids, for a project that is being opened. When this computer
    /// has no copy of the feed yet, one is downloaded first. False when the catalog has no such feed or no copy could
    /// be had; nothing is shown then.
    /// </summary>
    public async Task<bool> AddDataFeedFromCatalog(string entryId, string downloadId, string? layerName = null)
    {
        var entry = GetDataCatalogEntries().FirstOrDefault(e => e.Id == entryId);

        var feed = entry?.Downloads.FirstOrDefault(d => d.Id == downloadId && d.IsFeed);

        if (entry is null || feed is null)
            return false;

        try
        {
            var library = new Core.DataCatalog.LocalDataLibrary(GetDataLibraryFolder());

            var copy = library.Find(entry, feed);

            if (copy is null)
            {
                using var client = CreateDownloadHttpClient();

                var incoming = library.GetIncomingFile(entry, feed);

                await new Core.DataCatalog.FileDownloader(client).DownloadAsync(feed.Url, incoming, null, DataFeedRefresher.MaxFeedBytes);

                copy = await Task.Run(() => library.Add(entry, feed, incoming));
            }

            var layersBefore = GetAllLayers(Layers).Count;

            await AddDataFeed(entry, feed, copy.Path, layerName);

            return GetAllLayers(Layers).Count > layersBefore;
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or IOException or InvalidDataException or ArgumentException or TaskCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// The catalog ids of the feed <paramref name="dataSource"/> is kept current from, or null when it is not the
    /// data source of a feed layer.
    /// </summary>
    public Core.Models.Project.CatalogFeedReference? GetCatalogFeedOf(IDataSource? dataSource)
    {
        var refresher = _dataFeedRefreshers.FirstOrDefault(r => !r.IsDisposed && ReferenceEquals(r.Source, dataSource));

        return refresher is null
            ? null
            : new Core.Models.Project.CatalogFeedReference { EntryId = refresher.Entry.Id, DownloadId = refresher.Feed.Id };
    }

    /// <summary>
    /// The credit line the map owes to the data catalog sources on it: the base map's, then those of the layers
    /// whose file is in the data library (downloaded files and feeds), each once. Empty when nothing on the map
    /// comes from the catalog. Shown on the map and printed on the PDF sheet.
    /// </summary>
    public string MapAttribution
    {
        get
        {
            try
            {
                var entries = GetDataCatalogEntries();

                var library = new Core.DataCatalog.LocalDataLibrary(GetDataLibraryFolder());

                var onMap = new List<Core.DataCatalog.DataCatalogEntry?>();

                if (SelectedMapProvider is { } baseMap)
                    onMap.Add(Core.DataCatalog.DataCatalogBaseMaps.FindEntry(entries, baseMap));

                foreach (var layer in GetAllLayers(Layers))
                {
                    var entryId = library.FindEntryIdOf((layer.DataSource?.Location as IRI.Maptor.Core.Persistence.Model.FileLocation)?.Path);

                    if (entryId is not null)
                        onMap.Add(entries.FirstOrDefault(e => e.Id == entryId));
                }

                return Core.DataCatalog.DataCatalogAttribution.Build(onMap);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or System.Text.Json.JsonException)
            {
                // a credit line must never stop the map
                return string.Empty;
            }
        }
    }

    public bool HasMapAttribution => MapAttribution.Length > 0;

    private void RaiseMapAttributionChanged()
    {
        RaisePropertyChanged(nameof(MapAttribution));
        RaisePropertyChanged(nameof(HasMapAttribution));
    }

    /// <summary>The data catalog id of <paramref name="provider"/>, or null when it is not one of the catalog's base maps.</summary>
    public string? GetCatalogIdOfBaseMap(TileMapProvider? provider) =>
        provider is null ? null : Core.DataCatalog.DataCatalogBaseMaps.FindEntry(GetDataCatalogEntries(), provider)?.Id;

    /// <summary>
    /// Makes the base map of a catalog entry the base map, adding it to the offered base maps when needed. False
    /// when the catalog has no such entry or the entry is not a base map; the base map then stays as it is.
    /// </summary>
    public bool SelectCatalogBaseMap(string? entryId)
    {
        var entry = GetDataCatalogEntries().FirstOrDefault(e => e.Id == entryId);

        if (entry?.BaseMap is { } baseMap)
        {
            AddAndSelectBaseMap(baseMap);

            return true;
        }

        if (entry is not null && Core.DataCatalog.DataCatalogBaseMaps.CreateTemplateProvider(entry) is { } provider)
        {
            AddAndSelectBaseMap(provider);

            return true;
        }

        return false;
    }

    /// <summary>
    /// Makes a base map that is not built in the base map, adding it to the offered base maps first when no base map
    /// of the same name is among them (then that one is selected and <paramref name="provider"/> is not used).
    /// </summary>
    private void AddAndSelectBaseMap(TemplateTileMapProvider provider)
    {
        var existing = MapProviders.FirstOrDefault(m => m.Is(provider.FullName));

        if (existing is null)
        {
            provider.ChangeMode(BaseMapSettings.SelectedTileMapAccessMode, BaseMapSettings.LocalNetworkUrl, BaseMapSettings.ProxyAppUrl, BaseMapSettings.LocalNetworkTileLayout);

            MapProviders = new List<TileMapProvider>(MapProviders) { provider };
        }

        SetTileBaseMap(existing ?? provider);
    }

    public void RemoveAllProviders()
    {
        MapProviders = new List<TileMapProvider>();

        RemoveAllTileServices();
    }

    //public void RemoveProvider(string name)
    //{
    //    var nameInUpper = name?.ToUpper();

    //    if (MapProviders.ContainsKey(nameInUpper))
    //    {
    //        this.MapProviders.Remove(nameInUpper);
    //    }
    //}


    public async Task SetTileService(TileMapProvider baseMap, double opacity, Func<TileInfo, string> getLocalFileName)
    {
        //98.01.18
        //if (MapProviders.ContainsKey(baseMap.ProviderName))
        //{
        //    this.MapProviders.Add(baseMap.ProviderName, t => { baseMap.TileType = t; return baseMap; });
        //}

        if (!IsConnected)
        {
            await CheckNetAccess();
        }

        RequestSetTileService?.Invoke(baseMap, BaseMapSettings.IsBaseMapCacheEnabled, BaseMapSettings.BaseMapCacheDirectory, !IsConnected, getLocalFileName, opacity);
    }

    #endregion


    //*****************************************Selected Layers & Select Geometries & DrawGeometries & Identify & FlashPoints ******************
    #region Selected Layers & Select/Draw Geometries & Identify & FlashPoints 

    public async Task AddSelectedLayer(SelectedLayer selectedLayer)
    {
        if (selectedLayer is null)
            return;

        // One source: the rows of a tab are the data source's own feature objects, whoever built the tab (a
        // server search hands over new objects). Only those can be edited, deleted and saved, and only those
        // are what the map draws. A server-paged tab gets its rows from the source already.
        if (!selectedLayer.IsServerPaged &&
            selectedLayer.Features is { Count: > 0 } rows &&
            selectedLayer.AssociatedLayer?.DataSource is IEditableVectorDataSource rowSource)
        {
            var own = await rowSource.GetOwnFeaturesAsync(rows);

            if (!own.SequenceEqual(rows))
                selectedLayer.Features = new ObservableCollection<Feature<Point>>(own);
        }

        selectedLayer.AssociatedLayer.NumberOfSelectedFeatures = selectedLayer.CountOfSelectedFeatures;

        var existingLayer = SelectedLayers?.SingleOrDefault(l => l.Id == selectedLayer?.Id);

        if (existingLayer == null)
        {
            selectedLayer.RequestFeaturesChangedAsync = ShowSelectedFeatures;

            selectedLayer.RequestHighlightFeaturesChangedAsync = ShowHighlightedFeatures;

            selectedLayer.RequestFlashSinglePoint = FlashHighlightedFeatures;

            selectedLayer.RequestZoomTo = (features, callback) =>
            {
                var extent = BoundingBox.GetMergedBoundingBox(features.Select(f => f.TheGeometry.GetBoundingBox()));

                ZoomToExtent(extent, false, true, callback);
            };

            selectedLayer.RequestRemoveSelectedLayer = () => RemoveSelectedLayer(selectedLayer);

            selectedLayer.RequestRefreshLayer = RefreshLayerVisibility;

            selectedLayer.RequestShowErrorMessageAsync = async (error) => await DialogService.ShowErrorMessage(error);

            // every save through the table (its button, the legend, Layer Settings) asks what the legend asks
            selectedLayer.RequestConfirmSaveAsync = () => ConfirmVersionedSubmissionAsync(selectedLayer.AssociatedLayer);
            selectedLayer.RequestShowSaveNoteAsync = () => OfferCadExportAsync(selectedLayer.AssociatedLayer);

            //selectedLayer.PropertyChanged += (s, e) =>
            //{
            //    if (e.PropertyName == nameof(SelectedLayer.CanUndo))
            //    {
            //        (selectedLayer.AssociatedLayer as BaseLayer)?.RaisePropertyChanged(nameof(BaseLayer.CanUndoChanges));
            //        CommandManager.InvalidateRequerySuggested();
            //    }
            //};

            selectedLayer.RequestDrawAsync = async (geometryType) =>
            {
                var result = await GetDrawingAsync(geometryType.AsDrawMode());

                return result.HasNotNullResult() ? result.Result : null;
            };

            // the neighbours of a polygon are clicked on the map (MapViewer.Align.cs); the table writes them
            selectedLayer.RequestPickNeighboursAsync = reference => PickNeighboursToAlignAsync(selectedLayer.AssociatedLayer, reference);

            selectedLayer.RequestEditAsync = async oldFeature =>
            {
                selectedLayer.AssociatedLayer.IsBusy = true;

                // an invalid geometry is repaired first (asked), or not edited; a repaired one differs from the
                // stored one, so finishing the edit stores the fix even without further changes
                var geometryToEdit = await GetGeometryToEditAsync(oldFeature.TheGeometry);

                if (geometryToEdit is null)
                {
                    selectedLayer.AssociatedLayer.IsBusy = false;

                    return;
                }

                // a line may be split: its pieces then become features of the layer (below)
                var editResult = await EditAsync(geometryToEdit, MapSettings.EditingOptions,
                    new GeometryEditSubject(selectedLayer.AssociatedLayer?.LayerName, oldFeature.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)) { CanSplit = true });

                if (!editResult.HasNotNullResult())
                {
                    selectedLayer.AssociatedLayer.IsBusy = false;

                    return;
                }

                if (oldFeature.TheGeometry.AsWkt() == editResult.Result.AsWkt())
                {
                    selectedLayer.AssociatedLayer.IsBusy = false;

                    return;
                }

                // a line that came back in several parts, with "separate features" chosen on the bar: the longest
                // piece stays this feature, the others become new features with its attributes. Anything else is
                // the feature's new geometry.
                var changed = SplitPieces.Of(oldFeature.TheGeometry, editResult.Result, MapSettings.EditingOptions.PartFeatures) is { } pieces
                    ? selectedLayer.SplitFeature(oldFeature, pieces)
                    : selectedLayer.UpdateGeometry(oldFeature, editResult.Result);

                if (!changed)
                {
                    selectedLayer.AssociatedLayer.IsBusy = false;

                    return;
                }

                //Refresh
                if (selectedLayer.ShowSelectedOnMap)
                {
                    await ShowSelectedFeatures(selectedLayer.GetSelectedFeatures(), selectedLayer?.AssociatedLayer?.DefaultSymbology?.StrokeThickness);
                }

                selectedLayer.AssociatedLayer.IsBusy = false;

                Refresh(isNewExtent: true);
            };

            selectedLayer.RequestViewChanges = feature =>
            {
                RequestShowFeatureChangesDialog?.Invoke(feature, selectedLayer.Fields);
            };

            SelectedLayers.Add(selectedLayer);

            CurrentLayer = selectedLayer;

            if (selectedLayer.ShowSelectedOnMap)
            {
                await ShowSelectedFeatures(selectedLayer.GetSelectedFeatures(), selectedLayer.AssociatedLayer?.DefaultSymbology?.StrokeThickness);
            }
        }
        else
        {
            existingLayer.UpdateSelectedFeatures(selectedLayer.GetSelectedFeatures(includeRemoved: true));

            CurrentLayer = existingLayer;

            if (selectedLayer.ShowSelectedOnMap)
            {
                await ShowSelectedFeatures(selectedLayer.GetSelectedFeatures(), selectedLayer.AssociatedLayer?.DefaultSymbology?.StrokeThickness);
            }
        }

        this.ShowAttributeTable = true;
    }

    public void RemoveSelectedLayer(VectorLayer layer)
    {
        if (layer is null)
            return;

        var selectedLayer = SelectedLayers.SingleOrDefault(sl => sl.Id == layer.LayerId);

        layer.NumberOfSelectedFeatures = 0;

        if (selectedLayer != null)
            RemoveSelectedLayer(selectedLayer);
    }

    private void RemoveSelectedLayer(SelectedLayer selectedLayer)
    {
        if (selectedLayer is null)
            return;

        var layer = selectedLayer.AssociatedLayer;

        layer.NumberOfSelectedFeatures = 0;

        // The map shows the current tab only. Closing another tab leaves it alone; closing the current one
        // removes its drawings first, because removing the tab makes the next one current and that one
        // then draws its own (CurrentLayer), which must not be cleared afterwards.
        var wasCurrent = ReferenceEquals(CurrentLayer, selectedLayer);

        if (wasCurrent)
        {
            ClearLayer(LayerType.Selection, true);
            ClearLayer(LayerType.Highlight, true);
        }

        SelectedLayers.Remove(selectedLayer);

        // no tab strip bound (it would already have moved on): move on here
        if (wasCurrent && ReferenceEquals(CurrentLayer, selectedLayer))
            CurrentLayer = SelectedLayers.LastOrDefault();
    }

    public void RemoveSelectedLayers(Predicate<ILayer> layersToBeRemoved)
    {
        for (int i = SelectedLayers.Count - 1; i >= 0; i--)
        {
            if (layersToBeRemoved(SelectedLayers[i].AssociatedLayer))
            {
                RemoveSelectedLayer(SelectedLayers[i].AssociatedLayer);
            }
        }
    }

    private async Task ShowSelectedFeatures(IEnumerable<Feature<Point>> enumerable, double? strokeThickness)
    {
        ClearLayer(LayerType.Selection, true);
        ClearLayer(LayerType.Highlight, true);
        //ClearLayer("__$selection", true);
        //ClearLayer("__$highlight", true);

        if (enumerable.IsNullOrEmpty())
            return;

        await SelectGeometriesAsync(
            "__$selection",
            enumerable/*.Where(i => i.Status != FeatureStatus.Removed && i.Status != FeatureStatus.CanceledNew)*/.Select(i => i.TheGeometry).ToList(),
            VisualParameters.GetDefaultForSelection(strokeThickness));
    }

    private async Task ShowHighlightedFeatures(IEnumerable<Feature<Point>> enumerable, double? strokeThickness)
    {
        ClearLayer(LayerType.Highlight, true);
        //ClearLayer("__$highlight", true);
        ClearLayer(LayerType.AnimatingItem, true);

        if (enumerable.IsNullOrEmpty())
            return;

        if (enumerable?.Count() < 10 && enumerable.First().GeometryType/*TheGeometry.Type*/ == GeometryType.Point)
        {
            FlashPoints(enumerable.Select(e => e.TheGeometry.AsPoint()).ToList());
        }
        else
        {
            await HighlightGeometriesAsync(
                "__$highlight",
                enumerable.Select(i => i.TheGeometry).ToList(),
                VisualParameters.GetDefaultForHighlight(enumerable.FirstOrDefault(), strokeThickness));
        }
    }

    /// <summary>
    /// Zooms to <paramref name="feature"/> and highlights it, like a row selected in the identify window. A
    /// geometry with no usable extent (empty, NaN coordinates) is highlighted where possible but not zoomed to.
    /// </summary>
    public async Task ShowFeatureOnMapAsync(Feature<Point> feature)
    {
        var geometry = feature?.TheGeometry;

        if (geometry is null || geometry.IsEmpty())
        {
            ClearFeatureHighlight();
            return;
        }

        var extent = geometry.GetBoundingBox();

        if (!extent.IsNaN())
            Zoom(geometry);

        await ShowHighlightedFeatures([feature!], null);
    }

    // more features than this are zoomed to but not highlighted: the highlight draws every one of them
    private const int MaxFeaturesHighlightedTogether = 500;

    /// <summary>
    /// Zooms to the extent of <paramref name="features"/> together and highlights them (rows selected in a
    /// list). Features with no usable extent are left out; very many are zoomed to only.
    /// </summary>
    public async Task ShowFeaturesOnMapAsync(IReadOnlyList<Feature<Point>> features)
    {
        var shown = (features ?? [])
            .Where(f => f?.TheGeometry is { } geometry && !geometry.IsEmpty() && !geometry.GetBoundingBox().IsNaN())
            .ToList();

        if (shown.Count == 0)
        {
            ClearFeatureHighlight();
            return;
        }

        if (shown.Count == 1)
        {
            await ShowFeatureOnMapAsync(shown[0]);
            return;
        }

        ZoomToExtent(BoundingBox.GetMergedBoundingBox(shown.Select(f => f.TheGeometry.GetBoundingBox())), isExactExtent: false, isNewExtent: true);

        if (shown.Count <= MaxFeaturesHighlightedTogether)
            await ShowHighlightedFeatures(shown, null);
        else
            ClearFeatureHighlight();
    }

    /// <summary>Removes the highlight drawn by <see cref="ShowFeatureOnMapAsync"/>.</summary>
    public void ClearFeatureHighlight()
    {
        ClearLayer(LayerType.Highlight, true);
        ClearLayer(LayerType.AnimatingItem, true);
    }

    /// <summary>
    /// Saves the pending edits of <paramref name="layer"/>: through its attribute-table tab when one is open (the
    /// table then shows the saved state), otherwise straight to its data source.
    /// </summary>
    public async Task SaveLayerChangesAsync(ILayer layer)
    {
        var selectedLayer = SelectedLayers.FirstOrDefault(s => ReferenceEquals(s.AssociatedLayer, layer));

        if (selectedLayer is not null)
        {
            // the table asks the versioned-layer question itself (RequestConfirmSaveAsync)
            await selectedLayer.SaveChangesAsync();
        }
        else if (layer?.DataSource is IEditableVectorDataSource editable)
        {
            if (!await ConfirmVersionedSubmissionAsync(layer))
                return;

            await editable.SaveChangesAsync();

            await OfferCadExportAsync(layer);
        }

        Refresh(isNewExtent: true);
    }

    /// <summary>
    /// Whether the signed-in user may change feature geometries. True here; an application with permissions
    /// overrides it (it also gates fixing geometries in Layer Settings › Geometry).
    /// </summary>
    public virtual bool CanEditGeometry => true;

    public void FlashHighlightedFeatures(Feature<Point> geometry)
    {
        var point = geometry?.TheGeometry?.AsPoint();

        if (point != null)
        {
            FlashPoint(new Point(point.X, point.Y));
        }
    }


    public async Task SelectDrawingItem(DrawingItemLayer layer)
    {
        var highlightGeo = layer.Geometry;

        if (highlightGeo is null)
            return;

        var visualParameters = VisualParameters.GetDefaultForSelection(layer.DefaultSymbology?.StrokeThickness);

        await SelectGeometriesAsync(layer.HighlightGeometryKey.ToString(), [highlightGeo], visualParameters);
    }

    public async Task SelectGeometriesAsync(string layerName, List<Geometry<Point>> geometries, VisualParameters parameters)
    {
        await RequestSelectGeometries?.Invoke(layerName, geometries, parameters);
    }

    public async Task HighlightGeometriesAsync(string layerName, List<Geometry<Point>> geometry, VisualParameters parameters)
    {
        await RequestHighlightGeometries?.Invoke(layerName, geometry, parameters);
    }

    public async Task DrawGeometriesAsync(string layerName, List<Geometry<Point>> geometry, VisualParameters parameters)
    {
        await RequestAddGeometries?.Invoke(layerName, geometry, parameters);
    }


    public async Task DrawGeometryAsync(string name, Geometry<Point> geometry, VisualParameters parameters)
    {
        await DrawGeometriesAsync(name, [geometry], parameters);
    }


    public void FlashPoints(List<Point> points)
    {
        RequestFlashPoints?.Invoke(points);
    }

    public void FlashPoint(Point point)
    {
        RequestFlashPoint?.Invoke(point);
    }


    /// <summary>
    /// Returns the point selected by the user in WGS84
    /// </summary>
    /// <returns>Selected point in WGS84</returns>
    public async Task<Response<Point>> GetPoint()
    {
        return RequestGetPoint != null ?
            await RequestGetPoint() :
            Response<Point>.CreateFailed();

        //return RequestGetPoint != null ?
        //    RequestGetPoint() :
        //    //: new Task<Response<Point>>(() => Response<Point>.CreateFailed(Point.NaN));
        //    Task.FromResult(Response<Point>.CreateFailed());
    }

    #endregion


    #region Search  

    public virtual async void SearchByAttribute(string? searchText)
    {
        RemoveAllDrawingItems();

        if (string.IsNullOrWhiteSpace(searchText))
            return;

        var result = await SearchAsync(searchText);

        if (result == null)
            return;

        SelectedLayers = new ObservableCollection<SelectedLayer>();

        foreach (var item in result)
        {
            var layer = FindLayer(item.LayerId) as VectorLayer;

            if (layer is null)
                continue;

            var fields = layer.GetFields();

            var newLayer = new SelectedLayer/*<Feature<Point>>*/(this.DialogService, layer, fields)
            {
                ShowSelectedOnMap = true,
                Features = new ObservableCollection<Feature<Point>>(item.Features)
            };

            AddSelectedLayer(newLayer);
        }

        RemoveMapOptions();
    }

    public async Task<ObservableCollection<FeatureSet<Point>>?> SearchAsync(string? searchText)
    {
        var result = new ObservableCollection<FeatureSet<Point>>();

        if (string.IsNullOrWhiteSpace(searchText))
            return result;

        foreach (var layer in GetAllVectorLayers(this.Layers))
        {
            if (layer.Type != LayerType.VectorLayer)
                continue;

            if (!layer.IsSearchable)
                continue;

            var features = await (layer.DataSource as IVectorDataSource)!.SearchAsync(searchText);

            if (features is not null && !features.Features.IsNullOrEmpty())
            {
                features.Title = layer.LayerName;

                features.LayerId = layer.LayerId;

                result.Add(features);
            }
        }

        return result;
    }

    #endregion


    #region Identify

    private IdentifyResultsViewModel? _identifyResults;
    /// <summary>
    /// State behind the identify results window. One instance per map: every identify click
    /// refreshes it in place, and the host's modeless window binds to it (see
    /// <see cref="RequestShowIdentifyResults"/>). Map coupling goes through the delegates wired
    /// in <see cref="CreateIdentifyResults"/>.
    /// </summary>
    public IdentifyResultsViewModel IdentifyResults => _identifyResults ??= CreateIdentifyResults();

    private IdentifyResultsViewModel CreateIdentifyResults()
    {
        var viewModel = new IdentifyResultsViewModel();

        // selection in the tree ↔ highlight overlay (flashes a handful of points, draws everything else)
        viewModel.RequestHighlightAsync = ShowHighlightedFeatures;

        viewModel.RequestZoomTo = features =>
        {
            if (features.Count == 0)
                return;

            // same zoom as the feature table: an extent that collapses to a point (a point, or
            // points at one location) centres on it and zooms in one step per press, instead
            // of jumping to the fixed level Zoom(geometry) uses for a point
            var extent = BoundingBox.GetMergedBoundingBox(features.Select(f => f.TheGeometry.GetBoundingBox()));

            ZoomToExtent(extent, false, true);
        };

        // same as the feature table's pan: the centre of the features' extent, scale unchanged
        viewModel.RequestPanTo = features =>
        {
            if (features.Count == 0)
                return;

            var extent = BoundingBox.GetMergedBoundingBox(features.Select(f => f.TheGeometry.GetBoundingBox()));

            if (extent.IsNaN())
                return;

            PanTo(extent.Center, null);
        };

        viewModel.RequestClearHighlight = () =>
        {
            ClearLayer(LayerType.Highlight, true);
            ClearLayer(LayerType.AnimatingItem, true);
        };

        viewModel.RequestSelectDrawing = SelectDrawingItemFromIdentify;

        viewModel.RequestShowInAttributeTable = ShowInAttributeTableAsync;

        return viewModel;
    }

    /// <summary>
    /// Shows the given features of <paramref name="layer"/> in its attribute-table tab, highlighted and
    /// scrolled into view. Without a tab, one is opened listing just them (as a map selection would). An
    /// existing in-memory tab (the layer's full table, or a selection) keeps its rows and gains any feature it
    /// does not list yet. A Live layer's server-paged tab holds only one server page, so it is replaced by a
    /// selection tab listing these features (user decision 2026-11-05).
    /// </summary>
    public async Task ShowInAttributeTableAsync(VectorLayer layer, IReadOnlyList<Feature<Point>> features)
    {
        if (layer is null || features is null || features.Count == 0)
            return;

        var existing = SelectedLayers?.SingleOrDefault(l => l.Id == layer.LayerId);

        if (existing is not null && existing.IsServerPaged)
        {
            RemoveSelectedLayer(existing);
            existing = null;
        }

        if (existing is null)
        {
            existing = new SelectedLayer(this.DialogService, layer, layer.GetFields())
            {
                ShowSelectedOnMap = true,
                Features = new ObservableCollection<Feature<Point>>(),
            };

            await AddSelectedLayer(existing);
        }

        existing.ShowAndSelect(features);

        CurrentLayer = existing;

        this.ShowAttributeTable = true;

        // the tab's rows changed: redraw its selection, which clears the highlight layer, then the highlighted rows
        if (existing.ShowSelectedOnMap)
            await ShowSelectedFeatures(existing.GetSelectedFeatures(), layer.DefaultSymbology?.StrokeThickness);

        await existing.RefreshHighlightedFeaturesOnMap(existing.HighlightedFeatures);
    }

    // the drawing the identify results selected in the drawing legend; only this one is released
    // again, a drawing the user selected in the legend themselves stays selected
    private DrawingItemLayer? _identifySelectedDrawing;

    /// <summary>
    /// Select <paramref name="drawing"/> in the drawing legend (expanding it; the legend view
    /// scrolls to the row), or with null release the selection an earlier call made.
    /// </summary>
    private void SelectDrawingItemFromIdentify(DrawingItemLayer? drawing)
    {
        if (drawing is not null && ReferenceEquals(drawing, _identifySelectedDrawing))
            return;

        if (_identifySelectedDrawing is { } previous)
        {
            _identifySelectedDrawing = null;

            // the user may have moved on in the legend meanwhile; only undo what is still ours
            if (previous.IsSelectedInToc)
            {
                previous.IsSelectedInToc = false;

                if (ReferenceEquals(SelectedDrawingItem, previous))
                    SelectedDrawingItem = null;
            }
        }

        // a drawing deleted while the results window stayed open
        if (drawing is null || !DrawingItems.Contains(drawing))
            return;

        // already selected by the user: leave it theirs
        if (drawing.IsSelectedInToc)
            return;

        // the legend is single-select
        foreach (var other in DrawingItems)
        {
            if (!ReferenceEquals(other, drawing) && other.IsSelectedInToc)
                other.IsSelectedInToc = false;
        }

        IsDrawingLegendExpanded = true;

        // IsSelectedInToc draws the drawing's own highlight; SelectedDrawingItem moves the
        // legend's selection, which the legend view scrolls into view
        drawing.IsSelectedInToc = true;

        SelectedDrawingItem = drawing;

        _identifySelectedDrawing = drawing;
    }

    /// <summary>
    /// Identify under <paramref name="point"/> and present the hits in the identify results
    /// window. Results are no longer pushed into <see cref="SelectedLayers"/> / the attribute
    /// table; that path is left to the legend's attribute-table command.
    /// </summary>
    public virtual async Task IdentifyAsync(Point point)
    {
        try
        {
            this.IsBusy = true;

            var options = new IdentifyOptions()
            {
                IncludeNotInScaleRangeLayers = this.MapSettings.Identify_IncludeNotInScaleRangeLayers,
                IncludeInvisibleLayers = this.MapSettings.Identify_IncludeInvisibleLayers,
                SelectionTolerance = this.MapSettings.Identify_SelectionTolerance
            };

            var identify = await this.IdentifyFeaturesAsync(point, options);

            if (identify == null)
                return;

            var results = new List<(VectorLayer Layer, FeatureSet<Point> Hits)>();

            foreach (var item in identify)
            {
                if (this.FindLayer(item.LayerId) is VectorLayer layer)
                    results.Add((layer, item));
            }

            var drawings = IdentifyDrawingItems(point, options);

            // an empty list is a valid outcome: the window shows its "nothing here" state
            IdentifyResults.Update(point, results, drawings);

            RequestShowIdentifyResults?.Invoke(IdentifyResults);

            RemoveMapOptions();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"IdentifyAsync failed: {ex}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<ObservableCollection<FeatureSet<Point>>?> IdentifyFeaturesAsync(Point point, IdentifyOptions options)
    {
        var result = new ObservableCollection<FeatureSet<Point>>();

        var offset = this.RequestScreenDistanceMapDistance(options.SelectionTolerance);

        var geometryBoundary = new BoundingBox(point, offset).AsGeometry<Point>(SridHelper.WebMercator);

        foreach (var layer in GetAllVectorLayers(this.Layers))
        {
            if (layer.Type != LayerType.VectorLayer)
                continue;

            if (!layer.IsSearchable)
                continue;

            if (layer.Visibility != System.Windows.Visibility.Visible && !options.IncludeInvisibleLayers)
                continue;

            if (!layer.IsInScaleRange && !options.IncludeNotInScaleRangeLayers)
                continue;

            // a lazy source (e.g. shapefile) still loading in the background would answer empty
            await WaitWhileInitializingAsync(layer.DataSource);

            var features = await (layer.DataSource as IVectorDataSource)!.GetAsFeatureSetAsync(geometryBoundary);

            if (features is not null && !features.Features.IsNullOrEmpty())
            {
                features.Title = layer.LayerName;

                features.LayerId = layer.LayerId;

                features.Fields = layer.GetFields();

                result.Add(features);
            }
        }

        return result;
    }

    /// <summary>
    /// Drawing items under <paramref name="point"/> (Web Mercator), top of the drawing list first.
    /// Data layers are queried by <see cref="IdentifyFeaturesAsync"/>; drawings are kept apart so
    /// the results can show them separately. Only geometry drawings are tested: a text label has
    /// no feature. Each drawing's own geometry is tested, not its data source, so an edited
    /// drawing is matched by its current shape.
    /// </summary>
    public List<DrawingItemLayer> IdentifyDrawingItems(Point point, IdentifyOptions options)
    {
        var result = new List<DrawingItemLayer>();

        if (DrawingItems.IsNullOrEmpty())
            return result;

        var offset = this.RequestScreenDistanceMapDistance(options.SelectionTolerance);

        var geometryBoundary = new BoundingBox(point, offset).AsGeometry<Point>(SridHelper.WebMercator);

        foreach (var drawing in DrawingItems)
        {
            if (drawing.IsTextLayer || drawing.Geometry is not { } geometry || geometry.IsNullOrEmpty())
                continue;

            // a drawing can be hidden with its legend checkbox
            if (drawing.Visibility != System.Windows.Visibility.Visible && !options.IncludeInvisibleLayers)
                continue;

            if (geometry.Intersects(geometryBoundary))
                result.Add(drawing);
        }

        return result;
    }

    /// <summary>
    /// Completes when <paramref name="dataSource"/> is not loading. Only an in-progress load is
    /// awaited; a source that never loads (or already failed) completes at once.
    /// </summary>
    private static Task WaitWhileInitializingAsync(IDataSource? dataSource)
    {
        if (dataSource is null || !dataSource.IsInitializing)
            return Task.CompletedTask;

        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnIsInitializingChanged(object? sender, bool isInitializing)
        {
            if (isInitializing)
                return;

            dataSource.IsInitializingChanged -= OnIsInitializingChanged;
            completion.TrySetResult();
        }

        dataSource.IsInitializingChanged += OnIsInitializingChanged;

        // the load may have finished between the first check and the subscription
        if (!dataSource.IsInitializing)
            OnIsInitializingChanged(dataSource, false);

        return completion.Task;
    }

    /// <summary>
    /// Every vector layer of <paramref name="layers"/>, in groups too, searchable or not, drawings apart: what can be
    /// snapped to. Being searchable is about search and identify; snapping offers every layer, and the user unchecks
    /// what is not wanted in the sketch bar's list (decided 2026-11-28). The drawings have their own entry there.
    /// </summary>
    public List<VectorLayer> GetSnappableVectorLayers(IEnumerable<ILayer>? layers)
    {
        var result = new List<VectorLayer>();

        foreach (var layer in layers ?? Enumerable.Empty<ILayer>())
        {
            if (layer is GroupLayer group)
                result.AddRange(GetSnappableVectorLayers(group.SubLayers));
            else if (layer is VectorLayer vector and not DrawingItemLayer)
                result.Add(vector);
        }

        return result;
    }

    public List<VectorLayer> GetAllVectorLayers(IEnumerable<ILayer>? layers)
    {
        var result = new List<VectorLayer>();

        if (layers.IsNullOrEmpty())
        {
            return result;
        }

        result.AddRange(layers.Where(l => l.IsSearchable).OfType<VectorLayer>());

        result.AddRange(layers.Where(l => l.IsGroupLayer && l.IsSearchable).SelectMany(l => GetAllVectorLayers((l as GroupLayer).SubLayers)));

        return result;
    }

    #endregion


    //*****************************************Drawing Items*********************************************************
    #region Drawing Items

    //private (DrawingItemLayer layer, int index) TryGetSingleSelectedDrawingItem()
    //{
    //    var items = this.DrawingItems?.Select((d, index) => (item: d, index: index))?.Where(d => d.item.IsSelectedInToc)?.ToList();

    //    if (items.Count != 1)
    //    {
    //        return (null, 0);
    //    }

    //    return items.First();
    //}

    public bool CanMoveDrawingItemUp
    {
        get
        {
            if (SelectedDrawingItem == null)
                return false;

            return SelectedDrawingItem.IsSelectedInToc && CanMoveUpForDrawingItem(SelectedDrawingItem);
            //DrawingItems.IndexOf(SelectedDrawingItem) > 0;
        }
    }

    public bool CanMoveDrawingItemDown
    {
        get
        {
            if (SelectedDrawingItem == null)
                return false;

            return SelectedDrawingItem.IsSelectedInToc && CanMoveDownForDrawingItem(SelectedDrawingItem);
            // DrawingItems.IndexOf(SelectedDrawingItem) < DrawingItems.Count - 1;
        }
    }

    private void UpdateDrawingItems()
    {
        foreach (var item in DrawingItems)
        {
            item.CanMoveLayerDown = CanMoveDownForDrawingItem(item);
            item.CanMoveLayerUp = CanMoveUpForDrawingItem(item);
        }
    }


    private bool _isDrawingLegendExpanded = false;
    public bool IsDrawingLegendExpanded
    {
        get { return _isDrawingLegendExpanded; }
        set
        {
            _isDrawingLegendExpanded = value;
            RaisePropertyChanged();
        }
    }


    List<Func<DrawingItemLayer, ILegendCommand>>? drawingItemCommands = null;

    public List<Func<DrawingItemLayer, ILegendCommand>>? DrawingItemCommands
    {
        get
        {
            if (drawingItemCommands == null)
            {
                drawingItemCommands = new List<Func<DrawingItemLayer, ILegendCommand>>()
                {
                   layer => LegendCommand.CreateZoomToExtentCommand(this, layer),
                   layer => LegendCommand.CreateRemoveDrawingItemLayer(this, layer),
                   layer => LegendCommand.CreateEditDrawingItemLayer(this, layer),
                   layer => LegendCommand.CreateMergeDrawingItemsCommand(this, layer),
                   layer => LegendCommand.CreateExportDrawingItemLayerAsShapefile(this, layer),
                   layer => LegendCommand.CreateExportDrawingItemLayerAsGeoJson(this, layer),
                   layer => LegendCommand.CreateExportDrawingItemLayerAsDxf(this, layer),
                   layer => LegendCommand.CreateExportDrawingItemLayerAsCsv(this, layer/*, CoordinatePanel?.SelectedItem?.CoordinateDisplayMode*/),
                   layer => LegendToggleCommand.CreateToggleLayerLabelCommand(this, layer/*, layer.Labels*/)
                };
            }

            return drawingItemCommands;
        }
        set { drawingItemCommands = value; }
    }

    //public void AddDrawingItemCommand(Func<DrawingItemLayer, ILegendCommand> drawingItemCommandFunc)
    //{
    //    if (DrawingItemCommands is null)
    //        DrawingItemCommands = new List<Func<DrawingItemLayer, ILegendCommand>>();

    //    DrawingItemCommands.Add(drawingItemCommandFunc);
    //}


    public void AddDrawingItem(
        Geometry<Point> drawing,
        string? name = null,
        VisualParameters? visualParameters = null)
    {
        if (drawing.IsNullOrEmpty())
            return;

        var featureName = name ?? $"Drawing {DrawingItems?.Count}";

        var feature = new Feature<Point>(drawing, featureName);

        var simpleVisualParameters = visualParameters ?? VisualParameters.GetDefaultForDrawingItems();

        var labelParameters = VisualParameters.GetDefaultForDrawingItemLabels(simpleVisualParameters.Stroke);

        List<ISymbolizer> symbolizers = [new SimpleSymbolizer(simpleVisualParameters), new LabelSymbolizer(labelParameters, feature.LabelAttribute)];

        var drawingItemLayer = CreateDrawingItemLayer(featureName, feature, symbolizers/*, id*//*, source*/);

        if (drawingItemLayer != null)
            AddDrawingItem(drawingItemLayer);
    }

    public void AddDrawingItem(DrawingItemLayer item)
    {
        DrawingItems.Insert(0, item);

        PrepareDrawingItem(item);

        //this.AddLayer(item.AssociatedLayer);
        AddLayer(item);

        this.IsDrawingLegendExpanded = true;
    }

    public void InsertDrawingItem(int index, DrawingItemLayer item)
    {
        if (DrawingItems.Count < index)
        {
            DrawingItems.Add(item);
        }
        else
        {
            DrawingItems.Insert(index, item);
        }

        PrepareDrawingItem(item);

        //this.AddLayer(item.AssociatedLayer);
        AddLayer(item);
    }

    // hooks a drawing up to this map whatever path added it (new, project, drawing file); must run
    // before AddLayer, whose TrySetCommands gives a layer without commands the vector-layer ones
    private void PrepareDrawingItem(DrawingItemLayer item)
    {
        if (item.IsTextLayer)
        {
            // the label's own Delete button and its empty-label removal go through RequestDelete
            foreach (var (_, viewModel) in item.GetTextLabels())
            {
                viewModel.RequestDelete = () => RemoveDrawingItem(item);

                LastTextStyle.Watch(viewModel);
            }

            return;
        }

        // a geometry drawing from DrawingItemLayer.Deserialize has not been through
        // CreateDrawingItemLayer: give it the same drawing commands, highlight and visibility
        // handling (RequestHighlightGeometry is set only by TrySetCommandsForDrawingItemLayer)
        if (item.RequestHighlightGeometry is null)
            TrySetCommandsForDrawingItemLayer(item);
    }

    public void RemoveDrawingItem(DrawingItemLayer item)
    {
        DrawingItems.Remove(item);

        //this.RemoveLayer(item.AssociatedLayer);
        ClearLayer(item, true);

        ClearLayer(item.HighlightGeometryKey.ToString(), true, true);
    }

    // ---------------------------------------------------------------- line drawings merged into one

    /// <summary>A drawing other drawings can be merged into, or merged into another: a visible line drawing, not a text.</summary>
    public static bool IsMergeableDrawing(DrawingItemLayer? drawing)
        => drawing is { IsTextLayer: false } && MergedLines.IsLine(drawing.Geometry);

    /// <summary>True when <paramref name="target"/> is a line drawing and another line drawing is there to merge into it.</summary>
    public bool CanMergeDrawingsInto(DrawingItemLayer target)
        => IsMergeableDrawing(target) && DrawingItems.Any(d => !ReferenceEquals(d, target) && IsMergeableDrawing(d));

    /// <summary>
    /// Merges <paramref name="other"/> into <paramref name="target"/>: the target keeps its name and look and gets
    /// the lines of both (<see cref="MergedLines"/>); the other drawing is removed. False, with nothing changed,
    /// when either is not a line drawing or they are the same.
    /// </summary>
    public bool MergeDrawingItems(DrawingItemLayer target, DrawingItemLayer other)
    {
        if (ReferenceEquals(target, other) || !IsMergeableDrawing(target) || !IsMergeableDrawing(other))
            return false;

        if (MergedLines.Of(new[] { target.Geometry!, other.Geometry! }) is not { } merged)
            return false;

        target.Feature = new Feature<Point>(merged, target.LayerName);

        ClearLayer(target);
        AddLayer(target);

        RemoveDrawingItem(other);

        // the outline of the chosen drawing follows its new shape
        target.RequestHighlightGeometry?.Invoke(target);

        return true;
    }

    /// <summary>
    /// Asks the map to let the user click, one after another, the line drawings to merge into the given one, until
    /// Esc or a right click. Set by the map view; while it is not, "Merge with…" does nothing.
    /// </summary>
    public Func<DrawingItemLayer, Task>? RequestPickDrawingsToMerge;

    /// <summary>
    /// Asks the map to let the user click the polygons to align to the reference of the given session, until Enter
    /// (true: apply the picks), Esc or a right click (false). Set by the map view.
    /// </summary>
    public Func<AlignSession, Task<bool>>? RequestPickNeighboursToAlign;

    /// <summary>
    /// "Align neighbours" of a polygon of a layer: the polygons that overlap it are picked, the user clicks others
    /// on the map, and the picks come back when Enter ended it; null when the user left, the map cannot take the
    /// clicks, or geometries may not be edited. Nothing is written here.
    /// </summary>
    public async Task<AlignSession?> PickNeighboursToAlignAsync(VectorLayer layer, Feature<Point> reference)
    {
        if (!CanEditGeometry || RequestPickNeighboursToAlign is null || reference?.TheGeometry is null)
            return null;

        if (layer?.DataSource is not IVectorDataSource source)
            return null;

        var session = new AlignSession(source, reference);

        await session.PickOverlappingAsync();

        return await RequestPickNeighboursToAlign(session) ? session : null;
    }

    public void RemoveDrawingItem(string name)
    {
        var layer = DrawingItems.FirstOrDefault(d => d.LayerName == name);

        if (layer is not null)
            RemoveDrawingItem(layer);
    }

    public void RemoveAllDrawingItems()
    {
        for (int i = DrawingItems.Count - 1; i >= 0; i--)
        {
            RemoveDrawingItem(DrawingItems[i]);
        }
    }

    protected DrawingItemLayer? CreateDrawingItemLayer(string layerName, Feature<Point> drawing, IEnumerable<ISymbolizer> symbolizers)
    {
        var drawingItemLayer = DrawingItemLayer.Create(layerName, drawing, symbolizers);

        if (drawingItemLayer != null)
            TrySetCommandsForDrawingItemLayer(drawingItemLayer);

        return drawingItemLayer;
    }

    private bool CanMoveUpForDrawingItem(DrawingItemLayer? layer)
    {
        if (layer == null)
            return false;

        return DrawingItems.IndexOf(layer) > 0;
    }

    private bool CanMoveDownForDrawingItem(DrawingItemLayer? layer)
    {
        if (layer == null)
            return false;

        return DrawingItems.IndexOf(layer) < DrawingItems.Count - 1;
    }

    public void MoveDrawingItemDown(DrawingItemLayer? layer)
    {
        if (layer == null)
            return;

        var index = DrawingItems.IndexOf(layer);

        var otherLayer = DrawingItems[index + 1];

        SwapDrawingItems(layer, otherLayer);
    }

    public void MoveDrawingItemUp(DrawingItemLayer? layer)
    {
        if (layer == null)
            return;

        var index = DrawingItems.IndexOf(layer);

        var otherLayer = DrawingItems[index - 1];

        SwapDrawingItems(layer, otherLayer);
    }

    public void SwapDrawingItems(DrawingItemLayer first, DrawingItemLayer second)
    {
        // 1. Guard against null or same reference
        if (first == null || second == null) return;
        if (first == second) return;

        var newFirstIndex = DrawingItems.IndexOf(second);
        var newSecondIndex = DrawingItems.IndexOf(first);

        // Validate that both items exist
        if (newFirstIndex == -1 || newSecondIndex == -1)
            throw new InvalidOperationException("One of the items was not found in the collection.");

        SwapOrderValues(first, second);

        DrawingItems.Move(newFirstIndex, newSecondIndex);
        // consider
        //DrawingItems.Move(newSecondIndex, newFirstIndex);

        // update layers
        //first.CanMoveLayerDown = CanMoveDownForDrawingItem(first);
        //first.CanMoveLayerUp = CanMoveUpForDrawingItem(first);

        //second.CanMoveLayerDown = CanMoveDownForDrawingItem(second);
        //second.CanMoveLayerUp = CanMoveUpForDrawingItem(second);

        RequestUpdateZIndexes?.Invoke([first, second]);

        //Refresh(isNewExtent: false);

        //RemoveDrawingItem(first);
        //RemoveDrawingItem(second);

        //if (newSecondIndex < newFirstIndex)
        //{
        //    InsertDrawingItem(newSecondIndex, second);

        //    InsertDrawingItem(newFirstIndex, first);
        //}
        //else
        //{
        //    InsertDrawingItem(newFirstIndex, first);

        //    InsertDrawingItem(newSecondIndex, second);
        //}
    }

    private const string maptorDrawingFileExtension = "mtd";

    public async Task LoadDrawingItemFile(object owner)
    {
        // .mtd: drawings saved by Maptor; .geojson/.json: the same, a drawing exported from the drawings list, or any
        // other GeoJSON (a FeatureCollection, a feature, a geometry), drawn with the default style (DrawingItemFileReader)
        var fileNames = await DialogService.ShowOpenFilesDialogAsync($"*.{maptorDrawingFileExtension};*.geojson;*.json|*.{maptorDrawingFileExtension};*.geojson;*.json", owner);

        if (fileNames.IsNullOrEmpty())
            return;

        List<string> failed = [];

        foreach (var fileName in fileNames)
        {
            try
            {
                var json = System.IO.File.ReadAllText(fileName);

                var layerName = System.IO.Path.GetFileNameWithoutExtension(fileName);

                var entries = DrawingItemFileReader.Read(layerName, json);

                if (entries.Count == 0)
                {
                    failed.Add(Path.GetFileName(fileName));
                    continue;
                }

                foreach (var entry in entries)
                {
                    if (entry.Styled is not null)
                        AddDrawingItem(entry.Styled);
                    else if (entry.Geometry is not null)
                        AddDrawingItem(entry.Geometry, entry.Name);
                }
            }
            catch (Exception)
            {
                // not JSON, or a style or geometry that cannot be read
                failed.Add(Path.GetFileName(fileName));
            }
        }

        if (failed.Count > 0)
            await DialogService.ShowMessageAsync(string.Format(LocalizationManager.Instance["message_drawingFile_openFailed"], string.Join(", ", failed)), null, owner);
    }

    // writes every drawing, geometry and text, as its own .mtd file
    public async Task SaveDrawingItemFile(object owner)
    {
        // mtd: maptor drawings
        var folderName = await DialogService.ShowOpenFolderDialogAsync(owner);

        if (string.IsNullOrWhiteSpace(folderName))
            return;

        foreach (var item in DrawingItems)
        {
            // GeoJSON feature + embedded SLD; empty for a drawing with nothing to save (an empty label)
            var serialized = item.Serialize();

            if (string.IsNullOrEmpty(serialized))
                continue;

            var fileName = GetUniqueFileName(folderName, item.LayerName);

            System.IO.File.WriteAllText(fileName, serialized);
        }
    }

    // drawings often share a name (every label is "Text"): the next free "<name> (n).mtd"
    private string GetUniqueFileName(string folderPath, string desiredFileName)
    {
        // a layer name can hold characters a file name cannot
        var baseName = PathHelper.CleanFileName(desiredFileName).Trim();

        if (baseName.Length == 0)
            baseName = "Drawing";

        var fileName = $"{baseName}.{maptorDrawingFileExtension}";

        int counter = 1;

        while (File.Exists(Path.Combine(folderPath, fileName)))
        {
            fileName = $"{baseName} ({counter++}).{maptorDrawingFileExtension}";
        }

        return Path.Combine(folderPath, fileName);
    }

    #endregion

    //*****************************************General***************************************************************

    #region General

    //private ILayer? GetNextTocReorderableLayer(ObservableCollection<ILayer> layers, int currentIndex, bool asc)
    //{
    //    var startIndex = asc ? currentIndex + 1 : currentIndex - 1;

    //    if (asc)
    //    {
    //        for (int i = startIndex; i < layers.Count; i++)
    //        {
    //            if (layers[i].CanReorderInToc)
    //                return layers[i];
    //        }
    //    }
    //    else
    //    {
    //        for (int i = startIndex; i >= 0; i--)
    //        {
    //            if (layers[i].CanReorderInToc)
    //                return layers[i];
    //        }
    //    }

    //    return null;
    //}

    public async Task MoveLayerDown(ILayer? layer, ICollectionView? collectionView)
    {
        if (layer is null)
            return;

        if (layer is DrawingItemLayer dil)
        {
            MoveDrawingItemDown(dil);
        }
        else
        {
            if (layer.Parent is null && collectionView is not null)
            {
                await MoveLayerDown(collectionView.OfType<ILayer>().ToList(), layer);
            }
            else
            {
                await MoveLayerDown(layer.Parent.SubLayers, layer);
            }
        }
    }

    public Task MoveLayerDown(IList<ILayer> layers, ILayer layer)
    {
        var nextLayer = layers.OrderByDescending(l => l.TocOrder)
                                .FirstOrDefault(l => LegendViewModel.IsFilterPassed(l) && l.CanReorderInToc && l.TocOrder < layer.TocOrder);
        //var nextIndex = currentIndex + 1;

        //var nextLayer = GetNextTocReorderableLayer(layers, currentIndex, asc: true);

        if (nextLayer is null)
            return Task.CompletedTask;

        SwapLayerOrders(layer, nextLayer/*layers[nextIndex]*/);

        UpdateLayerCanMoveUpDown(layers, layer.TocGroup);

        return Task.CompletedTask;
    }


    public async Task MoveLayerUp(ILayer? layer, ICollectionView? collectionView)
    {
        if (layer is null)
            return;

        //if (LegendViewModel.HasActiveFilter)
        //    return;

        if (layer is DrawingItemLayer dil)
        {
            MoveDrawingItemUp(dil);
        }
        else
        {
            if (layer.Parent is null && collectionView is not null)
            {
                await MoveLayerUp(collectionView.OfType<ILayer>().ToList(), layer);
            }
            else
            {
                await MoveLayerUp(layer.Parent.SubLayers, layer);
            }
        }
    }

    public Task MoveLayerUp(IList<ILayer> layers, ILayer layer)
    {
        var nextLayer = layers.OrderBy(l => l.TocOrder).FirstOrDefault(l => LegendViewModel.IsFilterPassed(l) && l.CanReorderInToc && l.TocOrder > layer.TocOrder);
        //var nextIndex = currentIndex - 1;

        //var nextLayer = GetNextTocReorderableLayer(layers, currentIndex, asc: false);

        if (nextLayer is null)
            return Task.CompletedTask;

        SwapLayerOrders(layer, nextLayer/*layers[nextIndex]*/);

        UpdateLayerCanMoveUpDown(layers, layer.TocGroup);

        return Task.CompletedTask;
    }

    private void SwapLayerOrders(ILayer first, ILayer second)
    {
        SwapOrderValues(first, second);

        // no legend refresh: the root legend view and the per-group sub-layer views
        // live-sort on TocOrder, so both rows already moved when SwapOrderValues ran

        RequestUpdateZIndexes?.Invoke([first, second]);
    }

    /// <summary>
    /// Swaps both ordering fields of the two layers. TocOrder is the authoritative order:
    /// ArrangeZIndex re-derives every ZIndex from it on each refresh, so swapping ZIndex
    /// alone is reverted by the next pan/zoom/layer-add.
    /// </summary>
    private static void SwapOrderValues(ILayer first, ILayer second)
    {
        var tempTocOrder = first.TocOrder;
        first.TocOrder = second.TocOrder;
        second.TocOrder = tempTocOrder;

        var tempZIndex = first.ZIndex;
        first.ZIndex = second.ZIndex;
        second.ZIndex = tempZIndex;
    }

    /// <summary>
    /// Drag-and-drop reorder: places <paramref name="dragged"/> directly above or below
    /// <paramref name="target"/> within the same parent scope (root layers, a group's
    /// sub-layers, or the drawing-items panel). The participants' existing TocOrder values
    /// are redistributed over the new arrangement, so layers outside the scope keep both
    /// their values and their relative order.
    /// </summary>
    public void ReorderLayerByDrag(ILayer? dragged, ILayer? target, bool insertAbove)
    {
        if (dragged is null || target is null || ReferenceEquals(dragged, target))
            return;

        // within-parent reordering only; re-parenting is deliberately out of scope
        if (!ReferenceEquals(dragged.Parent, target.Parent))
            return;

        if (dragged is DrawingItemLayer draggedItem && target is DrawingItemLayer targetItem)
        {
            ReorderDrawingItemByDrag(draggedItem, targetItem, insertAbove);
            return;
        }

        if (!dragged.CanReorderInToc || !target.CanReorderInToc)
            return;

        var participants = (dragged.Parent is null
                ? Layers.Where(l => l.Parent is null)
                : dragged.Parent.SubLayers.AsEnumerable())
            .Where(l => l.CanReorderInToc && l.TocGroup == dragged.TocGroup)
            .ToList();

        if (!ApplyDragArrangement(participants, dragged, target, insertAbove))
            return;

        UpdateLayerCanMoveUpDown(participants, dragged.TocGroup);

        // re-derive every ZIndex from the new TocOrders and push them to the canvas in one pass
        RequestRearrangeLayerOrders?.Invoke();
    }

    private void ReorderDrawingItemByDrag(DrawingItemLayer dragged, DrawingItemLayer target, bool insertAbove)
    {
        var oldIndex = DrawingItems.IndexOf(dragged);
        var targetIndex = DrawingItems.IndexOf(target);

        if (oldIndex < 0 || targetIndex < 0)
            return;

        var newIndex = insertAbove ? targetIndex : targetIndex + 1;

        if (newIndex > oldIndex)
            newIndex--;

        if (newIndex == oldIndex)
            return;

        // panel order (index 0 on top) mirrors TocOrder descending — keep both in sync,
        // like SwapDrawingItems does for the chevron path. The Move also raises the
        // CollectionChanged that refreshes the per-item CanMoveLayerUp/Down flags.
        var values = DrawingItems.Select(d => d.TocOrder).OrderByDescending(v => v).ToList();

        DrawingItems.Move(oldIndex, newIndex);

        for (int i = 0; i < DrawingItems.Count; i++)
        {
            if (DrawingItems[i].TocOrder != values[i])
                DrawingItems[i].TocOrder = values[i];
        }

        RequestRearrangeLayerOrders?.Invoke();
    }

    /// <summary>
    /// Rearranges <paramref name="participants"/> (TOC order, highest TocOrder on top) so
    /// <paramref name="dragged"/> sits above/below <paramref name="target"/>, redistributing
    /// the participants' own TocOrder values. Returns false when nothing changed.
    /// </summary>
    private static bool ApplyDragArrangement(List<ILayer> participants, ILayer dragged, ILayer target, bool insertAbove)
    {
        if (!participants.Contains(dragged) || !participants.Contains(target))
            return false;

        var arranged = participants.OrderByDescending(l => l.TocOrder).ToList();

        var values = arranged.Select(l => l.TocOrder).ToList();

        arranged.Remove(dragged);

        var insertIndex = arranged.IndexOf(target) + (insertAbove ? 0 : 1);

        arranged.Insert(insertIndex, dragged);

        var changed = false;

        for (int i = 0; i < arranged.Count; i++)
        {
            // skipping unchanged values keeps live sorting from reshuffling untouched rows
            // (the TocOrder setter raises PropertyChanged unconditionally)
            if (arranged[i].TocOrder != values[i])
            {
                arranged[i].TocOrder = values[i];
                changed = true;
            }
        }

        return changed;
    }

    public void UpdateBaseMapOpacity(double opacity)
    {
        foreach (var layer in Layers.Where(i => i.Type == LayerType.BaseMap))
            layer.Opacity = opacity;
    }

    public async Task SetIsBusy(bool isBusy)
    {
        _isBusy = isBusy;
        RaisePropertyChanged(nameof(IsBusy));

        await Wait();
    }

    private async Task Wait()
    {
        await Task.Run(async () =>
        {
            await Task.Delay(1000);
        });
    }

    //private void ConfigHttpClient(System.Net.WebProxy? proxy)
    //{

    //    if (proxy?.Address != null)
    //    {
    //        HttpClientHandler handler = new HttpClientHandler();
    //        handler.Proxy = proxy;
    //        handler.UseProxy = true;
    //        HttpClient = new System.Net.Http.HttpClient(handler) { Timeout = new TimeSpan(0, 0, seconds: 10) };
    //        HttpClient.DefaultRequestHeaders.Add("User-Agent", "app!");
    //    }
    //    else
    //    {
    //        HttpClientHandler handler = new HttpClientHandler();
    //        handler.Proxy = null;
    //        handler.UseProxy = false;
    //        HttpClient = new System.Net.Http.HttpClient(handler) { Timeout = new TimeSpan(0, 0, seconds: 10) };
    //        HttpClient.DefaultRequestHeaders.Add("User-Agent", "app!");
    //    }

    //}


    public async virtual Task CheckNetAccess()
    {
        if (DoNotCheckInternet)
            return;

        var proxy = ProxySettings is null ? null : this.ProxySettings.GetProxy();// RequestGetProxy?.Invoke();

        IsConnected = await NetworkUtilities.IsConnectedToInternet(proxy);
    }

    public void SetMapCursors()
    {
        RequestApplyCursorSet?.Invoke(MapCursorHelper.CreateDefaultSet());

        RequestApplyExtraCursorSet?.Invoke(MapCursorHelper.CreateDefaultExtraSet());
    }

    [Obsolete("Use SetMapCursors() instead.")]
    public void SetMapCursorSet1() => SetMapCursors();

    public void SetDefaultCursor(MapAction action, Cursor cursor)
    {
        RequestSetDefaultCursor?.Invoke(action, cursor);
    }

    public void UpdateMapCursor()
    {
        RequestUpdateMapCursor?.Invoke();
    }


    public void ClearLayer(ILayer layer, bool remove = true, bool forceRemove = false, bool keepEmptyParentGroup = false)
    {
        RequestClearLayer?.Invoke(layer, remove, forceRemove, keepEmptyParentGroup);

        RemoveSelectedLayers(l => l.LayerId == layer.LayerId);
    }

    public void ClearLayer(LayerType type, bool remove, bool forceRemove = false, bool keepEmptyParentGroup = false)
    {
        //Clear(tag => tag.LayerType.HasFlag(type), remove, forceRemove);
        Clear(tag => tag.LayerType == type, remove, forceRemove, keepEmptyParentGroup);
    }

    public void ClearLayer(string layerName, bool remove = true, bool forceRemove = false, bool keepEmptyParentGroup = false)
    {
        Clear(layer => layer.LayerName == layerName, remove, forceRemove, keepEmptyParentGroup);
        //this.RequestClearLayerByName?.Invoke(layerName, remove);
    }

    public void ClearAll()
    {
        Clear(new Predicate<ILayer>(l => l.CanUserDelete == true), true);

        DrawingItems.Clear();
    }


    public void Clear(Predicate<ILayer> layersToBeRemoved, bool remove, bool forceRemove = false, bool keepEmptyParentGroup = false)
    {
        RequestClearLayerByCriteria?.Invoke(layersToBeRemoved, remove, forceRemove, keepEmptyParentGroup);

        RemoveSelectedLayers(layersToBeRemoved);
    }

    //1397.08.17: potentially error prone, do not consider removing SelectedLayers associated with the input criteria
    public void Clear(Predicate<LayerTag> criteria, bool remove, bool forceRemove = false, bool keepEmptyParentGroup = false)
    {
        RequestClearLayerByTag?.Invoke(criteria, remove, forceRemove, keepEmptyParentGroup);
    }

    //public void RemoveLayer(string layerName)
    //{
    //    this.RequestRemoveLayerByName?.Invoke(layerName);
    //}

    //public void RemoveLayer(ILayer layer, bool forceRemove = false)
    //{
    //    this.RequestRemoveLayer?.Invoke(layer, forceRemove);
    //}




    public void FireMapExtentChanged(BoundingBox currentExtent, bool isNewExtent)
    {
        RaisePropertyChanged(nameof(CurrentExtent));

        OnMapExtentChanged?.Invoke(null, EventArgs.Empty);

        if (!isNewExtent)
            return;

        var lastExtentIndex = ExtentHistoryLength - 1;

        if (CurrentExtentIndex > 0)
        {
            // remove all newer extents
            MapExtentHistory.RemoveRange(0, CurrentExtentIndex);
        }

        MapExtentHistory.Insert(0, currentExtent);

        CurrentExtentIndex = 0;

        if (ExtentHistoryLength > MaxExtentHistoryLength)
            MapExtentHistory.RemoveAt(lastExtentIndex);
    }

    public void FireMouseMove(WpfPoint currentPoint)
    {
        CurrentPoint = new Point(currentPoint.X, currentPoint.Y);

        if (this.CurrentPoint == null || double.IsNaN(this.CurrentPoint.Y))
            return;

        this.MapScale_NearestGoogleZoomLevel_CurrentPoint = WebMercatorUtility.CalculateMapScale(this.NearestGoogleZoomLevel, currentPoint.Y);

        this.MapScale_CurrentPoint = WebMercatorUtility.WebMercatorScaleToMapScale(this.MapScale, CurrentPoint.Y);

        this.CurrentPointGroundResolution = WebMercatorUtility.CalculateGroundResolution(this.NearestGoogleZoomLevel, CurrentPoint.Y);
        var currentPointGroundResolution = WebMercatorUtility.CalculateGroundResolution(MapScale_NearestGoogleZoomLevel_CurrentPoint /*CurrentPointNearestGoogleScale*/);

        var theScale1_local = WebMercatorUtility.CalculateMapScale(this.NearestGoogleZoomLevel, CurrentPoint.Y);
        var theScale_equator = WebMercatorUtility.CalculateMapScale(this.NearestGoogleZoomLevel, 0);


        var groundRes = WebMercatorUtility.CalculateGroundResolution(theScale_equator);
        var groundRes2 = WebMercatorUtility.CalculateGroundResolution(this.NearestGoogleZoomLevel, 0);

        if (this.MapExtentPanel != null)
        {
            MapExtentPanel.RefreshMetrics();
            //RaisePropertyChanged(nameof(MapExtentPanel.ScaleText));
            //RaisePropertyChanged(nameof(MapExtentPanel.GroundResolutionText));
        }

        OnMouseMove?.Invoke(this, currentPoint);
    }

    public void FireMapMouseUp(WpfPoint currentPoint)
    {
        OnMapMouseUp?.Invoke(this, currentPoint);
    }

    public void FireZoomChanged(double mapScale)
    {
        OnZoomChanged?.Invoke(this, mapScale);

        RaisePropertyChanged(nameof(MapScale));
        RaisePropertyChanged(nameof(InverseMapScale));

        RaisePropertyChanged(nameof(NearestGoogleZoomLevel));
        RaisePropertyChanged(nameof(MapScale_NearestGoogleZoomLevel));
        RaisePropertyChanged(nameof(InverseMapScale_NearestGoogleZoomLevel));

        if (CurrentPoint is null)
            return;

        this.MapScale_CurrentPoint = WebMercatorUtility.WebMercatorScaleToMapScale(this.MapScale, CurrentPoint.Y);
        this.CurrentPointGroundResolution = WebMercatorUtility.CalculateGroundResolution(this.NearestGoogleZoomLevel, CurrentPoint.Y);
    }

    #endregion


    //*****************************************Editing***************************************************************
    #region Editing

    /// <summary>
    /// Checks a geometry before it is edited (<see cref="GeometryValidator"/>): the editor needs a valid one (a
    /// closed ring, for example, makes its area readout throw). Valid, or only a ring in the wrong direction (the
    /// editor fixes that itself): the geometry as it is. Repairable: asks "Fix and edit?" and returns the repaired
    /// geometry, or null when the user says no. Unrepairable: says why and returns null.
    /// </summary>
    public async Task<Geometry<Point>?> GetGeometryToEditAsync(Geometry<Point>? geometry)
    {
        if (geometry is null)
            return null;

        var result = GeometryValidator.Validate(new Feature<Point>(geometry));

        if (result is null || result.HasAutomaticFixesOnly)
            return geometry;

        var problems = string.Join(", ", result.Issues
            .Where(i => !i.IsFixedAutomatically)
            .Select(ViewModels.LayerSettings.GeometryIssueTexts.IssueText)
            .Distinct());

        if (result.Outcome != GeometryRepairOutcome.Repaired)
        {
            await DialogService.ShowMessageAsync(string.Format(LocalizationManager.Instance["message_geometryIssues_cannotEdit"], problems), null);

            return null;
        }

        var answer = await DialogService.ShowYesNoDialogAsync(string.Format(LocalizationManager.Instance["message_geometryIssues_fixAndEdit"], problems));

        return answer == true ? result.RepairedGeometry : null;
    }

    /// <summary>
    /// What the current edit changes (layer name, feature ID), for the header of its geometry details; null while no
    /// edit is on, or when the edit did not say (a sketch). Set by <see cref="EditAsync(Geometry{Point}, EditableFeatureLayerOptions?, GeometryEditSubject?)"/>.
    /// </summary>
    public GeometryEditSubject? CurrentEditSubject { get; private set; }

    public Task<Response<Geometry<Point>>> EditAsync(Geometry<Point> geometry, EditableFeatureLayerOptions? options, GeometryEditSubject? subject = null)
    {
        // Editing supersedes any active draw/identify tool and coexists with Pan (see SwitchToMode).
        // Switch to Pan first so the tool's continuous loop fully stops BEFORE the edit starts; otherwise
        // the loop re-enters its drawing session (which calls CancelEditGeometry) and cancels the edit, so
        // the first edit click is lost. Done before the edit token is installed, so SwitchToMode does not
        // cancel it. Mirrors the nothing-drawn path (CancelDrawing -> ExitDrawMode -> Pan). No-op if Pan.
        if (MapAction != MapAction.Pan)
            MapAction = MapAction.Pan;

        this.ShowMapInfoPanel = true;

        SketchBar.SetMode(SketchBarMode.Editing);

        //options = options ?? MapSettings.EditingOptions;

        SketchBar.Options = options ?? MapSettings.EditingOptions;

        if (RequestEdit != null)
        {
            CurrentEditSubject = subject;

            return ForgetSubjectWhenDone(RequestEdit(geometry/*, options*/));
        }
        else
        {
            return Task.FromResult(Response<Geometry<Point>>.CreateFailed());
            //return new Task<Response<Geometry<Point>>>(() => ResponseFactory.Create<Geometry<Point>>(null));

        }
    }

    // the subject belongs to its edit only: a later edit that names none (a sketch, Measure) shows none
    private async Task<Response<Geometry<Point>>> ForgetSubjectWhenDone(Task<Response<Geometry<Point>>> edit)
    {
        var subject = CurrentEditSubject;

        try
        {
            return await edit;
        }
        finally
        {
            if (ReferenceEquals(CurrentEditSubject, subject))
                CurrentEditSubject = null;
        }
    }

    public async Task<Response<Geometry<Point>>> EditAsync(List<Point> points, bool isClosed, int srid, EditableFeatureLayerOptions? options = null)
    {
        if (points == null || points.Count < 1)
        {
            //return new Task<Response<Geometry<Point>>>(null);
            return Response<Geometry<Point>>.CreateFailed();
        }

        //1397.08.15.this is already done in EditAsync(geometry,options)
        //options = options ?? this.MapSettings.EditingOptions;
        //this.SketchBar.Options = options;

        var type = points.Count == 1 ? GeometryType.Point : isClosed ? GeometryType.Polygon : GeometryType.LineString;

        Geometry<Point> geometry = Geometry<Point>.Create(points, type, srid);

        return await EditAsync(geometry, options);
    }

    protected void CancelEdit()
    {
        //this.IsEditMode = false;

        RequestCancelEdit?.Invoke(); //this is called in MapViewer

        OnCancelEdit?.Invoke(null, EventArgs.Empty); //this is called in the apps
    }

    protected void FinishEdit()
    {
        //this.IsEditMode = false;

        RequestFinishEdit?.Invoke(); //this is called in MapViewer

        OnFinishEdit?.Invoke(null, EventArgs.Empty); //this is called in the apps
    }

    public void UpdateCurrentEditingPoint(Point webMercatorPoint)
    {
        SketchBar.UpdateCurrentEditingPoint(webMercatorPoint);
    }

    #endregion


    //*****************************************Layer Management******************************************************
    #region Layer Management

    public void RefreshLayerVisibility(ILayer layer)
    {
        RequestRefreshLayerVisibility?.Invoke(layer);
    }

    private async Task HandleRequestSaveChanges(ILayer layer)
    {
        try
        {
            var selectedLayer = SelectedLayers?.SingleOrDefault(sl => sl.Id == layer.LayerId);

            if (selectedLayer != null)
            {
                // the table asks the versioned-layer question itself (RequestConfirmSaveAsync)
                await selectedLayer.SaveChangesAsync();
            }
            else
            {
                if (!await ConfirmVersionedSubmissionAsync(layer))
                    return;

                var dataSource = layer.DataSource as IEditableVectorDataSource;

                if (dataSource != null)
                    await dataSource.SaveChangesAsync();

                if (!await OfferCadExportAsync(layer))
                    await DialogService.ShowMessage_DoneSuccessfully();
            }
        }
        catch (DomainException ex)
        {
            // kept as it is, so its own (localized) message is shown
            await DialogService.ShowErrorMessage(ex);
        }
        catch (Exception ex)
        {
            await DialogService.ShowErrorMessage(new DomainException(ex.Message));
        }
    }

    /// <summary>
    /// On a versioned layer Save does not write to live: it opens a review session and the
    /// map snaps back to the approved state (D34). That is invisible in an edit toolbar
    /// shared with ordinary layers, so it is stated before the write, not after it.
    /// Returns false when the editor backs out. Ordinary layers pass straight through.
    /// </summary>
    private async Task<bool> ConfirmVersionedSubmissionAsync(ILayer layer)
    {
        if (layer.DataSource is not IRI.Maptor.Core.Versioning.IVersionedEditTarget target)
            return true;

        var pendingCount = target.CountPendingChanges();

        if (pendingCount == 0)
            return true;

        var message = string.Format(
            IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance["versioning_submit_confirm"],
            pendingCount,
            layer.LayerName);

        if (await DialogService.ShowYesNoDialogAsync(message) != true)
            return false;

        // Without a title the review and history queues show a blank session column; the
        // layer name is the one label the editor never has to be asked for.
        if (string.IsNullOrWhiteSpace(target.NextSessionTitle))
            target.NextSessionTitle = layer.LayerName;

        return true;
    }

    private async Task HandleRequestUndoAllChanges(ILayer layer)
    {
        var message = IRI.Maptor.Presentation.Core.Properties.Resources.dialog_msg_discardPendingChanges;

        var sure = await DialogService.ShowYesNoDialogAsync(message);

        if (sure == false)
            return;

        var selectedLayer = SelectedLayers?.SingleOrDefault(sl => sl.Id == layer.LayerId);

        if (selectedLayer != null)
        {
            await selectedLayer.UndoAllChangesAsync();
        }
        else
        {
            (layer.DataSource as IEditableVectorDataSource)?.UndoAllChanges();

            RefreshLayerVisibility(layer);

            //if (selectedLayer != null && layer is VectorLayer vectorLayer)
            //{
            //    var features = await vectorLayer.GetFeaturesAsync();

            //    selectedLayer.UpdateSelectedFeatures(features?.Features ?? Enumerable.Empty<Feature<Point>>());
            //}
        }
    }

    //private bool GetCanUndoChanges(ILayer layer)
    //{
    //    var selectedLayer = SelectedLayers?.SingleOrDefault(sl => sl.Id == layer.LayerId);
    //    if (selectedLayer != null)
    //        return selectedLayer.CanUndo;
    //    return layer.HasPendingChanges;
    //}

    public void AddLayer(SpecialPointLayer layer)
    {
        RequestAddSpecialPointLayer?.Invoke(layer);
    }

    public void SetLayer(ILayer layer)
    {
        TrySetCommands(layer);

        RequestSetLayer?.Invoke(layer);
    }

    public void UnSetLayer(ILayer layer)
    {
        RequestRemoveLayer?.Invoke(layer);
    }

    public void RegisterLayerWidthMap(VectorLayer layer)
    {
        layer.RequestChangeSymbology = l => RequestShowSymbologyView?.Invoke(l);
        layer.RequestShowLayerSettings = l => RequestShowLayerSettingsView?.Invoke(l);

        layer.RequestMoveLayerUp = (l, cv) => MoveLayerUp(l, cv);
        layer.RequestMoveLayerDown = (l, cv) => MoveLayerDown(l, cv);
    }

    protected void TrySetCommands(ILayer layer)
    {
        if (layer.IsGroupLayer && !layer.SubLayers.IsNullOrEmpty())
        {
            foreach (var subLayer in layer.SubLayers)
            {
                TrySetCommands(subLayer);
            }

            return;
        }

        if (layer is not IWpfLayer wpfLayer)
            return;

        wpfLayer.RequestMoveLayerUp = (l, cv) => MoveLayerUp(l, cv);
        wpfLayer.RequestMoveLayerDown = (l, cv) => MoveLayerDown(l, cv);

        if (layer is VectorLayer)
        {
            if (layer is DrawingItemLayer drawingItemLayer)
            {
                if (drawingItemLayer.IsSpecialLayer())
                {
                    var commands = new List<ILegendCommand>();

                    foreach (var item in LegendCommand.GetDefaultTextLayerCommands())
                    {
                        commands.Add(item(this, drawingItemLayer));
                    }

                    wpfLayer.Commands = commands;

                    return;
                }
            }

            if (!(wpfLayer?.Commands?.Count > 0))
            {
                var commands = new List<ILegendCommand>();

                foreach (var item in LegendCommand.GetDefaultVectorLayerCommands/*<Feature<Point>>*/())
                {
                    commands.Add(item(this, layer));
                }

                wpfLayer.Commands = commands;
            }

            if (!(wpfLayer?.FeatureTableCommands?.Count > 0))
            {
                var commands = new List<IFeatureTableCommand>();

                foreach (var item in DefaultVectorLayerFeatureTableCommands)
                {
                    commands.Add(item(this));
                }

                wpfLayer.FeatureTableCommands = commands;
            }

            if ((layer as VectorLayer).RequestChangeSymbology == null)
            {
                (layer as VectorLayer).RequestChangeSymbology = l => RequestShowSymbologyView?.Invoke(l);
            }

            // switching among the layer's SLD styles (Symbology tab, legend) repaints the map
            (layer as VectorLayer)!.RequestRepaint ??= _ => Refresh(false);

            if (layer is IRI.Maptor.Presentation.Wpf.Layers.BaseLayer baseLayer)
            {
                baseLayer.RequestSaveChanges = async layer => await HandleRequestSaveChanges(layer);
                baseLayer.RequestUndoAllChanges = async layer => await HandleRequestUndoAllChanges(layer);
                baseLayer.RequestClearSelectedLayer = layer => RemoveSelectedLayers(l => l.LayerId == layer.LayerId);
                baseLayer.RequestShowLayerSettings = layer => this.RequestShowLayerSettingsView(layer);

                //baseLayer.CanUndoChangesProvider = GetCanUndoChanges;
            }
        }
        else if (layer.Type == LayerType.Raster || layer.Type == LayerType.ImagePyramid)
        {
            if (!(wpfLayer?.Commands?.Count > 0))
            {
                wpfLayer.Commands = new List<ILegendCommand>()
                {
                    LegendCommand.CreateZoomToExtentCommand(this, layer),
                    LegendCommand.CreateRemoveLayer(this, layer),
                };
            }
        }
    }

    protected void TrySetCommandsForDrawingItemLayer(DrawingItemLayer layer)
    {
        layer.Commands = DrawingItemCommands?.Select(dic => dic(layer))?.ToList() ?? [];

        layer.RequestHighlightGeometry = async di =>
         {
             if (di.CanShowHighlightGeometry())
             {
                 await SelectDrawingItem(di);
             }
             else
             {
                 // 1399.12.27
                 //ClearLayer(LayerType.Selection, true, true);

                 ClearLayer(di.HighlightGeometryKey.ToString(), true, true);
             }
         };

        layer.RequestChangeVisibility = async di =>
        {
            DrawingItemLayer drawingLayer = (DrawingItemLayer)di;

            RefreshLayerVisibility(di);

            if (drawingLayer.CanShowHighlightGeometry())
            {
                await SelectDrawingItem(drawingLayer);
            }
            else
            {
                ClearLayer(drawingLayer.HighlightGeometryKey.ToString(), true, true);
            }
        };

        //layer.RequestMoveLayerUp = l => this.MoveLayerUp(l);
        //layer.RequestMoveLayerDown = l => this.MoveLayerDown(l);

        if (layer.RequestChangeSymbology == null)
        {
            layer.RequestChangeSymbology = l => RequestShowSymbologyView?.Invoke(l);
        }

        if (layer.RequestShowLayerSettings is null)
        {
            layer.RequestShowLayerSettings = l => RequestShowLayerSettingsView?.Invoke(l);
        }
    }


    public void AddLayer(ILayer layer)
    {
        TrySetCommands(layer);

        RequestAddLayer?.Invoke(layer);
    }


    //public void RemoveLayer(string layerName)
    //{
    //    RequestRemoveLayerByName?.Invoke(layerName);
    //}


    // 1400.03.23
    /// <summary>
    /// Add Screen Geometry as drawing item and returns map geometry
    /// </summary>
    /// <param name="screenGeometry"></param>
    /// <returns></returns>
    public Geometry<Point> TransformScreenGeometryToWebMercatorGeometry(Geometry<Point> screenGeometry)
    {
        return RequestTransformScreenGeometryToWebMercatorGeometry?.Invoke(screenGeometry);
    }

    public ILayer FindLayer(Guid layerId)
    {
        var result = GetAllLayers(Layers).SingleOrDefault(l => l.LayerId == layerId);

        return result;
    }

    public ILayer? FindLayerByAuxilaryId(int? layerId)
    {
        if (!layerId.HasValue)
            return null;

        var allLayers = GetAllLayers(Layers);

        return allLayers.FirstOrDefault(l => l.AuxilaryId == layerId);
    }


    public List<ILayer> GetAllLayers(IEnumerable<ILayer>? layers)
    {
        if (layers.IsNullOrEmpty())
            return new List<ILayer>();

        var result = layers.Where(l => l.IsGroupLayer == false).ToList();

        result.AddRange(layers.Where(l => l.IsGroupLayer).SelectMany(l => GetAllLayers((l as GroupLayer)?.SubLayers)));

        return result;
    }

    #endregion


    //*****************************************PolyBezier************************************************************
    #region PolyBezier

    public void AddPolyBezierLayer(string name, List<Point> bezierPoints, Geometry symbol, VisualParameters decorationVisuals, bool showSymbolOnly)
    {
        RequestAddPolyBezier?.Invoke(name, bezierPoints, symbol, showSymbolOnly, decorationVisuals);
    }

    public void RemovePolyBezierLayers()
    {
        RequestRemovePolyBezierLayers?.Invoke();
    }

    protected async Task<Response<PolyBezierLayer>> GetBezier(Geometry symbol, VisualParameters decorationVisual)
    {
        if (RequestGetBezier != null)
        {
            return await RequestGetBezier(symbol, decorationVisual);
        }
        else
        {
            //return new Task<Response<PolyBezierLayer>>(() => Response<PolyBezierLayer>.CreateFailed());
            return Response<PolyBezierLayer>.CreateFailed();
        }
    }

    #endregion


    //*****************************************Zoom******************************************************************
    #region Zoom

    public void ZoomAndCenterToGoogleZoomLevel(int zoomLevel, Point centerMapPoint, Action callback = null, bool withAnimation = true)
    {
        RequestZoomAndCenterToGoogleZoomLevel?.Invoke(zoomLevel, centerMapPoint, callback, withAnimation);
    }

    //public void EnableRectangleZoomIn()
    //{
    //    //RequestEnableRectangleZoom?.Invoke();
    //    this.MapAction = MapAction.ZoomInRectangle;
    //}

    //public void EnableZoomOut()
    //{
    //    RequestEnableZoomOut?.Invoke();
    //}

    public void GoToIranExtent()
    {
        RequestIranExtent?.Invoke();
    }

    public void FullExtent()
    {
        RequestFullExtent?.Invoke();
    }

    public void Zoom(double mapScale)
    {
        RequestZoomToScale?.Invoke(mapScale);
    }

    public void ZoomInAtViewCenter()
    {
        RequestZoomAtViewCenter?.Invoke(true);
    }

    public void ZoomOutAtViewCenter()
    {
        RequestZoomAtViewCenter?.Invoke(false);
    }

    public void Zoom(double mapScale, Point center)
    {
        RequestZoomToPoint?.Invoke(center, mapScale);
    }

    //public void ZoomToGoogleZoomLevel(int googleZoomLevel)
    //{
    //    this.RequestZoomToGoogleZoomLevel?.Invoke(googleZoomLevel);
    //}

    //public void ZoomToGoogleScale(int googleZoomLevel, Point mapCenter, Action callback)
    //{
    //    this.RequestZoomAndCenterToGoogleZoomLevel?.Invoke(googleZoomLevel, mapCenter, callback, false);
    //}

    public void ZoomToExtent(BoundingBox boundingBox, bool isExactExtent, bool isNewExtent, Action? callback = null)
    {
        RequestZoomToExtent?.Invoke(boundingBox, isExactExtent, isNewExtent, callback);
    }

    public void Zoom(Geometry<Point> geometry)
    {
        RequestZoomToFeature?.Invoke(geometry);
    }

    #endregion


    //*****************************************Pan*******************************************************************
    #region Pan

    public void Pan()
    {
        //RequestPan?.Invoke();
        this.MapAction = MapAction.Pan;
    }

    public void PanTo(Point point, Action? callback)
    {
        RequestPanTo?.Invoke(point, callback);
    }

    public void PanToGeographicPoint(Point point, Action? callback = null)
    {
        var webMercatorPoint = MapProjects.GeodeticWgs84ToWebMercator(point);

        PanTo(webMercatorPoint, callback);
    }

    #endregion


    //*****************************************Drawing***************************************************************
    #region Drawing

    private void StartDrawModeLoop(MapAction action)
    {
        StopDrawModeLoop();

        var cts = new CancellationTokenSource();
        _drawModeCts = cts;
        _ = RunDrawModeLoopAsync(action, cts);
    }

    private void StopDrawModeLoop()
    {
        if (_drawModeCts == null)
            return;

        _drawModeCts.Cancel();
        _drawModeCts.Dispose();
        _drawModeCts = null;

        RequestCancelNewDrawing?.Invoke();
    }


    private async Task RunDrawModeLoopAsync(MapAction action, CancellationTokenSource cts)
    {
        var ct = cts.Token;

        try
        {
            var drawMode = action.ToDrawMode();

            while (!ct.IsCancellationRequested && MapAction == action)
            {
                try
                {
                    var result = await GetDrawingAsync(drawMode, MapSettings.DrawingOptions, continuousDrawing: true);

                    if (ct.IsCancellationRequested || MapAction != action)
                        break;

                    if (result.IsCanceled)
                    {
                        // Cancel requested while drawing was active – loop continues, but no new drawing starts immediately
                        continue;
                    }

                    if (result.HasNotNullResult())
                    {
                        var featureName = $"DRAWING {DrawingItems?.Count}";
                        AddDrawingItem(result.Result, featureName);
                        //await Task.Delay(500, ct);
                    }
                }
                catch (OperationCanceledException)
                {
                    // If the loop token was cancelled (StopDrawModeLoop), exit completely
                    if (ct.IsCancellationRequested) break;
                    // Otherwise (per-drawing cancellation) just continue
                }
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            // Only this loop, while it is still the installed one, may return to Pan.
            // A superseded loop (a newer StartDrawModeLoop already replaced _drawModeCts,
            // or StopDrawModeLoop nulled it) must NOT clobber the global MapAction.
            if (ReferenceEquals(_drawModeCts, cts) && MapAction == action)
                MapAction = MapAction.Pan;
        }
    }

    // ── Identify mode loop ────────────────────────────────────────────────────

    private CancellationTokenSource? _identifyModeCts;

    private void StartIdentifyModeLoop()
    {
        StopIdentifyModeLoop();
        _identifyModeCts = new CancellationTokenSource();
        _ = RunIdentifyModeLoopAsync(_identifyModeCts.Token);
    }

    private void StopIdentifyModeLoop()
    {
        if (_identifyModeCts == null)
            return;

        _identifyModeCts.Cancel();
        _identifyModeCts.Dispose();
        _identifyModeCts = null;

        // Cancel the pending view-side point-select session so the loop awaiting
        // it unblocks now (while MapAction already changed) and cannot later flip
        // MapAction back to Pan from its finally block.
        RequestCancelSelectPoint?.Invoke();
    }

    private async Task RunIdentifyModeLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && MapAction == MapAction.Identify)
            {
                try
                {
                    if (RequestSelectPointAsync == null)
                        break;

                    var result = await RequestSelectPointAsync();

                    if (ct.IsCancellationRequested || MapAction != MapAction.Identify)
                        break;

                    if (result.IsCanceled)
                        continue;

                    if (result.HasNotNullResult())
                        await IdentifyAsync(MapProjects.GeodeticWgs84ToWebMercator(result.Result));
                    //await IdentifyAsync(result.Result);
                }
                catch (OperationCanceledException)
                {
                    if (ct.IsCancellationRequested) break;
                }
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (MapAction == MapAction.Identify)
                MapAction = MapAction.Pan;
        }
    }

    public async Task<Response<Geometry<Point>>> GetDrawingAsync(
        DrawMode mode,
        EditableFeatureLayerOptions? options = null,
        bool continuousDrawing = false)
    {
        // ShowMapInfoPanel for the draw phase is owned by View.GetDrawingAsync (set as the new draw
        // session's final setup, so it survives a tool switch's teardown). Here we only set the title.
        SketchBar.SetMode(mode switch
        {
            DrawMode.Point => SketchBarMode.DrawPoint,
            DrawMode.Polyline => SketchBarMode.DrawPolyline,
            DrawMode.Rectangle => SketchBarMode.DrawRectangle,
            _ => SketchBarMode.DrawPolygon,
        });

        options = options ?? MapSettings.DrawingOptions;

        SketchBar.Options = options;

        if (RequestGetDrawingAsync == null)
            return Response<Geometry<Point>>.Empty;

        return await RequestGetDrawingAsync.Invoke(mode, continuousDrawing);
    }

    public void ExitDrawMode()
    {
        // Only a genuine user cancel (the draw loop is still installed) returns to Pan. When this is
        // reached as part of a tool switch, StopDrawModeLoop already ran and nulled _drawModeCts before
        // the setter installs the new draw loop — so here we must NOT clobber MapAction back to Pan.
        if (_drawModeCts == null)
            return;

        // Cancelling the whole draw tool: go back to Pan. The MapAction setter raises the
        // IsDraw*Mode change notifications (so the active Draw button unchecks) and, because the
        // previous action was a draw action, calls StopDrawModeLoop() itself — so the loop still stops.
        MapAction = MapAction.Pan;
    }

    protected void CancelNewDrawing()
    {
        RequestCancelNewDrawing?.Invoke(); //this is called in MapViewer

        OnCancelNewDrawing?.Invoke(null, EventArgs.Empty); //this is called in the apps
    }

    private void FinishNewDrawing()
    {
        //this is called in MapViewer
        RequestFinishNewDrawing?.Invoke();

        //this is called in the apps
        OnFinishNewDrawing?.Invoke(null, EventArgs.Empty);
    }

    private void FinishDrawingPart()
    {
        RequestFinishDrawingPart?.Invoke();
    }

    protected void DeleteDrawing()
    {
        //this.IsEditMode = false;

        RequestCancelEdit?.Invoke(); //this is called in MapViewer

        OnDeleteDrawing?.Invoke(null, EventArgs.Empty); //this is called in the apps
    }

    private void AddPointToNewDrawing()
    {
        if (SketchBar.CurrentWebMercatorEditingPoint.IsNaN())
            return;

        RequestAddPointToNewDrawing?.Invoke(SketchBar.CurrentWebMercatorEditingPoint);
    }

    #endregion


    //*****************************************RightClickOptions*****************************************************
    #region RightClickOptions

    protected void RegisterRightClickMapOptions(System.Windows.FrameworkElement view, ILocatable dataContext)
    {
        RequestRegisterMapOptions?.Invoke(new MapOptionsEventArgs<System.Windows.FrameworkElement>(view, dataContext));
    }

    protected void UnregisterRightClickMapOptions()
    {
        RequestUnregisterMapOptions?.Invoke();
    }

    protected void RemoveMapOptions()
    {
        RequestRemoveMapOptions?.Invoke();
    }

    public virtual void RegisterMapOptions()
    {

    }

    /// <summary>
    /// Puts previous/next extent on the left and right buttons of a right-click menu, following the same
    /// rule as the other previous/next buttons: previous sits on the reading-start side and points to it
    /// (left in LTR, right in RTL). The menu lies on the map canvas, which is always LeftToRight, so the
    /// left slot always shows a left arrow and the right slot a right one; only their meaning swaps.
    /// Call it once while building the menu, and call <see cref="UpdateExtentHistoryMapOptions"/> from the
    /// menu's <see cref="MapOptionsViewModel.PrepareAction"/> so a language switch shows on the next open.
    /// </summary>
    protected void SetExtentHistoryMapOptions(MapOptionsViewModel options)
    {
        // the menu's commands keep the predicates they were created with: read the direction at click time
        options.CanExecuteLeftCommandAction = _ => LocalizationManager.Instance.IsRightToLeft ? NextExtentEnabled : PreviousExtentEnabled;
        options.CanExecuteRightCommandAction = _ => LocalizationManager.Instance.IsRightToLeft ? PreviousExtentEnabled : NextExtentEnabled;

        options.LeftCommandAction = _ => GoToExtentFromMapOptions(previous: !LocalizationManager.Instance.IsRightToLeft);
        options.RightCommandAction = _ => GoToExtentFromMapOptions(previous: LocalizationManager.Instance.IsRightToLeft);

        UpdateExtentHistoryMapOptions(options);
    }

    /// <summary>Refreshes the symbols and tooltips set by <see cref="SetExtentHistoryMapOptions"/> for the current language.</summary>
    protected void UpdateExtentHistoryMapOptions(MapOptionsViewModel options)
    {
        var localization = LocalizationManager.Instance;
        var previous = localization["cmd_general_previousExtent"];
        var next = localization["cmd_general_nextExtent"];

        options.LeftIcon = MaptorIconKind.PreviousExtent;
        options.RightIcon = MaptorIconKind.NextExtent;

        options.LeftToolTip = localization.IsRightToLeft ? next : previous;
        options.RightToolTip = localization.IsRightToLeft ? previous : next;
    }

    private void GoToExtentFromMapOptions(bool previous)
    {
        if (previous)
            GoToPreviousExtent();
        else
            GoToNextExtent();

        RemoveMapOptions();
    }

    #endregion


    //*****************************************Measure***************************************************************
    #region Measure

    protected async Task<Response<Geometry<Point>>> Measure(DrawMode mode, Action? action = null)
    {
        if (MapAction.IsDrawAction())
            MapAction = MapAction.Pan;

        // ShowMapInfoPanel for the measure-draw phase is owned by View.GetDrawingAsync (set as the new
        // draw session's final setup, so it survives a Measure Length <-> Area switch). Here: title only.
        SketchBar.SetMode(mode == DrawMode.Polyline ? SketchBarMode.MeasureLength : SketchBarMode.MeasureArea);

        try
        {
            MapSettings.DrawingMeasureOptions.RequestHandleMeasureVisibilityChanged = null;
            System.Diagnostics.Trace.WriteLine("RequestHandleMeasureVisibilityChanged called #1");

            // only in the case of length measurement show edge lengths by default.
            MapSettings.DrawingMeasureOptions.IsEdgeLabelVisible = mode == DrawMode.Polyline;

            SketchBar.Options = MapSettings.DrawingMeasureOptions;

            var result = await RequestMeasure.Invoke(mode, /*MapSettings.DrawingMeasureOptions, MapSettings.EditingMeasureOptions,*/ action);

            if (result.HasNotNullResult())
            {
                SketchBar.Options = MapSettings.EditingMeasureOptions;

                await RequestEdit.Invoke(result.Result);
            }

            MapSettings.DrawingMeasureOptions.RequestHandleMeasureVisibilityChanged = null;
            System.Diagnostics.Trace.WriteLine("RequestHandleMeasureVisibilityChanged called #3");

            return result;
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);

            return Response<Geometry<Point>>.Empty;
        }
        finally
        {
            // check if it is not the case of canceling previous draw
            if (MapStatus != MapStatus.Drawing)
            {
                // After a measurement (draw + optional geometry edit) always return to Pan.
                MapAction = MapAction.Pan;
            }
        }
    }

    protected void CancelMeasure()
    {
        //this.IsMeasureMode = false;

        RequestCancelMeasure?.Invoke();
    }

    #endregion


    #region AddText

    private LastTextStyle? _lastTextStyle;
    private LastTextStyle LastTextStyle => _lastTextStyle ??= new LastTextStyle(() => MapSettings);

    protected async Task AddTextToMap()
    {
        try
        {
            var response = await GetPoint();

            if (!response.HasNotNullResult())
                return;

            await AddTextToMapAt(response.Result);
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
    }

    private async Task AddTextToMapAt(Point geodeticPoint)
    {
        TextboxMarkerViewModel viewModel = new TextboxMarkerViewModel() { LabelValue = string.Empty };

        if (LastTextStyle.Current is { } style)
            viewModel.ApplyStyle(style);

        var drawingItemLayer = DrawingItemLayer.CreateTextLayer("Text", viewModel, MapProjects.GeodeticWgs84ToWebMercator(geodeticPoint), focusTextBoxOnLoad: true);

        // AddDrawingItem wires the label's Delete (also for labels loaded from a file)
        AddDrawingItem(drawingItemLayer);
    }

    #endregion

    // ── DrawText mode loop ────────────────────────────────────────────────────

    private CancellationTokenSource? _textModeCts;

    private void StartTextModeLoop()
    {
        StopTextModeLoop();
        _textModeCts = new CancellationTokenSource();
        _ = RunTextModeLoopAsync(_textModeCts.Token);
    }

    private void StopTextModeLoop()
    {
        if (_textModeCts == null)
            return;

        _textModeCts.Cancel();
        _textModeCts.Dispose();
        _textModeCts = null;

        // Cancel the pending view-side point-select session (see StopIdentifyModeLoop).
        RequestCancelSelectPoint?.Invoke();
    }

    private async Task RunTextModeLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && MapAction == MapAction.DrawText)
            {
                try
                {
                    if (RequestSelectPointAsync == null)
                        break;

                    var result = await RequestSelectPointAsync();

                    if (ct.IsCancellationRequested || MapAction != MapAction.DrawText)
                        break;

                    if (result.IsCanceled)
                        continue;

                    if (result.HasNotNullResult())
                        await AddTextToMapAt(result.Result);
                }
                catch (OperationCanceledException)
                {
                    if (ct.IsCancellationRequested) break;
                }
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (MapAction == MapAction.DrawText)
                MapAction = MapAction.Pan;
        }
    }


    #region Save As Png

    public async Task<RenderTargetBitmap?> GetAsMergedDrawingVisual(BoundingBox boundingBox/*, int imageWidth, int imageHeight*/)
    {
        var imageWidth = (int)RequestMapDistanceToScreenDistance(boundingBox.Width);
        var imageHeight = (int)RequestMapDistanceToScreenDistance(boundingBox.Height);

        var visuals = await GetAsDrawingVisuals(boundingBox/*, imageWidth, imageHeight*/);

        if (visuals.IsNullOrEmpty())
            return null;

        return ImageUtility.Merge(visuals, imageWidth, imageHeight);
    }

    public async Task<List<DrawingVisual>> GetAsDrawingVisuals(BoundingBox boundingBox/*, int imageWidth, int imageHeight*/)
    {
        // print all layers in rectangle
        //var layers = this._layerManager.GetOrderedLayers();
        var layers = this.RequestGetOrderedLayers?.Invoke();

        var imageWidth = (int)RequestMapDistanceToScreenDistance(boundingBox.Width);
        var imageHeight = (int)RequestMapDistanceToScreenDistance(boundingBox.Height);

        double scaleX = imageWidth / boundingBox.Width;
        double scaleY = imageHeight / boundingBox.Height;
        var scale = Math.Max(scaleX, scaleY);

        List<DrawingVisual> visuals = new List<DrawingVisual>();

        foreach (var item in layers)
        {
            if (!item.IsVisible)
                continue;

            if (item.IsNotInScaleRange)
                continue;

            switch (item)
            {
                case TileServiceLayer tsl:
                    visuals.Add(tsl.AsDrawingVisual(boundingBox, TileZoomLevel, imageWidth, imageHeight));
                    break;

                case VectorLayer vectorLayer:
                    visuals.AddRange(await vectorLayer.AsDrawingVisual(boundingBox, imageWidth, imageHeight, scale/*this.MapScale*/));
                    break;

                case DrawingLayer drawingLayer:
                    visuals.Add(drawingLayer.AsDrawingVisual(boundingBox, imageWidth, imageHeight, scale/*this.MapScale*/));
                    break;

                //case FeatureLayer featureLayer:
                default:
                    break;
            }
        }

        visuals = visuals.Where(v => v != null).ToList();

        return visuals;
    }

    public async Task<BitmapSource?> CaptureThumbnailAsync(BoundingBox extent, int thumbWidth, int thumbHeight)
    {
        if (extent.IsNaN() || !extent.IsValid())
            return null;

        int zoomLevel = TileZoomLevel;

        var tiles = WebMercatorUtility.WebMercatorBoundingBoxToGoogleTileRegions(extent, zoomLevel);

        double scaleX = thumbWidth / extent.Width;

        double scaleY = thumbHeight / extent.Height;

        var clip = new RectangleGeometry(new System.Windows.Rect(0, 0, thumbWidth, thumbHeight));

        var baseMapVisual = new DrawingVisual();

        using (var drawingContext = baseMapVisual.RenderOpen())
        {
            drawingContext.PushClip(clip);

            var basemapLayers = this.RequestGetOrderedLayers?.Invoke() //_layerManager.GetOrderedLayers()
                .OfType<TileServiceLayer>()
                .Where(l => l.Visibility == System.Windows.Visibility.Visible);

            foreach (var layer in basemapLayers)
            {
                foreach (var tile in tiles)
                {
                    try
                    {
                        var image = layer.GetCachedTileAsync(tile);

                        if (!image.IsValid) continue;

                        var tileExtent = image.GeodeticWgs84BoundingBox.Transform(MapProjects.GeodeticWgs84ToWebMercator);

                        var rect = new System.Windows.Rect(
                                        (tileExtent.XMin - extent.XMin) * scaleX,
                                        (extent.YMax - tileExtent.YMax) * scaleY,
                                        tileExtent.Width * scaleX,
                                        tileExtent.Height * scaleY);

                        drawingContext.DrawImage(ImageUtility.CreateBitmapImage(image.Image), rect);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"MapViewer; CaptureThumbnailAsync tile error: {ex.Message}");
                    }
                }
            }

            drawingContext.Pop();
        }

        var vectorImage = await GetAsMergedDrawingVisual(extent/*, thumbWidth, thumbHeight*/);

        var vectorVisual = new DrawingVisual();

        using (var drawingContext = vectorVisual.RenderOpen())
        {
            drawingContext.PushClip(clip);

            var scale_x = thumbWidth / vectorImage.Width;
            var scale_y = thumbHeight / vectorImage.Height;

            var rect = new System.Windows.Rect(0, 0, vectorImage.Width * scale_x, vectorImage.Height * scale_y);

            drawingContext.DrawImage(vectorImage, rect);

            drawingContext.Pop();
        }

        //var vectorMerged = ImageUtility.Merge(vectorVisuals, vectorVisuals);

        var rtb = new RenderTargetBitmap(thumbWidth, thumbHeight, 96, 96, PixelFormats.Pbgra32);

        rtb.Render(baseMapVisual);

        rtb.Render(vectorVisual);
        //foreach (var v in vectorVisuals)
        //    rtb.Render(v);

        rtb.Freeze();

        return rtb;
    }


    #endregion


    #region Printing

    public void Print()
    {
        RequestPrint?.Invoke();
    }

    public async Task ClipAndExportMapAsPngAsync(object owner)
    {
        // select a rectangle 
        var polygon = await GetDrawingAsync(DrawMode.Rectangle);

        if (polygon.IsNullOrEmpty())
            return;

        var boundingBox = polygon.Result.GetBoundingBox();

        await ExportMapAsPngAsync(owner, boundingBox);

        this.MapAction = MapAction.Pan;
    }

    public async Task ExportMapAsPngAsync(object owner)
    {
        var boundingBos = PrintArea.IsNaN() ? CurrentExtent : PrintArea;

        await ExportMapAsPngAsync(owner, boundingBos);
    }

    protected async Task ExportMapAsPngAsync(object owner, BoundingBox boundingBox)
    {
        //if (RequestGetAsDrawingVisual is null)
        //    return;

        var fileName = await DialogService.ShowSaveFileDialogAsync("*.png|*.png", owner);

        if (string.IsNullOrWhiteSpace(fileName))
            return;

        //var toScreenMap = CreateMapToScreenFunc();

        var width = (int)RequestMapDistanceToScreenDistance(boundingBox.Width);
        var height = (int)RequestMapDistanceToScreenDistance(boundingBox.Height);

        var visuals = await GetAsDrawingVisuals(boundingBox/*, width, height*/); /*RequestGetAsDrawingVisual(boundingBox, width, height);*/

        ImageUtility.MergeAndSave(fileName, visuals, width, height, new TiffBitmapEncoder());

        //RenderTargetBitmap image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        //foreach (var drawingVisual in visuals)
        //{
        //    image.Render(drawingVisual);
        //}
        //var frame = BitmapFrame.Create(image);
        ////PngBitmapEncoder pngImage = new PngBitmapEncoder();
        //TiffBitmapEncoder tiffImage = new TiffBitmapEncoder();
        //tiffImage.Frames.Add(frame);
        //using (System.IO.Stream stream = System.IO.File.Create(fileName))
        //{
        //    tiffImage.Save(stream);
        //}
    }

    /// <summary>
    /// "Export to CAD": the layers the user ticks, written into one DXF file (<see cref="MapDxfExporter"/>).
    /// </summary>
    public virtual async Task ExportToCadAsync(object? owner)
    {
        try
        {
            // as the map is now: the labels are sized for it
            var mapScale = MapScale;
            var pixelSize = RequestScreenDistanceMapDistance(1);

            var viewModel = new Dialogs.CadExportDialogViewModel(GetSnappableVectorLayers(Layers), mapScale, CurrentExtent.Center);

            if (await DialogService.ShowCadExportDialogAsync(viewModel, owner) != true)
                return;

            var layers = viewModel.SelectedLayers;

            var fileName = await DialogService.ShowSaveFileDialogAsync(DataSourceKind.Dxf, owner, layers.Count == 1 ? layers[0].LayerName : null);

            if (string.IsNullOrWhiteSpace(fileName))
                return;

            IsBusy = true;

            await MapDxfExporter.WriteAsync(layers, SridHelper.AsSrsBase(viewModel.SrsChoice.EffectiveSrid), mapScale, pixelSize, fileName);

            IsBusy = false;

            await DialogService.ShowMessage_DoneSuccessfully(owner);
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// After a save of a DXF or DWG layer, whose file is never written: says so and offers "export to CAD".
    /// False, with nothing shown, for any other layer.
    /// </summary>
    private async Task<bool> OfferCadExportAsync(ILayer layer)
    {
        if (layer?.DataSource?.DataSourceKind is not (DataSourceKind.Dxf or DataSourceKind.Dwg))
            return false;

        if (await DialogService.ShowYesNoDialogAsync(LocalizationManager.Instance["message_cadExport_offerAfterSave"]) == true)
            await ExportToCadAsync(null);

        return true;
    }

    // Last-used print dialog selections, kept for the session so the dialog reopens pre-filled.
    private PrintToPdfDialogOptions? _lastPrintToPdfOptions;

    /// <summary>
    /// Company title shown in the right column of the decorated print-to-PDF sheet. Provided in
    /// code per app (not from user input); apps override to supply their organization name.
    /// </summary>
    public virtual string? PrintCompanyTitle => null;

    /// <summary>
    /// Company subtitle shown under <see cref="PrintCompanyTitle"/> on the print-to-PDF sheet.
    /// </summary>
    public virtual string? PrintCompanySubtitle => null;

    public async Task PrintToPdfAsync(object owner, bool supportPdfLayers = true)
    {
        var boundingBox = PrintArea.IsNaN() ? CurrentExtent : PrintArea;

        var mapScale = MapScale;

        // Show print options dialog (title, decorations, page setup)
        var thumbnailExtent = boundingBox;

        var printOptions = await DialogService.ShowPrintToPdfDialogAsync(
            owner,
            () => CaptureThumbnailAsync(thumbnailExtent, 320, 320),
            _lastPrintToPdfOptions);

        if (printOptions == null)
            return;

        _lastPrintToPdfOptions = printOptions;

        // Company title/subtitle are app-provided (not user input); inject them before building
        // decorations so the shared helper renders them RTL-safe like the map title.
        printOptions.CompanyTitle = PrintCompanyTitle;
        printOptions.CompanySubtitle = PrintCompanySubtitle;

        var decorations = printOptions.IncludeDecorations ? PdfDecorationHelper.BuildDecorations(printOptions) : null;

        if (decorations is not null)
            PdfDecorationHelper.SetAttribution(decorations, MapAttribution);

        // Create base PDF options; the plain (no decorations) export keeps the classic
        // extent-shaped auto page, the decorated one uses the dialog's page setup.
        var baseOptions = new PdfOptions
        {
            Title = string.IsNullOrWhiteSpace(printOptions.MapTitle) ? "Map Export" : printOptions.MapTitle,
            Creator = "IRI.Maptor",
            PageSize = PdfPageSize.Auto,
            BoundingBoxPadding = 0.05 // 5% padding
        };

        if (decorations?.HasAny == true)
        {
            baseOptions.PageSize = printOptions.PageSize;
            baseOptions.PageOrientation = printOptions.PageOrientation;
            baseOptions.BoundingBoxPadding = 0;

            // "Keep current map scale": size a custom page from the on-screen scale instead of
            // rescaling the map to fit the selected preset.
            if (printOptions.PreserveMapScale)
            {
                baseOptions.PreserveMapScale = true;
                baseOptions.PreservedWebMercatorScale = mapScale;
            }

            // Expand the extent to the layout frame's aspect ratio, so tiles and features
            // are fetched for everything the printed frame will show. (No-op in preserve-scale
            // mode, where the page is sized from this exact extent.)
            boundingBox = PdfWriter.ComputeDecoratedMapExtent(boundingBox, baseOptions, decorations);
        }

        // Show save dialog
        var fileName = await DialogService.ShowSaveFileDialogAsync("*.pdf|*.pdf", owner);

        if (string.IsNullOrWhiteSpace(fileName))
            return;

        // Get all layers
        var allLayers = GetAllLayers(Layers);

        // Collect raster (basemap) layers
        var rasterLayerPdfDataList = await PdfHelper.GetTiles(this, mapScale, boundingBox);

        var allVisibleInScaleLayers = allLayers.OfType<SymbolizableLayer>()
                                                .Where(l => l.Visibility == System.Windows.Visibility.Visible &&
                                                            l.CanRenderLayer(mapScale))
            .OrderBy(l => l.ZIndex)
            .ToList();

        // Fill the legend column with the printed layers' symbology (topmost layer first);
        // a legend failure must never kill the export.
        if (decorations is { ShowLegendColumn: true })
        {
            try
            {
                // text-on-map labels carry their own look; they get no legend entry
                decorations.LegendGroups = PdfLegendHelper.BuildLegendGroups(
                    Enumerable.Reverse(allVisibleInScaleLayers.Where(l => l is not DrawingItemLayer { IsTextLayer: true })), mapScale);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"PrintToPdfAsync legend build failed: {ex.Message}");
            }
        }

        // Collect layer data with features and symbology
        var layerPdfDataList = new List<PdfWriter.LayerPdfData>();

        foreach (var layer in allVisibleInScaleLayers)
        {
            try
            {
                // Text-on-map labels have no features: each marker prints as vector shapes. All are
                // passed on; PdfWriter drops those whose box misses the printed area, which is only
                // known there. No layer opacity: MapViewer draws markers at their own opacity.
                if (layer is DrawingItemLayer { IsTextLayer: true } textLayer)
                {
                    var texts = textLayer.GetTextLabels()
                        .Select(label => PdfMapTextHelper.BuildMapText(label.ViewModel, new Point(label.Locateable.X, label.Locateable.Y)))
                        .OfType<PdfWriter.PdfMapText>()
                        .ToList();

                    if (texts.Count > 0)
                    {
                        layerPdfDataList.Add(new PdfWriter.LayerPdfData
                        {
                            Features = new List<Feature<Point>>(),
                            Texts = texts,
                            ZIndex = layer.ZIndex,
                            LayerName = layer.LayerName
                        });
                    }
                    continue;
                }

                // Get features for current extent and scale
                var featureSet = await layer.GetFeatureSet(boundingBox, mapScale);

                if (featureSet == null || featureSet.HasNoGeometry())
                    continue;

                var allFeatures = featureSet.Features
                    .Where(f => f.TheGeometry != null && !f.TheGeometry.IsEmpty())
                    .ToList();

                if (allFeatures.Count == 0)
                    continue;

                // Iterate through ALL symbolizers in the layer
                foreach (var symbolizer in layer.Symbolizers)
                {
                    // Labels: when the label symbolizer is enabled and visible at this scale, print
                    // each feature's label as crisp vector glyphs at its on-screen anchor point.
                    if (symbolizer is LabelSymbolizer labelSymbolizer)
                    {
                        if (labelSymbolizer.Param?.IsInScaleRangeAndSelected(1.0 / mapScale) != true)
                            continue;

                        var labels = BuildPdfLabels(allFeatures, labelSymbolizer);
                        if (labels.Count > 0)
                        {
                            var labelParam = labelSymbolizer.Param;

                            // as on the screen: half the largest point symbol or the widest line, which a label keeps clear of
                            var largestSymbol = 0.0;
                            var widestLine = 0.0;

                            foreach (var other in layer.Symbolizers)
                            {
                                if (other is not SimpleSymbolizer { Param: { } otherParam })
                                    continue;

                                widestLine = Math.Max(widestLine, otherParam.StrokeThickness);

                                if (otherParam.PointSymbol is { } symbol)
                                    largestSymbol = Math.Max(largestSymbol, Math.Max(symbol.SymbolWidth, symbol.SymbolHeight));
                            }

                            RgbColor? halo = null;

                            if (labelParam.HaloRadius > 0)
                            {
                                var haloColor = Cartography.RenderStrategy.GetHaloColor(labelParam);

                                halo = new RgbColor(haloColor.R, haloColor.G, haloColor.B, haloColor.A);
                            }

                            layerPdfDataList.Add(new PdfWriter.LayerPdfData
                            {
                                Features = new List<Feature<Point>>(),
                                Labels = labels,
                                LabelPlacement = labelParam.LabelPlacement ?? new IRI.Maptor.Core.Spatial.Labeling.LabelPlacementOptions(),
                                LabelPointDistance = largestSymbol / 2.0 + 2,
                                LabelLineDistance = widestLine / 2.0,
                                LabelHalo = halo,
                                LabelHaloRadius = labelParam.HaloRadius,
                                ZIndex = layer.ZIndex,
                                Opacity = layer.Opacity,
                                LayerName = layer.LayerName
                            });
                        }
                        continue;
                    }

                    // Check if symbolizer is in scale range
                    if (!symbolizer.IsInScaleRange(mapScale))
                        continue;

                    // Filter features using symbolizer's filter
                    var filteredFeatures = allFeatures.Where(symbolizer.IsFilterPassed).ToList();

                    if (filteredFeatures.Count == 0)
                        continue;

                    // Convert this symbolizer's visual parameters to PDF options
                    var pdfOptions = ConvertSymbolizerToPdfOptions(symbolizer);

                    // Create separate LayerPdfData for this symbolizer's filtered features
                    var layerPdfData = new PdfWriter.LayerPdfData
                    {
                        Features = filteredFeatures,
                        Options = pdfOptions,
                        ZIndex = layer.ZIndex, // Use layer's ZIndex
                        Opacity = layer.Opacity * (symbolizer.Param?.Opacity ?? 1.0),
                        LayerName = layer.LayerName
                    };

                    layerPdfDataList.Add(layerPdfData);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Error processing layer {layer.LayerName}: {ex.Message}");
            }
        }

        #region Old code

        //// Get visible vector layers that are in scale
        //var vectorLayers = allLayers.OfType<VectorLayer>()
        //    .Where(layer =>
        //        layer.Type == LayerType.VectorLayer &&
        //        layer.Visibility == System.Windows.Visibility.Visible &&
        //        layer.CanRenderLayer(mapScale))
        //    .OrderBy(layer => layer.ZIndex)
        //    .ToList();

        //// Get EditableFeatureLayer instances
        //var editableFeatureLayers = allLayers.OfType<EditableFeatureLayer>()
        //    .Where(layer =>
        //        layer.Visibility == System.Windows.Visibility.Visible &&
        //        layer.CanRenderLayer(mapScale))
        //    .OrderBy(layer => layer.ZIndex)
        //    .ToList();

        //// Get DrawingLayer instances
        //var drawingLayers = allLayers.OfType<DrawingLayer>()
        //    .Where(layer =>
        //        layer.Visibility == System.Windows.Visibility.Visible &&
        //        layer.CanRenderLayer(mapScale))
        //    .OrderBy(layer => layer.ZIndex)
        //    .ToList();

        //// Get SpecialPointLayer instances
        //var specialPointLayers = allLayers.OfType<SpecialPointLayer>()
        //    .Where(layer =>
        //        layer.Visibility == System.Windows.Visibility.Visible &&
        //        layer.CanRenderLayer(mapScale))
        //    .OrderBy(layer => layer.ZIndex)
        //    .ToList();

        //// Get SpecialLineLayer instances
        //var specialLineLayers = allLayers.OfType<SpecialLineLayer>()
        //    .Where(layer =>
        //        layer.Visibility == System.Windows.Visibility.Visible &&
        //        layer.CanRenderLayer(mapScale))
        //    .OrderBy(layer => layer.ZIndex)
        //    .ToList();

        //// Get GridLayer instances
        //var gridLayers = allLayers.OfType<GridLayer>()
        //    .Where(layer =>
        //        layer.Visibility == System.Windows.Visibility.Visible &&
        //        layer.CanRenderLayer(mapScale))
        //    .OrderBy(layer => layer.ZIndex)
        //    .ToList();

        //foreach (var layer in vectorLayers)
        //{
        //    try
        //    {
        //        // Get features for current extent
        //        var featureSet = layer.DataSource.GetAsFeatureSet(boundingBox);

        //        if (featureSet == null || featureSet.Features == null || featureSet.Features.Count == 0)
        //            continue;

        //        // Filter features that intersect with bounding box
        //        var extentGeometry = boundingBox.AsGeometry<Point>(SridHelper.WebMercator);
        //        var allFeatures = featureSet.Features
        //            .Where(f => f.TheGeometry != null &&
        //                       !f.TheGeometry.IsNullOrEmpty() &&
        //                       f.TheGeometry.Intersects(extentGeometry))
        //            .ToList();

        //        if (allFeatures.Count == 0)
        //            continue;

        //        // Iterate through ALL symbolizers in the layer
        //        foreach (var symbolizer in layer.Symbolizers)
        //        {
        //            // Skip LabelSymbolizer (labels not supported in vector PDF)
        //            if (symbolizer is LabelSymbolizer)
        //                continue;

        //            // Check if symbolizer is in scale range
        //            if (!symbolizer.IsInScaleRange(mapScale))
        //                continue;

        //            // Filter features using symbolizer's filter
        //            var filteredFeatures = allFeatures
        //                .Where(symbolizer.IsFilterPassed)
        //                .ToList();

        //            if (filteredFeatures.Count == 0)
        //                continue;

        //            // Convert this symbolizer's visual parameters to PDF options
        //            var pdfOptions = ConvertSymbolizerToPdfOptions(symbolizer);

        //            // Create separate LayerPdfData for this symbolizer's filtered features
        //            var layerPdfData = new PdfWriter.LayerPdfData
        //            {
        //                Features = filteredFeatures,
        //                Options = pdfOptions,
        //                ZIndex = layer.ZIndex, // Use layer's ZIndex
        //                Opacity = layer.Opacity * (symbolizer.Param?.Opacity ?? 1.0),
        //                LayerName = layer.LayerName
        //            };

        //            layerPdfDataList.Add(layerPdfData);
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        Debug.WriteLine($"Error processing layer {layer.LayerName}: {ex.Message}");
        //        // Continue with other layers even if one fails
        //    }
        //}

        // Process EditableFeatureLayer instances
        //foreach (var layer in editableFeatureLayers)
        //{
        //    try
        //    {
        //        var features = ConvertEditableFeatureLayerToFeatures(layer, boundingBox);
        //        if (features.Count == 0)
        //            continue;

        //        // Process symbolizers (same logic as VectorLayer)
        //        foreach (var symbolizer in layer.Symbolizers)
        //        {
        //            if (symbolizer is LabelSymbolizer)
        //                continue;

        //            if (!symbolizer.IsInScaleRange(mapScale))
        //                continue;

        //            var filteredFeatures = features.Where(symbolizer.IsFilterPassed).ToList();
        //            if (filteredFeatures.Count == 0)
        //                continue;

        //            var pdfOptions = ConvertSymbolizerToPdfOptions(symbolizer);
        //            var layerPdfData = new PdfWriter.LayerPdfData
        //            {
        //                Features = filteredFeatures,
        //                Options = pdfOptions,
        //                ZIndex = layer.ZIndex,
        //                Opacity = layer.Opacity * (symbolizer.Param?.Opacity ?? 1.0),
        //                LayerName = layer.LayerName
        //            };

        //            layerPdfDataList.Add(layerPdfData);
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        Debug.WriteLine($"Error processing EditableFeatureLayer {layer.LayerName}: {ex.Message}");
        //    }
        //}

        //// Process DrawingLayer instances
        //foreach (var layer in drawingLayers)
        //{
        //    try
        //    {
        //        var features = ConvertDrawingLayerToFeatures(layer, boundingBox);
        //        if (features.Count == 0)
        //            continue;

        //        // Process symbolizers (same logic as VectorLayer)
        //        foreach (var symbolizer in layer.Symbolizers)
        //        {
        //            if (symbolizer is LabelSymbolizer)
        //                continue;

        //            if (!symbolizer.IsInScaleRange(mapScale))
        //                continue;

        //            var filteredFeatures = features.Where(symbolizer.IsFilterPassed).ToList();
        //            if (filteredFeatures.Count == 0)
        //                continue;

        //            var pdfOptions = ConvertSymbolizerToPdfOptions(symbolizer);
        //            var layerPdfData = new PdfWriter.LayerPdfData
        //            {
        //                Features = filteredFeatures,
        //                Options = pdfOptions,
        //                ZIndex = layer.ZIndex,
        //                Opacity = layer.Opacity * (symbolizer.Param?.Opacity ?? 1.0),
        //                LayerName = layer.LayerName
        //            };

        //            layerPdfDataList.Add(layerPdfData);
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        Debug.WriteLine($"Error processing DrawingLayer {layer.LayerName}: {ex.Message}");
        //    }
        //}

        // Process SpecialPointLayer instances (no symbolizers - use default symbology)
        //foreach (var layer in specialPointLayers)
        //{
        //    try
        //    {
        //        var features = ConvertSpecialPointLayerToFeatures(layer, boundingBox);
        //        if (features.Count == 0)
        //            continue;

        //        // Use default point symbology since SpecialPointLayer has no symbolizers
        //        var defaultPointOptions = new PdfOptions
        //        {
        //            FillColor = new RgbColor(0, 0, 255, 255), // Blue
        //            StrokeColor = new RgbColor(0, 0, 0, 255), // Black
        //            StrokeWidth = 1,
        //            PointCircleRadius = 3.0,
        //            Opacity = layer.Opacity
        //        };

        //        var layerPdfData = new PdfWriter.LayerPdfData
        //        {
        //            Features = features,
        //            Options = defaultPointOptions,
        //            ZIndex = layer.ZIndex,
        //            Opacity = layer.Opacity,
        //            LayerName = layer.LayerName
        //        };

        //        layerPdfDataList.Add(layerPdfData);
        //    }
        //    catch (Exception ex)
        //    {
        //        Debug.WriteLine($"Error processing SpecialPointLayer {layer.LayerName}: {ex.Message}");
        //    }
        //}

        //// Process SpecialLineLayer instances
        //foreach (var layer in specialLineLayers)
        //{
        //    try
        //    {
        //        var features = ConvertSpecialLineLayerToFeatures(layer, boundingBox);
        //        if (features.Count == 0)
        //            continue;

        //        // Process symbolizers (same logic as VectorLayer)
        //        foreach (var symbolizer in layer.Symbolizers)
        //        {
        //            if (symbolizer is LabelSymbolizer)
        //                continue;

        //            if (!symbolizer.IsInScaleRange(mapScale))
        //                continue;

        //            var filteredFeatures = features.Where(symbolizer.IsFilterPassed).ToList();
        //            if (filteredFeatures.Count == 0)
        //                continue;

        //            var pdfOptions = ConvertSymbolizerToPdfOptions(symbolizer);
        //            var layerPdfData = new PdfWriter.LayerPdfData
        //            {
        //                Features = filteredFeatures,
        //                Options = pdfOptions,
        //                ZIndex = layer.ZIndex,
        //                Opacity = layer.Opacity * (symbolizer.Param?.Opacity ?? 1.0),
        //                LayerName = layer.LayerName
        //            };

        //            layerPdfDataList.Add(layerPdfData);
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        Debug.WriteLine($"Error processing SpecialLineLayer {layer.LayerName}: {ex.Message}");
        //    }
        //}

        //// Process GridLayer instances
        //foreach (var layer in gridLayers)
        //{
        //    try
        //    {
        //        var features = ConvertGridLayerToFeatures(layer, boundingBox);
        //        if (features.Count == 0)
        //            continue;

        //        // Filter features that intersect with bounding box
        //        var extentGeometry = boundingBox.AsGeometry<Point>(SridHelper.WebMercator);
        //        var allFeatures = features
        //            .Where(f => f.TheGeometry != null &&
        //                       !f.TheGeometry.IsNullOrEmpty() &&
        //                       f.TheGeometry.Intersects(extentGeometry))
        //            .ToList();

        //        if (allFeatures.Count == 0)
        //            continue;

        //        // Process symbolizers (same logic as VectorLayer)
        //        foreach (var symbolizer in layer.Symbolizers)
        //        {
        //            if (symbolizer is LabelSymbolizer)
        //                continue;

        //            if (!symbolizer.IsInScaleRange(mapScale))
        //                continue;

        //            var filteredFeatures = allFeatures
        //                .Where(symbolizer.IsFilterPassed)
        //                .ToList();

        //            if (filteredFeatures.Count == 0)
        //                continue;

        //            var pdfOptions = ConvertSymbolizerToPdfOptions(symbolizer);
        //            var layerPdfData = new PdfWriter.LayerPdfData
        //            {
        //                Features = filteredFeatures,
        //                Options = pdfOptions,
        //                ZIndex = layer.ZIndex,
        //                Opacity = layer.Opacity * (symbolizer.Param?.Opacity ?? 1.0),
        //                LayerName = layer.LayerName
        //            };

        //            layerPdfDataList.Add(layerPdfData);
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        Debug.WriteLine($"Error processing GridLayer {layer.LayerName}: {ex.Message}");
        //    }
        //}


        #endregion

        // Check if we have any layers to export (raster or vector)
        if (layerPdfDataList.Count == 0 && rasterLayerPdfDataList.Count == 0)
        {
            // No layers to export
            return;
        }

        // Generate PDF (pass both vector and raster layers)
        var pdfBytes = PdfWriter.WriteLayers(
            layerPdfDataList,
            boundingBox,
            mapScale,
            baseOptions,
            rasterLayerPdfDataList.Count > 0 ? rasterLayerPdfDataList : null,
            supportPdfLayers,
            decorations);

        // Save to file
        File.WriteAllBytes(fileName, pdfBytes);
    }

    /// <summary>
    /// Converts a single symbolizer's visual parameters to PDF options
    /// </summary>
    private PdfOptions ConvertSymbolizerToPdfOptions(ISymbolizer? symbolizer)
    {
        var options = new PdfOptions();

        if (symbolizer?.Param == null)
            return options;

        var visualParams = symbolizer.Param;

        // Convert fill brush to RgbColor
        if (visualParams.Fill != null)
        {
            var fillColor = visualParams.Fill.AsSolidColor();
            if (fillColor.HasValue)
            {
                options.FillColor = new RgbColor(
                    fillColor.Value.R,
                    fillColor.Value.G,
                    fillColor.Value.B,
                    fillColor.Value.A
                );
            }
        }

        // Convert stroke brush to RgbColor
        if (visualParams.Stroke != null)
        {
            var strokeColor = visualParams.Stroke.AsSolidColor();
            if (strokeColor.HasValue)
            {
                options.StrokeColor = new RgbColor(
                    strokeColor.Value.R,
                    strokeColor.Value.G,
                    strokeColor.Value.B,
                    strokeColor.Value.A
                );
            }
        }

        // Set stroke width and opacity
        options.StrokeWidth = visualParams.StrokeThickness;
        options.Opacity = visualParams.Opacity;

        // Point symbol: reproduce the on-screen marker (cross, square, icon, …). The shape lives
        // on Param.PointSymbol (a SimplePointSymbolizer), not on the symbolizer itself.
        var pointSymbol = visualParams.PointSymbol;
        if (pointSymbol != null)
        {
            // px (1/96") -> points (1/72") so the printed marker keeps its on-screen physical size.
            const double pxToPoint = 72.0 / 96.0;
            options.PointCircleRadius = Math.Max(pointSymbol.SymbolWidth, pointSymbol.SymbolHeight) / 2.0 * pxToPoint;
            options.PointMarker = PdfDecorationHelper.BuildPointMarker(pointSymbol);
        }

        return options;
    }

    /// <summary>
    /// Builds crisp vector labels for a layer's features, mirroring the on-screen label engine:
    /// text from <c>Feature.Label</c> (using the symbolizer's configured attribute), anchor from
    /// <c>Param.PositionFunc</c>, and font/color/RTL from the label symbolizer's visual parameters.
    /// Identical label strings are shaped once and reused.
    /// </summary>
    private static List<PdfWriter.PdfFeatureLabel> BuildPdfLabels(List<Feature<Point>> features, LabelSymbolizer labelSymbolizer)
    {
        var result = new List<PdfWriter.PdfFeatureLabel>();

        var param = labelSymbolizer.Param;
        var positionFunc = param?.PositionFunc;
        if (param == null || positionFunc == null)
            return result;

        var fontSizePx = param.FontSize > 0 ? param.FontSize : 12;
        var fontFamily = param.FontFamily;
        var isRtl = param.IsRtl;

        RgbColor? color = null;
        var foreground = param.Foreground?.AsSolidColor();
        if (foreground.HasValue)
            color = new RgbColor(foreground.Value.R, foreground.Value.G, foreground.Value.B, foreground.Value.A);

        // Shape each distinct label string once; reuse the glyph outlines at every anchor.
        var glyphCache = new Dictionary<string, PdfVectorLogo?>();

        var placement = param.LabelPlacement ?? new IRI.Maptor.Core.Spatial.Labeling.LabelPlacementOptions();

        // a label longer than the wrap width is broken into lines, as on the screen
        double? wrapWidth = placement.WrapWidth > 0 ? placement.WrapWidth : null;

        // the order the labels are placed in: the first ones take the room they need
        var order = placement.AllowOverlap ? null : IRI.Maptor.Core.Spatial.Labeling.LabelOrder.Create(features, placement.PriorityAttribute);

        for (var n = 0; n < features.Count; n++)
        {
            var feature = features[order?[n] ?? n];

            if (feature?.TheGeometry == null || feature.TheGeometry.IsEmpty())
                continue;

            // the symbolizer's own text: a field, or a template of text and fields
            var text = labelSymbolizer.GetText(feature);
            if (string.IsNullOrWhiteSpace(text))
                continue;

            var geometryType = feature.TheGeometry.Type;

            var isPoint = geometryType == GeometryType.Point || geometryType == GeometryType.MultiPoint;

            var isLine = geometryType == GeometryType.LineString || geometryType == GeometryType.MultiLineString;

            // a label turned along a line stays on one line
            var isOneLine = wrapWidth is null || (placement.AutoPosition && isLine && placement.FollowLine);

            var key = isOneLine ? text : "\n" + text;

            if (!glyphCache.TryGetValue(key, out var glyphs))
            {
                glyphs = isOneLine
                    ? PdfDecorationHelper.RenderTextToVector(text.Replace('\n', ' '), fontSizePx, fontFamily, isRtl)
                    : PdfDecorationHelper.RenderTextToVector(text, fontSizePx, fontFamily, isRtl, wrapWidth, maxLines: 4);

                glyphCache[key] = glyphs;
            }

            if (glyphs == null)
                continue;

            Point anchor;
            try
            {
                anchor = positionFunc(feature.TheGeometry);
            }
            catch
            {
                continue;
            }

            if (anchor == null)
                continue;

            result.Add(new PdfWriter.PdfFeatureLabel
            {
                Glyphs = glyphs,
                Anchor = anchor,
                Color = color,
                Text = text,
                IsPoint = isPoint,
                Geometry = isPoint ? null : feature.TheGeometry,
            });
        }

        return result;
    }

    /// <summary>
    /// Converts EditableFeatureLayer to Feature collection
    /// </summary>
    //private List<Feature<Point>> ConvertEditableFeatureLayerToFeatures(EditableFeatureLayer layer, BoundingBox boundingBox)
    //{
    //    var geometry = layer.GetFinalGeometry();
    //    if (geometry == null || geometry.IsNullOrEmpty())
    //        return new List<Feature<Point>>();

    //    // Check if geometry intersects bounding box
    //    var extentGeometry = boundingBox.AsGeometry<Point>(SridHelper.WebMercator);
    //    if (!geometry.Intersects(extentGeometry))
    //        return new List<Feature<Point>>();

    //    return new List<Feature<Point>> { new Feature<Point>(geometry) };
    //}

    /// <summary>
    /// Converts DrawingLayer to Feature collection
    /// </summary>
    //private List<Feature<Point>> ConvertDrawingLayerToFeatures(DrawingLayer layer, BoundingBox boundingBox)
    //{
    //    var geometry = layer.GetFinalGeometry();
    //    if (geometry == null || geometry.IsNullOrEmpty())
    //        return new List<Feature<Point>>();

    //    var extentGeometry = boundingBox.AsGeometry<Point>(SridHelper.WebMercator);
    //    if (!geometry.Intersects(extentGeometry))
    //        return new List<Feature<Point>>();

    //    return new List<Feature<Point>> { new Feature<Point>(geometry) };
    //}

    /// <summary>
    /// Converts SpecialPointLayer to Feature collection
    /// </summary>
    //private List<Feature<Point>> ConvertSpecialPointLayerToFeatures(SpecialPointLayer layer, BoundingBox boundingBox)
    //{
    //    if (layer.Items == null || layer.Items.Count == 0)
    //        return new List<Feature<Point>>();

    //    // Filter points within bounding box
    //    var points = layer.Items
    //        .Where(item => boundingBox.Contains(new Point(item.X, item.Y)))
    //        .Select(item => new Point(item.X, item.Y))
    //        .ToList();

    //    if (points.Count == 0)
    //        return new List<Feature<Point>>();

    //    // Create single Point or MultiPoint geometry
    //    Geometry<Point> geometry;
    //    if (points.Count == 1)
    //    {
    //        geometry = Geometry<Point>.Create(points, GeometryType.Point, SridHelper.WebMercator);
    //    }
    //    else
    //    {
    //        geometry = Geometry<Point>.Create(points, GeometryType.MultiPoint, SridHelper.WebMercator);
    //    }

    //    return new List<Feature<Point>> { new Feature<Point>(geometry) };
    //}

    /// <summary>
    /// Converts SpecialLineLayer to Feature collection
    /// </summary>
    //private List<Feature<Point>> ConvertSpecialLineLayerToFeatures(SpecialLineLayer layer, BoundingBox boundingBox)
    //{
    //    var pointCollection = layer.PointCollection;
    //    if (pointCollection == null || pointCollection.Count < 2)
    //        return new List<Feature<Point>>();

    //    // Check if line intersects bounding box
    //    var lineGeometry = Geometry<Point>.Create(pointCollection, GeometryType.LineString, SridHelper.WebMercator);
    //    var extentGeometry = boundingBox.AsGeometry<Point>(SridHelper.WebMercator);

    //    if (!lineGeometry.Intersects(extentGeometry))
    //        return new List<Feature<Point>>();

    //    return new List<Feature<Point>> { new Feature<Point>(lineGeometry) };
    //}

    /// <summary>
    /// Converts GridLayer to Feature collection
    /// </summary>
    //private List<Feature<Point>> ConvertGridLayerToFeatures(GridLayer layer, BoundingBox boundingBox)
    //{
    //    if (layer.DataSource == null)
    //        return new List<Feature<Point>>();

    //    var featureSet = layer.DataSource.GetAsFeatureSet(boundingBox);
    //    if (featureSet?.Features == null || featureSet.Features.Count == 0)
    //        return new List<Feature<Point>>();

    //    return featureSet.Features
    //        .Where(f => f.TheGeometry != null && !f.TheGeometry.IsNullOrEmpty())
    //        .ToList();
    //}

    public async Task SetPrintAreaAsync()
    {
        // select a rectangle 
        var polygon = await GetDrawingAsync(DrawMode.Rectangle);

        if (polygon.IsNullOrEmpty())
            return;

        var boundingBox = polygon.Result.GetBoundingBox();

        PrintArea = boundingBox;
    }

    #endregion


    private async Task ShowExceptionMessageAsync(Exception ex)
    {
        if (ex is DomainException domainException)
        {
            await this.DialogService.ShowErrorMessage(domainException);
        }
        else if (ex is IOException)
        {
            await this.DialogService.ShowErrorMessage(MaptorLockedFileException.Instance);
            //await DialogService.ShowMessageAsync(_fileLockedError, _error, owner);
        }
        else if (ex is UnauthorizedAccessException)
        {
            await this.DialogService.ShowErrorMessage(MaptorLockedFileException.Instance);
            //await DialogService.ShowMessageAsync(_fileLockedError, _error, owner);
        }
        else if (ex is FormatException)
        {
            await this.DialogService.ShowErrorMessage(MaptorFormatException.Instance);
        }
        else
        {
            // the dialog only says "unknown error": the log is the one place the cause can be read
            System.Diagnostics.Trace.TraceError($"Unexpected error: {ex}");

            await this.DialogService.ShowErrorMessage(new MaptorUnknownException(ex.Message));
        }
    }

    #region Geometry check on open

    /// <summary>
    /// Checks the features of a file being added (<see cref="GeometryValidator"/>; cheap next to reading the file).
    /// The layer is always added: wrong ring orientation is fixed, every other problem is kept as read and reported
    /// in a notification that points to Layer Settings › Geometry. Returns the features to add, in the same order.
    /// </summary>
    protected async Task<List<Feature<Point>>> CheckGeometriesOnOpenAsync(IReadOnlyList<Feature<Point>> features, string layerName)
    {
        if (features is null || features.Count == 0)
            return features?.ToList() ?? new List<Feature<Point>>();

        var report = await Task.Run(() => GeometryValidator.Validate(features));

        if (report.IsClean)
            return features.ToList();

        // the notification draws text as given, so the counts are localized here (Persian digits in Persian)
        var message = report.NeedsUserDecision
            ? string.Format(LocalizationManager.Instance["message_geometryIssues_found"], LocalizationManager.GetLocalizedNumberString(report.InvalidFeatureCount), layerName)
            : string.Format(LocalizationManager.Instance["message_geometryIssues_orientationFixed"], LocalizationManager.GetLocalizedNumberString(report.AutomaticallyFixedFeatureCount), layerName);

        DialogService.ShowNotification(message);

        return GeometryRepair.KeepAsIs(report);
    }

    /// <summary>
    /// The same check for a data source a reader has just built (GeoJSON, TopoJSON, EsriJSON, CSV/TSV): orientation
    /// fixes are written back to the source's features, which nothing has used yet.
    /// </summary>
    protected async Task CheckGeometriesOnOpenAsync(MemoryDataSource dataSource, string layerName)
    {
        var featureSet = await dataSource.GetAsFeatureSetAsync();

        var features = featureSet?.Features;

        if (features is null || features.Count == 0)
            return;

        var checkedFeatures = await CheckGeometriesOnOpenAsync(features, layerName);

        // KeepAsIs keeps every feature in order; only features with a fixed orientation are new objects
        if (checkedFeatures.Count != features.Count)
            return;

        for (int i = 0; i < features.Count; i++)
        {
            if (!ReferenceEquals(checkedFeatures[i], features[i]))
                features[i].TheGeometry = checkedFeatures[i].TheGeometry;
        }
    }

    #endregion


    public void Refresh(bool isNewExtent)
    {
        RequestRefresh?.Invoke(isNewExtent);
    }


    //*****************************************Project File**********************************************************
    #region Project

    private const string _projectFileFilter = "Maptor Project (*." + MapProjectFile.Extension + ")|*." + MapProjectFile.Extension;

    private string? _currentProjectFilePath;

    /// <summary>
    /// Full path of the currently open project file, or null when no project is open.
    /// </summary>
    public string? CurrentProjectFilePath
    {
        get => _currentProjectFilePath;
        private set
        {
            _currentProjectFilePath = value;
            RaisePropertyChanged();
        }
    }

    /// <summary>
    /// Hook for applications to append app-specific data (e.g. server layer overrides)
    /// to the project before it is written to disk.
    /// </summary>
    protected virtual void OnSaveProject(MapProject project) { }

    /// <summary>
    /// Hook for applications to consume app-specific data after a loaded project
    /// has been applied to the map.
    /// </summary>
    protected virtual Task OnProjectLoadedAsync(MapProject project) => Task.CompletedTask;

    public async Task SaveProjectAsync(object? owner)
    {
        if (string.IsNullOrWhiteSpace(CurrentProjectFilePath))
            await SaveProjectAsAsync(owner);
        else
            await SaveProjectToAsync(CurrentProjectFilePath!);
    }

    public async Task SaveProjectAsAsync(object? owner)
    {
        var suggestedName = string.IsNullOrWhiteSpace(CurrentProjectFilePath)
            ? $"project.{MapProjectFile.Extension}"
            : Path.GetFileName(CurrentProjectFilePath);

        var fileName = await DialogService.ShowSaveFileDialogAsync(_projectFileFilter, owner, suggestedName);

        if (string.IsNullOrWhiteSpace(fileName))
            return;

        await SaveProjectToAsync(fileName!);
    }

    public async Task SaveProjectToAsync(string fileName)
    {
        try
        {
            IsBusy = true;

            var service = new MapProjectService(this);

            var project = service.BuildProject(fileName);

            OnSaveProject(project);

            MapProjectFile.Save(fileName, project);

            CurrentProjectFilePath = fileName;

            await ShowProjectItemsAsync(IRI.Maptor.Presentation.Core.Properties.Resources.message_project_notSaved, service.NotSaved, null);
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task OpenProjectAsync(object? owner)
    {
        var fileName = await DialogService.ShowOpenFileDialogAsync(_projectFileFilter, owner);

        if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
            return;

        var confirmed = await DialogService.ShowYesNoDialogAsync(IRI.Maptor.Presentation.Core.Properties.Resources.message_project_confirmReplace, owner);

        if (confirmed != true)
            return;

        await OpenProjectFromAsync(fileName!, owner);
    }

    public async Task OpenProjectFromAsync(string fileName, object? owner = null)
    {
        try
        {
            IsBusy = true;

            var project = MapProjectFile.Load(fileName);

            if (project is null || project.FormatVersion > MapProjectFile.SupportedFormatVersion)
            {
                await DialogService.ShowMessageAsync(IRI.Maptor.Presentation.Core.Properties.Resources.message_project_unsupportedVersion, null, owner);

                return;
            }

            var result = await new MapProjectService(this).ApplyAsync(project, fileName);

            await OnProjectLoadedAsync(project);

            CurrentProjectFilePath = fileName;

            await ShowProjectItemsAsync(IRI.Maptor.Presentation.Core.Properties.Resources.message_project_skippedLayers, result.SkippedLayers, owner);

            await ShowProjectItemsAsync(IRI.Maptor.Presentation.Core.Properties.Resources.message_project_notRestored, result.NotRestored, owner);
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Tells the user which items a project save or open left out; nothing is shown when there are none.</summary>
    private async Task ShowProjectItemsAsync(string messageFormat, IReadOnlyCollection<string> items, object? owner)
    {
        if (items.Count == 0)
            return;

        await DialogService.ShowMessageAsync(string.Format(messageFormat, string.Join(", ", items)), null, owner);
    }

    private RelayCommand? _saveProjectCommand;
    public RelayCommand SaveProjectCommand => _saveProjectCommand ??= new RelayCommand(async param => await SaveProjectAsync(param));

    private RelayCommand? _saveProjectAsCommand;
    public RelayCommand SaveProjectAsCommand => _saveProjectAsCommand ??= new RelayCommand(async param => await SaveProjectAsAsync(param));

    private RelayCommand? _openProjectCommand;
    public RelayCommand OpenProjectCommand => _openProjectCommand ??= new RelayCommand(async param => await OpenProjectAsync(param));

    #endregion



    //*****************************************File Formats *********************************************************
    #region Shapefile/Worldfile/GeoJson/KML/KMZ/Csv/Tsv/ZippedImagePyramid/etc.

    public virtual async Task AddShapefile(object owner, int? maxSizeInKB)
    {
        IsBusy = true;

        var fileName = await DialogService.ShowOpenFileDialogAsync(DataSourceKind.Shapefile/*"shapefile|*.shp"*/, owner);

        if (!File.Exists(fileName))
        {
            IsBusy = false;

            return;
        }

        FileInfo info = new FileInfo(fileName);

        if (!this.MapSettings.AllowLargeDataLoading && maxSizeInKB.HasValue && info.Length / 10000.0 > maxSizeInKB) //5k
        {
            await ShowExceptionMessageAsync(MaptorFileSizeExceedToOpenException.Instance);

            //await DialogService.ShowMessageAsync("حجم فایل انتخابی بیش از حد مجاز است", "خطا", owner);
            IsBusy = false;

            return;
        }

        System.Diagnostics.Debug.WriteLine($"***** AddShapefile begin {DateTime.Now.ToLongTimeString()}");

        await AddShapefile(fileName, owner);

        System.Diagnostics.Debug.WriteLine($"***** AddShapefile end {DateTime.Now.ToLongTimeString()}");
    }

    /// <summary><c>fallbackSrid</c>: the CRS the user chose for a shapefile without a readable .prj; the .prj wins when there is one.</summary>
    public async Task AddShapefile(string fileName, object owner, int? fallbackSrid = null)
    {
        try
        {
            var dataSource = ShapefileDataSourceFactory.CreateLazy(fileName, /*SrsBases.WebMercator,*/ null, fallbackSrid);

            var vectorLayer = new VectorLayer(Path.GetFileNameWithoutExtension(fileName),
                                dataSource,
                                [SimpleSymbolizer.Create(null, BrushHelper.PickBrush(), 3, 1)], //new VisualParameters(null, BrushHelper.PickBrush(), 3, 1),
                                LayerType.VectorLayer,
                                RenderMode.Default,
                                RasterizationMethod.GdiPlus,
                                ScaleInterval.All,
                                LegendViewModel.DefaultTocGroup)
            {
                IsSearchable = true
            };

            AddLayer(vectorLayer);
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
            //await DialogService.ShowMessageAsync(ex.Message, _error, owner);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public virtual async Task AddKmlfile(object owner, int? maxSizeInKB)
    {
        IsBusy = true;

        var fileName = await DialogService.ShowOpenFileDialogAsync(DataSourceKind.Kml/*"Keyhole Markup Language (KML)|*.kml"*/, owner);

        if (!File.Exists(fileName))
        {
            IsBusy = false;

            return;
        }

        FileInfo info = new FileInfo(fileName);

        if (maxSizeInKB.HasValue && info.Length / 10000.0 > maxSizeInKB) //5k
        {
            await ShowExceptionMessageAsync(MaptorFileSizeExceedToOpenException.Instance);
            //await DialogService.ShowMessageAsync("حجم فایل انتخابی بیش از حد مجاز است", "خطا", owner);
            IsBusy = false;

            return;
        }

        await AddKmlfile(fileName, owner);
    }

    public async Task AddKmlfile(string fileName, object owner)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
                throw new MaptorFileNotFoundException(fileName);

            List<Feature<Point>> features;

            try
            {
                var kmlFeatures = await KmlReader.ReadFeaturesFromFileAsync(fileName);
                features = kmlFeatures.ToFeatures();
            }
            catch
            {
                features = new List<Feature<Point>>();
            }

            if (features.IsNullOrEmpty())
            {
                try
                {
                    var geometries = await KmlReader.ReadFromFileAsync(fileName);
                    features = geometries.ToFeatures();
                }
                catch
                {
                    features = new List<Feature<Point>>();
                }
            }

            if (features.IsNullOrEmpty())
            {
                throw new MaptorEmptyFileException();
                //await DialogService.ShowMessageAsync("هیچ عارضه‌ای در فایل KML یافت نشد.", _error, owner);
                //return;
            }

            // checked while still geodetic, so out-of-range longitudes/latitudes are found
            features = await CheckGeometriesOnOpenAsync(features, Path.GetFileNameWithoutExtension(fileName));

            features = features.Select(f => f.Transform(MapProjects.GeodeticWgs84ToWebMercator<Point>, SridHelper.WebMercator)).ToList();

            // the sub-layers share the file: saving one writes all of them (KmlDataSource.CreateForFile)
            AddKmlLayers(Path.GetFileNameWithoutExtension(fileName), features, groups => KmlDataSource.CreateForFile(fileName, groups));
        }
        //catch (IOException)
        //{
        //    await HandleError(FileIsLockedException.Instance);
        //    //await DialogService.ShowMessageAsync(_fileLockedError, _error, owner);
        //}
        //catch (UnauthorizedAccessException)
        //{
        //    await HandleError(FileIsLockedException.Instance);
        //    //await DialogService.ShowMessageAsync(_fileLockedError, _error, owner);
        //}
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
            //await DialogService.ShowMessageAsync(ex.Message, _error, owner);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Adds pasted KML text as a layer (one sub-layer per geometry category, as for a file). The text is kept on the
    /// data source so a project can rebuild the layer; there is no file, so saving edits writes nothing.
    /// </summary>
    public async Task AddKmlText(string rawKml)
    {
        try
        {
            IsBusy = true;

            if (string.IsNullOrWhiteSpace(rawKml))
                return;

            // same two readers, in the same order, as AddKmlfile
            var features = await Task.Run(() =>
            {
                try
                {
                    var parsed = KmlReader.ParseFeatures(rawKml).ToFeatures();

                    if (!parsed.IsNullOrEmpty())
                        return parsed;
                }
                catch
                {
                }

                try
                {
                    return KmlReader.Parse(rawKml).ToFeatures();
                }
                catch
                {
                    return new List<Feature<Point>>();
                }
            });

            if (features.IsNullOrEmpty())
                throw MaptorEmptyFileException.Instance;

            const string layerName = "KML Import";

            // checked while still geodetic, so out-of-range longitudes/latitudes are found
            features = await CheckGeometriesOnOpenAsync(features, layerName);

            features = features.Select(f => f.Transform(MapProjects.GeodeticWgs84ToWebMercator<Point>, SridHelper.WebMercator)).ToList();

            AddKmlLayers(layerName, features, groups => KmlDataSource.CreateFromText(rawKml, groups));
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// The layers of KML features already in Web Mercator. They are grouped by geometry category (Point/Polyline/Polygon),
    /// so a KML with mixed feature types (e.g. points + polygon) is loaded as a GroupLayer with one VectorLayer per
    /// category; single- and multi-part of the same kind (Polygon + MultiPolygon) merge. One category gives one plain
    /// layer. <paramref name="createDataSources"/> makes one data source per group, in order.
    /// </summary>
    private void AddKmlLayers(string layerName, List<Feature<Point>> features, Func<IEnumerable<List<Feature<Point>>>, List<KmlDataSource>> createDataSources)
    {
        var groups = features.GroupBy(f => f.GeometryType.GetCategory()).ToList();

        var dataSources = createDataSources(groups.Select(g => g.ToList()));

        if (groups.Count == 1)
        {
            var symbolizers = features.CreateSymbolizersFromKml(features.First().GeometryType);

            AddLayer(new VectorLayer(layerName,
                                dataSources[0],
                                symbolizers,
                                LayerType.VectorLayer,
                                RenderMode.Default,
                                RasterizationMethod.GdiPlus,
                                ScaleInterval.All,
                                LegendViewModel.DefaultTocGroup)
            {
                IsSearchable = true
            });

            return;
        }

        // searchable so identify/search descend into the sub-layers (each keeps its own flag)
        var groupLayer = new GroupLayer(layerName) { IsSearchable = true };

        foreach (var (group, dataSource) in groups.Zip(dataSources))
        {
            var groupFeatures = group.ToList();

            var symbolizers = groupFeatures.CreateSymbolizersFromKml(groupFeatures.First().GeometryType);

            groupLayer.AddSubLayer(new VectorLayer($"{layerName}-{group.Key}",
                                dataSource,
                                symbolizers,
                                LayerType.VectorLayer,
                                RenderMode.Default,
                                RasterizationMethod.GdiPlus,
                                ScaleInterval.All,
                                LegendViewModel.DefaultTocGroup)
            {
                IsSearchable = true
            });
        }

        AddLayer(groupLayer);
    }

    public virtual async Task AddKmzfile(object owner, int? maxSizeInKB)
    {
        IsBusy = true;

        var fileName = await DialogService.ShowOpenFileDialogAsync(DataSourceKind.Kmz/*"Compressed KML files (KMZ)|*.kmz"*/, owner);

        if (!File.Exists(fileName))
        {
            IsBusy = false;

            return;
        }

        FileInfo info = new FileInfo(fileName);

        if (maxSizeInKB.HasValue && info.Length / 10000.0 > maxSizeInKB) //5k
        {
            await DialogService.ShowMessageAsync("حجم فایل انتخابی بیش از حد مجاز است", "خطا", owner);

            return;
        }

        await AddKmzfile(fileName, owner);
    }

    public async Task AddKmzfile(string fileName, object owner)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
                throw new MaptorFileNotFoundException(fileName);
            //throw new System.IO.FileNotFoundException($"KMZ file '{fileName}' was not found.", fileName);

            List<Feature<Point>> features;

            try
            {
                var kmzFeatures = await KmzReader.ReadFeaturesFromFileAsync(fileName);
                features = kmzFeatures.ToFeatures();
            }
            catch
            {
                features = new List<Feature<Point>>();
            }

            if (features.IsNullOrEmpty())
            {
                try
                {
                    var geometries = await KmzReader.ReadFromFileAsync(fileName);
                    features = geometries.ToFeatures();
                }
                catch
                {
                    features = new List<Feature<Point>>();
                }
            }

            if (features.IsNullOrEmpty())
            {
                //await DialogService.ShowMessageAsync("هیچ عارضه‌ای در فایل KML یافت نشد.", _error, owner);
                await ShowExceptionMessageAsync(new MaptorEmptyFileException());

                return;
            }

            // checked while still geodetic, so out-of-range longitudes/latitudes are found
            features = await CheckGeometriesOnOpenAsync(features, Path.GetFileNameWithoutExtension(fileName));

            features = features.Select(f => f.Transform(MapProjects.GeodeticWgs84ToWebMercator<Point>, SridHelper.WebMercator)).ToList();

            // Group by geometry category (Point/Polyline/Polygon) so that a KMZ with mixed feature
            // types (e.g. points + polygon) is loaded as a GroupLayer with one VectorLayer per
            // category - single- and multi-part of the same kind (Polygon + MultiPolygon) merge.
            var groups = features.GroupBy(f => f.GeometryType.GetCategory()).ToList();

            if (groups.Count == 1)
            {
                var dataSource = KmzDataSource.Create(fileName, features);

                var symbolizers = features.CreateSymbolizersFromKml(features.First().GeometryType);

                var vectorLayer = new VectorLayer(Path.GetFileNameWithoutExtension(fileName),
                                    dataSource,
                                    symbolizers,
                                    LayerType.VectorLayer,
                                    RenderMode.Default,
                                    RasterizationMethod.GdiPlus,
                                    ScaleInterval.All,
                                    LegendViewModel.DefaultTocGroup)
                {
                    IsSearchable = true
                };

                AddLayer(vectorLayer);
            }
            else
            {
                // searchable so identify/search descend into the sub-layers (each keeps its own flag)
                var groupLayer = new GroupLayer(Path.GetFileNameWithoutExtension(fileName)) { IsSearchable = true };

                // the sub-layers share the file: saving one writes all of them (KmzDataSource.CreateForFile)
                var dataSources = KmzDataSource.CreateForFile(fileName, groups.Select(g => g.ToList()));

                foreach (var (group, dataSource) in groups.Zip(dataSources))
                {
                    var groupFeatures = group.ToList();

                    var symbolizers = groupFeatures.CreateSymbolizersFromKml(groupFeatures.First().GeometryType);

                    var vectorLayer = new VectorLayer($"{Path.GetFileNameWithoutExtension(fileName)}-{group.Key}",
                                        dataSource,
                                        symbolizers,
                                        LayerType.VectorLayer,
                                        RenderMode.Default,
                                        RasterizationMethod.GdiPlus,
                                        ScaleInterval.All,
                                        LegendViewModel.DefaultTocGroup)
                    {
                        IsSearchable = true
                    };

                    groupLayer.AddSubLayer(vectorLayer);
                }

                AddLayer(groupLayer);
            }
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        //catch (IOException)
        //{
        //    await DialogService.ShowMessageAsync(_fileLockedError, _error, owner);
        //}
        //catch (UnauthorizedAccessException)
        //{
        //    await DialogService.ShowMessageAsync(_fileLockedError, _error, owner);
        //}
        //catch (Exception ex)
        //{
        //    await DialogService.ShowMessageAsync(ex.Message, _error, owner);
        //}
        finally
        {
            IsBusy = false;
        }
    }

    public virtual async Task AddGpxfile(object owner, int? maxSizeInKB = null)
    {
        IsBusy = true;

        var fileName = await DialogService.ShowOpenFileDialogAsync(DataSourceKind.Gpx/*"GPS Exchange Format (GPX)|*.gpx"*/, owner);

        if (!File.Exists(fileName))
        {
            IsBusy = false;
            return;
        }

        if (maxSizeInKB.HasValue)
        {
            var info = new FileInfo(fileName);
            if (info.Length / 1000.0 > maxSizeInKB)
            {
                //await DialogService.ShowMessageAsync("حجم فایل انتخابی بیش از حد مجاز است", _error, owner);
                await ShowExceptionMessageAsync(MaptorFileSizeExceedToOpenException.Instance);

                IsBusy = false;

                return;
            }
        }

        await AddGpxfile(fileName, owner);
    }

    public async Task AddGpxfile(string fileName, object owner)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
                throw new MaptorFileNotFoundException(fileName);
            //throw new System.IO.FileNotFoundException($"GPX file '{fileName}' was not found.", fileName);

            var features = new List<Feature<Point>>();

            //try
            //{
            var parsed = GpxFormat.Parse(fileName);

            foreach (var wpt in parsed.Waypoints)
            {
                var point = new Point(wpt.Longitude, wpt.Latitude);
                var geom = Geometry<Point>.CreatePointOrLineString(new List<Point> { point }, SridHelper.GeodeticWGS84);
                var attrs = new Dictionary<string, object?>();
                if (!string.IsNullOrWhiteSpace(wpt.Name)) attrs["name"] = wpt.Name;
                if (!string.IsNullOrWhiteSpace(wpt.Description)) attrs["description"] = wpt.Description;
                if (wpt.Elevation.HasValue) attrs["elevation"] = wpt.Elevation.Value;
                features.Add(new Feature<Point>(geom, attrs));
            }

            foreach (var route in parsed.Routes)
            {
                if (route.RoutePoints == null || route.RoutePoints.Count < 2) continue;
                var points = route.RoutePoints.Select(p => new Point(p.Longitude, p.Latitude)).ToList();
                var geom = Geometry<Point>.CreatePointOrLineString(points, SridHelper.GeodeticWGS84);
                var attrs = new Dictionary<string, object?>();
                if (!string.IsNullOrWhiteSpace(route.Name)) attrs["name"] = route.Name;
                features.Add(new Feature<Point>(geom, attrs));
            }

            foreach (var track in parsed.Tracks)
            {
                foreach (var segment in track.Segments ?? Enumerable.Empty<GpxTrackSegment>())
                {
                    if (segment.TrackPoints == null || segment.TrackPoints.Count < 2) continue;
                    var points = segment.TrackPoints
                        .Select(p => new Point(p.Longitude, p.Latitude))
                        .ToList();
                    var geom = Geometry<Point>.CreatePointOrLineString(points, SridHelper.GeodeticWGS84);
                    var attrs = new Dictionary<string, object?>();
                    if (!string.IsNullOrWhiteSpace(track.Name)) attrs["name"] = track.Name;
                    features.Add(new Feature<Point>(geom, attrs));
                }
            }
            //}
            //catch (Exception ex)
            //{
            //    throw;
            //    //await DialogService.ShowMessageAsync(ex.Message, _error, owner);
            //    //return;
            //}

            if (features.IsNullOrEmpty())
            {
                throw MaptorEmptyFileException.Instance;
                //await DialogService.ShowMessageAsync("هیچ عارضه‌ای در فایل GPX یافت نشد.", _error, owner);
                //return;
            }

            // checked while still geodetic, so out-of-range longitudes/latitudes are found
            features = await CheckGeometriesOnOpenAsync(features, Path.GetFileNameWithoutExtension(fileName));

            features = features.Select(f => f.Transform(MapProjects.GeodeticWgs84ToWebMercator<Point>, SridHelper.WebMercator)).ToList();

            var dataSource = GpxDataSource.Create(fileName, features);
            var geometryType = features.First().GeometryType/*TheGeometry.Type*/;
            var symbolizers = features.CreateSymbolizersFromKml(geometryType);

            var vectorLayer = new VectorLayer(Path.GetFileNameWithoutExtension(fileName),
                                dataSource,
                                symbolizers,
                                LayerType.VectorLayer,
                                RenderMode.Default,
                                RasterizationMethod.GdiPlus,
                                ScaleInterval.All,
                                LegendViewModel.DefaultTocGroup)
            {
                IsSearchable = true
            };

            AddLayer(vectorLayer);
        }
        //catch (IOException)
        //{
        //    await DialogService.ShowMessageAsync(_fileLockedError, _error, owner);
        //}
        //catch (UnauthorizedAccessException)
        //{
        //    await DialogService.ShowMessageAsync(_fileLockedError, _error, owner);
        //}
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);

            //await DialogService.ShowMessageAsync(ex.Message, _error, owner);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public virtual async Task AddDxffile(int? maxSizeInKB)
    {
        // IsBusy is raised only after the dialog returns: the busy overlay animates under the
        // blurred owner window, and that full-window re-render per frame slowed the dialog's open.
        var result = await DialogService.ShowDxfOpenDialogAsync(ownerWindow: null);

        if (result == null)
            return;

        if (!File.Exists(result.FilePath))
            return;

        FileInfo info = new FileInfo(result.FilePath);

        if (maxSizeInKB.HasValue && info.Length / 10000.0 > maxSizeInKB) //5k
        {
            await ShowExceptionMessageAsync(MaptorFileSizeExceedToOpenException.Instance);
            //await DialogService.ShowMessageAsync("حجم فایل انتخابی بیش از حد مجاز است", "خطا", ownerWindow: null);
            return;
        }

        IsBusy = true;

        await AddDxffile(result.FilePath, owner: null, result.SelectedSrid);
    }

    public async Task AddDxffile(string fileName, object owner, int sourceSrid)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
                throw new MaptorFileNotFoundException(fileName);
            //throw new System.IO.FileNotFoundException($"DXF file '{fileName}' was not found.", fileName);

            // a DWG drawing gives the same features as a DXF one, and is read only
            bool isDwg = string.Equals(Path.GetExtension(fileName), ".dwg", StringComparison.OrdinalIgnoreCase);

            var dxfFeatures = isDwg
                ? await IRI.Maptor.Core.Spatial.IO.Dwg.DwgReader.ReadFeaturesFromFile(fileName, sourceSrid)
                : await DxfReader.ReadFeaturesFromFile(fileName, sourceSrid);

            if (dxfFeatures.IsNullOrEmpty())
            {
                throw MaptorEmptyFileException.Instance;
                //await DialogService.ShowMessageAsync("هیچ عارضه‌ای در فایل DXF یافت نشد.", _error, owner);
                //return;
            }

            if (dxfFeatures.Any(f => f.Geometry.Srid == 0))
            {
                throw MaptorDxfSrsNotFoundException.Instance;
                //await DialogService.ShowMessageAsync("سیستم مختصات DXF یافت نشد.", _error, owner);
                //return;
            }

            // Group by geometry category (Point/Polyline/Polygon) so single- and multi-part of the
            // same kind (e.g. Polygon + MultiPolygon) merge into one sub-layer, like KML/KMZ.
            // CAD annotation (text, dimensions, arrows, ...) goes to separate "-other" sub-layers:
            // the plain sub-layers then hold only real-world features.
            var groups = dxfFeatures
                .GroupBy(f => (Category: f.Geometry.Type.GetCategory(), f.IsAnnotation))
                .OrderBy(g => g.Key.IsAnnotation)
                .ThenBy(g => g.Key.Category)
                .ToList();

            // create the parent group layer; searchable so identify/search descend into the
            // sub-layers ("-other" annotation sub-layers stay non-searchable on their own flag)
            GroupLayer groupLayer = new GroupLayer(Path.GetFileNameWithoutExtension(fileName)) { IsSearchable = true };

            var groupFeatures = new List<List<Feature<Point>>>(groups.Count);

            foreach (var group in groups)
            {
                var features = group.Select(f =>
                {
                    var feature = f.Geometry.AsFeature(); // Area, Length

                    feature.Attributes["DxfLayer"] = f.DxfLayerName;
                    feature.Attributes["Entity"] = f.EntityType;
                    feature.Attributes["Color"] = f.Color ?? string.Empty;

                    if (!string.IsNullOrEmpty(f.Text))
                        feature.Attributes["Text"] = f.Text;

                    return feature;
                }).ToList();

                if (features.IsNullOrEmpty())
                {
                    throw MaptorEmptyFileException.Instance;
                    //await DialogService.ShowMessageAsync("هیچ عارضه‌ای در فایل DXF یافت نشد.", _error, owner);
                    //return;
                }

                groupFeatures.Add(features.Select(f => f.Project(SrsBases.WebMercator/*new WebMercator()*/)).ToList());
            }

            // one check (and one notification) for the whole file; KeepAsIs keeps every feature in order,
            // so the checked list is cut back into the groups by their sizes
            var checkedFeatures = await CheckGeometriesOnOpenAsync(groupFeatures.SelectMany(g => g).ToList(), Path.GetFileNameWithoutExtension(fileName));

            for (int i = 0, start = 0; i < groupFeatures.Count; start += groupFeatures[i].Count, i++)
                groupFeatures[i] = checkedFeatures.GetRange(start, groupFeatures[i].Count);

            foreach (var (group, features) in groups.Zip(groupFeatures))
            {
                MemoryDataSource dataSource = isDwg
                    ? DwgDataSource.Create(fileName, features, sourceSrid)
                    : DxfDataSource.Create(fileName, features, sourceSrid);

                //var geometryType = features.First().GeometryType/*TheGeometry.Type*/;

                var symbolizers = new List<ISymbolizer> { SimpleSymbolizer.Create(null, BrushHelper.PickBrush(), 3, 1) };

                var layerName = group.Key.IsAnnotation
                    ? $"{Path.GetFileNameWithoutExtension(fileName)}-{group.Key.Category}-other"
                    : $"{Path.GetFileNameWithoutExtension(fileName)}-{group.Key.Category}";

                var vectorLayer = new VectorLayer(layerName,
                                    dataSource,
                                    symbolizers,
                                    LayerType.VectorLayer,
                                    RenderMode.Default,
                                    RasterizationMethod.GdiPlus,
                                    ScaleInterval.All,
                                    LegendViewModel.DefaultTocGroup)
                {
                    // annotation ("-other") layers are display-only CAD decoration
                    IsSearchable = !group.Key.IsAnnotation
                };

                groupLayer.AddSubLayer(vectorLayer);
            }

            AddLayer(groupLayer);
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
            //await DialogService.ShowMessageAsync(ex.Message, _error, owner);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public virtual async Task AddWgs84Worldfile(object owner)
    {
        IsBusy = true;

        var fileName = await DialogService.ShowOpenFileDialogAsync(DataSourceKind.Worldfile/*"Worldfile|*.bmp;*.jpg;*.jpeg;*.png;*.tif;*.tiff"*/, owner);

        if (!File.Exists(fileName))
        {
            IsBusy = false;

            return;
        }

        await AddWorldfile(fileName, SridHelper.GeodeticWGS84, owner);
    }

    public virtual async Task AddWebMercatorWorldfile(object owner)
    {
        IsBusy = true;

        try
        {
            var fileName = await DialogService.ShowOpenFileDialogAsync(DataSourceKind.Worldfile/*"Worldfile|*.bmp;*.jpg;*.jpeg;*.png;*.tif;*.tiff"*/, owner);

            if (!File.Exists(fileName))
            {
                IsBusy = false;

                return;
            }

            await AddWorldfile(fileName, SridHelper.WebMercator, owner);
        }
        //catch (IOException)
        //{
        //    await DialogService.ShowMessageAsync(_fileLockedError, _error, owner);
        //}
        //catch (UnauthorizedAccessException)
        //{
        //    await DialogService.ShowMessageAsync(_fileLockedError, _error, owner);
        //}
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
            //await DialogService.ShowMessageAsync(ex.Message, _error, owner);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public virtual async Task AddWorldfile(string fileName, int srid, object owner)
    {
        try
        {
            var dataSource = await GeoRasterFileDataSource.CreateAsync(fileName, DataSourceKind.Worldfile, srid);

            if (dataSource == null)
                return;

            var rasterLayer = new RasterLayer(
                dataSource,
                Path.GetFileNameWithoutExtension(fileName),
                LayerType.Raster,
                .9,
                System.Windows.Visibility.Visible,
                ScaleInterval.All);

            AddLayer(rasterLayer);
        }
        //catch (IOException)
        //{
        //    await DialogService.ShowMessageAsync(_fileLockedError, _error, owner);
        //}
        //catch (UnauthorizedAccessException)
        //{
        //    await DialogService.ShowMessageAsync(_fileLockedError, _error, owner);
        //}
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
            //await DialogService.ShowMessageAsync(ex.Message, _error, owner);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public virtual async Task AddZippedImagePyramid(object owner)
    {
        IsBusy = true;

        var fileName = await DialogService.ShowOpenFileDialogAsync(DataSourceKind.ZippedImagePyramid/*"Image Pyramid file|*.pyrmd"*/, owner);

        if (!File.Exists(fileName))
        {
            IsBusy = false;

            return;
        }

        await AddZippedImagePyramid(fileName);
    }

    public async Task AddZippedImagePyramid(string fileName)
    {
        try
        {
            IsBusy = true;

            if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
                throw new MaptorFileNotFoundException(fileName);

            var rasterLayer = new RasterLayer(new ZippedImagePyramidDataSource(fileName),
                Path.GetFileNameWithoutExtension(fileName),
                LayerType.ImagePyramid,
                1,
                System.Windows.Visibility.Visible,
                ScaleInterval.All);

            AddLayer(rasterLayer);
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Opens an MBTiles tileset and adds it to the map as a group layer (one group per file).
    /// Raster tilesets are added as a single raster sub-layer; vector (MVT/PBF) tilesets are added
    /// as one vector sub-layer per <c>vector_layers</c> entry, each with default per-layer styling.
    /// </summary>
    public virtual async Task AddMBTiles(object owner)
    {
        IsBusy = true;

        var fileName = await DialogService.ShowOpenFileDialogAsync(DataSourceKind.MBTiles, owner);

        if (!File.Exists(fileName))
        {
            IsBusy = false;

            return;
        }

        await AddMBTiles(fileName);
    }

    public async Task AddMBTiles(string fileName)
    {
        try
        {
            IsBusy = true;

            if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
                throw new MaptorFileNotFoundException(fileName);

            if (IsVectorMbTiles(fileName))
            {
                AddVectorMBTiles(fileName);

                return;
            }

            var dataSource = new MbTilesDataSource(fileName);

            var name = string.IsNullOrWhiteSpace(dataSource.Metadata?.Name)
                ? Path.GetFileNameWithoutExtension(fileName)
                : dataSource.Metadata.Name;

            var rasterLayer = new RasterLayer(
                dataSource,
                name,
                LayerType.Raster,
                1,
                System.Windows.Visibility.Visible,
                ScaleInterval.All);

            var groupLayer = new GroupLayer(name);

            groupLayer.AddSubLayer(rasterLayer);

            AddLayer(groupLayer);
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Returns true when the MBTiles file stores vector (Mapbox Vector Tile) data, based on the
    /// <c>format</c> metadata field.
    /// </summary>
    private static bool IsVectorMbTiles(string fileName)
    {
        using var reader = new MbTilesReader(fileName);

        reader.Open();

        var format = reader.Metadata?.Format;

        return string.Equals(format, "pbf", StringComparison.OrdinalIgnoreCase)
            || string.Equals(format, "mvt", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Opens a PMTiles archive of pictures and adds it to the map as a raster layer in a group of its own, as
    /// <see cref="AddMBTiles(string)"/> does. An archive of vector tiles is refused with a message.
    /// </summary>
    public virtual async Task AddPmTiles(object owner)
    {
        IsBusy = true;

        var fileName = await DialogService.ShowOpenFileDialogAsync(DataSourceKind.PMTiles, owner);

        if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
        {
            IsBusy = false;

            return;
        }

        await AddPmTiles(fileName);
    }

    public async Task AddPmTiles(string fileName)
    {
        try
        {
            IsBusy = true;

            if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
                throw new MaptorFileNotFoundException(fileName);

            var dataSource = await IRI.Maptor.Core.Persistence.RasterDataSources.PmTilesDataSource.OpenAsync(fileName);

            var rasterLayer = new RasterLayer(
                dataSource,
                dataSource.Name,
                LayerType.Raster,
                1,
                System.Windows.Visibility.Visible,
                ScaleInterval.All);

            var groupLayer = new GroupLayer(dataSource.Name);

            groupLayer.AddSubLayer(rasterLayer);

            AddLayer(groupLayer);
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Builds a group layer for a vector MBTiles file: one <see cref="VectorLayer"/> per MVT layer,
    /// all backed by a single shared tile provider so each physical tile is decoded once per extent.
    /// </summary>
    private void AddVectorMBTiles(string fileName)
    {
        var provider = new MbTilesVectorTileProvider(fileName);

        var name = string.IsNullOrWhiteSpace(provider.Metadata?.Name)
            ? Path.GetFileNameWithoutExtension(fileName)
            : provider.Metadata!.Name;

        var groupLayer = new GroupLayer(name);

        foreach (var info in provider.VectorLayers)
        {
            var dataSource = new MbTilesVectorDataSource(provider, info);

            var symbology = MbTilesVectorSymbology.For(info);

            var vectorLayer = new VectorLayer(
                info.Id,
                dataSource,
                symbology,
                LayerType.VectorLayer,
                RenderMode.Default,
                RasterizationMethod.GdiPlus,
                ScaleInterval.All);

            groupLayer.AddSubLayer(vectorLayer);
        }

        AddLayer(groupLayer);
    }

    /// <summary>
    /// Opens an OGC GeoPackage (.gpkg) and adds its content to the map: feature (vector) tables as
    /// one group of vector layers and tile (raster) tables as another group.
    /// </summary>
    public virtual async Task AddGeoPackage(object owner)
    {
        IsBusy = true;

        var fileName = await DialogService.ShowOpenFileDialogAsync(DataSourceKind.GeoPackage, owner);

        if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
        {
            IsBusy = false;

            return;
        }

        await AddGeoPackage(fileName);
    }

    public async Task AddGeoPackage(string fileName)
    {
        try
        {
            IsBusy = true;

            if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
                throw new MaptorFileNotFoundException(fileName);

            var (vectorLayers, tileLayers) = GetGeoPackageLayers(fileName);

            if (vectorLayers.Count == 0 && tileLayers.Count == 0)
            {
                await ShowExceptionMessageAsync(
                    new InvalidOperationException("The GeoPackage contains no vector or tile layers."));

                return;
            }

            if (vectorLayers.Count > 0)
                AddGeoPackageVectorLayers(fileName, vectorLayers);

            if (tileLayers.Count > 0)
                AddGeoPackageTileLayers(fileName, tileLayers);
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Reads the feature and tile table names from a GeoPackage without loading data.
    /// </summary>
    private (List<string> Vector, List<string> Tiles) GetGeoPackageLayers(string fileName)
    {
        var vectorLayers = new List<string>();
        var tileLayers = new List<string>();

        using (var vectorReader = new GpkgVectorReader(fileName))
        {
            vectorReader.Open();
            vectorLayers = vectorReader.GetFeatureLayers()
                .Where(l => !string.IsNullOrWhiteSpace(l.TableName))
                .Select(l => l.TableName)
                .ToList();
        }

        using (var tileReader = new GpkgTileReader(fileName))
        {
            tileReader.Open();
            tileLayers = tileReader.GetTileLayers()
                .Where(l => !string.IsNullOrWhiteSpace(l.TableName))
                .Select(l => l.TableName)
                .ToList();
        }

        return (vectorLayers, tileLayers);
    }

    /// <summary>
    /// Adds one <see cref="VectorLayer"/> per GeoPackage feature table under a single group.
    /// </summary>
    private void AddGeoPackageVectorLayers(string fileName, List<string> layerNames)
    {
        // searchable so identify/search descend into the sub-layers
        var groupLayer = new GroupLayer($"{Path.GetFileNameWithoutExtension(fileName)} (Vector)") { IsSearchable = true };

        foreach (var layerName in layerNames)
        {
            try
            {
                var dataSource = new GeoPackageDataSource(fileName, layerName);

                var vectorLayer = new VectorLayer(
                    layerName,
                    dataSource,
                    VisualParameters.CreateNew(0.9),
                    LayerType.VectorLayer,
                    RenderMode.Default,
                    RasterizationMethod.GdiPlus,
                    ScaleInterval.All,
                    LegendViewModel.DefaultTocGroup)
                {
                    IsSearchable = true
                };

                groupLayer.AddSubLayer(vectorLayer);
            }
            catch (Exception ex)
            {
                // Skip a single problematic table instead of failing the whole file.
                System.Diagnostics.Trace.WriteLine($"GeoPackage: skipped vector layer '{layerName}': {ex.Message}");
            }
        }

        if (groupLayer.SubLayers.Count > 0)
            AddLayer(groupLayer);
    }

    /// <summary>
    /// Adds one <see cref="RasterLayer"/> per GeoPackage tile table under a single group.
    /// </summary>
    private void AddGeoPackageTileLayers(string fileName, List<string> layerNames)
    {
        var groupLayer = new GroupLayer($"{Path.GetFileNameWithoutExtension(fileName)} (Tiles)");

        foreach (var layerName in layerNames)
        {
            try
            {
                var dataSource = new GeoPackageTileDataSource(fileName, layerName);

                var name = string.IsNullOrWhiteSpace(dataSource.LayerMetadata?.Description)
                    ? layerName
                    : dataSource.LayerMetadata!.Description;

                var rasterLayer = new RasterLayer(
                    dataSource,
                    name,
                    LayerType.Raster,
                    1,
                    System.Windows.Visibility.Visible,
                    ScaleInterval.All);

                groupLayer.AddSubLayer(rasterLayer);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine($"GeoPackage: skipped tile layer '{layerName}': {ex.Message}");
            }
        }

        if (groupLayer.SubLayers.Count > 0)
            AddLayer(groupLayer);
    }

    /// <summary>
    /// <summary>
    /// Opens the CSV/TSV import dialog and adds the layer.
    /// </summary>
    public virtual async Task AddDelimitedTextFile(object owner, bool initialIsCsv)
    {
        // No IsBusy before the dialog (see AddDxffile); the overload below raises it.
        var result = await DialogService.ShowCsvTsvOpenDialogAsync(ownerWindow: null, initialIsCsv: initialIsCsv, initialSrid: null);

        if (result == null || string.IsNullOrWhiteSpace(result.RawText))
            return;

        await AddDelimitedTextFile(
            result.IsFileSelected ? result.FilePath : null,
            result.RawText,
            result.IsCsv,
            result.SelectedSrid,
            result.IsLongitudeFirst,
            result.UseFirstLineAsHeader,
            result.GeometryType);
    }

    public async Task AddDelimitedTextFile(
        string? filePath,
        string? rawText,
        bool isCsv,
        int sourceSrid,
        bool isLongitudeFirst,
        bool useFirstLineAsHeader,
        GeometryType geometryType)
    {
        try
        {
            IsBusy = true;

            var isFileSelected = !string.IsNullOrWhiteSpace(filePath);

            if (isFileSelected && !File.Exists(filePath))
                throw new MaptorFileNotFoundException(filePath!);

            if (!isFileSelected && string.IsNullOrWhiteSpace(rawText))
                return;

            DataSourceKind dataSourceKind = isCsv ? DataSourceKind.Csv : DataSourceKind.Tsv;

            TextDataSource dataSource;

            if (isFileSelected)
            {
                dataSource = await TextDataSource.CreateFromFileAsync(
                                        filePath!,
                                        geometryType,
                                        dataSourceKind,
                                        sourceSrid,
                                        isLongitudeFirst,
                                        useFirstLineAsHeader);
            }
            else
            {
                dataSource = await TextDataSource.CreateFromTextAsync(
                                        rawText!,
                                        geometryType,
                                        dataSourceKind,
                                        sourceSrid,
                                        isLongitudeFirst,
                                        useFirstLineAsHeader);
            }

            if (dataSource == null)
                return;

            var layerName = !string.IsNullOrEmpty(filePath)
                ? Path.GetFileNameWithoutExtension(filePath)
                : (isCsv ? "CSV Import" : "TSV Import");

            await CheckGeometriesOnOpenAsync(dataSource, layerName);

            AddLayer(new VectorLayer(
                            layerName,
                            dataSource,
                            VisualParameters.CreateNew(0.9),
                            LayerType.VectorLayer,
                            RenderMode.Default,
                            RasterizationMethod.GdiPlus,
                            ScaleInterval.All,
                            LegendViewModel.DefaultTocGroup)
            { IsSearchable = true });
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public virtual async Task AddGeoJson(object owner)
    {
        // No IsBusy before the dialog (see AddDxffile); the overload below raises it.
        var result = await DialogService.ShowGeoJsonTopoJsonOpenDialogAsync(owner, isGeoJson: true, null);

        if (result == null || string.IsNullOrWhiteSpace(result.RawJson))
            return;

        await AddGeoJson(
            result.IsFileSelected ? result.FilePath : null,
            result.RawJson,
            result.IsLongitudeFirst,
            result.SelectedSrid);
    }

    public async Task AddGeoJson(string? filePath, string? rawJson, bool isLongitudeFirst, int sourceSrid)
    {
        try
        {
            IsBusy = true;

            var isFileSelected = !string.IsNullOrWhiteSpace(filePath);

            if (isFileSelected && !File.Exists(filePath))
                throw new MaptorFileNotFoundException(filePath!);

            if (!isFileSelected && string.IsNullOrWhiteSpace(rawJson))
                return;

            MemoryDataSource dataSource = isFileSelected
                ? await GeoJsonDataSource.CreateFromFileAsync(filePath!, isLongitudeFirst, sourceSrid)
                : await GeoJsonDataSource.CreateFromTextAsync(rawJson!, isLongitudeFirst, sourceSrid);

            var layerName = !string.IsNullOrEmpty(filePath)
                ? Path.GetFileNameWithoutExtension(filePath)
                : "GeoJSON Import";

            await CheckGeometriesOnOpenAsync(dataSource, layerName);

            AddLayer(new VectorLayer(layerName, dataSource,
                [SimpleSymbolizer.Create(null, BrushHelper.PickBrush(), 3, 1)],
                LayerType.VectorLayer,
                RenderMode.Default,
                RasterizationMethod.GdiPlus,
                ScaleInterval.All,
                LegendViewModel.DefaultTocGroup)
            {
                IsSearchable = true
            });
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    //public async Task AddGeoJson(string geoJsonFeatureSetFileName, object owner)
    //{
    //    try
    //    {
    //        var dataSource = await GeoJsonDataSource.CreateFromFileAsync(geoJsonFeatureSetFileName);

    //        var vectorLayer = new VectorLayer(Path.GetFileNameWithoutExtension(geoJsonFeatureSetFileName), dataSource,
    //            [SimpleSymbolizer.Create(null, BrushHelper.PickBrush(), 3, 1)],
    //            LayerType.VectorLayer,
    //            RenderMode.Default,
    //            RasterizationMethod.GdiPlus, ScaleInterval.All)
    //        {
    //            IsSearchable = true
    //        };

    //        AddLayer(vectorLayer);
    //    }
    //    catch (Exception ex)
    //    {
    //        await ShowExceptionMessageAsync(ex);
    //        //await DialogService.ShowMessageAsync(ex.Message, _error, owner);
    //    }
    //    finally
    //    {
    //        IsBusy = false;
    //    }
    //}

    public virtual async Task AddTopoJson(object owner)
    {
        IsBusy = true;

        var result = await DialogService.ShowGeoJsonTopoJsonOpenDialogAsync(owner, isGeoJson: false, null);

        if (result == null || string.IsNullOrWhiteSpace(result.RawJson))
        {
            IsBusy = false;
            return;
        }

        await AddTopoJson(
            result.IsFileSelected ? result.FilePath : null,
            result.RawJson,
            result.SelectedSrid);
    }

    public async Task AddTopoJson(string? filePath, string? rawJson, int sourceSrid)
    {
        try
        {
            IsBusy = true;

            var isFileSelected = !string.IsNullOrWhiteSpace(filePath);

            if (isFileSelected && !File.Exists(filePath))
                throw new MaptorFileNotFoundException(filePath!);

            if (!isFileSelected && string.IsNullOrWhiteSpace(rawJson))
                return;

            MemoryDataSource dataSource = isFileSelected
                ? await TopoJsonDataSource.CreateFromFileAsync(filePath!, sourceSrid)
                : await TopoJsonDataSource.CreateFromTextAsync(rawJson!, sourceSrid);

            var layerName = !string.IsNullOrEmpty(filePath)
                ? Path.GetFileNameWithoutExtension(filePath)
                : "TopoJSON Import";

            await CheckGeometriesOnOpenAsync(dataSource, layerName);

            AddLayer(new VectorLayer(layerName, dataSource,
                [SimpleSymbolizer.Create(null, BrushHelper.PickBrush(), 3, 1)],
                LayerType.VectorLayer,
                RenderMode.Default,
                RasterizationMethod.GdiPlus,
                ScaleInterval.All,
                LegendViewModel.DefaultTocGroup)
            {
                IsSearchable = true
            });
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// A GML feature collection. Each geometry's own srsName (or the collection's) decides its CRS;
    /// <paramref name="fallbackSrid"/> is for a file that names none.
    /// </summary>
    public Task AddGmlFile(string filePath, int fallbackSrid)
        => AddVectorFileAsync(filePath, async () => await GmlDataSource.CreateFromFileAsync(filePath, fallbackSrid));

    /// <summary>A GeoParquet file; its CRS comes from the file (WGS 84 when it names none).</summary>
    public Task AddGeoParquet(string filePath)
        => AddVectorFileAsync(filePath, async () => await GeoParquetDataSource.CreateFromFileAsync(filePath));

    /// <summary>An Esri ASCII grid (elevation) as a shaded picture; <paramref name="srid"/> is its CRS, which the file does not name.</summary>
    public async Task AddElevationGrid(string filePath, int srid)
    {
        try
        {
            IsBusy = true;

            if (!File.Exists(filePath))
                throw new MaptorFileNotFoundException(filePath);

            var dataSource = await GeoRasterFileDataSource.CreateFromElevationGridAsync(filePath, srid);

            AddLayer(new RasterLayer(
                dataSource,
                Path.GetFileNameWithoutExtension(filePath),
                LayerType.Raster,
                .9,
                System.Windows.Visibility.Visible,
                ScaleInterval.All));
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    // a file-backed vector layer as AddTopoJson adds one: named after the file, geometries checked on open
    private async Task AddVectorFileAsync(string filePath, Func<Task<MemoryDataSource>> createDataSource)
    {
        try
        {
            IsBusy = true;

            if (!File.Exists(filePath))
                throw new MaptorFileNotFoundException(filePath);

            var dataSource = await createDataSource();

            var layerName = Path.GetFileNameWithoutExtension(filePath);

            await CheckGeometriesOnOpenAsync(dataSource, layerName);

            AddLayer(new VectorLayer(layerName, dataSource,
                [SimpleSymbolizer.Create(null, BrushHelper.PickBrush(), 3, 1)],
                LayerType.VectorLayer,
                RenderMode.Default,
                RasterizationMethod.GdiPlus,
                ScaleInterval.All,
                LegendViewModel.DefaultTocGroup)
            {
                IsSearchable = true
            });
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public virtual async Task AddEsriJson(object owner, int? maxSizeInKB)
    {
        IsBusy = true;

        var fileName = await DialogService.ShowOpenFileDialogAsync(DataSourceKind.EsriJson, owner);

        if (!File.Exists(fileName))
        {
            IsBusy = false;

            return;
        }

        FileInfo info = new FileInfo(fileName);

        if (maxSizeInKB.HasValue && info.Length / 10000.0 > maxSizeInKB) //5k
        {
            await ShowExceptionMessageAsync(MaptorFileSizeExceedToOpenException.Instance);

            IsBusy = false;

            return;
        }

        await AddEsriJson(fileName, owner);
    }

    /// <summary><c>fallbackSrid</c>: the CRS the user chose for a file that names none; the file's spatial reference wins when it has one.</summary>
    public async Task AddEsriJson(string fileName, object owner, int? fallbackSrid = null)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
                throw new MaptorFileNotFoundException(fileName);

            //List<Feature<Point>> features;

            var dataSource = await EsriJsonDataSource.CreateFromFileAsync(fileName, fallbackSrid);

            if (dataSource is null)
                return;

            await CheckGeometriesOnOpenAsync(dataSource, Path.GetFileNameWithoutExtension(fileName));

            // read esri geojsons
            //var esriFeatureSet = await EsriJsonFeatureSet.Load(fileName);

            //if (esriFeatureSet is null || esriFeatureSet.Features.IsNullOrEmpty())
            //    throw new MaptorEmptyFileException();

            //var featureSet = esriFeatureSet.AsFeatureSet();

            //features = featureSet.Features.Select(f => f.Project(SrsBases.WebMercator)).ToList();

            //var dataSource = new MemoryDataSource(features, false, DataSourceKind.EsriJson);

            //var geometryType = features.First().GeometryType/*TheGeometry.Type*/;

            //var symbolizers = features.CreateSymbolizersFromKml(geometryType);

            var vectorLayer = new VectorLayer(Path.GetFileNameWithoutExtension(fileName),
                                dataSource,
                                [SimpleSymbolizer.Create(null, BrushHelper.PickBrush(), 3, 1)],
                                LayerType.VectorLayer,
                                RenderMode.Default,
                                RasterizationMethod.GdiPlus,
                                ScaleInterval.All,
                                LegendViewModel.DefaultTocGroup)
            {
                IsSearchable = true
            };

            AddLayer(vectorLayer);
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    #endregion


    /// <summary>
    /// Adds pasted Esri JSON as a layer. <paramref name="fallbackSrid"/> (the user's choice) is used only when the text
    /// names no spatial reference. The text is kept on the data source so a project can rebuild the layer.
    /// </summary>
    public async Task AddEsriJsonText(string rawJson, int? fallbackSrid)
    {
        try
        {
            IsBusy = true;

            if (string.IsNullOrWhiteSpace(rawJson))
                return;

            var dataSource = await EsriJsonDataSource.CreateFromTextAsync(rawJson, fallbackSrid);

            if (dataSource is null)
                return;

            const string layerName = "Esri JSON Import";

            await CheckGeometriesOnOpenAsync(dataSource, layerName);

            AddLayer(new VectorLayer(layerName,
                                dataSource,
                                [SimpleSymbolizer.Create(null, BrushHelper.PickBrush(), 3, 1)],
                                LayerType.VectorLayer,
                                RenderMode.Default,
                                RasterizationMethod.GdiPlus,
                                ScaleInterval.All,
                                LegendViewModel.DefaultTocGroup)
            {
                IsSearchable = true
            });
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);
        }
        finally
        {
            IsBusy = false;
        }
    }

    //*****************************************Add data from file*****************************************************
    #region Add data from file (one command for every vector format)

    /// <summary>
    /// The size limit for adding a file of this format, in the measure the per-format commands use (file length
    /// / 10 000), or null for none. Shapefiles: 2000; <c>MapSettings.AllowLargeDataLoading</c> lifts it. Apps
    /// override this to change a limit.
    /// </summary>
    protected virtual int? GetImportSizeLimit(DataSourceKind kind) => kind == DataSourceKind.Shapefile ? 2000 : null;

    private bool ExceedsImportSizeLimit(DataSourceKind kind, string fileName)
    {
        if (kind == DataSourceKind.Shapefile && MapSettings?.AllowLargeDataLoading == true)
            return false;

        var limit = GetImportSizeLimit(kind);

        return limit.HasValue && new FileInfo(fileName).Length / 10000.0 > limit.Value;
    }

    /// <summary>
    /// "Add data from file": one file of any supported vector format (<see cref="ImportFormatDetector.FileKinds"/>).
    /// The format comes from the file itself, so the user never has to know whether it is, say, KML or KMZ.
    /// </summary>
    public virtual async Task AddDataFromFile(object owner)
    {
        // No IsBusy before the dialogs (see AddDxffile); it is raised once the file is being read.
        var filter = ImportFormatDetector.GetFileDialogFilter(LocalizationManager.Instance["dialog_importFile_allSupportedFiles"]);

        var fileName = await DialogService.ShowOpenFileDialogAsync(filter, owner);

        if (string.IsNullOrWhiteSpace(fileName))
            return;

        await AddDataFromFile(fileName, owner);
    }

    /// <summary>
    /// Works out the format of <paramref name="fileName"/> and adds it: straight away when the file holds
    /// everything needed (KML, KMZ, GPX, GeoPackage, shapefile with a .prj), otherwise after the import options
    /// dialog (CRS and the format's own options). Unknown formats and files over the size limit get a message.
    /// </summary>
    public Task AddDataFromFile(string fileName, object owner) => AddDataFromFile(fileName, owner, ignoreSizeLimit: false);

    /// <summary>
    /// "Add data from file" for <paramref name="fileName"/>. <paramref name="ignoreSizeLimit"/> skips the import size
    /// limit (<see cref="GetImportSizeLimit"/>): it is for files the application itself offers, the data catalog's
    /// downloads, not for files the user picks.
    /// </summary>
    private async Task AddDataFromFile(string fileName, object owner, bool ignoreSizeLimit)
    {
        DataSourceKind kind;

        try
        {
            if (string.IsNullOrWhiteSpace(fileName) || !File.Exists(fileName))
                throw new MaptorFileNotFoundException(fileName);

            kind = ImportFormatDetector.DetectFromFile(fileName) ?? throw MaptorUnsupportedFileFormatException.Instance;

            if (!ignoreSizeLimit && ExceedsImportSizeLimit(kind, fileName))
                throw MaptorFileSizeExceedToOpenException.Instance;
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);

            return;
        }

        if (ImportFormatDetector.CanAddWithoutOptions(kind, fileName))
        {
            // Each reader resets IsBusy when it is done.
            IsBusy = true;

            switch (kind)
            {
                case DataSourceKind.Shapefile:
                    await AddShapefile(fileName, owner);
                    break;

                case DataSourceKind.Kml:
                    await AddKmlfile(fileName, owner);
                    break;

                case DataSourceKind.Kmz:
                    await AddKmzfile(fileName, owner);
                    break;

                case DataSourceKind.Gpx:
                    await AddGpxfile(fileName, owner);
                    break;

                case DataSourceKind.GeoPackage:
                    await AddGeoPackage(fileName);
                    break;

                case DataSourceKind.GeoParquet:
                    await AddGeoParquet(fileName);
                    break;

                case DataSourceKind.PMTiles:
                    await AddPmTiles(fileName);
                    break;

                // the file names its CRS (CanAddWithoutOptions checked it): no fallback needed
                case DataSourceKind.GML:
                    await AddGmlFile(fileName, 0);
                    break;

                default:
                    IsBusy = false;
                    break;
            }

            return;
        }

        var options = await DialogService.ShowImportOptionsDialogAsync(kind, fileName, owner);

        if (options is null)
            return;

        await AddData(options, owner);
    }

    /// <summary>
    /// A file or folder dropped on the map: a folder goes to <see cref="AddFileGeodatabase(string, object)"/>, a file to
    /// <see cref="AddDataFromFile(string, object)"/>, so a drop behaves exactly as the two commands do.
    /// </summary>
    public Task AddDataFromPath(string path, object owner)
        => Directory.Exists(path) ? AddFileGeodatabase(path, owner) : AddDataFromFile(path, owner);

    /// <summary>
    /// "File geodatabase": an Esri file geodatabase, which is a folder (<c>name.gdb</c>), so it is picked with a
    /// folder dialog rather than with "Add data".
    /// </summary>
    public virtual async Task AddFileGeodatabase(object owner)
    {
        // No IsBusy before the dialog (see AddDxffile); it is raised once the geodatabase is being read.
        var folder = await DialogService.ShowOpenFolderDialogAsync(owner);

        if (string.IsNullOrWhiteSpace(folder))
            return;

        await AddFileGeodatabase(folder, owner);
    }

    /// <summary>
    /// The most rows a file geodatabase layer may have to be offered, or null for no limit: the reader loads a whole
    /// layer into memory. 200 000; <c>MapSettings.AllowLargeDataLoading</c> lifts it, as it lifts the shapefile limit.
    /// Apps override this to change it.
    /// </summary>
    protected virtual long? GetFileGeodatabaseRowLimit() => MapSettings?.AllowLargeDataLoading == true ? null : 200_000;

    /// <summary>
    /// Shows the geodatabase in <paramref name="folder"/> in the picker, then adds the ticked feature classes as one group
    /// named after it, with a sub-group per feature dataset. Each layer loads its features once added, as a shapefile
    /// layer does. A folder that is not a geodatabase gets the unsupported-format message, one without any dataset a
    /// message, and feature classes that fail when they are added are listed in a message.
    /// </summary>
    public async Task AddFileGeodatabase(string folder, object owner)
    {
        if (ImportFormatDetector.DetectFromFolder(folder) != DataSourceKind.FileGdb)
        {
            await ShowExceptionMessageAsync(MaptorUnsupportedFileFormatException.Instance);

            return;
        }

        List<FileGdbDatasetPickerItem> items;

        try
        {
            IsBusy = true;

            var rowLimit = GetFileGeodatabaseRowLimit();

            // reads the catalog and the header of every table
            items = await Task.Run(() => FileGeodatabase.Open(folder).Datasets.Select(d => FileGdbDatasetPickerItem.Create(d, rowLimit)).ToList());
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);

            return;
        }
        finally
        {
            IsBusy = false;
        }

        if (items.Count == 0)
        {
            await DialogService.ShowMessageAsync(GetFileGeodatabaseSkippedMessage(0, new List<(string Name, string Reason)>()), null, owner);

            return;
        }

        var picker = new Dialogs.FileGdbDatasetPickerViewModel(Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)), items);

        var choice = await DialogService.ShowFileGdbDatasetPickerAsync(picker, owner);

        if (choice is not { } chosen || chosen.Datasets.Count == 0)
            return;

        int added;
        List<(string Name, string Reason)> skipped;

        try
        {
            (added, skipped) = await AddFileGeodatabaseLayersAsync(folder, chosen.Datasets, chosen.FallbackSrid);
        }
        catch (Exception ex)
        {
            await ShowExceptionMessageAsync(ex);

            return;
        }

        if (added == 0 || skipped.Count > 0)
            await DialogService.ShowMessageAsync(GetFileGeodatabaseSkippedMessage(added, skipped), null, owner);
    }

    /// <summary>
    /// Adds the named feature classes of the geodatabase in <paramref name="folder"/> without the picker, as a project
    /// file reopens them: one group, as <see cref="AddFileGeodatabase(string, object)"/> makes it.
    /// <paramref name="fallbackSrid"/> is the CRS chosen for the ones without one. Returns the names that could not be
    /// added (no longer in the geodatabase, or failing) with the reason; nothing is shown.
    /// </summary>
    public async Task<List<(string Name, string Reason)>> AddFileGeodatabaseDatasets(string folder, IReadOnlyCollection<string> datasetNames, int? fallbackSrid)
    {
        var geodatabase = await Task.Run(() => FileGeodatabase.Open(folder));

        var datasets = datasetNames.Select(name => (Name: name, Dataset: geodatabase.GetDataset(name))).ToList();

        var (_, skipped) = await AddFileGeodatabaseLayersAsync(folder, datasets.Where(d => d.Dataset is not null).Select(d => d.Dataset!).ToList(), fallbackSrid);

        skipped.InsertRange(0, datasets.Where(d => d.Dataset is null).Select(d => (d.Name, "not in the geodatabase")));

        return skipped;
    }

    /// <summary>The group of <paramref name="datasets"/> (each schema read on a worker thread): how many layers were added, and the ones that failed.</summary>
    private async Task<(int Added, List<(string Name, string Reason)> Skipped)> AddFileGeodatabaseLayersAsync(string folder, IReadOnlyList<FileGdbDataset> datasets, int? fallbackSrid)
    {
        try
        {
            IsBusy = true;

            var (created, skipped) = await Task.Run(() => FileGdbDataSource.CreateAll(datasets, fallbackSrid));

            if (created.Count > 0)
                AddLayer(CreateFileGeodatabaseGroup(folder, created));

            return (created.Count, skipped);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private GroupLayer CreateFileGeodatabaseGroup(string folder, List<FileGdbDataSource> dataSources)
    {
        // searchable so identify/search descend into the sub-layers
        var group = new GroupLayer(Path.GetFileNameWithoutExtension(Path.TrimEndingDirectorySeparator(folder))) { IsSearchable = true };

        foreach (var dataSource in dataSources.Where(d => d.FeatureDatasetName is null))
            group.AddSubLayer(CreateFileGeodatabaseLayer(dataSource));

        foreach (var featureDataset in dataSources.Where(d => d.FeatureDatasetName is not null)
                                                  .GroupBy(d => d.FeatureDatasetName!, StringComparer.OrdinalIgnoreCase))
        {
            var subGroup = new GroupLayer(featureDataset.Key) { IsSearchable = true };

            foreach (var dataSource in featureDataset)
                subGroup.AddSubLayer(CreateFileGeodatabaseLayer(dataSource));

            group.AddSubLayer(subGroup);
        }

        return group;
    }

    // as AddShapefile makes a shapefile layer
    private static VectorLayer CreateFileGeodatabaseLayer(FileGdbDataSource dataSource)
        => new(dataSource.Title,
               dataSource,
               [SimpleSymbolizer.Create(null, BrushHelper.PickBrush(), 3, 1)],
               LayerType.VectorLayer,
               RenderMode.Default,
               RasterizationMethod.GdiPlus,
               ScaleInterval.All,
               LegendViewModel.DefaultTocGroup)
        {
            IsSearchable = true
        };

    private static string GetFileGeodatabaseSkippedMessage(int addedCount, List<(string Name, string Reason)> skipped)
    {
        const int maxListed = 20;

        var lines = new List<string>
        {
            LocalizationManager.Instance[addedCount == 0 ? "message_fileGdb_nothingAdded" : "message_fileGdb_skipped"]
        };

        if (skipped.Count > 0)
        {
            lines.Add(string.Empty);
            lines.AddRange(skipped.Take(maxListed).Select(s => $"{s.Name}: {s.Reason}"));

            if (skipped.Count > maxListed)
                lines.Add("…");
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// "Paste data": the import options dialog in paste mode. The format is guessed from the text (GeoJSON, TopoJSON,
    /// Esri JSON, KML, CSV, TSV) and can be changed there; the layer is added with that format's reader.
    /// </summary>
    public virtual async Task PasteData(object owner)
    {
        // No IsBusy before the dialog (see AddDxffile); the readers raise it.
        var options = await DialogService.ShowImportOptionsDialogAsync(null, null, owner);

        if (options is null)
            return;

        await AddData(options, owner);
    }

    /// <summary>
    /// Adds what the import options dialog returned, with the existing reader of its format.
    /// </summary>
    public async Task AddData(Dialogs.ImportOptionsDialogResult options, object owner)
    {
        // Each reader resets IsBusy when it is done.
        IsBusy = true;

        switch (options.Kind)
        {
            case DataSourceKind.Csv:
            case DataSourceKind.Tsv:
                await AddDelimitedTextFile(
                    options.FilePath,
                    options.RawText,
                    options.Kind == DataSourceKind.Csv,
                    options.SourceSrid,
                    options.IsLongitudeFirst,
                    options.UseFirstLineAsHeader,
                    options.GeometryType);
                break;

            case DataSourceKind.GeoJson:
                await AddGeoJson(options.FilePath, options.RawText, options.IsLongitudeFirst, options.SourceSrid);
                break;

            case DataSourceKind.TopoJson:
                await AddTopoJson(options.FilePath, options.RawText, options.SourceSrid);
                break;

            case DataSourceKind.EsriJson when options.FilePath is not null:
                await AddEsriJson(options.FilePath, owner, options.SourceSrid);
                break;

            case DataSourceKind.EsriJson when options.RawText is not null:
                await AddEsriJsonText(options.RawText, options.SourceSrid);
                break;

            case DataSourceKind.Kml when options.RawText is not null:
                await AddKmlText(options.RawText);
                break;

            case DataSourceKind.Dxf or DataSourceKind.Dwg when options.FilePath is not null:
                await AddDxffile(options.FilePath, owner, options.SourceSrid);
                break;

            case DataSourceKind.Shapefile when options.FilePath is not null:
                await AddShapefile(options.FilePath, owner, options.SourceSrid);
                break;

            case DataSourceKind.GML when options.FilePath is not null:
                await AddGmlFile(options.FilePath, options.SourceSrid);
                break;

            case DataSourceKind.Grd when options.FilePath is not null:
                await AddElevationGrid(options.FilePath, options.SourceSrid);
                break;

            default:
                // a kind the options dialog never returns (e.g. a DXF without a file)
                IsBusy = false;
                await ShowExceptionMessageAsync(MaptorUnsupportedFileFormatException.Instance);
                break;
        }
    }

    #endregion


    #region Command

    #region -   Zoom/Pan Commands

    private RelayCommand _goToIranExtentCommand;
    public RelayCommand GoToIranExtentCommand
    {
        get
        {
            if (_goToIranExtentCommand == null)
            {
                _goToIranExtentCommand = new RelayCommand(param => GoToIranExtent());
            }

            return _goToIranExtentCommand;
        }
    }


    private RelayCommand _fullExtentCommand;
    public RelayCommand FullExtentCommand
    {
        get
        {
            if (_fullExtentCommand == null)
            {
                _fullExtentCommand = new RelayCommand(param => FullExtent());
            }

            return _fullExtentCommand;
        }
    }


    private RelayCommand _rectangleZoomCommand;
    public RelayCommand RectangleZoomCommand
    {
        get
        {
            if (_rectangleZoomCommand == null)
            {
                _rectangleZoomCommand = new RelayCommand(param => this.MapAction = MapAction.ZoomInRectangle/*EnableRectangleZoomIn()*/);
            }

            return _rectangleZoomCommand;
        }
    }


    private RelayCommand _zoomOutCommand;
    public RelayCommand ZoomOutCommand
    {
        get
        {
            if (_zoomOutCommand == null)
            {
                _zoomOutCommand = new RelayCommand(param => this.MapAction = MapAction.ZoomOut/*EnableZoomOut()*/);
            }

            return _zoomOutCommand;
        }
    }


    private RelayCommand _panCommand;
    public RelayCommand PanCommand
    {
        get
        {
            if (_panCommand == null)
            {
                _panCommand = new RelayCommand(param => Pan());
            }

            return _panCommand;
        }
    }


    private RelayCommand _previousExtentCommand;
    public RelayCommand PreviousExtentCommand
    {
        get
        {
            if (_previousExtentCommand == null)
            {
                _previousExtentCommand = new RelayCommand(param => GoToPreviousExtent(), _ => PreviousExtentEnabled);
            }

            return _previousExtentCommand;
        }
    }


    private RelayCommand _nextExtentCommand;
    public RelayCommand NextExtentCommand
    {
        get
        {
            if (_nextExtentCommand == null)
            {
                _nextExtentCommand = new RelayCommand(param => GoToNextExtent(), _ => NextExtentEnabled);
            }

            return _nextExtentCommand;
        }
    }


    private RelayCommand _zoomInAtCenterCommand;
    public RelayCommand ZoomInAtCenterCommand
    {
        get
        {
            if (_zoomInAtCenterCommand == null)
            {
                _zoomInAtCenterCommand = new RelayCommand(param => ZoomInAtViewCenter());
            }

            return _zoomInAtCenterCommand;
        }
    }


    private RelayCommand _zoomOutAtCenterCommand;
    public RelayCommand ZoomOutAtCenterCommand
    {
        get
        {
            if (_zoomOutAtCenterCommand == null)
            {
                _zoomOutAtCenterCommand = new RelayCommand(param => ZoomOutAtViewCenter());
            }

            return _zoomOutAtCenterCommand;
        }
    }


    #endregion

    #region -   Layer Management Commands

    //private RelayCommand _moveLayerUpCommand;

    //public RelayCommand MoveLayerUpCommand
    //{
    //    get
    //    {
    //        if (_moveLayerUpCommand == null)
    //        {
    //            _moveLayerUpCommand = new RelayCommand(param =>MoveLayerUp(), this.);
    //        }

    //        return _moveLayerUpCommand;
    //    }
    //}


    //private RelayCommand _moveLayerDownCommand;

    //public RelayCommand MoveLayerDownCommand
    //{
    //    get
    //    {
    //        if (_moveLayerDownCommand == null)
    //        {
    //            _moveLayerDownCommand = new RelayCommand(param =>
    //            {
    //            });
    //        }

    //        return _moveLayerDownCommand;
    //    }
    //}


    private RelayCommand? _addDataFromFileCommand;
    /// <summary>One command for every vector file format; the format is worked out from the file.</summary>
    public RelayCommand AddDataFromFileCommand => _addDataFromFileCommand ??= new RelayCommand(async param => await AddDataFromFile(param));


    private RelayCommand? _exportToCadCommand;
    /// <summary>Layers of the map into one DXF file.</summary>
    public RelayCommand ExportToCadCommand => _exportToCadCommand ??= new RelayCommand(async param => await ExportToCadAsync(param));


    private RelayCommand? _pasteDataCommand;
    /// <summary>Pasted GeoJSON, TopoJSON, Esri JSON, KML, CSV or TSV text; the format is guessed from the text.</summary>
    public RelayCommand PasteDataCommand => _pasteDataCommand ??= new RelayCommand(async param => await PasteData(param));


    private RelayCommand? _addFileGeodatabaseCommand;
    /// <summary>An Esri file geodatabase, a folder, picked with a folder dialog.</summary>
    public RelayCommand AddFileGeodatabaseCommand => _addFileGeodatabaseCommand ??= new RelayCommand(async param => await AddFileGeodatabase(param));


    private RelayCommand? _showDataCatalogCommand;
    /// <summary>The catalog of open data sources: read about them, and put one on the map.</summary>
    public RelayCommand ShowDataCatalogCommand => _showDataCatalogCommand ??= new RelayCommand(async param => await ShowDataCatalog(param));


    private RelayCommand _addShapefileCommand;
    public RelayCommand AddShapefileCommand
    {
        get
        {
            if (_addShapefileCommand == null)
            {
                _addShapefileCommand = new RelayCommand(async param =>
                {
                    await AddShapefile(param, 2000);
                });
            }
            return _addShapefileCommand;
        }
    }


    private RelayCommand _addGeoJSONfileCommand;
    public RelayCommand AddGeoJSONfileCommand
    {
        get
        {
            if (_addGeoJSONfileCommand == null)
            {
                _addGeoJSONfileCommand = new RelayCommand(async param =>
                {
                    await AddGeoJson(param);
                });
            }
            return _addGeoJSONfileCommand;
        }
    }


    private RelayCommand _addTopoJsonCommand;
    public RelayCommand AddTopoJsonCommand
    {
        get
        {
            if (_addTopoJsonCommand == null)
            {
                _addTopoJsonCommand = new RelayCommand(async param =>
                {
                    await AddTopoJson(param);
                });
            }
            return _addTopoJsonCommand;
        }
    }


    private RelayCommand _addEsriJsonCommand;
    public RelayCommand AddEsriJsonCommand
    {
        get
        {
            if (_addEsriJsonCommand == null)
            {
                _addEsriJsonCommand = new RelayCommand(async param =>
                {
                    await AddEsriJson(param, null);
                });
            }
            return _addEsriJsonCommand;
        }
    }


    private RelayCommand _addKmlfileCommand;
    public RelayCommand AddKmlfileCommand
    {
        get
        {
            if (_addKmlfileCommand == null)
            {
                _addKmlfileCommand = new RelayCommand(async param =>
                {
                    await AddKmlfile(param, null);
                });
            }

            return _addKmlfileCommand;
        }
    }


    private RelayCommand _addKmzfileCommand;
    public RelayCommand AddKmzfileCommand
    {
        get
        {
            if (_addKmzfileCommand == null)
            {
                _addKmzfileCommand = new RelayCommand(async param =>
                {
                    await AddKmzfile(param, null);
                });
            }

            return _addKmzfileCommand;
        }
    }


    private RelayCommand _addGpxfileCommand;
    public RelayCommand AddGpxfileCommand
    {
        get
        {
            if (_addGpxfileCommand == null)
            {
                _addGpxfileCommand = new RelayCommand(async param =>
                {
                    await AddGpxfile(param, null);
                });
            }

            return _addGpxfileCommand;
        }
    }


    private RelayCommand _addDxffileCommand;
    public RelayCommand AddDxffileCommand
    {
        get
        {
            if (_addDxffileCommand == null)
            {
                _addDxffileCommand = new RelayCommand(async param =>
                {
                    await AddDxffile(null);
                });
            }

            return _addDxffileCommand;
        }
    }


    private RelayCommand _addWgs84WorldfileCommand;
    public RelayCommand AddWgs84WorldfileCommand
    {
        get
        {
            if (_addWgs84WorldfileCommand == null)
            {
                _addWgs84WorldfileCommand = new RelayCommand(async param => { await AddWgs84Worldfile(param); });
            }
            return _addWgs84WorldfileCommand;
        }
    }


    private RelayCommand _addWebMercatorWorldfileCommand;
    public RelayCommand AddWebMercatorWorldfileCommand
    {
        get
        {
            if (_addWebMercatorWorldfileCommand == null)
            {
                _addWebMercatorWorldfileCommand = new RelayCommand(async param => { await AddWebMercatorWorldfile(param); });
            }
            return _addWebMercatorWorldfileCommand;
        }
    }


    private RelayCommand _addZippedImagePyramidCommand;
    public RelayCommand AddZippedImagePyramidCommand
    {
        get
        {
            if (_addZippedImagePyramidCommand == null)
            {
                _addZippedImagePyramidCommand = new RelayCommand(async param => await AddZippedImagePyramid(param));
            }

            return _addZippedImagePyramidCommand;
        }
    }


    private RelayCommand _addMBTilesCommand;
    public RelayCommand AddMBTilesCommand
    {
        get
        {
            if (_addMBTilesCommand == null)
            {
                _addMBTilesCommand = new RelayCommand(async param => await AddMBTiles(param));
            }

            return _addMBTilesCommand;
        }
    }


    private RelayCommand _addPmTilesCommand;
    public RelayCommand AddPmTilesCommand
    {
        get
        {
            if (_addPmTilesCommand == null)
            {
                _addPmTilesCommand = new RelayCommand(async param => await AddPmTiles(param));
            }

            return _addPmTilesCommand;
        }
    }


    private RelayCommand _addGeoPackageCommand;
    public RelayCommand AddGeoPackageCommand
    {
        get
        {
            if (_addGeoPackageCommand == null)
            {
                _addGeoPackageCommand = new RelayCommand(async param => await AddGeoPackage(param));
            }

            return _addGeoPackageCommand;
        }
    }


    private RelayCommand _addTsvCommand;
    public RelayCommand AddTsvCommand
    {
        get
        {
            if (_addTsvCommand == null)
            {
                _addTsvCommand = new RelayCommand(async param => { await AddDelimitedTextFile(param, false); });
            }

            return _addTsvCommand;
        }
    }


    private RelayCommand _addCsvCommand;
    public RelayCommand AddCsvCommand
    {
        get
        {
            if (_addCsvCommand == null)
            {
                _addCsvCommand = new RelayCommand(async param => { await AddDelimitedTextFile(param, true); });
            }

            return _addCsvCommand;
        }
    }


    private RelayCommand _changeBaseMapCommand;
    public RelayCommand ChangeBaseMapCommand
    {
        get
        {
            if (_changeBaseMapCommand == null)
            {
                _changeBaseMapCommand = new RelayCommand(async param => await ChangeBaseMap(param?.ToString()));
                //{
                //try
                //{
                //    var provider = MapProviders.FirstOrDefault(m => m.Is(param?.ToString()));

                //    SetTileBaseMap(provider/*, BaseMapOpacity*/);
                //}
                //catch (Exception ex)
                //{
                //    await HandleError(ex);
                //    //Debug.WriteLine("exception at ChangeBaseMapCommand: " + ex);
                //}
                //});
            }

            return _changeBaseMapCommand;
        }
    }

    private RelayCommand _clearAllCommand;
    public RelayCommand ClearAllCommand

    {
        get
        {
            if (_clearAllCommand == null)
            {
                _clearAllCommand = new RelayCommand(param =>
                {
                    //RequestClearAll?.Invoke();
                    this.ClearAll();
                });
            }

            return _clearAllCommand;
        }
    }


    private RelayCommand _clearVectorLayersCommand;
    public RelayCommand ClearVectorLayersCommand

    {
        get
        {
            if (_clearVectorLayersCommand == null)
            {
                _clearVectorLayersCommand = new RelayCommand(async param =>
                {
                    var sure = await DialogService.ShowYesNoDialogAsync(string.Empty);

                    if (sure != true)
                        return;

                    this.Clear(l => l.DataSource?.DataSourceKind.GetCategory() == DataSourceCategory.Vector, true);
                });
            }

            return _clearVectorLayersCommand;
        }
    }

    private RelayCommand _clearRasterLayersCommand;
    public RelayCommand ClearRasterLayersCommand

    {
        get
        {
            if (_clearRasterLayersCommand == null)
            {
                _clearRasterLayersCommand = new RelayCommand(param =>
                {
                    this.Clear(l => l.DataSource?.DataSourceKind.GetCategory() == DataSourceCategory.Raster, true);
                });
            }

            return _clearRasterLayersCommand;
        }
    }

    #endregion

    #region -   Measurement Commands

    private RelayCommand _measureLengthCommand;
    public RelayCommand MeasureLengthCommand
    {
        get
        {
            if (_measureLengthCommand == null)
                _measureLengthCommand = new RelayCommand(async param => _ = await Measure(DrawMode.Polyline));

            return _measureLengthCommand;
        }
    }

    private RelayCommand _measureAreaCommand;
    public RelayCommand MeasureAreaCommand
    {
        get
        {
            if (_measureAreaCommand == null)
                _measureAreaCommand = new RelayCommand(async param => _ = await Measure(DrawMode.Polygon));

            return _measureAreaCommand;
        }
    }

    private RelayCommand _cancelMeasureCommand;
    public RelayCommand CancelMeasureCommand
    {
        get
        {
            if (_cancelMeasureCommand == null)
            {
                _cancelMeasureCommand = new RelayCommand(param => CancelMeasure());
            }

            return _cancelMeasureCommand;
        }
    }

    #endregion

    #region -   Drawing Commands


    private RelayCommand _addTextToMapCommand;
    public RelayCommand AddTextToMapCommand
    {
        get
        {
            if (_addTextToMapCommand == null)
            {
                _addTextToMapCommand = new RelayCommand(_ => MapAction = MapAction.DrawText);
            }

            return _addTextToMapCommand;
        }
    }

    //private RelayCommand _drawTextModeCommand;
    //public RelayCommand DrawTextModeCommand =>
    //    _drawTextModeCommand ??= new RelayCommand(_ => MapAction = MapAction.DrawText);

    private RelayCommand _drawPolygonCommand;
    public RelayCommand DrawPolygonCommand
    {
        get
        {
            if (_drawPolygonCommand == null)
            {
                _drawPolygonCommand = new RelayCommand(param => this.MapAction = MapAction.DrawPolygon /*IsDrawPolygonMode = !IsDrawPolygonMode*/);
            }
            return _drawPolygonCommand;
        }
    }

    private RelayCommand _drawRectangleCommand;
    public RelayCommand DrawRectangleCommand
    {
        get
        {
            if (_drawRectangleCommand == null)
            {
                _drawRectangleCommand = new RelayCommand(param => this.MapAction = MapAction.DrawRectangle /*IsDrawRectangleMode = !IsDrawRectangleMode*/);
            }
            return _drawRectangleCommand;
        }
    }

    private RelayCommand _identifyModeCommand;
    public RelayCommand IdentifyModeCommand =>
        _identifyModeCommand ??= new RelayCommand(param =>
        {
            MapAction = MapAction == MapAction.Identify ? MapAction.Pan : MapAction.Identify;
        });

    private RelayCommand _drawPolylineCommand;
    public RelayCommand DrawPolylineCommand
    {
        get
        {
            if (_drawPolylineCommand == null)
            {
                _drawPolylineCommand = new RelayCommand(param => this.MapAction = MapAction.DrawPolyline /*IsDrawPolylineMode = !IsDrawPolylineMode*/);
            }
            return _drawPolylineCommand;
        }
    }

    private RelayCommand _drawPointCommand;
    public RelayCommand DrawPointCommand
    {
        get
        {
            if (_drawPointCommand == null)
            {
                _drawPointCommand = new RelayCommand(param => this.MapAction = MapAction.DrawPoint /*IsDrawPointMode = !IsDrawPointMode*/);
            }
            return _drawPointCommand;
        }
    }


    private RelayCommand _addPointToNewDrawingCommand;
    public RelayCommand AddPointToNewDrawingCommand
    {
        get
        {
            if (_addPointToNewDrawingCommand == null)
            {
                _addPointToNewDrawingCommand = new RelayCommand(param => AddPointToNewDrawing());
            }

            return _addPointToNewDrawingCommand;
        }
    }

    private RelayCommand _cancelNewDrawingCommand;
    public RelayCommand CancelNewDrawingCommand
    {
        get
        {
            if (_cancelNewDrawingCommand == null)
            {
                _cancelNewDrawingCommand = new RelayCommand(param => CancelNewDrawing());
            }
            return _cancelNewDrawingCommand;
        }
    }

    private RelayCommand _finishNewDrawingPartCommand;
    public RelayCommand FinishNewDrawingPartCommand
    {
        get
        {
            if (_finishNewDrawingPartCommand == null)
            {
                _finishNewDrawingPartCommand = new RelayCommand(
                    param => FinishDrawingPart(),
                    param => CanFinishDrawingPart);
            }
            return _finishNewDrawingPartCommand;
        }
    }

    private RelayCommand _finishNewDrawingCommand;
    public RelayCommand FinishNewDrawingCommand
    {
        get
        {
            if (_finishNewDrawingCommand == null)
            {
                _finishNewDrawingCommand = new RelayCommand(
                    param => FinishNewDrawing(),
                    param => CanFinishNewDrawing);
            }
            return _finishNewDrawingCommand;
        }
    }

    private RelayCommand _cancelEditDrawingCommand;
    public RelayCommand CancelEditDrawingCommand
    {
        get
        {
            if (_cancelEditDrawingCommand == null)
            {
                _cancelEditDrawingCommand = new RelayCommand(param => CancelEdit());
            }
            return _cancelEditDrawingCommand;
        }
    }

    private RelayCommand _deleteDrawingCommand;
    public RelayCommand DeleteDrawingCommand
    {
        get
        {
            if (_deleteDrawingCommand == null)
            {
                _deleteDrawingCommand = new RelayCommand(param => DeleteDrawing());
            }
            return _deleteDrawingCommand;
        }

    }

    private RelayCommand _finishEditDrawingCommand;
    public RelayCommand FinishEditDrawingCommand
    {
        get
        {

            if (_finishEditDrawingCommand == null)
            {
                _finishEditDrawingCommand = new RelayCommand(param => FinishEdit());
            }
            return _finishEditDrawingCommand;
        }
    }

    #endregion

    #region -   Drawing Items Commands

    private RelayCommand _addGeoJsonToDrawingItemsCommand;
    public RelayCommand AddGeoJsonToDrawingItemsCommand
    {
        get
        {
            if (_addGeoJsonToDrawingItemsCommand == null)
            {
                _addGeoJsonToDrawingItemsCommand = new RelayCommand(async param =>
                {
                    try
                    {
                        var fileName = await DialogService.ShowOpenFileDialogAsync(DataSourceKind.GeoJson/*"*.json|*.json"*/, param);

                        if (string.IsNullOrWhiteSpace(fileName))
                            return;

                        var featureSet = await GeoJsonFeatureSet.LoadAsync(fileName);

                        if (featureSet.Features.IsNullOrEmpty())
                            return;

                        var features = featureSet.Features.Select(f => f.AsFeature(true, SrsBases.WebMercator)).ToList();

                        //var dataSource = GeoJsonSource<SqlFeature>.CreateFromFile(fileName, f => f);
                        //var dataSource = new MemoryDataSource(
                        //    features/*,f => f.Label,null*/);

                        //var geometries = dataSource.GetAsFeatureSet()?.Features;

                        if (features.IsNullOrEmpty())
                            return;

                        if (features.Count != 1)
                        {
                            throw MaptorSingleFeatureFileExpectedException.Instance;
                            //await DialogService.ShowMessageAsync("فایل جی‌سان حاوی تک عارضه باید باشد", _error, param);
                            //return;
                        }

                        AddDrawingItem(features.First().TheGeometry, Path.GetFileNameWithoutExtension(fileName)/*, null, int.MinValue*//*, dataSource*/);
                    }
                    //catch (IOException)
                    //{
                    //    await DialogService.ShowMessageAsync(_fileLockedError, _error, param);
                    //}
                    //catch (UnauthorizedAccessException)
                    //{
                    //    await DialogService.ShowMessageAsync(_fileLockedError, _error, param);
                    //}
                    catch (Exception ex)
                    {
                        await ShowExceptionMessageAsync(ex);
                        //await DialogService.ShowMessageAsync(ex.Message, _error, param);
                    }
                });
            }

            return _addGeoJsonToDrawingItemsCommand;
        }
    }

    private RelayCommand _addLongLatTxtToDrawingItemsCommand;
    public RelayCommand AddLongLatTxtToDrawingItemsCommand
    {
        get
        {
            if (_addLongLatTxtToDrawingItemsCommand == null)
            {
                _addLongLatTxtToDrawingItemsCommand = new RelayCommand(async param =>
                {
                    try
                    {
                        // No IsBusy before the dialog (see AddDxffile).
                        var result = await DialogService.ShowCsvTsvOpenDialogAsync(ownerWindow: null, initialIsCsv: true, initialSrid: null);

                        if (result == null || string.IsNullOrWhiteSpace(result.RawText))
                            return;

                        IsBusy = true;

                        DataSourceKind dataSourceKind = result.IsCsv ? DataSourceKind.Csv : DataSourceKind.Tsv;

                        TextDataSource dataSource;

                        if (result.IsFileSelected)
                        {
                            dataSource = await TextDataSource.CreateFromFileAsync(
                                                    result.FilePath!,
                                                    result.GeometryType,
                                                    dataSourceKind,
                                                    result.SelectedSrid,
                                                    result.IsLongitudeFirst,
                                                    result.UseFirstLineAsHeader);
                        }
                        else
                        {
                            dataSource = await TextDataSource.CreateFromTextAsync(
                                                    result.RawText,
                                                    result.GeometryType,
                                                    dataSourceKind,
                                                    result.SelectedSrid,
                                                    result.IsLongitudeFirst,
                                                    result.UseFirstLineAsHeader);
                        }

                        if (dataSource == null)
                            return;

                        var layerName = !string.IsNullOrEmpty(result.FilePath)
                            ? Path.GetFileNameWithoutExtension(result.FilePath)
                            : (result.IsCsv ? "CSV Import" : "TSV Import");

                        var geometry = await dataSource.GetAsFeatureSetAsync();

                        if (geometry == null || geometry.Features.IsNullOrEmpty())
                            return;

                        if (geometry.GeometryType == GeometryType.Point)
                        {
                            var points = geometry.Features.Select(f => f.TheGeometry).ToList();

                            if (points.Count > 1)
                            {
                                AddDrawingItem(Geometry<Point>.Create(points, GeometryType.MultiPoint, geometry.Srid), layerName);
                            }
                            else
                            {
                                AddDrawingItem(points.First(), layerName);
                            }

                        }
                        else
                        {
                            AddDrawingItem(geometry.Features?.FirstOrDefault()?.TheGeometry, layerName);
                        }
                    }
                    //catch (IOException)
                    //{
                    //    await DialogService.ShowMessageAsync(_fileLockedError, _error, owner);
                    //}
                    //catch (UnauthorizedAccessException)
                    //{
                    //    await DialogService.ShowMessageAsync(_fileLockedError, _error, owner);
                    //}
                    catch (Exception ex)
                    {
                        await ShowExceptionMessageAsync(ex);
                        //await DialogService.ShowMessageAsync(ex.Message, _error, owner);
                    }
                    finally
                    {
                        IsBusy = false;
                    }

                    //try
                    //{
                    //    var fileName = await DialogService.ShowOpenFileDialogAsync(DataSourceKind.Csv/*"*.csv|*.csv"*/, param);

                    //    if (string.IsNullOrWhiteSpace(fileName))
                    //        return;

                    //    var wgsPoints = IOHelper.ReadAllPoints(fileName, IOHelper.CsvDelimiterChar);

                    //    if (wgsPoints.IsNullOrEmpty())
                    //        return;

                    //    var webMercatorPoints = wgsPoints.Select(p => p.Project(SrsBases.GeodeticWgs84, SrsBases.WebMercator)).ToList();

                    //    var geometry = Geometry<Point>.CreatePointOrLineStringOrPolygon(webMercatorPoints, SridHelper.WebMercator);

                    //    AddDrawingItem(geometry, Path.GetFileNameWithoutExtension(fileName));
                    //} 
                    //catch (Exception ex)
                    //{
                    //    await ShowExceptionMessageAsync(ex); 
                    //}
                });
            }

            return _addLongLatTxtToDrawingItemsCommand;
        }
    }


    private RelayCommand _addShapefileToDrawingItemsCommand;
    public RelayCommand AddShapefileToDrawingItemsCommand
    {
        get
        {
            if (_addShapefileToDrawingItemsCommand == null)
            {
                _addShapefileToDrawingItemsCommand = new RelayCommand(async param =>
                {
                    try
                    {
                        var fileName = await DialogService.ShowOpenFileDialogAsync(DataSourceKind.Shapefile/*"*.shp|*.shp"*/, param);

                        if (string.IsNullOrWhiteSpace(fileName))
                            return;

                        var dataSource = ShapefileDataSourceFactory.Create(fileName/*, SrsBases.WebMercator*//*new WebMercator()*/);

                        var featureSet = await dataSource.GetAsFeatureSetAsync();
                        var geometries = featureSet?.Features;

                        if (geometries.IsNullOrEmpty())
                            return;

                        if (geometries.Count != 1)
                        {
                            throw MaptorSingleFeatureFileExpectedException.Instance;
                            //await DialogService.ShowMessageAsync("شیپ فایل حاوی تک عارضه باید باشد", _error, param);
                            //return;
                        }

                        AddDrawingItem(geometries.First().TheGeometry, Path.GetFileNameWithoutExtension(fileName)/*, null, int.MinValue*//*, dataSource*/);
                    }
                    //catch (IOException)
                    //{
                    //    await DialogService.ShowMessageAsync(_fileLockedError, _error, param);
                    //}
                    //catch (UnauthorizedAccessException)
                    //{
                    //    await DialogService.ShowMessageAsync(_fileLockedError, _error, param);
                    //}
                    catch (Exception ex)
                    {
                        await ShowExceptionMessageAsync(ex);
                        //await DialogService.ShowMessageAsync(ex.Message, _error, param);
                    }
                });
            }

            return _addShapefileToDrawingItemsCommand;
        }
    }


    private RelayCommand _removeAllDrawingItemsCommand;
    public RelayCommand RemoveAllDrawingItemsCommand
    {
        get
        {
            if (_removeAllDrawingItemsCommand == null)
            {
                _removeAllDrawingItemsCommand = new RelayCommand(async param =>
                {
                    var sure = await DialogService.ShowYesNoDialogAsync(string.Empty);

                    if (sure != true)
                        return;

                    RemoveAllDrawingItems();
                }, _ => DrawingItems?.Count > 0);
            }

            return _removeAllDrawingItemsCommand;
        }
    }


    private RelayCommand _moveDrawingItemUpCommand;
    public RelayCommand MoveDrawingItemUpCommand
    {
        get
        {
            if (_moveDrawingItemUpCommand == null)
            {
                _moveDrawingItemUpCommand = new RelayCommand(param =>
                {
                    MoveDrawingItemUp(SelectedDrawingItem);
                });
            }

            return _moveDrawingItemUpCommand;
        }
    }


    private RelayCommand _moveDrawingItemDownCommand;
    public RelayCommand MoveDrawingItemDownCommand
    {
        get
        {
            if (_moveDrawingItemDownCommand == null)
            {
                _moveDrawingItemDownCommand = new RelayCommand(param =>
                {
                    MoveDrawingItemDown(SelectedDrawingItem);
                });
            }

            return _moveDrawingItemDownCommand;
        }
    }

    private RelayCommand _openDrawingItemFileCommand;
    public RelayCommand OpenDrawingItemFileCommand
    {
        get
        {
            if (_openDrawingItemFileCommand == null)
            {
                _openDrawingItemFileCommand = new RelayCommand(async param =>
                {
                    await LoadDrawingItemFile(param);
                });
            }

            return _openDrawingItemFileCommand;
        }
    }

    private RelayCommand _saveDrawingItemFileCommand;

    public RelayCommand SaveDrawingItemFileCommand
    {
        get
        {
            if (_saveDrawingItemFileCommand == null)
            {
                _saveDrawingItemFileCommand =
                    new RelayCommand(
                        async param => await SaveDrawingItemFile(param),
                        _ => DrawingItems.Count > 0);
            }

            return _saveDrawingItemFileCommand;
        }
    }


    #endregion

    #region -   Print & Export Commands

    private RelayCommand _printCommand;
    public RelayCommand PrintCommand
    {
        get
        {
            if (_printCommand == null)
            {
                _printCommand = new RelayCommand(param => Print());
            }

            return _printCommand;
        }
    }

    private RelayCommand _clipAndExportMapAsPngCommand;
    public RelayCommand ClipAndExportMapAsPngCommand
    {
        get
        {
            if (_clipAndExportMapAsPngCommand == null)
            {
                _clipAndExportMapAsPngCommand = new RelayCommand(async param => await ClipAndExportMapAsPngAsync(param));
            }

            return _clipAndExportMapAsPngCommand;
        }
    }

    private RelayCommand _exportMapAsPngCommand;
    public RelayCommand ExportMapAsPngCommand
    {
        get
        {
            if (_exportMapAsPngCommand == null)
            {
                _exportMapAsPngCommand = new RelayCommand(async param => await ExportMapAsPngAsync(param));
            }

            return _exportMapAsPngCommand;
        }
    }

    private RelayCommand _printToPdfCommand;
    public RelayCommand PrintToPdfCommand
    {
        get
        {
            if (_printToPdfCommand == null)
            {
                _printToPdfCommand = new RelayCommand(async param => await PrintToPdfAsync(param));
            }

            return _printToPdfCommand;
        }
    }

    private RelayCommand _setPrintAreaCommand;
    public RelayCommand SetPrintAreaCommand
    {
        get
        {
            if (_setPrintAreaCommand == null)
            {
                _setPrintAreaCommand = new RelayCommand(async param => { await SetPrintAreaAsync(); });
            }

            return _setPrintAreaCommand;
        }
    }

    #endregion


    // ******************** Others *********************
    // *************************************************
    private RelayCommand _searchByAttributeCommand;
    public RelayCommand SearchByAttributeCommand
    {
        get
        {
            if (_searchByAttributeCommand == null)
            {
                _searchByAttributeCommand = new RelayCommand(param => SearchByAttribute(param?.ToString()));
            }

            return _searchByAttributeCommand;
        }
    }

    private RelayCommand _goToCommand;
    public RelayCommand GoToCommand
    {
        get
        {
            if (_goToCommand == null)
            {
                _goToCommand = new RelayCommand(param => RequestShowGoToView?.Invoke(CurrentExtent.Center));
            }

            return _goToCommand;
        }
    }

    private RelayCommand _mgrsGoToCommand;
    public RelayCommand MgrsGoToCommand
    {
        get
        {
            if (_mgrsGoToCommand == null)
            {
                _mgrsGoToCommand = new RelayCommand(param => RequestShowMgrsGoToView?.Invoke());
            }

            return _mgrsGoToCommand;
        }
    }

    /// <summary>Whether the MGRS grid layer is on the map right now.</summary>
    public bool IsMgrsGridVisible => _mapGrids?.MgrsItem.IsChecked == true;

    /// <summary>What <see cref="IsMgrsGridVisible"/> was when it was last announced.</summary>
    private bool _wasMgrsGridVisible;

    /// <summary>
    /// Tells the ribbon toggle when the MGRS grid has left the map behind its back.
    /// </summary>
    /// <remarks>
    /// The layer is <c>CanUserDelete = true</c>, so the legend can remove it without the toggle
    /// knowing. <see cref="MapGridsViewModel.OnLayersChanged"/> has already noticed by the time
    /// this runs; what is left is to raise the change for the binding.
    /// </remarks>
    private void ReconcileMgrsGridLayer()
    {
        if (_wasMgrsGridVisible == IsMgrsGridVisible)
            return;

        _wasMgrsGridVisible = IsMgrsGridVisible;

        RaisePropertyChanged(nameof(IsMgrsGridVisible));
    }

    private MapGridsViewModel? _mapGrids;

    /// <summary>
    /// The map grids — geodetic, UTM and the named projected systems — and which are drawn.
    /// </summary>
    /// <remarks>
    /// Built on first use rather than in the constructor, so the titles follow the UI language in
    /// force when the ribbon first binds to it.
    /// </remarks>
    public MapGridsViewModel MapGrids => _mapGrids ??= new MapGridsViewModel(this);

    /// <summary>The drop-down's items. A shorthand for <see cref="MapGrids"/>' collection.</summary>
    public ObservableCollection<MapGridItemViewModel> MapGridItems => MapGrids.Items;

    private RelayCommand _toggleMgrsGridCommand;

    /// <summary>
    /// Puts the MGRS grid layer on the map, or takes it off again. The layer is held by reference
    /// rather than looked up by name, so one the user has renamed in the legend is still the one
    /// this removes.
    /// </summary>
    public RelayCommand ToggleMgrsGridCommand
    {
        get
        {
            if (_toggleMgrsGridCommand == null)
            {
                _toggleMgrsGridCommand = new RelayCommand(param =>
                {
                    // Through the grids' view model, which gives every grid on the map its own ring
                    // of the collar; a grid added behind its back would print over the others.
                    MapGrids.MgrsItem.IsChecked = !MapGrids.MgrsItem.IsChecked;

                    ReconcileMgrsGridLayer();
                });
            }

            return _toggleMgrsGridCommand;
        }
    }

    private RelayCommand _checkInternetAccessCommand;
    public RelayCommand CheckInternetAccessCommand
    {
        get
        {
            if (_checkInternetAccessCommand == null)
            {
                _checkInternetAccessCommand = new RelayCommand(async param => { await CheckNetAccess(); });
            }

            return _checkInternetAccessCommand;
        }
    }



    private RelayCommand _closeAllTablesCommand;
    public RelayCommand CloseAllTablesCommand
    {
        get
        {
            if (_closeAllTablesCommand == null)
            {
                _closeAllTablesCommand = new RelayCommand(param =>
                {
                    this.RemoveSelectedLayers(l => true);

                    this.ShowAttributeTable = false;

                    this.ShowFeatureTablesOptions = false;
                });
            }

            return _closeAllTablesCommand;
        }
    }


    #endregion



    #region Events

    public event EventHandler<WpfPoint> OnMouseMove;

    public event EventHandler<double> OnZoomChanged;

    public event EventHandler<WpfPoint> OnMapMouseUp;

    public event EventHandler OnMapExtentChanged;

    public event EventHandler OnCancelEdit;

    public event EventHandler OnFinishEdit;

    public event EventHandler OnCancelNewDrawing;

    public event EventHandler OnFinishNewDrawing;

    public event EventHandler OnDeleteDrawing;

    #endregion
}