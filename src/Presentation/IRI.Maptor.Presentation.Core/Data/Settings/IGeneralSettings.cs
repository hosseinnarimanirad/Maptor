using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Core.Models;
using System.Collections.Generic;

namespace IRI.Maptor.Presentation.Core.Data;

public interface IGeneralSettings
{
    //string? SelectedCultureName { get; set; }
    LanguageType CurrentLanguage { get; set; }

    List<LanguageType> AvailableLanguages { get; set; }

    double LegendFontSize { get; set; }


    bool Scalebar_ShowScalebar { get; set; }

    bool Scalebar_ShowScaleValue { get; set; }

    bool Scalebar_ShowZoomLevel { get; set; }

    bool CoordinatePanel_ShowCoordinatePanel { get; set; }

    /// <summary>Whether the map has an overview map at all (the plate, or its button when folded).</summary>
    bool OverviewMap_ShowOverviewMap { get; set; }

    /// <summary>Whether the overview map is open; folded, only its button is on the map.</summary>
    bool OverviewMap_IsExpanded { get; set; }

    /// <summary>
    /// Whether the coordinate panel shows the MGRS reference beside the coordinates. Off by
    /// default: MGRS is a military grid, not something most maps need on screen.
    /// </summary>
    bool CoordinatePanel_ShowMgrs { get; set; }

    /// <summary>
    /// The coordinate system the coordinate panel shows, as the user last picked it. A system the
    /// host does not offer is ignored and the panel shows its first one.
    /// </summary>
    CoordinateDisplayMode CoordinatePanel_DisplayMode { get; set; }

    /// <summary>
    /// Which map grids were switched on, as their keys joined by commas — <c>geodetic,utm</c>.
    /// Empty means none, which is the default.
    /// </summary>
    /// <remarks>
    /// Keys rather than indices, so a grid added to or removed from the catalogue later does not
    /// silently restore a different one. A key that no longer exists is ignored on restore.
    /// </remarks>
    string MapGrids_SelectedKeys { get; set; }

    bool Legend_ShowLegendTools { get; set; }

    bool Legend_ShowLayerColors { get; set; }

    bool FeatureTable_UseMultiRowTabs { get; set; }

    /// <summary>Calendar of the date/time columns in the feature table's Excel export.</summary>
    ExportCalendar FeatureTable_ExportCalendar { get; set; }

    /// <summary>Time zone of the date/time columns in the feature table's Excel export.</summary>
    ExportTimeZone FeatureTable_ExportTimeZone { get; set; }

    MahAppsThemeColor? MahAppsTheme { get; set; }

    ThemeMode? MahAppsThemeMode { get; set; }

}
