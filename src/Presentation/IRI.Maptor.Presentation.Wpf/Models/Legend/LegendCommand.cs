using System;
using System.Collections.Generic;
using MahApps.Metro.IconPacks;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Presentation.Core.Properties;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Spatial.GeoJsonFormat;

using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.SpatialReferenceSystem.MapProjections;
using System.Globalization;
using DocumentFormat.OpenXml.Drawing.Charts;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Core.Persistence.Abstractions;

namespace IRI.Maptor.Presentation.Wpf.Models.Legend;

public class LegendCommand : LegendCommandBase
{

    private LegendCommand()
    {
    }

    public LegendCommand(string tooltipResourceKey) : base(tooltipResourceKey)
    {
    }

    #region Defaults for ILayer

    public static LegendCommand Create(ILayer layer, Action action, string markup, string tooltipResourceKey)
    {
        var result = new LegendCommand()
        {
            PathMarkup = markup,
            Command = new RelayCommand(param => action()),
            ToolTipResourceKey = tooltipResourceKey,
            Layer = layer
        };

        result.Command = new RelayCommand(param => action());

        return result;
    }


    public static Func<MapViewModelBase, ILayer, LegendCommand> CreateZoomToExtentCommandFunc = CreateZoomToExtentCommand;
    public static LegendCommand CreateZoomToExtentCommand(MapViewModelBase map, ILayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_general_zoomToExtent))
        {
            PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.StretchToPageOutline }.Data,
            Layer = layer,
        };

        result.Command = new RelayCommand((param) =>
        {
            if (layer == null || map == null)
                return;

            map.ZoomToExtent(result.Layer.Extent, isExactExtent: false, isNewExtent: true);
        });

        return result;
    }


    public static Func<MapViewModelBase, ILayer, ILegendCommand> CreateRemoveLayerFunc = CreateRemoveLayer;
    public static ILegendCommand CreateRemoveLayer(MapViewModelBase map, ILayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_legendItem_remove))
        {
            PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.TrashCanOutline }.Data,
            Layer = layer,
        };

        result.Command = new RelayCommand(param =>
        {
            map.ClearLayer(layer, true);
        });

        return result;
    }

    public static ILegendCommand CreateShowSymbologyView(ILayer layer, Action showSymbologyViewAction)
    {
        var pathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.Cart }.Data;

        return Create(layer, showSymbologyViewAction, pathMarkup, nameof(Resources.cmd_legendItem_showSymbology));
    }

    #endregion


    #region Defaults for VectorLayer

    public static Func<MapViewModelBase, ILayer, ILegendCommand> CreateClearSelectedFunc = (presenter, layer) => CreateClearSelected(presenter, layer as VectorLayer);
    public static ILegendCommand CreateClearSelected(MapViewModelBase map, VectorLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_legendItem_clearSelected))
        {
            PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.SelectionRemove }.Data,
            Layer = layer,
            IsCommandVisible = false,
        };

        result.Command = new RelayCommand(param =>
        {
            map.RemoveSelectedLayer(layer);
        });

        layer.OnSelectedFeaturesChanged += (sender, e) => { result.IsCommandVisible = e.Arg.HasSelectedFeatures; };

        return result;
    }


    public static Func<MapViewModelBase, ILayer, ILegendCommand> CreateSelectByDrawingFunc()
    {
        return (presenter, layer) => CreateSelectByDrawing(presenter, layer as VectorLayer);
    }
    public static ILegendCommand CreateSelectByDrawing(MapViewModelBase map, VectorLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_legendItem_selectByDrawing))
        {
            PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.SelectionSearch }.Data,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            var options = EditableFeatureLayerOptions.CreateDefaultForDrawing(false, true);

            //options.IsOptionsAvailable = false;

            var drawingResult = await map.GetDrawingAsync(DrawMode.Polygon, options);

            if (!drawingResult.HasNotNullResult())
                return;

            var features = await layer.GetFeaturesAsync(drawingResult.Result);

            if (features == null)
            {
                return;
            }

            var newLayer = new SelectedLayer(map.DialogService, layer, layer.GetFields())
            {
                ShowSelectedOnMap = true
            };

            if (features != null)
            {
                newLayer.Features = new System.Collections.ObjectModel.ObservableCollection<Feature<Point>>(features.Features);
            }

            map.AddSelectedLayer(newLayer);
        });

        return result;
    }


    public static Func<MapViewModelBase, ILayer, LegendCommand> CreateShowAttributeTableFunc()
    {
        return (presenter, layer) => CreateShowAttributeTable(presenter, layer as VectorLayer);
    }

    public static LegendCommand CreateShowAttributeTable(MapViewModelBase map, VectorLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_legendItem_showAttributes))
        {
            PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.TableLarge }.Data,
            Layer = layer,
        };

        result.Command = new RelayCommand(async (param) =>
        {
            if (layer == null || map == null)
                return;

            // A Live layer is not in memory: the table pages, filters and sorts on the server instead.
            if (layer.DataSource is IServerQueryableVectorDataSource { CanQueryServer: true } server)
            {
                var pagedLayer = new SelectedLayer(map.DialogService, layer, layer.GetFields())
                {
                    Features = new System.Collections.ObjectModel.ObservableCollection<Feature<Point>>(),
                };

                pagedLayer.EnableServerPaging(server);

                map.AddSelectedLayer(pagedLayer);

                return;
            }

            var features = await layer.GetFeaturesAsync();

            var newLayer = new SelectedLayer(map.DialogService, layer, layer.GetFields());

            //newLayer.RequestSave = l =>
            //{
            //    layer.sou
            //};

            if (features == null)
            {
                newLayer.Features = new System.Collections.ObjectModel.ObservableCollection<Feature<Point>>();
            }
            else
            {
                newLayer.Features = new System.Collections.ObjectModel.ObservableCollection<Feature<Point>>(features.Features);
            }

            map.AddSelectedLayer(newLayer);

            //map.ShowAttributeTable = true;
        });

        return result;
    }


    public static Func<MapViewModelBase, ILayer, ILegendCommand> CreateExportAsPngFunc = (presenter, layer) => CreateExportAsPng(presenter, layer as VectorLayer);
    public static ILegendCommand CreateExportAsPng(MapViewModelBase map, VectorLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_legendItem_exportAsPng))
        {
            PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.Image }.Data,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var fileName = await map.DialogService.ShowSaveFileDialogAsync("*.png|*.png", null, layer.LayerName);

                if (string.IsNullOrWhiteSpace(fileName))
                    return;

                await layer.SaveAsPng(fileName, map.CurrentExtent, map.ActualWidth, map.ActualHeight, map.MapScale);
            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }


    public static Func<MapViewModelBase, ILayer, ILegendCommand> CreateExportAsShapefileFunc = (presenter, layer) => CreateExportAsShapefile(presenter, layer as VectorLayer);
    public static ILegendCommand CreateExportAsShapefile(MapViewModelBase map, VectorLayer layer)
    {
        var resource = System.Windows.Application.Current?.FindResource("shp");

        var geometry = resource as System.Windows.Media.Geometry;

        var result = new LegendCommand(nameof(Resources.cmd_legendItem_exportAsShapefile))
        {
            PathMarkup = geometry?.ToString(CultureInfo.InvariantCulture),// IRI.Maptor.Presentation.Wpf.Assets.ShapeStrings.Others.shapefile,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var fileName = await map.DialogService.ShowSaveFileDialogAsync(DataSourceKind.Shapefile /*"*.shp|*.shp"*/, null, layer.LayerName);

                if (string.IsNullOrWhiteSpace(fileName))
                    return;

                await layer.ExportAsShapefileAsync(fileName);
            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    public static Func<MapViewModelBase, ILayer, ILegendCommand> CreateExportAsGeoJsonFunc = (presenter, layer) => CreateExportAsGeoJson(presenter, layer as VectorLayer);
    public static ILegendCommand CreateExportAsGeoJson(MapViewModelBase map, VectorLayer layer)
    {
        var resource = System.Windows.Application.Current?.FindResource("json");

        var geometry = resource as System.Windows.Media.Geometry;

        var result = new LegendCommand(nameof(Resources.cmd_legendItem_exportAsGeoJson))
        {
            PathMarkup = geometry?.ToString(CultureInfo.InvariantCulture),// IRI.Maptor.Presentation.Wpf.Assets.ShapeStrings.Others.json,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var fileName = await map.DialogService.ShowSaveFileDialogAsync(DataSourceKind.GeoJson/*"*.json|*.json"*/, null, layer.LayerName);

                if (string.IsNullOrWhiteSpace(fileName))
                    return;

                // 1400.02.31
                // به خاطر خروجی برنامه البرز نگار
                // چون در سایت ژئوجی‌سان دات آی‌او
                // بارگذاری می شه خروجی‌ها
                await layer.ExportAsGeoJsonAsync(fileName, true);
            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }


    //public static ILegendCommand CreateMoveLayerOrderUp(MapViewModelBase map, VectorLayer layer)
    //{
    //    var result = new LegendCommand(nameof(Resources.cmd_legend_moveUp))
    //    {
    //        PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.Image }.Data,
    //        Layer = layer,
    //    };

    //    result.Command = new RelayCommand(async param =>
    //    {
    //        try
    //        {

    //            if (layer.Parent == null)
    //            {
    //                var index = map.Layers.IndexOf(layer);
    //            }
    //            else
    //            {
    //            }

    //            var otherLayer = DrawingItems[index - 1];
    //        }
    //        catch (Exception ex)
    //        {
    //            await map.DialogService.ShowMessageAsync(ex.Message, null, param);
    //        }
    //    });

    //    return result;


    //}


    internal static List<Func<MapViewModelBase, ILayer, ILegendCommand>> GetDefaultVectorLayerCommands()
    {
        return new List<Func<MapViewModelBase, ILayer, ILegendCommand>>()
        {
            CreateZoomToExtentCommandFunc,
            CreateShowAttributeTableFunc(),
            CreateRemoveLayerFunc,
            CreateExportAsPngFunc,
            CreateSelectByDrawingFunc(),
            CreateClearSelectedFunc,
        };
    }

    #endregion


    #region Drawing Item Legend Commands


    public static ILegendCommand CreateRemoveDrawingItemLayer(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_remove))
        {
            PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.TrashCanOutline }.Data,
            Layer = layer,

        };

        result.Command = new RelayCommand(param =>
        {
            map.RemoveDrawingItem(layer);

            //map.Refresh();
        });

        return result;
    }

    // ***************** Edit ********************
    // *******************************************
    public static ILegendCommand CreateEditDrawingItemLayer(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_edit))
        {
            PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.VectorSquareEdit }.Data, // the edit-geometry symbol (also the feature table edit button)
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            layer.IsBusy = true;

            // a drawing imported from a file can be invalid: repaired first (asked), or not edited
            var geometryToEdit = await map.GetGeometryToEditAsync(layer.Geometry);

            if (geometryToEdit is null)
            {
                layer.IsBusy = false;

                return;
            }

            // a drawing is a layer of its own: its name, no feature ID. A line may be split: its pieces then become
            // drawings of their own (below)
            var before = layer.Geometry;

            var editResult = await map.EditAsync(geometryToEdit, map.MapSettings.EditingOptions, new GeometryEditSubject(layer.LayerName, null) { CanSplit = true });

            if (!(editResult.IsCanceled == true))
            {
                map.ClearLayer(layer);
            }

            if (editResult.HasNotNullResult())
            {
                // a line that came back in several parts, with "separate features" chosen on the bar: the longest
                // piece stays this drawing
                var options = map.MapSettings.EditingOptions;

                var pieces = SplitPieces.WithFirstParts(before, editResult.Result, options.PartFeatures);

                layer.Feature = new Feature<Point>(pieces is null ? editResult.Result : pieces[0].Geometry, layer.LayerName);

                //shapeItem.AssociatedLayer = new VectorLayer(shapeItem.Title, new List<SqlGeometry>() { editResult.Result.AsSqlGeometry() }, VisualParameters.GetRandomVisualParameters(), LayerType.Drawing, RenderingApproach.Default, RasterizationApproach.DrawingVisual);

                map.ClearLayer(layer);
                map.AddLayer(layer);
                //map.SetLayer(layer);

                // the other pieces: drawings of their own, named after this one, with its look but in the colour
                // they had on the map during the edit, so they can be told from it
                for (int i = 1; pieces is not null && i < pieces.Count; i++)
                {
                    var look = layer.GetMainOrDefaultSymbology().Clone();

                    if (pieces[i].FirstPart < options.PartColors.Count && options.PartColors[pieces[i].FirstPart] is { } colour)
                        look.Stroke = new System.Windows.Media.SolidColorBrush(colour);

                    map.AddDrawingItem(pieces[i].Geometry, $"{layer.LayerName} ({i + 1})", look);
                }

                // 1400.03.08- remove highlighted geometry
                layer.IsSelectedInToc = false;
                //map.ClearLayer(layer.HighlightGeometryKey.ToString(), true, true);

                //map.Refresh();

                //if (layer.DataSource != null)
                //{
                //    (layer.DataSource as IEditableVectorDataSource/*<Feature<Point>, Point>*/)?.Update(new Feature<Point>(editResult.Result) { Id = layer.Id });
                //}
            }


            layer.IsBusy = false;

        });

        return result;
    }

    // ***************** Merge with… **************
    // *******************************************
    /// <summary>
    /// "Merge with…" on a line drawing: the user then clicks on the map the line drawings to merge into it, one
    /// after another (<see cref="MapViewModelBase.RequestPickDrawingsToMerge"/>). Shown for line drawings; it can
    /// run while another line drawing is there.
    /// </summary>
    public static ILegendCommand CreateMergeDrawingItemsCommand(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_mergeWith))
        {
            PathMarkup = EditIcons.JoinHere,
            Layer = layer,
            IsCommandVisible = MapViewModelBase.IsMergeableDrawing(layer),
        };

        result.Command = new RelayCommand(
            async param =>
            {
                if (map.RequestPickDrawingsToMerge is { } pick && map.CanMergeDrawingsInto(layer))
                    await pick(layer);
            },
            param => map.CanMergeDrawingsInto(layer));

        return result;
    }

    // ***************** Export As Shapefile *****
    // *******************************************
    public static ILegendCommand CreateExportDrawingItemLayerAsShapefile(MapViewModelBase map, DrawingItemLayer layer)
    {
        var resource = System.Windows.Application.Current?.FindResource("shp");

        var geometry = resource as System.Windows.Media.Geometry;

        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_exportAsShapefile))
        {
            PathMarkup = geometry?.ToString(CultureInfo.InvariantCulture),// IRI.Maptor.Presentation.Wpf.Assets.ShapeStrings.Others.shapefile,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var file = await map.DialogService.ShowSaveFileDialogAsync(DataSourceKind.Shapefile/*"*.shp|*.shp"*/, null, layer.LayerName);

                if (string.IsNullOrWhiteSpace(file))
                    return;

                if (layer.Geometry.IsNullOrEmpty())
                    return;

                var geodeticGeometry = layer.Geometry.Project(SrsBases.GeodeticWgs84);

                var meanPoint = geodeticGeometry.GetMeanPoint();

                if (meanPoint is null)
                    return;

                var utmZone = MapProjects.FindUtmZone(meanPoint.X);

                var coordinateDisplayMode = map.CoordinatePanel?.SelectedItem?.CoordinateDisplayMode ?? CoordinateDisplayMode.GeodeticDecimal;

                var targetSrs = SrsBase.Create(coordinateDisplayMode, utmZone) ?? SrsBases.GeodeticWgs84;

                var esriShape = layer.Geometry.Project(targetSrs).AsEsriShape();

                if (esriShape is null)
                    return;

                IRI.Maptor.Core.ShapefileFormat.Shapefile.Save(file, [esriShape], true, true);
            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    // ***************** Export As GeoJson *******
    // *******************************************
    public static ILegendCommand CreateExportDrawingItemLayerAsGeoJson(MapViewModelBase map, DrawingItemLayer layer)
    {
        var resource = System.Windows.Application.Current?.FindResource("json");

        var geometry = resource as System.Windows.Media.Geometry;

        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_exportAsGeoJson))
        {
            PathMarkup = geometry?.ToString(CultureInfo.InvariantCulture),// IRI.Maptor.Presentation.Wpf.Assets.ShapeStrings.Others.json,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                // a text label has no geometry: it is written as its saved form, a GeoJSON point with
                // the text in its Label property and the style as the embedded SLD (what .mtd files
                // hold), so "open drawing file" reads it back; an empty label has nothing to export
                var textLabel = layer.IsTextLayer ? layer.Serialize() : null;

                if (layer.IsTextLayer && string.IsNullOrEmpty(textLabel))
                    return;

                var file = await map.DialogService.ShowSaveFileDialogAsync(DataSourceKind.GeoJson/*"*.json|*.json"*/, null, layer.LayerName);

                if (string.IsNullOrWhiteSpace(file))
                    return;

                if (textLabel is not null)
                {
                    await System.IO.File.WriteAllTextAsync(file, textLabel);
                    return;
                }

                var feature = GeoJsonFeature.Create(layer.Geometry.Project(SrsBases.GeodeticWgs84).AsGeoJson());

                GeoJsonFeatureSet featureSet = new GeoJsonFeatureSet() { Features = new List<GeoJsonFeature>() { feature }, TotalFeatures = 1 };

                await featureSet.SaveAsync(file, false, false);
            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    // ***************** Export As CSV ***********
    // *******************************************
    public static ILegendCommand CreateExportDrawingItemLayerAsCsv(MapViewModelBase map, DrawingItemLayer layer)
    {
        var resource = System.Windows.Application.Current?.FindResource("csv");

        var geometry = resource as System.Windows.Media.Geometry;


        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_exportAsCsv))
        {
            PathMarkup = geometry!.ToString(CultureInfo.InvariantCulture),//IRI.Maptor.Presentation.Wpf.Assets.ShapeStrings.Others.json,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var file = await map.DialogService.ShowSaveFileDialogAsync(DataSourceKind.Csv/*"*.csv|*.csv"*/, null, layer.LayerName);

                if (string.IsNullOrWhiteSpace(file))
                    return;

                if (layer.Geometry.IsNullOrEmpty())
                    return;

                var geodeticGeometry = layer.Geometry.Project(SrsBases.WebMercator, SrsBases.GeodeticWgs84);

                var meanPoint = geodeticGeometry.GetMeanPoint();

                if (meanPoint is null)
                    return;

                var utmZone = MapProjects.FindUtmZone(meanPoint.X);

                //save to csv
                var points = layer.Geometry.GetAllPoints();

                if (points.IsNullOrEmpty())
                    return;

                List<string> lines = new List<string>();

                var options = CopyCoordinateOptions.Create(map.MapSettings.Clipboard_LatLongPrecision, map.MapSettings.Clipboard_XyPrecision);

                options.UtmZone = utmZone;

                var coordinateDisplayMode = map.CoordinatePanel?.SelectedItem?.CoordinateDisplayMode ?? CoordinateDisplayMode.GeodeticDecimal;

                foreach (var point in points)
                {
                    var coordinate = CoordinateHelper.Format(point,
                                                                coordinateDisplayMode/*coordinateDisplayMode ?? CoordinateDisplayMode.GeodeticDecimal*/,
                                                                options/*thousandSeparator: false, null, null, null, null*/);

                    lines.Add($"{coordinate.x}, {coordinate.y}");
                }

                await System.IO.File.WriteAllLinesAsync(file, lines);
            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    // ***************** Export As DXF ***********
    // *******************************************
    public static ILegendCommand CreateExportDrawingItemLayerAsDxf(MapViewModelBase map, DrawingItemLayer layer)
    {
        var resource = System.Windows.Application.Current?.FindResource("dxf");

        var geometry = resource as System.Windows.Media.Geometry;


        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_exportAsDxf))
        {
            PathMarkup = geometry!.ToString(CultureInfo.InvariantCulture),//IRI.Maptor.Presentation.Wpf.Assets.ShapeStrings.Others.json,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var file = await map.DialogService.ShowSaveFileDialogAsync(DataSourceKind.Dxf, null, layer.LayerName);

                if (string.IsNullOrWhiteSpace(file))
                    return;

                if (layer.Geometry.IsNullOrEmpty())
                    return;

                var geodeticGeometry = layer.Geometry.Project(SrsBases.GeodeticWgs84);

                var meanPoint = geodeticGeometry.GetMeanPoint();

                if (meanPoint is null)
                    return;

                var utmZone = MapProjects.FindUtmZone(meanPoint.X);

                var coordinateDisplayMode = map.CoordinatePanel?.SelectedItem?.CoordinateDisplayMode ?? CoordinateDisplayMode.GeodeticDecimal;

                var targetSrs = SrsBase.Create(coordinateDisplayMode, utmZone) ?? SrsBases.GeodeticWgs84;

                var targetGeometry = layer.Geometry.Project(targetSrs);

                await targetGeometry.SaveAsDxfAsync(file);
            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }



    public static ILegendCommand CreateExportDrawingItemLayerAsPng(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_exportAsPng))
        {
            PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.Image }.Data,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var fileName = await map.DialogService.ShowSaveFileDialogAsync("*.png|*.png", null, layer.LayerName);

                if (string.IsNullOrWhiteSpace(fileName))
                    return;

                var groundBoundingBox = layer.Geometry.GetBoundingBox().Expand(1.1);

                var currentScreenSize = WebMercatorUtility.ToScreenSize(map.NearestGoogleZoomLevel, groundBoundingBox);

                var mapScale = WebMercatorUtility.GetGoogleMapScale(map.NearestGoogleZoomLevel);

                await layer.SaveAsPng(fileName, groundBoundingBox, currentScreenSize.Width, currentScreenSize.Height, mapScale);
            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    // ***************** Exterior Ring ***********
    // *******************************************
    public static ILegendCommand CreateGetExteriorRingCommand(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_exteriorRing))
        {
            PathMarkup = IRI.Maptor.Presentation.Wpf.Assets.ShapeStrings.SegoePrint.exteriorRing,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var geometry = layer.Geometry.GetExteriorRing();

                if (geometry is null)
                    return;

                map.AddDrawingItem(geometry, $"{layer.LayerName}-ExteriorRing");
            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    // ***************** Envelope ****************
    // *******************************************
    public static ILegendCommand CreateGetEnvelopeCommand(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_envelope))
        {
            PathMarkup = IRI.Maptor.Presentation.Wpf.Assets.ShapeStrings.SegoePrint.envelope,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var geometry = layer.Geometry.GetEnvelope();

                if (geometry is null)
                    return;

                map.AddDrawingItem(geometry, $"{layer.LayerName}-Envelope");
            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    // ***************** Convex Hull *************
    // *******************************************
    public static ILegendCommand CreateGetConvexHullCommand(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_convexHull))
        {
            PathMarkup = IRI.Maptor.Presentation.Wpf.Assets.ShapeStrings.SegoePrint.convexHull,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var geometry = layer.Geometry.GetConvexHull();

                if (geometry is null)
                    return;

                map.AddDrawingItem(geometry, $"{layer.LayerName}-ConvexHull");
            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    // ***************** Boundary ****************
    // *******************************************
    public static ILegendCommand CreateGetBoundaryCommand(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_boundary))
        {
            PathMarkup = IRI.Maptor.Presentation.Wpf.Assets.ShapeStrings.SegoePrint.boundary,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var geometry = layer.Geometry.GetBoundary();
                map.AddDrawingItem(geometry, $"{layer.LayerName}-Boundary");
            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    // ***************** Break into geometries ***
    // *******************************************
    public static ILegendCommand CreateBreakIntoGeometriesCommand(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_breakIntoGeometries))
        {
            PathMarkup = IRI.Maptor.Presentation.Wpf.Assets.ShapeStrings.SegoePrint.extractGeometries,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var geometries = layer.Geometry.Split(clone: true);

                var counter = 0;

                foreach (var geo in geometries)
                {
                    map.AddDrawingItem(geo/*.AsGeometry()*/, $"{layer.LayerName} Geometry #{counter++}");
                }
            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    // ***************** Extract points **********
    // *******************************************
    public static ILegendCommand CreateBreakIntoPointsCommand(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_breakIntoPoints))
        {
            PathMarkup = IRI.Maptor.Presentation.Wpf.Assets.ShapeStrings.SegoePrint.extractPoints,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var pointCollection = Geometry<Point>.Create(layer.Geometry.GetAllPoints(), GeometryType.MultiPoint, layer.Geometry.Srid);

                map.AddDrawingItem(pointCollection, $"{layer.LayerName} Points");
            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    // ***************** Duplicate ***************
    // *******************************************
    public static ILegendCommand CreateCloneDrawingItemCommand(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand(nameof(Resources.cmd_drawingLegendItem_duplicateFeature))
        {
            PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.ContentCopy }.Data,
            Layer = layer,
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var cloned = layer.Geometry.Clone();

                map.AddDrawingItem(cloned, $"{layer.LayerName} cloned-{map.NearestGoogleZoomLevel}");

            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    // ***************** Simplify by Angle *******
    // *******************************************
    public static ILegendCommand CreateSimplifyByAngleCommand(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand()
        {
            PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.FlagTriangle }.Data,
            Layer = layer,
            ToolTipResourceKey = "ساده‌سازی روش زاویه",
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var simplified = layer.Geometry.Simplify(SimplificationType.CumulativeAngle, new SimplificationParameters() { AngleThreshold = 0.99, Retain3Points = true });

                map.AddDrawingItem(simplified, $"{layer.LayerName} simplified-{map.NearestGoogleZoomLevel}");

            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    // ***************** Simplify by Area ********
    // *******************************************
    public static ILegendCommand CreateSimplifyByAreaCommand(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand()
        {
            PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.FlagTriangle }.Data,
            Layer = layer,
            ToolTipResourceKey = "ساده‌سازی روش مساحت",
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var simplified = layer.Geometry.Simplify(SimplificationType.CumulativeTriangleRoutine, map.NearestGoogleZoomLevel, new SimplificationParameters() { Retain3Points = true });

                map.AddDrawingItem(simplified, $"{layer.LayerName} simplified-{map.NearestGoogleZoomLevel}");

            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    // ***************** Simplifications **********
    // *******************************************
    public static ILegendCommand CreateSimplifyByVWCommand(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand()
        {
            PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.FlagTriangle }.Data,
            Layer = layer,
            ToolTipResourceKey = "ساده‌سازی روش ویزوال",
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var simplified = layer.Geometry.Simplify(SimplificationType.VisvalingamWhyatt, map.NearestGoogleZoomLevel, new SimplificationParameters() { Retain3Points = true });

                map.AddDrawingItem(simplified, $"{layer.LayerName} simplified-VW-{map.NearestGoogleZoomLevel}");

            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    public static ILegendCommand CreateSimplifyByRDPCommand(MapViewModelBase map, DrawingItemLayer layer)
    {
        var result = new LegendCommand()
        {
            PathMarkup = new PackIconMaterial() { Kind = PackIconMaterialKind.FlagTriangle }.Data,
            Layer = layer,
            ToolTipResourceKey = "ساده‌سازی روش داگلاس",
        };

        result.Command = new RelayCommand(async param =>
        {
            try
            {
                var simplified = layer.Geometry.Simplify(SimplificationType.RamerDouglasPeucker, map.NearestGoogleZoomLevel, new SimplificationParameters() { Retain3Points = true });
                //VisualSimplification.sim layer.Geometry.Simplify()
                map.AddDrawingItem(simplified, $"{layer.LayerName} simplified-RDP-{map.NearestGoogleZoomLevel}");

            }
            catch (Exception ex)
            {
                await map.DialogService.ShowMessageAsync(ex.Message, null, param);
            }
        });

        return result;
    }

    #endregion


    #region Default Text Layer

    internal static List<Func<MapViewModelBase, DrawingItemLayer, ILegendCommand>> GetDefaultTextLayerCommands()
    {
        return new List<Func<MapViewModelBase, DrawingItemLayer, ILegendCommand>>()
        {
            (p,l) => CreateZoomToExtentCommandFunc(p,l),
            CreateRemoveDrawingItemLayer,
            CreateExportDrawingItemLayerAsGeoJson,
        };
    }

    #endregion
}
