using System;
using System.Linq;
using System.Windows.Input;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Wpf.Models.CoordinateEditor;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Core;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.CoordinateEditor;

public class GeometryEditorViewModel : Notifier
{
    private EditableFeatureLayer _featureLayer;
    public EditableFeatureLayer FeatureLayer
    {
        get { return _featureLayer; }
        set
        {
            // Unsubscribe from old feature layer's event
            if (_featureLayer != null)
            {
                _featureLayer.LocateablesReconstructed -= FeatureLayer_LocateablesReconstructed;
                _featureLayer.OnGeometryChanged -= RefreshPartNodes;
                _featureLayer.PiecesChanged -= ApplyPieces;
            }

            _featureLayer = value;

            // Subscribe to new feature layer's event
            if (_featureLayer != null)
            {
                _featureLayer.LocateablesReconstructed += FeatureLayer_LocateablesReconstructed;

                // a point added to or taken from a part changes its line of the list (LocateablesReconstructed is
                // not raised for a point added at the end)
                _featureLayer.OnGeometryChanged += RefreshPartNodes;

                // what the pieces of a cut line become: shown on their lines of the list
                _featureLayer.PiecesChanged += ApplyPieces;
            }

            // Initialize SRS components if not already initialized
            if (_srsViewModel == null)
            {
                _srsViewModel = new CoordinateEditorSrsViewModel();
                // Subscribe to SRS changes to update CurrentPointEditor and DataGrid
                _srsViewModel.PropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == nameof(CoordinateEditorSrsViewModel.SelectedSrsType) ||
                        e.PropertyName == nameof(CoordinateEditorSrsViewModel.SelectedEllipsoid) ||
                        e.PropertyName == nameof(CoordinateEditorSrsViewModel.UtmZone))
                    {
                        _currentPointEditor?.UpdateFromSelectedPoint();

                        RefreshRows();
                    }
                };
            }

            if (_currentPointEditor == null)
            {
                _currentPointEditor = new CurrentPointEditorModel
                {
                    SrsViewModel = _srsViewModel
                };
            }

