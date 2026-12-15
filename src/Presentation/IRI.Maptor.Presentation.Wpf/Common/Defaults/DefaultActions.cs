using System;
using System.Linq;
using System.Windows;
using System.Collections.Generic;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.SpatialReferenceSystem;

using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Presentation.Wpf.ViewModels.Symbology;
using IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Services;
using System.Threading.Tasks;
using IRI.Maptor.Presentation.Core.Layers;

namespace IRI.Maptor.Presentation.Wpf.Defaults;

public static class DefaultActions
{

    public static Action<IRI.Maptor.Core.Common.Primitives.Point> GetDefaultGoToAction(Window ownerWindow, MapViewModelBase mapPresenter)
    {
        var result = new Action<IRI.Maptor.Core.Common.Primitives.Point>((IRI.Maptor.Core.Common.Primitives.Point webMercatorPoint) =>
        {
            var gotoPresenter = GoToViewModel.Create(mapPresenter);

            // open in the system the coordinate panel shows, which is the one the user reads in
            if (mapPresenter.CoordinatePanel?.SelectedItem is { } panelSystem)
                gotoPresenter.SelectSystem(panelSystem.CoordinateDisplayMode);

            // prime every tab with the map centre before the window shows, so the first frame
            // already reads the current position
            gotoPresenter.SetWebMercatorPoint(webMercatorPoint);

            var gotoView = new IRI.Maptor.Presentation.Wpf.Controls.GoToMetroWindow(gotoPresenter);

            gotoView.Owner = ownerWindow;
            gotoView.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            gotoView.Show();
        });

        return result;
    }


    /// <summary>
    /// Opens the MGRS panel. Separate from the Go To window because an MGRS reference names a
    /// region rather than a position, so the panel zooms to an extent instead of panning to a
    /// point, and it takes no starting position.
    /// </summary>
    public static Action GetDefaultMgrsGoToAction(Window ownerWindow, MapViewModelBase mapPresenter)
    {
        return new Action(() =>
        {
            var presenter = MgrsGoToViewModel.Create(mapPresenter);

            var view = new IRI.Maptor.Presentation.Wpf.Controls.MgrsGoToMetroWindow(presenter);

            view.Owner = ownerWindow;
            view.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            view.Show();
        });
    }


    public static void GetDefaultShowSymbologyView(Window ownerWindow, ILayer layer, MapViewModelBase viewModel)
    {
        if (layer is not SymbolizableLayer symbolizable)
            return;

        // an SLD-styled layer has rules, filters and styles the simple dialog cannot show: go to the SLD editor
        if (symbolizable.SourceSld is not null)
        {
            ShowSldEditorView(ownerWindow, layer, viewModel);
            return;
        }

        var view = new IRI.Maptor.Presentation.Wpf.Controls.Symbology.SymbologyView();

        var presenter = new SymbologyViewModel();

        presenter.Symbology = symbolizable.GetMainOrDefaultSymbology().Clone();

        presenter.LayerName = layer.LayerName;

        presenter.GeometryType = symbolizable.SpatialModelMode;

        presenter.RequestCloseAction = view.Close;

        presenter.ShowAdvancedOption = true;

        presenter.RequestShowAdvancedAction = () =>
        {
            view.Close();

            ShowSldEditorView(ownerWindow, layer, viewModel);
        };

        presenter.ShowResetOption = symbolizable.CanResetSymbology;

        presenter.IsUserModified = symbolizable.IsSymbologyUserModified;

        presenter.RequestResetAction = () =>
        {
            if (!symbolizable.ResetSymbologyToDefault())
                return;

            // re-seed the dialog fields from the restored symbology
            presenter.Symbology = symbolizable.GetMainOrDefaultSymbology().Clone();

            presenter.IsUserModified = false;

            viewModel.Refresh(false);
        };

        presenter.RequestApplyAction = p =>
        {
            var param = symbolizable.GetMainOrDefaultSymbology();

            param.Fill = p.Symbology.Fill;
            param.Stroke = p.Symbology.Stroke;
            param.StrokeThickness = p.Symbology.StrokeThickness;

            // changed in place: the legend (and the Symbology tab behind this dialog) must be rebuilt
            symbolizable.RaiseSymbologyChanged();

            symbolizable.IsSymbologyUserModified = true;

            if (layer is DrawingItemLayer drawingItemLayer)
            {
                //update symbology
                if (layer.IsSelectedInToc)
                    drawingItemLayer.RequestHighlightGeometry?.Invoke(drawingItemLayer);
            }

            view.Close();

            //in order to update the symbology for the layer on the map after dialog was closed
            viewModel.ClearLayer(layer, remove: true, forceRemove: true, keepEmptyParentGroup: true);

            viewModel.AddLayer(layer);
        };

        view.DataContext = presenter;
        view.Owner = ownerWindow;
        view.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        view.Show();
    }

