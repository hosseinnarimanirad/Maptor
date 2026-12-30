using System.Text.Json.Serialization;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Presentation.Core.Models.MapText;

namespace IRI.Maptor.Presentation.Core.Data;

public class MapSettings : IMapSettings
{
    public const int DefaultZoomStepsPerGoogleLevel = 2;

    public BoundingBox? InitialExtent { get; set; }
    public bool IsDoubleClickZoomEnabled { get; set; } = true;
    public bool IsMouseWheelZoomEnabled { get; set; } = true;
    public int MaxGoogleZoomLevel { get; set; } = 20;
    public int MinGoogleZoomLevel { get; set; } = 1;

    public int ZoomStepsPerGoogleLevel { get; set; } = DefaultZoomStepsPerGoogleLevel;

    // google road/hybrid generally serve level 22 where they have coverage; satellite often stops
    // at 21. Apps whose MaxGoogleZoomLevel is 20 or lower never reach this, so it is a no-op there.
    public int MaxTileZoomLevel { get; set; } = 22;

    /// <summary>
    /// Legacy view over <see cref="ZoomStepsPerGoogleLevel"/>; prefer the step count itself.
    /// Not serialized, so it can never be merged back over the step count it derives from.
    /// </summary>
    [JsonIgnore]
    public bool IsGoogleZoomLevelsEnabled
    {
        get => ZoomStepsPerGoogleLevel <= 1;
        set => ZoomStepsPerGoogleLevel = value ? 1 : DefaultZoomStepsPerGoogleLevel;
    }

    public bool AllowLargeDataLoading { get; set; } = false;

    public bool Clipboard_IsLatitudeFirst { get; set; } = true;
    public int Clipboard_XyPrecision { get; set; } = 2;
    public int Clipboard_LatLongPrecision { get; set; } = 5;


    public bool ShowTileBorder { get; set; } = true;

    public bool Grid_ShowInnerValues { get; set; } = true;

    public bool Grid_ShowGraticuleTicks { get; set; } = true;

    public bool Grid_LabelSubdivisions { get; set; } = true;

    public bool Grid_TurnSideValues { get; set; } = true;

    public bool Identify_IncludeNotInScaleRangeLayers { get; set; } = true;

    public bool Identify_IncludeInvisibleLayers { get; set; } = true;

    public int Identify_SelectionTolerance { get; set; } = 7;

    public const int DefaultSnappingTolerancePixels = 10;

    public int Snapping_TolerancePixels { get; set; } = DefaultSnappingTolerancePixels;

    public bool Snapping_ToVertices { get; set; } = true;

    public bool Snapping_ToEdges { get; set; } = true;

    public bool Snapping_ToEnds { get; set; } = true;

    public bool Snapping_ToMidpoints { get; set; } = true;

    public bool Snapping_ToPerpendiculars { get; set; } = true;

    public bool Snapping_ToIntersections { get; set; } = true;

    public bool Snapping_ShowGuides { get; set; } = true;

    public bool Snapping_Trace { get; set; }

    public bool Snapping_ShowCursorBox { get; set; } = true;

    // advanced by default, so settings saved before this choice existed keep every tool
    public bool IsSimpleMode { get; set; }

    public MapTextStyle? Text_LastStyle { get; set; }


    public static MapSettings Default = new MapSettings();
}