            RaisePropertyChanged();
            RaisePropertyChanged(nameof(SrsViewModel));
            RaisePropertyChanged(nameof(CurrentPointEditor));
        }
    }


    // the geometry as it is edited, with its polygons, parts and points in the layer's own order: every index here
    // (polygon, part, point) is an index into the layer
    public Geometry<Point>? Geometry => _featureLayer?.GetCurrentGeometry();

    public bool IsEmptyGeometry => this.Geometry.IsNullOrEmpty() || this.HasNoPoints;

    public bool HasNoPoints => this.TotalPointCount < 1;

    public bool HasNoParts => this.Parts is null || this.Parts.Count < 1;

    public bool IsRingBase =>
            GeometryType == IRI.Maptor.Core.Common.Enums.GeometryType.Polygon ||
            GeometryType == IRI.Maptor.Core.Common.Enums.GeometryType.MultiPolygon;

    //public bool IsMultiGeometry => GeometryType == IRI.Maptor.Core.Common.Enums.GeometryType.MultiPoint ||
    //                                GeometryType == IRI.Maptor.Core.Common.Enums.GeometryType.MultiLineString ||
    //                                GeometryType == IRI.Maptor.Core.Common.Enums.GeometryType.MultiPolygon;

    public GeometryType? GeometryType => Geometry?.Type;

    private bool _isEditable = false;
    public bool IsEditable
    {
        get => _isEditable;
        set
        {
            _isEditable = value;
            RaisePropertyChanged();
        }
    }

    private bool _showInnerAngle = true;
    public bool ShowInnerAngle
    {
        get => _showInnerAngle;
        set
        {
            _showInnerAngle = value;
            RaisePropertyChanged();
            // Refresh angle columns when this changes
            RefreshRows();
        }
    }

    // decimal degrees to begin with: seconds to two decimals are more than the azimuths are worth
    private bool _useDecimalDegreesForAngles = true;
    public bool UseDecimalDegreesForAngles
    {
        get => _useDecimalDegreesForAngles;
        set
        {
            _useDecimalDegreesForAngles = value;
            RaisePropertyChanged();
            // Refresh angle columns when this changes
            RefreshRows();
        }
    }

    private bool _showZColumn = true;
    public bool ShowZColumn
    {
        get => _showZColumn;
        set
        {
            _showZColumn = value;
            RaisePropertyChanged();
        }
    }

    public GeometryEditorViewModel(EditableFeatureLayer editableFeatureLayer)
    {
        this.FeatureLayer = editableFeatureLayer;

        this.Tools = new GeometryPartToolsViewModel(this);

        SyncPolygonIndex();

        RefreshPoints();

        RefreshPartNodes();

        var vertices = editableFeatureLayer.GetVertices();

        if (vertices.FindSelectedLocatable() is { } selectedOnMap)
            UpdateSelectedPoint(selectedOnMap, vertices.FindSelectedLocatableIndex());

        this.IsEditable = true;

        // Points are already initialized by RefreshPointsFromCurrentPart() called in CurrentPartIndex setter
        // which also subscribes to PropertyChanged events
        // UpdateValidationState is called by RefreshPointsFromCurrentPart via UpdatePointCountProperties
        UpdateValidationState();

        RaisePropertyChangedForMultiPartSection();
        RaisePropertyChangedForMultiPolygonSection();
    }


    #region Grid rows

    // The grid shows every point of the current part (its rows are made only for what is in view). A row's cells
    // are worked out from the point and its neighbours, so they are asked again when a point moves or an option
    // of the grid changes: every cell binds to this number.
    private int _rowsVersion;
    public int RowsVersion => _rowsVersion;

    private void RefreshRows()
    {
        _rowsVersion++;

        RaisePropertyChanged(nameof(RowsVersion));
    }

    #endregion


    #region Current Point Navigation

    public int CurrentPointIndex
    {
        get
        {
            if (SelectedPoint is null || Points is null)
                return -1;

            return Points.IndexOf(SelectedPoint);
        }
    }

    public int CurrentPointNumber => Math.Max(CurrentPointIndex + 1, 0);

    public int TotalPointCount => Points?.Count ?? 0;

    public bool IsPreviousPointAvailable
    {
        get
        {
            if (SelectedPoint is null || IsEmptyGeometry)
                return false;

            return CurrentPointIndex > 0;
        }
    }

    // with nothing selected, "next" is the first point
    public bool IsNextPointAvailable => !IsEmptyGeometry && CurrentPointIndex < TotalPointCount - 1;

    #endregion


    #region Editing Point Section

    private CoordinateEditorSrsViewModel? _srsViewModel;
    public CoordinateEditorSrsViewModel? SrsViewModel
    {
        get => _srsViewModel;
        set
        {
            if (_srsViewModel == value)
                return;

            _srsViewModel = value;
            RaisePropertyChanged();

            // Update CurrentPointEditor's SRS ViewModel reference
            if (_currentPointEditor != null)
            {
                _currentPointEditor.SrsViewModel = value;
            }
        }
    }

    private CurrentPointEditorModel? _currentPointEditor;
    public CurrentPointEditorModel? CurrentPointEditor
    {
        get => _currentPointEditor;
        set
        {
            if (_currentPointEditor == value)
                return;

            _currentPointEditor = value;
            RaisePropertyChanged();

            // Wire up SRS ViewModel
            if (_currentPointEditor != null && _srsViewModel != null)
            {
                _currentPointEditor.SrsViewModel = _srsViewModel;
            }
        }
    }

    /// <summary>
    /// Checks if the geometry has Z coordinates
    /// </summary>
    public bool HasZ()
    {
        if (FeatureLayer == null)
            return false;

        return Geometry?.HasZ() ?? false;
    }

    /// <summary>
    /// Checks if the geometry has M coordinates
    /// </summary>
    public bool HasM()
    {
        if (FeatureLayer == null)
            return false;

        return Geometry?.HasM() ?? false;
    }

    #endregion


    #region The list of polygons, rings and parts

    /// <summary>
    /// What the geometry is made of, as a list beside the points: the polygons of a multipolygon each followed by
    /// its rings, the rings of a polygon, or the parts of a multi-line. The selected line is the polygon and part
    /// whose points are shown; selecting another one shows its points.
    /// </summary>
    public ObservableCollection<GeometryPartNode> PartNodes { get; } = new();

    // set while this class itself moves the selection or the indexes, so that one does not answer the other
    private bool _isSyncingPartNode;

    private GeometryPartNode? _selectedPartNode;
    public GeometryPartNode? SelectedPartNode
    {
        get => _selectedPartNode;
        set
        {
            // a list that is being filled again says "nothing selected" for a moment: the selection is this class's
            if (value is null || ReferenceEquals(_selectedPartNode, value))
                return;

            _selectedPartNode = value;

            RaisePropertyChanged();

            if (_isSyncingPartNode)
                return;

            _isSyncingPartNode = true;

            try
            {
                if (value.PolygonIndex is int polygon && polygon != CurrentPolygonIndex)
                    CurrentPolygonIndex = polygon;

                // a polygon shows its outer ring
                var part = value.PartIndex ?? 0;

                if (part != CurrentPartIndex)
                    CurrentPartIndex = part;
            }
            finally
            {
                _isSyncingPartNode = false;
            }

            HighlightSelectedPartNode();

            // picked here, so it may be anywhere; a line that follows a vertex picked on the map is in view already
            if ((SelectedNodeIsPolygon ? CurrentPolygon : CurrentPart) is { } picked)
                RequestBringIntoView?.Invoke(picked);
        }
    }

    /// <summary>Asks the map to show this polygon, ring or part if none of it is in view.</summary>
    public event Action<IGeometry>? RequestBringIntoView;

    /// <summary>
    /// Shows on the map which polygon, ring or part is selected in the list. Not when the list is one line: there
    /// is nothing to tell it from.
    /// </summary>
    private void HighlightSelectedPartNode()
    {
        RaisePieceActionChanged();

        if (FeatureLayer is null)
            return;

        if (_selectedPartNode is { } node && PartNodes.Count > 1)
            FeatureLayer.HighlightPart(node.PolygonIndex, node.PartIndex);
        else
            FeatureLayer.ClearHighlight();
    }

    /// <summary>
    /// Brings the list up to date with the geometry. While the geometry keeps its shape (a point was added, removed)
    /// the lines are kept and only their counts change, so the list does not jump; otherwise it is made again.
    /// </summary>
    private void RefreshPartNodes()
    {
        var fresh = GeometryPartNode.ListOf(Geometry);

        var sameShape = fresh.Count == PartNodes.Count;

        for (int i = 0; sameShape && i < fresh.Count; i++)
            sameShape = fresh[i].IsSamePlaceAs(PartNodes[i]);

        if (sameShape)
        {
            for (int i = 0; i < fresh.Count; i++)
            {
                PartNodes[i].PointCount = fresh[i].PointCount;
                PartNodes[i].IsValid = fresh[i].IsValid;
            }
        }
        else
        {
            _isSyncingPartNode = true;

            try
            {
                PartNodes.Clear();

                foreach (var node in fresh)
                    PartNodes.Add(node);
            }
            finally
            {
                _isSyncingPartNode = false;
            }
        }

        SyncSelectedPartNode();

        ApplyPieces();
    }

    /// <summary>
    /// Selects the line of the current polygon and part. A selected polygon stays selected while its outer ring is
    /// the part shown (that is what selecting a polygon shows); in every other case the ring or part itself.
    /// </summary>
    private void SyncSelectedPartNode()
    {
        if (_isSyncingPartNode)
            return;

        GeometryPartNode? wanted = null;

        if (_selectedPartNode is { Kind: GeometryPartKind.Polygon } polygon && polygon.PolygonIndex == CurrentPolygonIndex && CurrentPartIndex == 0)
            wanted = PartNodes.FirstOrDefault(n => n.IsSamePlaceAs(polygon));

        wanted ??= PartNodes.FirstOrDefault(n => n.Kind != GeometryPartKind.Polygon && n.PolygonIndex == CurrentPolygonIndex && n.PartIndex == CurrentPartIndex);

        if (!ReferenceEquals(wanted, _selectedPartNode))
        {
            _selectedPartNode = wanted;

            RaisePropertyChanged(nameof(SelectedPartNode));
        }

        // also when the same line stays selected: the list may have got its second line, or lost it
        HighlightSelectedPartNode();
    }

    private bool SelectedNodeIsPolygon => _selectedPartNode?.Kind == GeometryPartKind.Polygon;

    #region Pieces of a cut line

    // puts on each line of the list what its piece becomes (colour and text), or clears it while there are no pieces
    private void ApplyPieces()
    {
        var pieces = FeatureLayer?.Pieces ?? [];

        foreach (var node in PartNodes)
        {
            var piece = node.Kind == GeometryPartKind.Part && node.PartIndex is { } index ? pieces.FirstOrDefault(p => p.Part == index) : null;

            node.PieceBrushKey = piece?.BrushKey ?? string.Empty;
            node.PieceText = piece?.Text ?? string.Empty;
            node.IsPieceKept = piece?.IsKept ?? false;
        }

        RaisePieceActionChanged();
    }

    private void RaisePieceActionChanged()
    {
        RaisePropertyChanged(nameof(IsSelectedPieceNew));
        RaisePropertyChanged(nameof(CanMakeFeature));
        RaisePropertyChanged(nameof(KeepHereText));

        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    // the part selected in the list, when it is a line of the edited geometry
    private int? SelectedPiecePart
        => FeatureLayer is not null && _selectedPartNode is { Kind: GeometryPartKind.Part, PartIndex: { } index } && TotalPartCount > 1 ? index : null;

    private EditableFeatureLayer.PieceInfo? SelectedPiece
        => SelectedPiecePart is { } index ? FeatureLayer.Pieces.FirstOrDefault(p => p.Part == index) : null;

    /// <summary>The selected part is (in) a new feature: it can keep the ID instead, or go back into the feature that keeps it.</summary>
    public bool IsSelectedPieceNew => SelectedPiece is { IsKept: false };

    /// <summary>
    /// The selected part can be taken out as a feature of its own: it is one of several parts of the feature that
    /// keeps the ID (or of a line that is one feature so far), in an edit that may give more than one feature.
    /// </summary>
    public bool CanMakeFeature
    {
        get
        {
            if (SelectedPiecePart is null || FeatureLayer is not { CanSplit: true } layer)
                return false;

            return layer.Pieces.Count == 0 || (SelectedPiece is { IsKept: true } && layer.Pieces.Count(p => p.IsKept) > 1);
        }
    }

    /// <summary>The caption of "keep the ID here": a drawing has no ID, so it reads "Keep this one".</summary>
    public string KeepHereText
        => IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance[
            string.IsNullOrWhiteSpace(FeatureLayer?.PieceOwnerId) ? "geometryDetails_pieces_keepThis" : "geometryDetails_pieces_keepIdHere"];

    private RelayCommand? _keepPieceCommand;

    /// <summary>The feature of the selected part keeps the ID.</summary>
    public RelayCommand KeepPieceCommand =>
        _keepPieceCommand ??= new RelayCommand(param => FeatureLayer.TrySetKeeper(SelectedPiecePart ?? -1), param => IsSelectedPieceNew);

    private RelayCommand? _rejoinPieceCommand;

    /// <summary>The selected part goes back into the feature that keeps the ID.</summary>
    public RelayCommand RejoinPieceCommand =>
        _rejoinPieceCommand ??= new RelayCommand(param => FeatureLayer.TryRejoin(SelectedPiecePart ?? -1), param => IsSelectedPieceNew);

    private RelayCommand? _makeFeatureCommand;

    /// <summary>The selected part becomes a feature of its own.</summary>
    public RelayCommand MakeFeatureCommand =>
        _makeFeatureCommand ??= new RelayCommand(param => FeatureLayer.TryMakeFeature(SelectedPiecePart ?? -1), param => CanMakeFeature);

    #endregion

    private RelayCommand? _deleteSelectedPartNodeCommand;

    /// <summary>
    /// Deletes what is selected in the list: a polygon of a multipolygon, a hole, or a part. An outer ring is not
    /// deleted by itself (that would make the first hole the polygon): its polygon is.
    /// </summary>
    public RelayCommand DeleteSelectedPartNodeCommand =>
        _deleteSelectedPartNodeCommand ??= new RelayCommand(param =>
        {
            if (SelectedNodeIsPolygon)
                DeletePolygonCommand.Execute(CurrentPolygon);
            else
                DeletePartCommand.Execute(CurrentPart);
        },
        param => _selectedPartNode is { } node && !HasInvalidPoints && node.Kind switch
        {
            GeometryPartKind.Polygon => CurrentPolygon != null && TotalPolygonCount > 1,
            GeometryPartKind.OuterRing => false,
            _ => CurrentPart != null && TotalPartCount > 1 && DeletePartCommand.CanExecute(CurrentPart)
        });

    private RelayCommand? _zoomToSelectedPartNodeCommand;
    public RelayCommand ZoomToSelectedPartNodeCommand =>
        _zoomToSelectedPartNodeCommand ??= new RelayCommand(param =>
        {
            if (SelectedNodeIsPolygon)
                ZoomToCurrentPolygonCommand.Execute(null);
            else
                ZoomToCurrentPartCommand.Execute(null);
        },
        param => _selectedPartNode != null && (SelectedNodeIsPolygon ? CurrentPolygon != null : CurrentPart != null));

    #endregion


    #region Parts

    // a geometry that is not made of parts (a point, a line) is its own one part
    private bool IsSinglePart => Geometry?.Points != null;

    private List<IGeometry>? Parts => GeometryType == IRI.Maptor.Core.Common.Enums.GeometryType.MultiPolygon ?
                                           CurrentPolygon?.GetGeometries() :
                                           IsSinglePart ? new List<IGeometry> { Geometry! } :
                                            Geometry?.GetGeometries();

    public IGeometry? CurrentPart
    {
        get
        {
            if (HasNoParts || CurrentPartIndex < 0 || CurrentPartIndex >= TotalPartCount)
                return null;

            return Parts![CurrentPartIndex];
        }
    }

    private int _currentPartIndex = 0;
    public int CurrentPartIndex
    {
        get => _currentPartIndex;
        set
        {
            if (value < 0 || value > TotalPartCount)
                return;

            _currentPartIndex = value;

            // Refresh Points collection from the current part
            RefreshPoints();

            RaisePropertyChangedForDataGridSection();

            RaisePropertyChangedForMultiPartSection();
        }
    }

    public int CurrentPartNumber => CurrentPartIndex + 1;

    public int TotalPartCount => Parts?.Count ?? 0;

    public bool IsNextPartAvailable => CurrentPart != null && CurrentPartIndex < TotalPartCount - 1;

    public bool IsPreviousPartAvailable => CurrentPart != null && CurrentPartIndex > 0;

    public bool CurrentPartIsValid => CurrentPart?.IsValid() == true;

    #endregion


    #region Multi Polygons

    private List<IGeometry>? Polygons => GeometryType == IRI.Maptor.Core.Common.Enums.GeometryType.MultiPolygon ?
                                            Geometry?.GetGeometries() : null;

    public IGeometry? CurrentPolygon
    {
        get
        {
            if (Polygons.IsNullOrEmpty() || CurrentPolygonIndex is null || CurrentPolygonIndex < 0 || CurrentPolygonIndex >= TotalPolygonCount)
                return null;

            return Polygons[CurrentPolygonIndex.Value];
        }
    }

    private int? _currentPolygonIndex = null;
    public int? CurrentPolygonIndex
    {
        get => _currentPolygonIndex;
        set
        {
            if (Polygons is null || value < 0 || value >= TotalPolygonCount)
                return;

            if (_currentPolygonIndex == value)
                return;

            _currentPolygonIndex = value;

            // Refresh the parts
            CurrentPartIndex = 0;

            // Refresh Points collection from the current part
            //RefreshPointsFromCurrentPart();

            RaisePropertyChanged();

            RaisePropertyChangedForDataGridSection();
            RaisePropertyChangedForMultiPartSection();
            RaisePropertyChangedForMultiPolygonSection();
        }
    }

    /// <summary>
    /// Keeps the polygon index with the geometry: a polygon of a multipolygon (the first one to begin with), and none
    /// for every other type. The geometry can become a multipolygon, or stop being one, while it is edited.
    /// </summary>
    private void SyncPolygonIndex()
    {
        var count = TotalPolygonCount;

        _currentPolygonIndex = count > 0 ? Math.Clamp(_currentPolygonIndex ?? 0, 0, count - 1) : null;
    }

    public int? CurrentPolygonNumber => CurrentPolygonIndex + 1;

    public int TotalPolygonCount => Polygons?.Count ?? 0;

    public bool IsNextPolygonAvailable => Polygons != null && CurrentPolygonIndex < TotalPolygonCount - 1;

    public bool IsPreviousPolygonAvailable => Polygons != null && CurrentPolygonIndex > 0;

    private bool IsSinglePolygon => GeometryType == IRI.Maptor.Core.Common.Enums.GeometryType.Polygon;

    // a polygon that is not part of a multipolygon is polygon 1 of 1, and is valid when the geometry is
    public bool CurrentPolygonIsValid => (CurrentPolygon ?? (IsSinglePolygon ? Geometry : null))?.IsValid() == true;

    public int PolygonNumberForDisplay => CurrentPolygonNumber ?? (IsSinglePolygon ? 1 : 0);

    public int PolygonCountForDisplay => IsSinglePolygon ? 1 : TotalPolygonCount;

    #endregion


    private void RaisePropertyChangedForDataGridSection()
    {
        // Notify that all CurrentPart-dependent properties have changed
        RaisePropertyChanged(nameof(SelectedPoint));

        RaisePropertyChanged(nameof(CurrentPointIndex));
        RaisePropertyChanged(nameof(CurrentPointNumber));
        RaisePropertyChanged(nameof(TotalPointCount));
        RaisePropertyChanged(nameof(IsPreviousPointAvailable));
        RaisePropertyChanged(nameof(IsNextPointAvailable));

        RaisePropertyChanged(nameof(IsEditable));
    }

    private void RaisePropertyChangedForMultiPartSection()
    {
        RaisePropertyChanged(nameof(CurrentPart));
        RaisePropertyChanged(nameof(CurrentPartIndex));
        RaisePropertyChanged(nameof(CurrentPartNumber));
        RaisePropertyChanged(nameof(TotalPartCount));
        RaisePropertyChanged(nameof(IsNextPartAvailable));
        RaisePropertyChanged(nameof(IsPreviousPartAvailable));
        RaisePropertyChanged(nameof(CurrentPartIsValid));

        SyncSelectedPartNode();
    }

    private void RaisePropertyChangedForMultiPolygonSection()
    {
        RaisePropertyChanged(nameof(CurrentPolygon));
        RaisePropertyChanged(nameof(CurrentPolygonIndex));
        RaisePropertyChanged(nameof(CurrentPolygonNumber));
        RaisePropertyChanged(nameof(TotalPolygonCount));
        RaisePropertyChanged(nameof(IsNextPolygonAvailable));
        RaisePropertyChanged(nameof(IsPreviousPolygonAvailable));
        RaisePropertyChanged(nameof(CurrentPolygonIsValid));
        RaisePropertyChanged(nameof(PolygonNumberForDisplay));
        RaisePropertyChanged(nameof(PolygonCountForDisplay));
        RaisePropertyChanged(nameof(IsRingBase));
    }

    #region Current Geometry or Geometry Part

    // all points of the current geometry part
    private ObservableCollection<Locateable> _points = new ObservableCollection<Locateable>();
    public ObservableCollection<Locateable> Points
    {
        get => _points;
        set
        {
            if (_points != null)
                _points.CollectionChanged -= Points_CollectionChanged;

            _points = value ?? new ObservableCollection<Locateable>();

            if (_points != null)
                _points.CollectionChanged += Points_CollectionChanged;

            RaisePropertyChanged();
            UpdatePointCountProperties();
        }
    }

    private Locateable? _selectedPoint;

    private bool _isUpdatingFromChangeCurrentEditingPoint = false;

    public Locateable? SelectedPoint
    {
        get
        {
            return _selectedPoint;
        }
        set
        {
            if (_selectedPoint == value)
                return;

            // Unsubscribe from old point's PropertyChanged
            if (_selectedPoint != null)
            {
                _selectedPoint.PropertyChanged -= SelectedPoint_PropertyChanged;
            }

            _selectedPoint = value;

            // Subscribe to new point's PropertyChanged
            if (_selectedPoint != null)
            {
                _selectedPoint.PropertyChanged += SelectedPoint_PropertyChanged;
            }

            //RaisePropertyChanged();
            //RaisePropertyChanged(nameof(CurrentPointIndex));
            //RaisePropertyChanged(nameof(CurrentPointNumber));
            //RaisePropertyChanged(nameof(IsPreviousPointAvailable));
            //RaisePropertyChanged(nameof(IsNextPointAvailable));
            RaisePropertyChangedForDataGridSection();

            // Update command states
            CommandManager.InvalidateRequerySuggested();

            // Calculate global index from current part index and local point index
            if (_selectedPoint != null && CurrentPointIndex >= 0)
            {
                int globalIndex = GetGlobalIndex(CurrentPointIndex);
                FeatureLayer.SelectPoint(globalIndex);
            }

            // Update CurrentPointEditor when SelectedPoint changes
            if (_currentPointEditor != null)
            {
                _currentPointEditor.CurrentPoint = _selectedPoint;
                _currentPointEditor.HasZ = HasZ();
                _currentPointEditor.HasM = HasM();
            }
        }
    }

    /// <summary>
    /// Event fired when SelectedPoint coordinates change (from DataGrid editing)
    /// </summary>
    public event Action<Point>? RequestUpdateCurrentEditingPoint;

    private bool _hasInvalidPoints = false;
    public bool HasInvalidPoints
    {
        get => _hasInvalidPoints;
        private set
        {
            if (_hasInvalidPoints != value)
            {
                _hasInvalidPoints = value;
                RaisePropertyChanged();
                // Update command states
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool IsPointValid(Locateable point)
    {
        if (point == null)
            return false;
        return !double.IsNaN(point.X) && !double.IsNaN(point.Y);
    }

    protected void UpdateValidationState()
    {
        if (IsEmptyGeometry)
        {
            HasInvalidPoints = false;
            return;
        }

        HasInvalidPoints = Points.Any(p => !IsPointValid(p));
    }

    private void SelectedPoint_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_isUpdatingFromChangeCurrentEditingPoint)
            return; // Prevent infinite loop when updating from ChangeCurrentEditingPoint

        if (e.PropertyName == nameof(Locateable.X) || e.PropertyName == nameof(Locateable.Y))
        {
            if (_selectedPoint != null)
            {
                // Fire event with Web Mercator coordinates (SelectedPoint already uses Web Mercator)
                RequestUpdateCurrentEditingPoint?.Invoke(new Point(_selectedPoint.X, _selectedPoint.Y));

                // Update CurrentPointEditor when coordinates change (e.g., from map drag)
                _currentPointEditor?.UpdateFromSelectedPoint();
            }
        }
    }

    protected void Point_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Locateable.X) || e.PropertyName == nameof(Locateable.Y))
        {
            UpdateValidationState();
            PointsChanged?.Invoke(Points);

            // the rows of the moved point and of its neighbours (distance, azimuth, angle)
            RefreshRows();
        }
    }

    public int GetPointNumber(Locateable point)
    {
        if (point == null || Points == null)
            return 0;

        int index = Points.IndexOf(point);
        return index >= 0 ? index + 1 : 0;
    }

    protected void Points_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // Subscribe/unsubscribe to point property changes
        if (e.NewItems != null)
        {
            foreach (Locateable point in e.NewItems)
            {
                point.PropertyChanged += Point_PropertyChanged;
            }
        }
        if (e.OldItems != null)
        {
            foreach (Locateable point in e.OldItems)
            {
                point.PropertyChanged -= Point_PropertyChanged;
            }
        }

        UpdateValidationState();
        PointsChanged?.Invoke(Points);
        UpdatePointCountProperties();

        // the neighbours of an added or removed point
        RefreshRows();
    }

    private void UpdatePointCountProperties()
    {
        RaisePropertyChanged(nameof(TotalPointCount));
        RaisePropertyChanged(nameof(IsPreviousPointAvailable));
        RaisePropertyChanged(nameof(IsNextPointAvailable));

        UpdateValidationState();
    }

    internal void ChangeCurrentEditingPoint(Point currentWebMercatorEditingPoint)
    {
        if (SelectedPoint is null)
            return;

        // Set flag to prevent infinite loop when updating SelectedPoint coordinates
        _isUpdatingFromChangeCurrentEditingPoint = true;
        try
        {
            SelectedPoint.MoveTo(currentWebMercatorEditingPoint.X, currentWebMercatorEditingPoint.Y);

            // Update CurrentPointEditor when coordinates change from map
            _currentPointEditor?.UpdateFromSelectedPoint();
        }
        finally
        {
            _isUpdatingFromChangeCurrentEditingPoint = false;
        }
    }

    // in the case the selected point is changed outside
    // and even its coordinates may have been changed
    // index is the index of the point across all parts of a geometry
    // so it does not depend on the part nor on the 
    internal void UpdateSelectedPoint(Locateable l, int index)
    {
        if (l == null)
            return;

        // Multi-part geometry: find which part contains this global index
        //var (partIndex, localIndex) = GetPartAndLocalIndex(index);
        var pointAddress = Geometry.FindPointAddress(index);
        var partIndex = pointAddress.PartIndex;
        var localIndex = pointAddress.LocalPointIndex;

        if (partIndex < 0 && localIndex < 0)
            return;

        // in a multipolygon the part is a ring of one polygon: that polygon first
        if (pointAddress.PolygonIndex is int polygonIndex && polygonIndex != CurrentPolygonIndex)
            CurrentPolygonIndex = polygonIndex;

        // Switch to the correct part if needed
        if (partIndex != CurrentPartIndex)
            CurrentPartIndex = partIndex;

        // Ensure Points collection is up to date
        if (localIndex < 0 || localIndex >= TotalPointCount)
            return;

        // Update the selected point and its coordinates
        this.SelectedPoint = Points[localIndex];

        if (this.SelectedPoint != null)
        {
            this.SelectedPoint.MoveTo(l.X, l.Y);

            // Update CurrentPointEditor when coordinates change
            if (_currentPointEditor is not null)
            {
                //_currentPointEditor?.UpdateFromSelectedPoint();
                _currentPointEditor.CurrentPoint = this.SelectedPoint;
            }
        }

    }

    public event Action<ObservableCollection<Locateable>>? PointsChanged;

    /// <summary>
    /// Refreshes the Points collection from the current part's Locateable objects
    /// Uses the same Locateable instances from EditableFeatureLayer so changes on the map update the DataGrid
    /// </summary>
    /// <param name="preservePageAndSelection">If true, preserves the current page index and selection when possible</param>
    private void RefreshPoints()
    {
        if (FeatureLayer == null)
            return;

        if (Geometry == null)
            return;

        // Preserve current selection and page before refreshing
        Locateable? previousSelectedPoint = SelectedPoint;

        // Unsubscribe from old points
        if (_points != null)
        {
            foreach (var point in _points)
            {
                point.PropertyChanged -= Point_PropertyChanged;
            }
        }

        // Get Locateable objects from EditableFeatureLayer for the current part
        // These are the same instances used on the map, so changes will sync automatically
        List<Locateable> newPoints = FeatureLayer.GetLocateablesForPart(CurrentPolygonIndex, CurrentPartIndex);

        // Subscribe to new points' PropertyChanged events
        foreach (var point in newPoints)
        {
            point.PropertyChanged += Point_PropertyChanged;
        }

        // Update Points collection (this will trigger CollectionChanged)
        Points = new ObservableCollection<Locateable>(newPoints);

        // the rows are other points now: none of them is selected yet
        SelectedPoint = null;
    }

    /// <summary>
    /// Handles the LocateablesReconstructed event from FeatureLayer
    /// Refreshes the Points collection when Locateables are reconstructed (e.g., after add/remove operations)
    /// </summary>
    private void FeatureLayer_LocateablesReconstructed()
    {
        SyncPolygonIndex();

        RaisePropertyChangedForMultiPolygonSection();

        // Validate and adjust CurrentPartIndex if needed
        if (TotalPartCount == 0 && _currentPartIndex != 0)
        {
            CurrentPartIndex = 0;
        }
        else if (TotalPartCount > 0 && CurrentPartIndex >= TotalPartCount)
        {
            // CurrentPartIndex is out of bounds, adjust to last valid index
            CurrentPartIndex = TotalPartCount - 1;
        }
        else
        {
            RefreshPoints();
        }

        RefreshPartNodes();

        //// Preserve page and selection when refreshing due to reconstruction
        //RefreshPointsFromCurrentPart();
    }

    /// <summary>
    /// Calculates the global index from a part index and local index within that part
    /// </summary>
    private int GetGlobalIndex(int localIndex)
    {
        if (Geometry is null)
            return -1;

        if (HasNoParts)
        {
            // Single-part geometry: local index is the global index
            return localIndex;
        }

        if (CurrentPartIndex < 0 || CurrentPartIndex >= TotalPartCount)
            return -1;

        if (GeometryType == IRI.Maptor.Core.Common.Enums.GeometryType.MultiPolygon)
            return Geometry.ToGlobalPointIndex(new PointAddress(CurrentPolygonIndex, CurrentPartIndex, localIndex));

        else
            return Geometry.ToGlobalPointIndex(new PointAddress(null, CurrentPartIndex, localIndex));         
    }

    #endregion


    public event Action<Locateable>? RequestPanToPoint;

    public event Action<Locateable>? RequestZoomToPoint;

    public event Action<Locateable, CoordinateDisplayMode>? RequestCopyCoordinate;

    public event Action<IGeometry?>? RequestZoomToGeometry;

    #region Methods

    private void AddNewPoint()
    {
        if (FeatureLayer == null)
            return;

        // Add point to the current part being viewed, not necessarily the last part 
        if (Geometry == null)
            return;

        //if (this.CurrentPointEditor?.CurrentPoint != null)
        //    this.CurrentPointEditor.CurrentPoint = null;

        // Use AddVertexToPart to add to the current part
        var newPoint = GetNewPoint();

        if (newPoint.IsNaN())
            return;

        Locateable? locatable = FeatureLayer.AddVertexToPart(newPoint, CurrentPolygonIndex, CurrentPartIndex);

        if (locatable is null)
            return;

        this.Points.Add(locatable);

        // selected (the grid brings its row into view)
        GoToPoint(this.Points.Count - 1);

        RaisePropertyChangedForDataGridSection();
        RaisePropertyChangedForMultiPartSection();
        RaisePropertyChangedForMultiPolygonSection();
    }

    //private void InsertNewPointBeforeSelectedPoint()
    //{
    //    if (SelectedPoint == null || HasNoPoints || FeatureLayer == null)
    //        return;

    //    int selectedIndex = Points.IndexOf(SelectedPoint);

    //    if (selectedIndex < 0)
    //        return;

    //    // Calculate global index from current part and local index
    //    int globalIndex = GetGlobalIndex(selectedIndex);

    //    // Insert point into geometry at the calculated global index
    //    // This will call ReconstructLocateables() which will trigger LocateablesReconstructed event
    //    // The event handler will refresh Points collection and preserve selection
    //    var newLocateable = FeatureLayer.InsertVertexAt(new IRI.Maptor.Core.Common.Primitives.Point(0, 0), globalIndex);

    //    if (newLocateable is null)
    //        return;

    //    // After reconstruction, Points collection is refreshed by event handler
    //    // Find the newly inserted point and select it
    //    var refreshedPoints = FeatureLayer.GetLocateablesForPart(CurrentPartIndex);
    //    int newLocalIndex = selectedIndex; // Inserted before selected, so same index
    //    if (newLocalIndex >= 0 && newLocalIndex < refreshedPoints.Count)
    //    {
    //        SelectedPoint = refreshedPoints[newLocalIndex];

    //        // Calculate which page the new point is on
    //        int pageOfNewPoint = newLocalIndex / SelectedPageSize;
    //        if (pageOfNewPoint != CurrentPageIndex)
    //        {
    //            CurrentPageIndex = pageOfNewPoint;
    //        }
    //    }


    //    PointsChanged?.Invoke(Points);
    //}

    /// <summary>
    /// The row a new point is put after, to be next to the selected row: the selected row itself (the new point is
    /// then between it and the next row), or the row before it (between the previous row and it). A ring goes round:
    /// its last row is before its first. Null when there is no such edge: before the first point of a line, after
    /// its last, or nothing selected.
    /// </summary>
    private Locateable? EdgeStartForInsert(bool beforeSelected)
    {
        if (SelectedPoint is null || FeatureLayer is null || !FeatureLayer.CanInsertVertices)
            return null;

        var count = TotalPointCount;

        var start = beforeSelected ? CurrentPointIndex - 1 : CurrentPointIndex;

        if (CurrentPointIndex < 0 || count < 2)
            return null;

        if (IsRingBase)
            start = (start + count) % count;

        else if (start < 0 || start >= count - 1)
            return null;

        return Points[start];
    }

    /// <summary>
    /// True before the first row of a line and after its last one: no edge is there, so the new point makes the line
    /// longer (<see cref="EditableFeatureLayer.ExtendLineAt"/>).
    /// </summary>
    private bool IsLineEndForInsert(int index, bool before)
        => FeatureLayer is { CanInsertVertices: true } && !IsRingBase && TotalPointCount >= 2 && index == (before ? 0 : TotalPointCount - 1);

    private void InsertPoint(bool beforeSelected)
    {
        // in the middle of the edge, or beyond the end of a line; the layer adds it in place and the rows are read
        // again from the layer (LocateablesReconstructed), so the new point is looked for among them
        var inserted = EdgeStartForInsert(beforeSelected) is { } edgeStart
            ? FeatureLayer.InsertVertexAfter(edgeStart)
            : IsLineEndForInsert(CurrentPointIndex, beforeSelected) ? FeatureLayer.ExtendLineAt(SelectedPoint) : null;

        if (inserted is null)
            return;

        // selected, in view, with its coordinates in the boxes: ready to be typed over
        GoToPoint(Points.IndexOf(inserted));
    }

    private void DeletePoint(Locateable? point)
    {
        if (FeatureLayer is null || point is null)
            return;

        int indexToDelete = Points.IndexOf(point);

        if (indexToDelete < 0)
            return;

        // Calculate global index to select the point on the map before deleting
        int globalIndex = GetGlobalIndex(indexToDelete);

        // Select the point on the map so TryDeleteCurrentPoint can find it
        FeatureLayer.SelectPoint(globalIndex);

        // Delete the point from geometry
        // This will call ReconstructLocateables() which triggers LocateablesReconstructed event
        // The event handler will refresh Points collection
        FeatureLayer.TryDeleteCurrentPoint();

        SelectNearestPoint(indexToDelete);

    }

    private void SelectNearestPoint(int index)
    {
        // After reconstruction, Points collection is refreshed by event handler
        // Clear selection or select nearest remaining point
        if (TotalPointCount > 0)
        {
            // Select the point at the same index, or the previous one if at end
            int newIndex = index < TotalPointCount ? index : TotalPointCount - 1;

            if (newIndex >= 0)
            {
                SelectedPoint = Points[newIndex];
            }
        }
        else
        {
            SelectedPoint = null;
        }
    }

    /// <summary>The tools that change the selected line, ring or polygon at once (reverse, simplify, move, ...).</summary>
    public GeometryPartToolsViewModel Tools { get; }

    /// <summary>Selects the point at <paramref name="index"/> of the part shown (nothing when there is none there).</summary>
    public void GoToPointIndex(int index) => GoToPoint(index);

    /// <summary>
    /// Shows the ring or part <paramref name="partIndex"/> (of the polygon <paramref name="polygonIndex"/> of a
    /// multipolygon) and selects its point <paramref name="pointIndex"/>, or none; the map is asked to show it.
    /// </summary>
    public void GoTo(int? polygonIndex, int partIndex, int? pointIndex)
    {
        if (polygonIndex is int polygon && polygon != CurrentPolygonIndex)
            CurrentPolygonIndex = polygon;

        if (partIndex != CurrentPartIndex && partIndex >= 0 && partIndex < TotalPartCount)
            CurrentPartIndex = partIndex;

        if (pointIndex is int point && point >= 0 && point < TotalPointCount)
        {
            GoToPoint(point);

            RequestPanToPoint?.Invoke(Points[point]);
        }
        else if (CurrentPart is { } part)
        {
            SelectedPoint = null;

            RequestBringIntoView?.Invoke(part);
        }
    }

    private void GoToPoint(int index)
    {
        if (index < 0 || index >= TotalPointCount)
            return;

        // Navigate to previous point
        Locateable? point = Points[index];

        if (point == null)
            return;

        // the grid brings the selected row into view
        SelectedPoint = point;
    }

    private Point GetNewPoint()
    {
        if (SrsViewModel is null || CurrentPointEditor is null)
            return Point.NaN;

        if (SrsViewModel.SelectedSrsType == IRI.Maptor.Core.SpatialReferenceSystem.CoordinateDisplayMode.GeodeticDms)
        {
            var point = CurrentPointEditor.GetNewLatLong();

            return SrsViewModel.ConvertToWebMercator(point.X, point.Y);
        }
        else
        {
            var point = CurrentPointEditor.GetNewXY();

            return SrsViewModel.ConvertToWebMercator(point.X, point.Y, SrsViewModel.UtmZone);
        }
    }

    #endregion


    #region Point Commands

    private RelayCommand? _addPointCommand;
    public RelayCommand AddPointCommand =>
        _addPointCommand ??= new RelayCommand(param => AddNewPoint(), param => !HasInvalidPoints && !GetNewPoint().IsNaN());


    //private RelayCommand? _insertPointBeforeSelectedCommand;
    //public RelayCommand InsertPointBeforeSelectedCommand =>
    //    _insertPointBeforeSelectedCommand ??= new RelayCommand(param => InsertNewPointBeforeSelectedPoint(), param => SelectedPoint != null && !HasInvalidPoints);


    // a row given (the "+" under a row of the grid): after that row, which is selected first
    private RelayCommand? _insertPointAfterCommand;
    public RelayCommand InsertPointAfterCommand =>
        _insertPointAfterCommand ??= new RelayCommand(param =>
        {
            if (param is Locateable row && Points.Contains(row))
                SelectedPoint = row;

            InsertPoint(beforeSelected: false);
        },
        param => !HasInvalidPoints && (param is Locateable row
            ? EdgeStartForInsertAfter(Points.IndexOf(row)) != null || IsLineEndForInsert(Points.IndexOf(row), before: false)
            : CanInsertPoint(beforeSelected: false)));

    /// <summary>True when a point can be added before / after the selected row: on the edge there, or beyond the end of a line.</summary>
    private bool CanInsertPoint(bool beforeSelected)
        => EdgeStartForInsert(beforeSelected) != null || (SelectedPoint != null && IsLineEndForInsert(CurrentPointIndex, beforeSelected));

    /// <summary>The start of the edge after the row at <paramref name="index"/>: null after the last point of a line.</summary>
    private Locateable? EdgeStartForInsertAfter(int index)
    {
        if (FeatureLayer is null || !FeatureLayer.CanInsertVertices || index < 0 || TotalPointCount < 2 || (!IsRingBase && index >= TotalPointCount - 1))
            return null;

        return Points[index];
    }


    #region Undo, redo, copy rows

    private RelayCommand? _undoCommand;
    public RelayCommand UndoCommand =>
        _undoCommand ??= new RelayCommand(param => FeatureLayer?.TryUndo(), param => FeatureLayer?.CanUndo == true);

    private RelayCommand? _redoCommand;
    public RelayCommand RedoCommand =>
        _redoCommand ??= new RelayCommand(param => FeatureLayer?.TryRedo(), param => FeatureLayer?.CanRedo == true);

    /// <summary>
    /// The rows of the grid as text, one line each and the columns split by tabs, as a spreadsheet takes them: the
    /// number and the coordinates in the coordinate system the grid shows them in, with no thousands separator.
    /// </summary>
    public string RowsAsText()
    {
        static string L(string key) => IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance[key];

        var options = new CopyCoordinateOptions { UseThousandSeparator = false, UtmZone = SrsViewModel?.UtmZone };

        if (SrsViewModel is not null)
        {
            options.LatLongPrecision = SrsViewModel.LatLongPrecision;
            options.XyPrecision = SrsViewModel.XYPrecision;
            options.Ellipsoid = SrsViewModel.SelectedEllipsoid;
        }

        var mode = SrsViewModel?.SelectedSrsType ?? CoordinateDisplayMode.GeodeticDecimal;

        var text = new System.Text.StringBuilder();

        text.Append(L("geometryDetails_coordinateGrid_number")).Append('	')
            .Append(L("geometryDetails_coordinateGrid_x")).Append('	')
            .Append(L("geometryDetails_coordinateGrid_y")).AppendLine();

        for (int i = 0; i < Points.Count; i++)
        {
            var (x, y) = CoordinateHelper.Format(new Point(Points[i].X, Points[i].Y), mode, options);

            text.Append(i + 1).Append('	').Append(x).Append('	').Append(y).AppendLine();
        }

        return text.ToString();
    }

    private RelayCommand? _copyRowsCommand;
    public RelayCommand CopyRowsCommand =>
        _copyRowsCommand ??= new RelayCommand(param => ClipboardHelper.CopyText(RowsAsText()), param => TotalPointCount > 0);

    #endregion

    private RelayCommand? _insertPointBeforeCommand;
    public RelayCommand InsertPointBeforeCommand =>
        _insertPointBeforeCommand ??= new RelayCommand(param =>
        {
            if (param is Locateable row && Points.Contains(row))
                SelectedPoint = row;

            InsertPoint(beforeSelected: true);
        },
        // a row given (the "+" above a row of the grid): only above the first row of a line, which makes the line
        // longer; above any other row it would be the "+" under the row before it
        param => !HasInvalidPoints && (param is Locateable row
            ? IsLineEndForInsert(Points.IndexOf(row), before: true)
            : CanInsertPoint(beforeSelected: true)));


    private RelayCommand? _deleteCurrentPointCommand;
    public RelayCommand DeleteCurrentPointCommand =>
        _deleteCurrentPointCommand ??= new RelayCommand(param => DeletePoint(SelectedPoint), param => SelectedPoint != null && FeatureLayer != null && CanLoseAPoint);

    // the layer does not delete a point of a ring of three or of a line of two (EditableFeatureLayer.TryDeleteVertex)
    private bool CanLoseAPoint => TotalPointCount > (IsRingBase ? 3 : 2);


    private RelayCommand? _goToFirstPointCommand;
    public RelayCommand GoToFirstPointCommand =>
        _goToFirstPointCommand ??= new RelayCommand(param => GoToPoint(0), param => TotalPointCount > 0 && CurrentPointIndex != 0 && !HasInvalidPoints);


    private RelayCommand? _goToLastPointCommand;
    public RelayCommand GoToLastPointCommand =>
        _goToLastPointCommand ??= new RelayCommand(param => GoToPoint(TotalPointCount - 1), param => TotalPointCount > 0 && CurrentPointIndex != TotalPointCount - 1 && !HasInvalidPoints);


    private RelayCommand? _panToCurrentPointCommand;
    public RelayCommand PanToCurrentPointCommand =>
        _panToCurrentPointCommand ??= new RelayCommand(param =>
        {
            if (SelectedPoint != null)
            {
                RequestPanToPoint?.Invoke(SelectedPoint);
            }
        }, param => SelectedPoint != null && !HasInvalidPoints);


    private RelayCommand? _goToPreviousPointCommand;
    public RelayCommand GoToPreviousPointCommand =>
        _goToPreviousPointCommand ??= new RelayCommand(param =>
        {
            if (SelectedPoint == null || IsEmptyGeometry)
                return;

            int currentIndex = Points.IndexOf(SelectedPoint);

            GoToPoint(currentIndex - 1);

        }, param => IsPreviousPointAvailable && !HasInvalidPoints);


    private RelayCommand? _goToNextPointCommand;
    public RelayCommand GoToNextPointCommand =>
        _goToNextPointCommand ??= new RelayCommand(param =>
        {
            if (IsEmptyGeometry)
                return;

            // -1 with nothing selected: the first point then
            GoToPoint(CurrentPointIndex + 1);

            //if (currentIndex < 0 || currentIndex >= TotalPointCount - 1)
            //    return;

            //// Navigate to next point
            //Locateable? nextPoint = Points[currentIndex + 1];
            //if (nextPoint == null)
            //    return;

            //SelectedPoint = nextPoint;

            //// Adjust page if needed
            //int pageOfNextPoint = (currentIndex + 1) / SelectedPageSize;
            //if (pageOfNextPoint != CurrentPageIndex)
            //{
            //    CurrentPageIndex = pageOfNextPoint;
            //}
        }, param => IsNextPointAvailable && !HasInvalidPoints);


    private RelayCommand? _zoomToCurrentPointCommand;
    public RelayCommand ZoomToCurrentPointCommand =>
        _zoomToCurrentPointCommand ??= new RelayCommand(param =>
        {
            if (SelectedPoint != null && IsPointValid(SelectedPoint))
            {
                RequestZoomToPoint?.Invoke(SelectedPoint);
            }
        }, param => SelectedPoint != null && IsPointValid(SelectedPoint) && !HasInvalidPoints);


    private RelayCommand? _copyCurrentPointCommand;
    public RelayCommand CopyCurrentPointCommand =>
        _copyCurrentPointCommand ??= new RelayCommand(param =>
        {
            if (SelectedPoint != null)
            {
                RequestCopyCoordinate?.Invoke(SelectedPoint, (CoordinateDisplayMode)param);
            }
        }, param => SelectedPoint != null);



    private RelayCommand? _applyCurrentPointChangesCommand;
    public RelayCommand ApplyCurrentPointChangesCommand =>
        _applyCurrentPointChangesCommand ??= new RelayCommand(param =>
        {
            if (CurrentPointEditor == null)
                return;

            // one step of undo, as a vertex dragged on the map is: kept before the point moves
            if (CurrentPointEditor.CurrentPoint != null && CurrentPointEditor.ValidateInput())
                FeatureLayer?.RecordUndoPoint();

            bool success = CurrentPointEditor.ApplyChanges();
            if (success)
            {
                // Changes applied successfully, the Locateable has been updated
                // The DataGrid refreshes through the point's own change (Point_PropertyChanged)
            }
        }, param => CurrentPointEditor != null && CurrentPointEditor.ValidateInput());

    /// <summary>
    /// A coordinate typed in a cell of the grid (X or Y), in the grid's coordinate system: the point moves there, with
    /// its other coordinate unchanged, as one step of undo. Geodetic values may be decimal degrees or degrees, minutes
    /// and seconds in any common notation (the DMS mode shows the latter); the other systems take a plain number.
    /// Returns false, and changes nothing, when the text is not such a value (or a longitude / latitude out of range).
    /// </summary>
    public bool TrySetCoordinate(Locateable point, bool isX, string? text)
    {
        if (SrsViewModel is null || point is null)
            return false;

        var isGeodetic = SrsViewModel.SelectedSrsType is CoordinateDisplayMode.GeodeticDecimal or CoordinateDisplayMode.GeodeticDms;

        double value;

        if (isGeodetic)
        {
            if (!IRI.Maptor.Core.Common.Helpers.CoordinateTextParser.TryParseAngle(text, out value))
                return false;

            if (isX ? !IRI.Maptor.Core.Common.Helpers.CoordinateTextParser.IsValidLongitude(value)
                    : !IRI.Maptor.Core.Common.Helpers.CoordinateTextParser.IsValidLatitude(value))
                return false;
        }
        else if (!IRI.Maptor.Core.Common.Helpers.CoordinateTextParser.TryParseNumber(text, out value))
        {
            return false;
        }

        Point moved;

        try
        {
            // the other coordinate as it is, not as the grid rounds it
            var current = SrsViewModel.ConvertFromWebMercator(new Point(point.X, point.Y));

            moved = SrsViewModel.ConvertToWebMercator(isX ? value : current.X, isX ? current.Y : value);
        }
        catch
        {
            return false;
        }

        if (moved.IsNaN() || double.IsInfinity(moved.X) || double.IsInfinity(moved.Y))
            return false;

        // one step of undo, as a vertex dragged on the map is: kept before the point moves
        FeatureLayer?.RecordUndoPoint();

        point.MoveTo(moved.X, moved.Y);

        return true;
    }

    #endregion


    #region Multi-part commands

    private RelayCommand? _addPartCommand;
    public RelayCommand AddPartCommand =>
        _addPartCommand ??= new RelayCommand(param =>
        {
            if (FeatureLayer == null)
                return;

            // the first point of the new part: what the coordinate boxes hold (read before the part is added)
            var firstPoint = GetNewPoint();

            if (firstPoint.IsNaN())
                return;

            // Add a new empty part - this will trigger ReconstructLocateables()
            bool success = false;

            if (IsRingBase)
            {
                success = FeatureLayer.TryAddNewRing(CurrentPolygonIndex);
            }
            else
            {
                success = FeatureLayer.TryAddNewPart();
            }


            if (!success) return;

            // Wait for the geometry structure to be updated
            // The LocateablesReconstructed event will fire and refresh Points
            // After that, we can safely add a point to the new part

            int newPartIndex = TotalPartCount - 1;

            // Verify the new part exists in the geometry before adding point 
            if (Geometry?.Geometries != null && newPartIndex < Geometry.Geometries.Count)
            {
                // Add a point (0,0) to the new part
                // AddVertexToPart will directly manipulate the geometry and trigger ReconstructLocateables()
                var newPointLocatable = FeatureLayer.AddVertexToPart(firstPoint, CurrentPolygonIndex, newPartIndex);

                if (newPointLocatable != null)
                {
                    // Navigate to the new part to show it in the DataGrid
                    // (Required to select the new point in the DataGrid)
                    CurrentPartIndex = newPartIndex;

                    // After CurrentPartIndex changes, RefreshPointsFromCurrentPart() is called
                    // Wait a moment for the Points collection to refresh, then select the new point
                    var refreshedPoints = FeatureLayer.GetLocateablesForPart(CurrentPolygonIndex, newPartIndex);
                    if (refreshedPoints.Count > 0)
                    {
                        // Select the newly added point (first point in the new part)
                        SelectedPoint = refreshedPoints[0];
                    }
                }
            }


            RaisePropertyChangedForDataGridSection();
            RaisePropertyChangedForMultiPartSection();
            RaisePropertyChangedForMultiPolygonSection();


            //GeometryChanged?.Invoke(Parts);
        }, param => !GetNewPoint().IsNaN());

    private RelayCommand? _deletePartCommand;
    public RelayCommand DeletePartCommand =>
        _deletePartCommand ??= new RelayCommand(param =>
        {
            if (FeatureLayer == null)
                return;

            int indexToDelete = -1;

            // Extract part index from parameter
            if (param is IGeometry part)
            {
                indexToDelete = Parts?.IndexOf(part) ?? -1;
            }
            else if (param is int partIndex)
            {
                indexToDelete = partIndex;
            }

            if (HasNoParts || indexToDelete < 0 || indexToDelete >= TotalPartCount)
                return;

            // Store state before deletion
            int oldPartCount = TotalPartCount;
            bool wasCurrentPart = indexToDelete == CurrentPartIndex;
            bool wasLastPart = indexToDelete == TotalPartCount - 1;

            // Delete the part from the geometry - this will trigger ReconstructLocateables().
            // The parts listed for a multipolygon are the rings of its current polygon, so there the ring of that
            // polygon is deleted; a part of the multipolygon itself is a whole polygon (DeletePolygonCommand).
            bool success = CurrentPolygonIndex is int polygonIndex
                ? FeatureLayer.TryDeleteRing(polygonIndex, indexToDelete)
                : FeatureLayer.TryDeletePartByIndex(indexToDelete);

            if (success)
            {
                // After LocateablesReconstructed event fires and refreshes Points,
                // update CurrentPartIndex appropriately
                int newPartCount = TotalPartCount;

                if (newPartCount == 0)
                {
                    // All parts deleted
                    CurrentPartIndex = 0;
                }
                else if (wasCurrentPart)
                {
                    // Deleted the current part
                    if (wasLastPart && CurrentPartIndex > 0)
                    {
                        // Was last part, move to previous part
                        CurrentPartIndex = CurrentPartIndex - 1;
                    }
                    else if (!wasLastPart)
                    {
                        // Was not last part, stay at same index (which now points to next part)
                        CurrentPartIndex = CurrentPartIndex;
                    }
                    else
                    {
                        // Was last part but it was the only part, set to 0
                        CurrentPartIndex = 0;
                    }
                }
                else if (indexToDelete < CurrentPartIndex)
                {
                    // Deleted part was before current part, decrement index
                    CurrentPartIndex = CurrentPartIndex - 1;
                }
                // If deleted part was after current part, CurrentPartIndex stays the same

                // Notify that CurrentPart has changed
                RaisePropertyChangedForDataGridSection();
                RaisePropertyChangedForMultiPartSection();
                RaisePropertyChangedForMultiPolygonSection();
            }
        }, param => !IsSinglePart);

    private RelayCommand? _goToNextPartCommand;
    public RelayCommand GoToNextPartCommand =>
        _goToNextPartCommand ??= new RelayCommand(param =>
        {
            if (TotalPartCount == 0)
                return;

            CurrentPartIndex = (CurrentPartIndex < TotalPartCount - 1) ? CurrentPartIndex + 1 : 0;

            GoToPoint(0);

        }, param => IsNextPartAvailable);

    private RelayCommand? _goToPreviousPartCommand;
    public RelayCommand GoToPreviousPartCommand =>
        _goToPreviousPartCommand ??= new RelayCommand(param =>
        {
            if (TotalPartCount == 0)
                return;

            CurrentPartIndex = (CurrentPartIndex > 0) ? CurrentPartIndex - 1 : TotalPartCount - 1;

            GoToPoint(0);

        }, param => IsPreviousPartAvailable);

    private RelayCommand? _zoomToCurrentPartCommand;
    public RelayCommand ZoomToCurrentPartCommand =>
        _zoomToCurrentPartCommand ??= new RelayCommand(param =>
        {
            if (CurrentPart != null)
            {
                RequestZoomToGeometry?.Invoke(CurrentPart);
            }
        }, param => CurrentPart != null);

    #endregion


    #region Polygon Commands

    private RelayCommand? _addPolygonCommand;
    public RelayCommand AddPolygonCommand =>
        _addPolygonCommand ??= new RelayCommand(param =>
        {
            if (FeatureLayer == null)
                return;

            if (!IsRingBase)
                return;

            // the first point of the new polygon: what the coordinate boxes hold (read before the polygon is added)
            var firstPoint = GetNewPoint();

            if (firstPoint.IsNaN())
                return;

            // Add a new empty part - this will trigger ReconstructLocateables()
            bool success = FeatureLayer.TryAddNewPart();

            if (success)
            {
                // Wait for the geometry structure to be updated
                // The LocateablesReconstructed event will fire and refresh Points
                // After that, we can safely add a point to the new part

                int newPolygonIndex = TotalPolygonCount - 1;
                // Add a point (0,0) to the new part
                // AddVertexToPart will directly manipulate the geometry and trigger ReconstructLocateables()
                // the new polygon has one ring, whatever ring of the current polygon is shown
                var newPointLocatable = FeatureLayer.AddVertexToPart(firstPoint, newPolygonIndex, 0);

                if (newPointLocatable != null)
                {
                    // Navigate to the new part to show it in the DataGrid
                    // (Required to select the new point in the DataGrid)
                    CurrentPolygonIndex = newPolygonIndex;

                    // After CurrentPartIndex changes, RefreshPointsFromCurrentPart() is called
                    // Wait a moment for the Points collection to refresh, then select the new point
                    var refreshedPoints = FeatureLayer.GetLocateablesForPart(newPolygonIndex, 0);
                    if (refreshedPoints.Count > 0)
                    {
                        // Select the newly added point (first point in the new part)
                        SelectedPoint = refreshedPoints[0];
                    }
                }

                RaisePropertyChangedForDataGridSection();
                RaisePropertyChangedForMultiPartSection();
                RaisePropertyChangedForMultiPolygonSection();
            }

            //GeometryChanged?.Invoke(Parts);
        }, param => IsRingBase && !GetNewPoint().IsNaN());


    private RelayCommand? _deletePolygonCommand;
    public RelayCommand DeletePolygonCommand =>
        _deletePolygonCommand ??= new RelayCommand(param =>
        {
            if (FeatureLayer == null)
                return;

            // the current polygon: a part of the multipolygon itself
            if (CurrentPolygonIndex is not int indexToDelete || indexToDelete >= TotalPolygonCount)
                return;

            // this will trigger ReconstructLocateables(): the polygon index is kept in range there (the polygon
            // that took the deleted one's place, or the last one)
            if (!FeatureLayer.TryDeletePartByIndex(indexToDelete))
                return;

            // another polygon is shown now: its first ring
            CurrentPartIndex = 0;

            RaisePropertyChangedForDataGridSection();
            RaisePropertyChangedForMultiPartSection();
            RaisePropertyChangedForMultiPolygonSection();
        });


    private RelayCommand? _goToNextPolygonCommand;
    public RelayCommand GoToNextPolygonCommand =>
        _goToNextPolygonCommand ??= new RelayCommand(param =>
        {
            if (Polygons.IsNullOrEmpty())
                return;

            CurrentPolygonIndex = (CurrentPolygonIndex < TotalPolygonCount - 1) ? CurrentPolygonIndex + 1 : 0;

        }, param => IsNextPolygonAvailable);


    private RelayCommand? _goToPreviousPolygonCommand;
    public RelayCommand GoToPreviousPolygonCommand =>
        _goToPreviousPolygonCommand ??= new RelayCommand(param =>
        {
            if (Polygons.IsNullOrEmpty())
                return;

            CurrentPolygonIndex = (CurrentPolygonIndex > 0) ? CurrentPolygonIndex - 1 : TotalPolygonCount - 1;

        }, param => IsPreviousPolygonAvailable);


    private RelayCommand? _zoomToCurrentPolygonCommand;
    public RelayCommand ZoomToCurrentPolygonCommand =>
        _zoomToCurrentPolygonCommand ??= new RelayCommand(param =>
        {
            if (CurrentPolygon != null)
            {
                RequestZoomToGeometry?.Invoke(CurrentPolygon);
            }
        }, param => CurrentPolygon != null);



    #endregion
}
