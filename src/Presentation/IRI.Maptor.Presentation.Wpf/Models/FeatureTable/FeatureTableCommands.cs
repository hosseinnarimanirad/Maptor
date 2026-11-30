using System;
using System.Linq;
using System.Collections.Generic;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.Models;

public static class FeatureTableCommands
{
    #region Defaults

    public static FeatureTableCommand Create(Action action, string markup, string tooltip)
    {
        var result = new FeatureTableCommand()
        {
            PathMarkup = markup,
            Command = new RelayCommand(param => action()),
            ToolTip = tooltip,
        };

        result.Command = new RelayCommand(param => action());

        return result;
    }


    public static FeatureTableCommand CreateZoomToExtentCommand(MapViewModelBase map)
    {
        var markup = new MahApps.Metro.IconPacks.PackIconMaterial() { Kind = MahApps.Metro.IconPacks.PackIconMaterialKind.MagnifyExpand }.Data;

        var result = new FeatureTableCommand()
        {
            PathMarkup = markup,
            //Layer = layer.AssociatedLayer,
            ToolTip = "محدودهٔ عارضه"
        };

        result.Command = new RelayCommand((param) =>
        {
            var layer = param as SelectedLayer;

            if (layer == null || map == null)
                return;

            var features = layer.HighlightedFeatures;

            var extent = BoundingBox.GetMergedBoundingBox(features.Select(f => f.TheGeometry.GetBoundingBox()));

            map.ZoomToExtent(extent, isExactExtent: false, isNewExtent: true, () => { TryFlashPoint(map, features); });
        }, HasHighlightedRows);

        return result;
    }

    // Centres the map on the selected features and keeps the current scale.
    public static FeatureTableCommand CreatePanToCommand(MapViewModelBase map)
    {
        var markup = new MahApps.Metro.IconPacks.PackIconMaterial() { Kind = MahApps.Metro.IconPacks.PackIconMaterialKind.HandBackRight }.Data;

        var result = new FeatureTableCommand()
        {
            PathMarkup = markup,
            ToolTip = LocalizationManager.Instance["featureTable_panToFeature"]
        };

        result.Command = new RelayCommand((param) =>
        {
            var layer = param as SelectedLayer;

            if (layer == null || map == null)
                return;

            var features = layer.HighlightedFeatures;

            if (features == null || !features.Any())
                return;

            var extent = BoundingBox.GetMergedBoundingBox(features.Select(f => f.TheGeometry.GetBoundingBox()));

            map.PanTo(extent.Center, () => { TryFlashPoint(map, features); });
        }, HasHighlightedRows);

        return result;
    }

    /// <summary>The commands that work on the selected rows (zoom, pan, to drawings) are off while no row is selected.</summary>
    private static bool HasHighlightedRows(object? param) => (param as SelectedLayer)?.HighlightedFeatures?.Count > 0;

    private static void TryFlashPoint(MapViewModelBase map, IEnumerable<Feature<Point>> point)
    {
        if (point?.Count() == 1 && point.First().GeometryType/*TheGeometry.Type */== GeometryType.Point)
        {
            map.FlashHighlightedFeatures(point.First());
        }
    }

    #endregion

    /// <summary>Export commands (Excel, to drawings) are refused for a layer whose data may not leave the application.</summary>
    private static bool IsExportAllowed(object? param) => (param as SelectedLayer)?.AssociatedLayer?.IsExportAllowed != false;

    #region Export Excel