    /// <summary>
    /// Opens the full SLD editor for a layer, seeded with its current symbology
    /// (the pristine <see cref="SymbolizableLayer.SourceSld"/> when the layer was styled
    /// from an SLD, otherwise the <see cref="SymbolizableLayer.GetSld"/> reconstruction).
    /// Apply/OK pushes the edited SLD back onto the layer and repaints the map. When the SLD holds
    /// several styles, the editor works on the layer's active style and keeps the others unchanged.
    /// </summary>
    public static void ShowSldEditorView(Window ownerWindow, ILayer layer, MapViewModelBase viewModel)
    {
        if (layer is not SymbolizableLayer symbolizable)
            return;

        var fields = symbolizable.GetFields();

        var fieldNames = fields?
            .Select(f => f.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToList();

        var presenter = SldEditorViewModel.Create(
            layer.LayerName,
            symbolizable.SourceSld ?? symbolizable.GetSld(),
            fieldNames,
            symbolizable.SpatialModelMode,
            fields,
            symbolizable.ActiveStyleName);

        // the generator's "values in the layer": only when the layer holds all its features (not Live)
        presenter.ValuesProvider = SldRuleGeneratorViewModel.ValuesProviderFor(layer);

        var view = new IRI.Maptor.Presentation.Wpf.Controls.Symbology.Sld.SldEditorWindow(presenter)
        {
            Owner = ownerWindow,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };

        presenter.RequestApplyAction = p =>
        {
            var sld = p.ToStyledLayerDescriptor();

            // keep drawing the edited style (its name may have been changed in the style panel)
            symbolizable.ApplySld(sld, p.StyleName);

            symbolizable.IsSymbologyUserModified = true;

            if (layer is DrawingItemLayer drawingItemLayer && layer.IsSelectedInToc)
                drawingItemLayer.RequestHighlightGeometry?.Invoke(drawingItemLayer);

            // same repaint path the project-file override replay uses after ReplaceSymbolizers
            viewModel.Refresh(false);
        };

        presenter.ShowResetOption = symbolizable.CanResetSymbology;

        presenter.RequestResetToDefaultAction = () =>
        {
            if (!symbolizable.ResetSymbologyToDefault())
                return;

            // re-seed the editor from the restored symbology
            presenter.TargetStyleName = symbolizable.ActiveStyleName;
            presenter.FromStyledLayerDescriptor(symbolizable.SourceSld ?? symbolizable.GetSld());
            presenter.RefreshPreview();
            presenter.SelectedRule = presenter.Rules.FirstOrDefault();

            viewModel.Refresh(false);
        };

        // the scale range's "Map now" line: follows the map while the window is open
        void updateMapScale()
        {
            var center = MapProjects.WebMercatorToGeodeticWgs84(viewModel.CurrentExtent.Center);

            presenter.MapScale.Update(viewModel.MapScale, center?.Y ?? 0);
        }

        EventHandler<double> onZoomChanged = (_, _) => updateMapScale();

        viewModel.OnZoomChanged += onZoomChanged;
        view.Activated += (_, _) => updateMapScale();   // a pan changes the latitude without a zoom
        view.Closed += (_, _) => viewModel.OnZoomChanged -= onZoomChanged;

        updateMapScale();

        view.Show();
    }

    // one Layer Settings window per layer: asking again brings the open one to the front
    private static readonly Dictionary<ILayer, Window> _openLayerSettings = new();

    /// <summary>
    /// Opens Layer Settings for <paramref name="layer"/>. Modeless (since 2026-11-08): the map stays usable, so the
    /// Geometry tab can show a feature on it and the user can pan or edit while the window is open.
    /// </summary>
    public static Task GetDefaultShowLayerSettingsView(IDialogService dialogService, Window ownerWindow, ILayer layer, MapViewModelBase viewModel)
    {
        if (_openLayerSettings.TryGetValue(layer, out var openView))
        {
            if (openView.WindowState == WindowState.Minimized)
                openView.WindowState = WindowState.Normal;

            openView.Activate();

            return Task.CompletedTask;
        }

        var view = new IRI.Maptor.Presentation.Wpf.Controls.Dialogs.LayerSettingsDialogView();

        LayerSettings_VectorExportViewModel exportViewModel = new LayerSettings_VectorExportViewModel(viewModel, layer as VectorLayer)
        {
            // in the case of webapi setting it to layer.DataSource.DataSourceKind is not good
            //SelectedDataSourceKind = /*layer.DataSource?.DataSourceKind ??*/ DataSourceKind.Shapefile
        };

        LayerSettings_StatisticsViewModel statisticsViewModel = new LayerSettings_StatisticsViewModel(layer as VectorLayer);

        // the quick and SLD editors open over the settings dialog (it is modal), not over the main window
        var symbologyViewModel = new LayerSettings_SymbologyViewModel(layer as SymbolizableLayer)
        {
            RequestQuickEdit = () => GetDefaultShowSymbologyView(view, layer, viewModel),
            RequestAdvancedEdit = () => ShowSldEditorView(view, layer, viewModel),
        };

        // vector layers only; selecting a problem shows the feature on the map behind the (modeless) window
        LayerSettings_GeometryViewModel? geometryViewModel = layer is VectorLayer vectorLayer
            ? new LayerSettings_GeometryViewModel(vectorLayer, viewModel.CanEditGeometry)
            {
                RequestShowOnMap = viewModel.ShowFeatureOnMapAsync,
                RequestShowManyOnMap = viewModel.ShowFeaturesOnMapAsync,
                RequestShowInAttributeTable = features => viewModel.ShowInAttributeTableAsync(vectorLayer, features),
                RequestClearHighlight = viewModel.ClearFeatureHighlight,
                RequestRefreshMap = () => viewModel.Refresh(isNewExtent: true),
                RequestSaveAsync = () => viewModel.SaveLayerChangesAsync(layer),
                RequestConfirmAsync = async question => await dialogService.ShowYesNoDialogAsync(question, view) == true,
            }
            : null;

        // layers with an editable source only; it follows the source, so it needs no telling about edits made elsewhere
        LayerSettings_TrackChangesViewModel? trackChangesViewModel = layer is VectorLayer { DataSource: IRI.Maptor.Core.Persistence.Abstractions.IEditableVectorDataSource } editableLayer
            ? new LayerSettings_TrackChangesViewModel(editableLayer)
            {
                RequestShowOnMap = viewModel.ShowFeatureOnMapAsync,
                RequestShowManyOnMap = viewModel.ShowFeaturesOnMapAsync,
                // the window the attribute table opens for a changed row ("View changes")
                RequestViewChanges = feature => viewModel.RequestShowFeatureChangesDialog?.Invoke(feature, editableLayer.GetFields()),
                RequestShowInAttributeTable = features => viewModel.ShowInAttributeTableAsync(editableLayer, features),
                RequestClearHighlight = viewModel.ClearFeatureHighlight,
                RequestRefreshMap = () => viewModel.Refresh(isNewExtent: true),
                RequestSaveAsync = () => viewModel.SaveLayerChangesAsync(layer),
                RequestConfirmAsync = async question => await dialogService.ShowYesNoDialogAsync(question, view) == true,
            }
            : null;

        // layers with an editable source only; the source is a layer of the map, so a file is opened with the map's
        // own commands (over this window) and becomes the source. The layers inside groups count too: a
        // geodatabase's layers are added as one group
        LayerSettings_ImportViewModel? importViewModel = layer is VectorLayer { DataSource: IRI.Maptor.Core.Persistence.Abstractions.IEditableVectorDataSource } importLayer
            ? new LayerSettings_ImportViewModel(importLayer, () => viewModel.GetAllVectorLayers(viewModel.Layers))
            {
                RequestAddFileAsync = () => viewModel.AddDataFromFile(view),
                RequestAddFolderAsync = () => viewModel.AddFileGeodatabase(view),
                RequestShowOnMap = viewModel.ShowFeatureOnMapAsync,
                RequestShowManyOnMap = viewModel.ShowFeaturesOnMapAsync,
                RequestClearHighlight = viewModel.ClearFeatureHighlight,
                RequestRefreshMap = () => viewModel.Refresh(isNewExtent: true),
                RequestSaveAsync = () => viewModel.SaveLayerChangesAsync(layer),
            }
            : null;

        // a layer added or removed on the map while the window was in the background
        if (importViewModel is not null)
            view.Activated += (_, _) => importViewModel.RefreshSources();

        LayerSettingsViewModel layerSettingsViewModel = new LayerSettingsViewModel(layer, exportViewModel, statisticsViewModel)
        {
            Symbology = symbologyViewModel,
            Geometry = geometryViewModel,
            TrackChanges = trackChangesViewModel,
            Import = importViewModel,
        };

        view.DataContext = layerSettingsViewModel;

        if (ownerWindow is not null)
        {
            view.Owner = ownerWindow;
            view.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }

        view.Closed += (_, _) =>
        {
            _openLayerSettings.Remove(layer);

            // a job still running (a check, a fix of many features) stops with its window
            geometryViewModel?.Busy.Cancel();
            trackChangesViewModel?.Busy.Cancel();
            importViewModel?.Busy.Cancel();

            // leave no highlight behind from the tabs (other highlights are not touched)
            if (geometryViewModel?.HasHighlight == true || trackChangesViewModel?.HasHighlight == true || importViewModel?.HasHighlight == true)
                viewModel.ClearFeatureHighlight();
        };

        _openLayerSettings[layer] = view;

        view.Show();

        return Task.CompletedTask;
    }
}
