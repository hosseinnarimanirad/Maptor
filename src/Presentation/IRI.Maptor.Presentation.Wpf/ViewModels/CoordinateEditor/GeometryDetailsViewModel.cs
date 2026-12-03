using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.ObjectModel;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Presentation.Wpf.Services;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Spatial.IO.TopoJson;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Wpf.Models.CoordinateEditor;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.CoordinateEditor;

public class GeometryDetailsViewModel : Notifier
{
    private readonly IDialogService _dialogService;

    private readonly EditableFeatureLayer _editableFeatureLayer;

    public GeometryDetailsViewModel(EditableFeatureLayer editableFeatureLayer, IDialogService dialogService, GeometryEditSubject? subject = null)
    {
        Subject = subject;

        _dialogService = dialogService ?? throw new ArgumentNullException(nameof(dialogService));

        _editableFeatureLayer = editableFeatureLayer;

        // Refresh the summary and the format text when points or parts are added or removed. OnGeometryChanged
        // covers every such change; LocateablesReconstructed misses a point added at the end of a part.
        _editableFeatureLayer.OnGeometryChanged += EditableFeatureLayer_LocateablesReconstructed;

        // A moved vertex (dragged on the map, or typed here) changes no structure, only the measures: the layer
        // says so through its measure properties.
        _editableFeatureLayer.PropertyChanged += EditableFeatureLayer_PropertyChanged;

        // Initialize available formats
        AvailableFormats = new ObservableCollection<string>
        {
            "WKT",
            "WKB",
            "SQL Server WKT",
            "SQL Server Native Binary",
            "GeoJSON",
            //"GML 2",
            //"GML 3",
            "KML",
            "Esri JSON Geometry",
            "TopoJSON",
            //"DXF"     // not available as text yet: it was listed and always empty
        };

        SelectedFormat = "WKT"; // Default format

        // before the geometry: the format text is worked out in the system selected
        this.GeometryEditor = new GeometryEditorViewModel(_editableFeatureLayer);

        UpdateFormatSystems();

        this.Geometry = editableFeatureLayer.GetFinalFixedGeometry();

        // the UTM zone of the format text is the zone the coordinates are shown in
        GeometryEditor.SrsViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CoordinateEditorSrsViewModel.UtmZone))
            {
                UpdateFormatSystems();
                UpdateStringRepresentation();
            }
        };
    }

    private void EditableFeatureLayer_LocateablesReconstructed()
    {
        // Refresh geometry when parts are added/deleted
        // This will trigger UpdateAllProperties() which updates all dependent properties
        Geometry = _editableFeatureLayer.GetFinalFixedGeometry();

        RaiseMeasures();
    }

    private void EditableFeatureLayer_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // one of the measure properties is enough: the layer raises them together
        if (e.PropertyName != nameof(EditableFeatureLayer.EllipsoidalLength))
            return;

        // the length and the area follow the vertex as it is dragged; the rest (the format text, the zones) is
        // worked out from a copy of the whole geometry, so it waits until the vertex has come to rest
        RaiseMeasures();

        RefreshWhenAtRest();
    }

    private void RaiseMeasures()
    {
        RaisePropertyChanged(nameof(LengthLabel));
        RaisePropertyChanged(nameof(AreaLabel));
    }

    /// <summary>How long a moved vertex must rest before the format text and the zones are worked out again.</summary>
    private static readonly TimeSpan RestBeforeRefresh = TimeSpan.FromMilliseconds(250);

    private int _refreshRequest;

    // Each move asks again and only the last request, once nothing has asked after it for a while, does the work.
    // The work is done on the thread that asked (the UI thread), with no timer of the UI.
    private async void RefreshWhenAtRest()
    {
        var request = ++_refreshRequest;

        // the thread that asked: asked from outside the dispatcher's loop there is no synchronization context,
        // the wait ends on a pool thread, and the collections here belong to the thread of the view
        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;

        await Task.Delay(RestBeforeRefresh);

        if (dispatcher.CheckAccess())
            RefreshIfLast(request);
        else
            _ = dispatcher.BeginInvoke(new Action(() => RefreshIfLast(request)));
    }

    private void RefreshIfLast(int request)
    {
        if (request != _refreshRequest)
            return;

        Geometry = _editableFeatureLayer.GetFinalFixedGeometry();
    }

    /// <summary>A polygon: it has an area, and its length is its perimeter.</summary>
    public bool HasArea => _editableFeatureLayer.HasArea;

    /// <summary>Length of a line, perimeter of a polygon: on the ellipsoid, of the geometry as it is now.</summary>
    public string LengthLabel => _editableFeatureLayer.HasAnyPoint() ? _editableFeatureLayer.LengthLabel : string.Empty;

    public string AreaLabel => HasArea && _editableFeatureLayer.HasAnyPoint() ? _editableFeatureLayer.AreaLabel : string.Empty;

    private IGeometry _geometry;
    public IGeometry Geometry
    {
        get => _geometry;
        set
        {
            _geometry = value;
            UpdateAllProperties();
        }
    }

    public CoordinateDimension Dimension => _geometry.GetDimension();

    private int? _utmZone;
    public int? UtmZone
    {
        get => _utmZone;
        set
        {
            _utmZone = value;
            RaisePropertyChanged();
        }
    }

    private List<int> _utmZones = new List<int>();
    public List<int> UtmZones
    {
        get => _utmZones;
        private set
        {
            _utmZones = value ?? new List<int>();
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(SpansMultipleUtmZones));
        }
    }

    public bool SpansMultipleUtmZones => UtmZones.Count > 1;

    public int NumberOfPoints => Geometry.TotalNumberOfPoints;

    // a point or a line is one geometry, not none (it has no parts to count)
    public int NumberOfGeometries => Geometry.NumberOfGeometries == 0 && Geometry.TotalNumberOfPoints > 0 ? 1 : Geometry.NumberOfGeometries;

    public string GeometryType => Geometry.Type.ToString();


    #region Problems

    /// <summary>The problems of the geometry as it is now, found again after every change.</summary>
    public ObservableCollection<GeometryProblem> Problems { get; } = new();

    public bool HasProblems => Problems.Count > 0;

    private void UpdateProblems()
    {
        Problems.Clear();

        foreach (var problem in GeometryProblemFinder.Find(_editableFeatureLayer.GetCurrentGeometry()))
            Problems.Add(problem);

        RaisePropertyChanged(nameof(HasProblems));
    }

    private RelayCommand? _goToProblemCommand;

    /// <summary>Shows the ring or part of a problem, and its point when it has one, in the window and on the map.</summary>
    public RelayCommand GoToProblemCommand => _goToProblemCommand ??= new RelayCommand(param =>
    {
        if (param is GeometryProblem problem)
            GeometryEditor.GoTo(problem.PolygonIndex, problem.PartIndex, problem.PointIndex);
    }, param => param is GeometryProblem && !GeometryEditor.HasInvalidPoints);

    #endregion


    #region The coordinate system of the format text

    /// <summary>One coordinate system the format text can be in.</summary>
    public record FormatSystem(string Name, int? UtmZone)
    {
        public override string ToString() => Name;
    }

    public const string Wgs84Name = "WGS 84 (EPSG:4326)";

    public const string WebMercatorName = "Web Mercator (EPSG:3857)";

    public ObservableCollection<FormatSystem> FormatSystems { get; } = new();

    private FormatSystem? _selectedFormatSystem;

    /// <summary>The system of the format text: Web Mercator to begin with, as it always was. KML is always WGS 84.</summary>
    public FormatSystem? SelectedFormatSystem
    {
        get => _selectedFormatSystem;
        set
        {
            if (value is null || Equals(_selectedFormatSystem, value))
                return;

            _selectedFormatSystem = value;

            RaisePropertyChanged();

            UpdateStringRepresentation();
        }
    }

    /// <summary>KML has one system of its own, WGS 84: the choice does not apply to it.</summary>
    public bool CanChooseFormatSystem => SelectedFormat != "KML";

    /// <summary>
    /// WGS 84, Web Mercator, and UTM in each zone the geometry lies in, and in the zone the grid shows coordinates in
    /// when that is another one. A UTM system chosen stays chosen while its zone is listed.
    /// </summary>
    private void UpdateFormatSystems()
    {
        var zones = UtmZones.ToList();

        if (GeometryEditor?.SrsViewModel?.UtmZone is int gridZone && !zones.Contains(gridZone))
            zones.Add(gridZone);

        var was = _selectedFormatSystem;

        FormatSystems.Clear();

        FormatSystems.Add(new FormatSystem(Wgs84Name, null));
        FormatSystems.Add(new FormatSystem(WebMercatorName, null));

        foreach (var zone in zones.Where(z => z is >= 1 and <= 60))
            FormatSystems.Add(new FormatSystem($"UTM {zone} (EPSG:{SridHelper.GetUtmSrid(zone)} / {32700 + zone})", zone));

        _selectedFormatSystem = FormatSystems.FirstOrDefault(s => s == was)
                                ?? (was?.UtmZone is not null ? FormatSystems.FirstOrDefault(s => s.UtmZone is not null) : null)
                                ?? FormatSystems[1];

        RaisePropertyChanged(nameof(SelectedFormatSystem));
    }

    /// <summary>The geometry in the system of the format text (a copy; Web Mercator as the layer has it).</summary>
    private Geometry<Point>? GeometryForFormat(Geometry<Point> webMercator, bool forceWgs84)
    {
        var system = forceWgs84 ? FormatSystems.FirstOrDefault() : _selectedFormatSystem;

        if (system is null || system.Name == WebMercatorName)
            return webMercator;

        var geodetic = webMercator.Transform(MapProjects.WebMercatorToGeodeticWgs84, SridHelper.GeodeticWGS84);

        if (system.UtmZone is not int zone)
            return geodetic;

        var isNorth = geodetic.GetBoundingBox().YMin >= 0;

        return geodetic.Transform(p => MapProjects.GeodeticToUTM(p, Ellipsoids.WGS84, zone, isNorth), isNorth ? SridHelper.GetUtmSrid(zone) : 32700 + zone);
    }

    #endregion

    /// <summary>2D, 3D (Z), 2D + M, 3D + M: said as it is in every language.</summary>
    public string DimensionText => Dimension switch
    {
        CoordinateDimension.Z => "3D",
        CoordinateDimension.M => "2D + M",
        CoordinateDimension.ZM => "3D + M",
        _ => "2D"
    };


    #region Format selection properties

    private ObservableCollection<string> _availableFormats;
    public ObservableCollection<string> AvailableFormats
    {
        get => _availableFormats;
        set
        {
            _availableFormats = value ?? new ObservableCollection<string>();
            RaisePropertyChanged();
        }
    }

    private string _selectedFormat = "WKT";
    public string SelectedFormat
    {
        get => _selectedFormat;
        set
        {
            if (_selectedFormat != value)
            {
                _selectedFormat = value;
                RaisePropertyChanged();
                RaisePropertyChanged(nameof(CanChooseFormatSystem));
                UpdateStringRepresentation();
            }
        }
    }

    private string _stringRepresentation = string.Empty;
    public string StringRepresentation
    {
        get => _stringRepresentation;
        set
        {
            _stringRepresentation = value ?? string.Empty;
            RaisePropertyChanged();
        }
    }

    // Export command
    private RelayCommand _exportCommand;
    public RelayCommand ExportCommand =>
        _exportCommand ??= new RelayCommand(param => ExportCurrentFormat());

    private async Task ExportCurrentFormat()
    {
        if (string.IsNullOrEmpty(StringRepresentation))
        {
            await _dialogService.ShowMessageAsync(
                $"No {SelectedFormat} content available to export.",
                "Export Failed",
                null);
            return;
        }

        // Determine file extension based on format
        string extension = SelectedFormat switch
        {
            "WKT" => ".wkt",
            "WKB" => ".wkb",
            "SQL Server WKT" => ".wkt",
            "SQL Server Native Binary" => ".bin",
            "GeoJSON" => ".geojson",
            "GML 2" => ".gml",
            "GML 3" => ".gml",
            "KML" => ".kml",
            "Esri JSON Geometry" => ".json",
            "TopoJSON" => ".topojson",
            "DXF" => ".dxf",
            _ => ".txt"
        };

        var fileName = await _dialogService.ShowSaveFileDialogAsync(
            $"{SelectedFormat} files (*{extension})|*{extension}|All files (*.*)|*.*",
            null,
            $"geometry{extension}");

        if (!string.IsNullOrEmpty(fileName))
        {
            try
            {
                File.WriteAllText(fileName, StringRepresentation);
                await _dialogService.ShowMessageAsync(
                    $"{SelectedFormat} exported successfully.",
                    "Export Success",
                    null);
            }
            catch (Exception ex)
            {
                await _dialogService.ShowMessageAsync(
                    $"Failed to export {SelectedFormat}: {ex.Message}",
                    "Export Failed",
                    null);
            }
        }
    }


    private void UpdateStringRepresentation()
    {
        if (this._geometry is not Geometry<Point> webMercator || webMercator.IsNullOrEmpty())
        {
            StringRepresentation = string.Empty;
            return;
        }

        var _geometry = GeometryForFormat(webMercator, forceWgs84: SelectedFormat == "KML") ?? webMercator;

        try
        {
            switch (SelectedFormat)
            {
                case "WKT":
                    StringRepresentation = _geometry.AsWkt() ?? string.Empty;
                    break;

                case "WKB":
                    var wkbBytes = _geometry.AsWkb();
                    StringRepresentation = wkbBytes != null ? HexStringHelper.ToHexStringUsingBitFiddle(wkbBytes, true) : string.Empty;
                    break;

                case "SQL Server WKT":
                    StringRepresentation = _geometry.AsSqlServerWkt() ?? string.Empty;
                    break;

                case "SQL Server Native Binary":
                    var nativeBytes = _geometry.AsSqlServerNativeBinary();
                    StringRepresentation = nativeBytes != null ? HexStringHelper.ToHexStringUsingBitFiddle(nativeBytes, true) : string.Empty;
                    break;

                case "GeoJSON":
                    var geoJson = _geometry.AsGeoJson()?.Serialize(indented: true, removeSpaces: false);

                    StringRepresentation = geoJson ?? string.Empty;
                    break;

                case "GML 2":
                    // Not directly available, leave empty for now
                    StringRepresentation = string.Empty;
                    break;

                case "GML 3":
                    // Requires SqlGeometry conversion, leave empty for now
                    StringRepresentation = string.Empty;
                    break;

                case "KML":
                    if (_geometry is Geometry<Point> geom)
                    {
                        var kmlGeometry = geom.Srid == SridHelper.GeodeticWGS84
                            ? geom
                            : geom.Project(SrsBases.GeodeticWgs84);
                        StringRepresentation = kmlGeometry.AsKml() ?? string.Empty;
                    }
                    else
                    {
                        StringRepresentation = string.Empty;
                    }
                    break;

                case "Esri JSON Geometry":
                    if (_geometry is Geometry<Point> egeom)
                    {
                        StringRepresentation = egeom.AsEsriJsonGeometry().ToString() ?? string.Empty;
                    }
                    else
                    {
                        StringRepresentation = string.Empty;
                    }
                    break;
                      
                case "TopoJSON":
                    if (_geometry is Geometry<Point> topoGeom && !topoGeom.IsNullOrEmpty())
                    {
                        var topoJson = TopoJsonConverter.FromFeatures([topoGeom.AsFeature()]);
                        StringRepresentation = JsonSerializer.Serialize(topoJson);
                    }
                    else
                    {
                        StringRepresentation = string.Empty;
                    }
                    break;

                case "DXF":
                    // Not directly available, leave empty for now
                    StringRepresentation = string.Empty;
                    break;

                default:
                    StringRepresentation = string.Empty;
                    break;
            }
        }
        catch
        {
            StringRepresentation = string.Empty;
        }
    }

    #endregion


    // Editor properties
    private GeometryEditorViewModel _geometryEditor;
    public GeometryEditorViewModel GeometryEditor
    {
        get => _geometryEditor;
        set
        {
            // Unsubscribe from old editor's events
            if (_geometryEditor != null)
            {
                _geometryEditor.RequestUpdateCurrentEditingPoint -= GeometryEditor_RequestUpdateCurrentEditingPoint;
                _geometryEditor.RequestZoomToPoint -= GeometryEditor_RequestZoomToPoint;
                _geometryEditor.RequestZoomToGeometry -= GeometryEditor_RequestZoomToGeometry;
                _geometryEditor.RequestPanToPoint -= GeometryEditor_RequestPanToPoint;
                _geometryEditor.RequestCopyCoordinate -= GeometryEditor_RequestCopyCoordinate;
                _geometryEditor.RequestBringIntoView -= GeometryEditor_RequestBringIntoView;
            }

            _geometryEditor = value;

            // Subscribe to new editor's events
            if (_geometryEditor != null)
            {
                _geometryEditor.RequestUpdateCurrentEditingPoint += GeometryEditor_RequestUpdateCurrentEditingPoint;
                _geometryEditor.RequestZoomToPoint += GeometryEditor_RequestZoomToPoint;
                _geometryEditor.RequestZoomToGeometry += GeometryEditor_RequestZoomToGeometry;
                _geometryEditor.RequestPanToPoint += GeometryEditor_RequestPanToPoint;
                _geometryEditor.RequestCopyCoordinate += GeometryEditor_RequestCopyCoordinate;
                _geometryEditor.RequestBringIntoView += GeometryEditor_RequestBringIntoView;
            }

            RaisePropertyChanged();
        }
    }

    /// <summary>
    /// Action to update CurrentEditingPoint in MapViewModelBase when coordinates change in DataGrid
    /// </summary>
    public Action<Point>? RequestUpdateCurrentEditingPoint { get; set; }

    /// <summary>
    /// Action to zoom to a point on the map
    /// </summary>
    public Action<Point>? RequestZoomToPoint { get; set; }

    public Action<IGeometry?>? RequestZoomToGeometry { get; set; }

    /// <summary>
    /// Action to pan to a point on the map
    /// </summary>
    public Action<Point>? RequestPanToPoint { get; set; }

    /// <summary>
    /// Action to copy coordinate to clipboard
    /// </summary>
    public Action<Locateable, CoordinateDisplayMode>? RequestCopyCoordinate { get; set; }

    /// <summary>Action to pan the map to a polygon, ring or part when none of it is in view</summary>
    public Action<IGeometry>? RequestBringIntoView { get; set; }

    private void GeometryEditor_RequestBringIntoView(IGeometry geometry) => RequestBringIntoView?.Invoke(geometry);

    /// <summary>The window is closing: what it showed on the map goes with it.</summary>
    public void OnClosed() => _editableFeatureLayer.ClearHighlight();

    private void GeometryEditor_RequestUpdateCurrentEditingPoint(Point webMercatorPoint)
    {
        RequestUpdateCurrentEditingPoint?.Invoke(webMercatorPoint);
    }

    private void GeometryEditor_RequestZoomToPoint(Locateable locateable)
    {
        if (locateable != null)
        {
            var point = new Point(locateable.X, locateable.Y);
            RequestZoomToPoint?.Invoke(point);
        }
    }

    private void GeometryEditor_RequestZoomToGeometry(IGeometry? geometry)
    {
        if (geometry != null)
        {
            RequestZoomToGeometry?.Invoke(geometry);
        }
    }


    private void GeometryEditor_RequestPanToPoint(Locateable locateable)
    {
        if (locateable != null)
        {
            var point = new Point(locateable.X, locateable.Y);
            RequestPanToPoint?.Invoke(point);
        }
    }

    private void GeometryEditor_RequestCopyCoordinate(Locateable locateable, CoordinateDisplayMode mode)
    {
        if (locateable is null)
            return;

        //var point = new Point(locateable.X, locateable.Y);

        RequestCopyCoordinate?.Invoke(locateable, mode);
    }

    /// <summary>What the edit changes (layer name, feature ID), shown first in the header; null for a sketch.</summary>
    public GeometryEditSubject? Subject { get; }

    /// <summary>Asks whoever shows these details (the map) to close them: their close button, Save and Cancel.</summary>
    public event Action? RequestClose;

    // the close button: the details close, the edit goes on
    private RelayCommand? _closeCommand;
    public RelayCommand CloseCommand => _closeCommand ??= new RelayCommand(param => RequestClose?.Invoke(), param => true);

    private RelayCommand _saveGeometryCommand;
    public RelayCommand SaveGeometryCommand =>
        _saveGeometryCommand ??= new RelayCommand(param =>
        {
            _editableFeatureLayer.FinishEditing();
            RequestClose?.Invoke();
        }, param => true);

    private RelayCommand _cancelEditingCommand;
    public RelayCommand CancelEditingCommand =>
        _cancelEditingCommand ??= new RelayCommand(param =>
        {
            // a sketch is cancelled by the map's drawing session, an edit by the layer itself
            if (_editableFeatureLayer.Options.IsNewDrawing)
                _editableFeatureLayer.CancelDrawing();
            else
                _editableFeatureLayer.CancelEditing();

            RequestClose?.Invoke();
        }, param => true);


    private RelayCommand _copySelectedFormat;

    public RelayCommand CopySelectedFormat
    {
        get
        {
            if (_copySelectedFormat == null)
            {
                _copySelectedFormat = new RelayCommand(param =>
                {
                    ClipboardHelper.CopyText(StringRepresentation);
                });
            }

            return _copySelectedFormat;
        }
    }


    private void UpdateAllProperties()
    {
        if (_geometry == null || _geometry.IsEmpty())
        {
            ClearAllProperties();
            return;
        }

        // Calculate dimension
        //Dimension = _geometry.GetDimension();
        RaisePropertyChanged(nameof(Dimension));
        RaisePropertyChanged(nameof(DimensionText));

        // Get geometry in WGS84 geodetic for calculations
        Geometry<Point>? geodeticGeometry = _editableFeatureLayer.GetGeodeticWgs84Geometry();
        if (geodeticGeometry == null)
        {
            ClearAllProperties();
            return;
        }

        // Update counts
        RaisePropertyChanged(nameof(NumberOfPoints));
        RaisePropertyChanged(nameof(NumberOfGeometries));
        RaisePropertyChanged(nameof(GeometryType));
        //NumberOfPoints = _geometry.TotalNumberOfPoints;
        //NumberOfGeometries = _geometry.NumberOfGeometries;
        //GeometryType = _geometry.Type.ToString();

        // Calculate UTM zones
        CalculateUtmZones(geodeticGeometry);

        // the format text may be in one of them
        UpdateFormatSystems();

        // Extract points in WGS84 geodetic
        //ExtractPoints(geodeticGeometry);

        // Update string representation for selected format
        UpdateStringRepresentation();

        UpdateProblems();

    }


    private void CalculateUtmZones(Geometry<Point> geodeticGeometry)
    {
        if (geodeticGeometry == null || geodeticGeometry.IsNullOrEmpty())
        {
            UtmZone = null;
            UtmZones = new List<int>();
            return;
        }

        var allPoints = geodeticGeometry.GetAllPoints();
        if (allPoints == null || allPoints.Count == 0)
        {
            UtmZone = null;
            UtmZones = new List<int>();
            return;
        }

        // Calculate UTM zone for each point
        var zones = new HashSet<int>();

        foreach (var point in allPoints)
        {
            try
            {
                int zone = MapProjects.FindUtmZone(point.X);
                zones.Add(zone);
            }
            catch
            {
                // Skip invalid points
            }
        }

        UtmZones = zones.OrderBy(z => z).ToList();

        UtmZone = UtmZones.FirstOrDefault();

    }

    //private void ExtractPoints(Geometry<Point> geodeticGeometry)
    //{
    //    var points = new ObservableCollection<NotifiablePoint>();

    //    if (geodeticGeometry == null || geodeticGeometry.IsNullOrEmpty())
    //    {
    //        //Points = points;
    //        return;
    //    }

    //    var allGeodeticPoints = geodeticGeometry.GetAllPoints();
    //    if (allGeodeticPoints == null || allGeodeticPoints.Count == 0)
    //    {
    //        //Points = points;
    //        return;
    //    }

    //    // Get original points with Z/M if available
    //    List<IPoint>? originalPoints = null;
    //    if (_geometry is Geometry<PointZ> geomZ)
    //    {
    //        originalPoints = geomZ.GetAllPoints()?.Cast<IPoint>().ToList();
    //    }
    //    else if (_geometry is Geometry<PointM> geomM)
    //    {
    //        originalPoints = geomM.GetAllPoints()?.Cast<IPoint>().ToList();
    //    }
    //    else if (_geometry is Geometry<PointZM> geomZM)
    //    {
    //        originalPoints = geomZM.GetAllPoints()?.Cast<IPoint>().ToList();
    //    }

    //    // Match geodetic points with original points to get Z/M
    //    for (int i = 0; i < allGeodeticPoints.Count; i++)
    //    {
    //        var geodeticPoint = allGeodeticPoints[i];
    //        var pointInfo = new NotifiablePoint
    //        {
    //            X = geodeticPoint.X, // Longitude
    //            Y = geodeticPoint.Y  // Latitude
    //        };

    //        // Try to get Z and M from original points if available
    //        if (originalPoints != null && i < originalPoints.Count)
    //        {
    //            var originalPoint = originalPoints[i];
    //            if (originalPoint is IHasZ hasZ)
    //            {
    //                pointInfo.Z = hasZ.Z;
    //            }
    //            if (originalPoint is IHasM hasM)
    //            {
    //                pointInfo.M = hasM.M;
    //            }
    //        }

    //        points.Add(pointInfo);
    //    }

    //    //Points = points;
    //}

    private void ClearAllProperties()
    {
        //Dimension = CoordinateDimension.TwoD;
        UtmZone = null;
        UtmZones = new List<int>();
        //NumberOfPoints = 0;
        //NumberOfGeometries = 0;
        //GeometryType = string.Empty;
        //Points = new ObservableCollection<PointInfo>();
        StringRepresentation = string.Empty;

        UpdateProblems();
    }

    internal void ChangeCurrentEditingPoint(Point currentWebMercatorEditingPoint)
    {
        GeometryEditor.ChangeCurrentEditingPoint(currentWebMercatorEditingPoint);
    }
}

