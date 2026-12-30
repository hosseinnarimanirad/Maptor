using System;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models.MapText;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Model;

namespace IRI.Maptor.Presentation.Wpf.Models.Settings;

public class MapSettingsModel : Notifier, IMapSettings
{
    private readonly IMapSettings _settings;

    public event EventHandler<bool>? OnIsMouseWheelZoomEnabledChanged;

    public event EventHandler<bool>? OnIsDoubleClickZoomEnabledChanged;


    #region Zoom

    public bool IsMouseWheelZoomEnabled
    {
        get => _settings.IsMouseWheelZoomEnabled;
        set
        {
            _settings.IsMouseWheelZoomEnabled = value;
            RaisePropertyChanged();

            this.OnIsMouseWheelZoomEnabledChanged?.Invoke(this, value);
        }
    }

    public bool IsDoubleClickZoomEnabled
    {
        get => _settings.IsDoubleClickZoomEnabled;
        set
        {
            _settings.IsDoubleClickZoomEnabled = value;
            RaisePropertyChanged();

            this.OnIsDoubleClickZoomEnabledChanged?.Invoke(this, value);
        }
    }

    /// <summary>
    /// How many zoom steps span one google zoom level. 1 snaps every step to a google zoom level;
    /// higher values insert evenly spaced mid levels for a softer zoom.
    /// </summary>
    public int ZoomStepsPerGoogleLevel
    {
        get => _settings.ZoomStepsPerGoogleLevel;
        set
        {
            _settings.ZoomStepsPerGoogleLevel = Math.Clamp(value, 1, 8);
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(IsGoogleZoomLevelsEnabled));
        }
    }

    //public Action<bool>? FireIsGoogleZoomLevelsEnabledChanged;
    public bool IsGoogleZoomLevelsEnabled
    {
        get => _settings.IsGoogleZoomLevelsEnabled;
        set
        {
            _settings.IsGoogleZoomLevelsEnabled = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(ZoomStepsPerGoogleLevel));
            //this.FireIsGoogleZoomLevelsEnabledChanged?.Invoke(value);
        }
    }

    /// <summary>
    /// Lowest and highest google zoom level either bound may be set to. Matches
    /// <see cref="IRI.Maptor.Core.Spatial.Helpers.WebMercatorUtility"/>, whose zoom scale table
    /// covers levels 1..24; the previous 2..22 window made the default MinGoogleZoomLevel of 1
    /// unreachable through this model.
    /// </summary>
    public const int LowestGoogleZoomLevel = 1;

    public const int HighestGoogleZoomLevel = 24;

    //public Action<int>? FireMinGoogleZoomLevelChanged;
    //private int _minGoogleZoomLevel = 1;
    public int MinGoogleZoomLevel
    {
        get => _settings.MinGoogleZoomLevel;
        set
        {
            if (value > MaxGoogleZoomLevel)
                return;

            _settings.MinGoogleZoomLevel = Math.Clamp(value, LowestGoogleZoomLevel, HighestGoogleZoomLevel);
            RaisePropertyChanged();
            //this.FireMinGoogleZoomLevelChanged?.Invoke(value);
        }
    }

    //public Action<int>? FireMaxGoogleZoomLevelChanged;
    //private int _maxGoogleZoomLevel = 22;
    public int MaxGoogleZoomLevel
    {
        get => _settings.MaxGoogleZoomLevel;
        set
        {
            if (value < MinGoogleZoomLevel)
                return;

            _settings.MaxGoogleZoomLevel = Math.Clamp(value, LowestGoogleZoomLevel, HighestGoogleZoomLevel);
            RaisePropertyChanged();
            //this.FireMaxGoogleZoomLevelChanged?.Invoke(value);
        }
    }

    /// <summary>
    /// Highest google zoom level tiles are requested at; zooming past it upscales the tiles the
    /// provider does have instead of blanking the base map.
    /// </summary>
    public int MaxTileZoomLevel
    {
        get => _settings.MaxTileZoomLevel;
        set
        {
            _settings.MaxTileZoomLevel = Math.Clamp(value, LowestGoogleZoomLevel, HighestGoogleZoomLevel);
            RaisePropertyChanged();
        }
    }

    public BoundingBox? InitialExtent
    {
        get => _settings.InitialExtent;
        set
        {
            _settings.InitialExtent = value;
            RaisePropertyChanged();
        }
    }

    #endregion


    // if true, user can load large shp files
    public bool AllowLargeDataLoading
    {
        get => _settings.AllowLargeDataLoading;
        set
        {
            _settings.AllowLargeDataLoading = value;
            RaisePropertyChanged(); 
        }
    }

    #region Clipboard

    // if true, long/lat is copied to clipboard otherwise lat/long is copied
    public bool Clipboard_IsLatitudeFirst
    {
        get => _settings.Clipboard_IsLatitudeFirst;
        set
        {
            _settings.Clipboard_IsLatitudeFirst = value;
            RaisePropertyChanged();
        }
    }

    public int Clipboard_XyPrecision
    {
        get => _settings.Clipboard_XyPrecision;
        set
        {
            _settings.Clipboard_XyPrecision = value;
            RaisePropertyChanged();
        }
    }

    public int Clipboard_LatLongPrecision
    {
        get => _settings.Clipboard_LatLongPrecision;
        set
        {
            _settings.Clipboard_LatLongPrecision = value;
            RaisePropertyChanged();
        }
    }

    //public bool  { get; set; }
    //public bool  { get; set; }


    #endregion

    #region Map Style

    // if true, the border for webmercator tiles will apear
    public bool ShowTileBorder
{
        get => _settings.ShowTileBorder;
        set
        {
            _settings.ShowTileBorder = value;
            RaisePropertyChanged();
        }
    }

    public bool Grid_ShowInnerValues
    {
        get => _settings.Grid_ShowInnerValues;
        set
        {
            _settings.Grid_ShowInnerValues = value;
            RaisePropertyChanged();
        }
    }

    public bool Grid_ShowGraticuleTicks
    {
        get => _settings.Grid_ShowGraticuleTicks;
        set
        {
            _settings.Grid_ShowGraticuleTicks = value;
            RaisePropertyChanged();
        }
    }

    public bool Grid_LabelSubdivisions
    {
        get => _settings.Grid_LabelSubdivisions;
        set
        {
            _settings.Grid_LabelSubdivisions = value;
            RaisePropertyChanged();
        }
    }

    public bool Grid_TurnSideValues
    {
        get => _settings.Grid_TurnSideValues;
        set
        {
            _settings.Grid_TurnSideValues = value;
            RaisePropertyChanged();
        }
    }

    #endregion


    #region Identify

    // ignore invisible layers or not in identify
    public bool Identify_IncludeInvisibleLayers
    {
        get => _settings.Identify_IncludeInvisibleLayers;
        set
        {
            _settings.Identify_IncludeInvisibleLayers = value;
            RaisePropertyChanged();
        }
    }


    // ignore layers which are not in scale range or not
    public bool Identify_IncludeNotInScaleRangeLayers
    {
        get => _settings.Identify_IncludeNotInScaleRangeLayers;
        set
        {
            _settings.Identify_IncludeNotInScaleRangeLayers = value;
            RaisePropertyChanged();
        }
    }

    public int Identify_SelectionTolerance
    {
        get => _settings.Identify_SelectionTolerance;
        set
        {
            _settings.Identify_SelectionTolerance = Math.Clamp(value, 5, 14);
            RaisePropertyChanged();
        }
    }


    #endregion


    #region Snapping

    public const int MinSnappingTolerancePixels = 5;

    public const int MaxSnappingTolerancePixels = 25;

    public int Snapping_TolerancePixels
    {
        get => _settings.Snapping_TolerancePixels;
        set
        {
            _settings.Snapping_TolerancePixels = Math.Clamp(value, MinSnappingTolerancePixels, MaxSnappingTolerancePixels);
            RaisePropertyChanged();
        }
    }

    public bool Snapping_ToVertices
    {
        get => _settings.Snapping_ToVertices;
        set
        {
            _settings.Snapping_ToVertices = value;
            RaisePropertyChanged();
        }
    }

    public bool Snapping_ToEdges
    {
        get => _settings.Snapping_ToEdges;
        set
        {
            _settings.Snapping_ToEdges = value;
            RaisePropertyChanged();
        }
    }

    public bool Snapping_ToEnds
    {
        get => _settings.Snapping_ToEnds;
        set
        {
            _settings.Snapping_ToEnds = value;
            RaisePropertyChanged();
        }
    }

    public bool Snapping_ToMidpoints
    {
        get => _settings.Snapping_ToMidpoints;
        set
        {
            _settings.Snapping_ToMidpoints = value;
            RaisePropertyChanged();
        }
    }

    public bool Snapping_ToPerpendiculars
    {
        get => _settings.Snapping_ToPerpendiculars;
        set
        {
            _settings.Snapping_ToPerpendiculars = value;
            RaisePropertyChanged();
        }
    }

    public bool Snapping_ToIntersections
    {
        get => _settings.Snapping_ToIntersections;
        set
        {
            _settings.Snapping_ToIntersections = value;
            RaisePropertyChanged();
        }
    }

    public bool Snapping_ShowGuides
    {
        get => _settings.Snapping_ShowGuides;
        set
        {
            _settings.Snapping_ShowGuides = value;
            RaisePropertyChanged();
        }
    }

    public bool Snapping_Trace
    {
        get => _settings.Snapping_Trace;
        set
        {
            _settings.Snapping_Trace = value;
            RaisePropertyChanged();
        }
    }

    public bool Snapping_ShowCursorBox
    {
        get => _settings.Snapping_ShowCursorBox;
        set
        {
            _settings.Snapping_ShowCursorBox = value;
            RaisePropertyChanged();
        }
    }

    #endregion

    public bool IsSimpleMode
    {
        get => _settings.IsSimpleMode;
        set
        {
            _settings.IsSimpleMode = value;
            RaisePropertyChanged();
        }
    }

    public MapTextStyle? Text_LastStyle
    {
        get => _settings.Text_LastStyle;
        set
        {
            _settings.Text_LastStyle = value;
            RaisePropertyChanged();
        }
    }

    public MapSettingsModel(IMapSettings settings/*, Action<bool> fireIsMouseWheelZoomEnabledChanged, Action<bool> fireIsDoubleClickZoomEnabledChanged*/)
    {
        this._settings = settings;

        //this.FireIsMouseWheelZoomEnabledChanged = fireIsMouseWheelZoomEnabledChanged;

        //this.FireIsDoubleClickZoomEnabledChanged = fireIsDoubleClickZoomEnabledChanged;

        //this.IsMouseWheelZoomEnabled = true;

        //this.IsDoubleClickZoomEnabled = true;
    }

    public IMapSettings GetData() => _settings;



    private EditableFeatureLayerOptions _drawingOptions = EditableFeatureLayerOptions.CreateDefaultForDrawing(true, true, true);
    public EditableFeatureLayerOptions DrawingOptions { get => _drawingOptions; /*set => _drawingOptions = value;*/ }


    private EditableFeatureLayerOptions _editingOptions = EditableFeatureLayerOptions.CreateDefaultForEditing(true, true);
    public EditableFeatureLayerOptions EditingOptions { get => _editingOptions; /*set => _editingOptions = value;*/ }


    private EditableFeatureLayerOptions _drawingMeasureOptions = EditableFeatureLayerOptions.CreateDefaultForDrawingMeasure(true, true, true);
    public EditableFeatureLayerOptions DrawingMeasureOptions { get => _drawingMeasureOptions; /*set => _drawingMeasureOptions = value;*/ }


    private EditableFeatureLayerOptions _editingMeasureOptions = EditableFeatureLayerOptions.CreateDefaultForEditingMeasure(true, true);
    public EditableFeatureLayerOptions EditingMeasureOptions { get => _editingMeasureOptions; /*set => _editingMeasureOptions = value;*/ }

}