    public static FeatureTableCommand CreateExportToExcelCommand(MapViewModelBase map)
    {
        var markup = new MahApps.Metro.IconPacks.PackIconMaterial() { Kind = MahApps.Metro.IconPacks.PackIconMaterialKind.MicrosoftExcel }.Data;

        var result = new FeatureTableCommand()
        {
            PathMarkup = markup,
            //Layer = layer.AssociatedLayer,
            ToolTip = "خروجی اکسل"
        };

        result.Command = new RelayCommand(async (param) =>
        {
            var layer = param as SelectedLayer;

            if (layer == null || map == null)
                return;

            var features = layer.GetSelectedFeatures();

            // Create headers from field aliases; same column rule as the grid, so the file never has columns the table hides
            List<string>? headers = null;

            List<string>? fieldNames = null;

            // date/time fields are written as text in the time zone and calendar chosen in the settings
            Dictionary<string, Field> dateFields = new();

            if (!layer.Fields.IsNullOrEmpty())
            {
                var exportedFields = layer.Fields.Where(FeatureTableHelper.IsDisplayableField).ToList();

                headers = exportedFields.Select(f => f.Alias ?? f.Name).ToList();
                fieldNames = exportedFields.Select(f => f.Name).ToList();

                foreach (var field in exportedFields.Where(f => f.ResolveDataType() == FieldDataType.DateTime))
                    dateFields[field.Name] = field;
            }

            var calendar = map.GeneralSettings.FeatureTable_ExportCalendar;
            var timeZone = map.GeneralSettings.FeatureTable_ExportTimeZone;

            //
            List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();

            foreach (var item in features)
            {
                // Create ordered dictionary matching field order to ensure columns align with headers
                Dictionary<string, object> orderedRow;
                if (fieldNames != null && headers != null)
                {
                    orderedRow = new Dictionary<string, object>();

                    foreach (var fieldName in fieldNames)
                    {
                        if (item.Attributes.TryGetValue(fieldName, out var value))
                        {
                            if (dateFields.TryGetValue(fieldName, out var dateField) && ExportDateTimeHelper.TryGetDateTime(value, out var dateTime))
                                value = ExportDateTimeHelper.Format(dateTime, timeZone, calendar, dateField.DisplayFormat);

                            orderedRow[fieldName] = value;
                        }
                        else
                        {
                            // keep the slot: cells are written by position, so a missing value would shift the row
                            orderedRow[fieldName] = null!;
                        }
                    }

                    rows.Add(orderedRow);
                }
                else
                {
                    rows.Add(item.Attributes);
                }
            }

            //گرفتن مسیر فایل
            var fileName = await map.DialogService.ShowSaveFileDialogAsync("*.xlsx|*.xlsx", null, layer.LayerName);

            if (string.IsNullOrWhiteSpace(fileName))
                return;

            ExcelHelper.WriteDictionary(rows, fileName, "Sheet1", null, headers);

        }, param => IsExportAllowed(param));

        return result;
    }

    #endregion

    #region Export As Drawing Item

    public static FeatureTableCommand CreateExportAsDrawingLayersCommand(MapViewModelBase map)
    {
        // MapPinPlusFill is the drawing items symbol (legend title and every "to drawings" command)
        var markup = new MahApps.Metro.IconPacks.PackIconPhosphorIcons() { Kind = MahApps.Metro.IconPacks.PackIconPhosphorIconsKind.MapPinPlusFill }.Data;

        var result = new FeatureTableCommand()
        {
            PathMarkup = markup,
            //Layer = layer.AssociatedLayer,
            ToolTip = "انتقال به ترسیم‌ها"
        };

        result.Command = new RelayCommand((param) =>
        {
            var layer = param as SelectedLayer;

            if (layer == null || map == null)
                return;

            var features = layer.HighlightedFeatures;

            if (features.IsNullOrEmpty())
                return;

            foreach (var feature in features)
            {
                map.AddDrawingItem(feature.TheGeometry);
            }

        }, param => IsExportAllowed(param) && HasHighlightedRows(param));

        return result;
    }

    #endregion


    public static FeatureTableCommand CreateBufferCommand(MapViewModelBase map)
    {
        var markup = new MahApps.Metro.IconPacks.PackIconMaterial() { Kind = MahApps.Metro.IconPacks.PackIconMaterialKind.DeathlyHallows }.Data;

        var result = new FeatureTableCommand()
        {
            PathMarkup = markup,
            ToolTip = "بافر"
        };

        result.Command = new RelayCommand((param) =>
        {
            var layer = param as SelectedLayer;

            if (layer == null || map == null)
                return;

            var features = layer.HighlightedFeatures;

            if (features.IsNullOrEmpty())
                return;

            foreach (var feature in features)
            {
                var buffer = feature.TheGeometry.Buffer(100);
                map.AddDrawingItem(buffer);
            }

        });

        return result;
    }


    internal static List<Func<MapViewModelBase, IFeatureTableCommand>> GetDefaultVectorLayerCommands()
    {
        return new List<Func<MapViewModelBase, IFeatureTableCommand>>()
        {
            CreateZoomToExtentCommand,
            CreatePanToCommand,
            CreateExportToExcelCommand,
            CreateExportAsDrawingLayersCommand,
            //CreateBufferCommand
        };
    }
}
