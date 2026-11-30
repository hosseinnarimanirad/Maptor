using System;
using System.Linq;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf.Models;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.FormatData;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.OpenFile;
using IRI.Maptor.Samples.Wpf.Gallery.Shell;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.Rasters;

/// <summary>
/// Raster layers from files: an elevation grid drawn as a shaded picture (<see cref="MapViewModelBase.AddElevationGrid"/>),
/// an MBTiles tile set and an image with a world file, each through the map's own command.
/// </summary>
public partial class RastersSample : UserControl
{
    private bool _initialized;

    public RastersSample()
    {
        InitializeComponent();
    }

    private MapViewModelBase? Presenter => DataContext as MapViewModelBase;

    private Window Owner => Window.GetWindow(this)!;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized)
            return; // Loaded fires again each time the gallery re-attaches this view

        _initialized = true;

        var presenter = new GalleryMapViewModel();

        presenter.InitializeSettings(ProxySettings.Default, BaseMapSettings.Default, new MapSettings { InitialExtent = OpenFileSample.TownExtent }, GeneralSettings.Default);

        await MapInitializationHelper.InitializeMapAsync(map, Owner, presenter);

        DataContext = presenter;

        presenter.SelectedMapProvider = TileMapProviderFactory.GoogleRoadMap;
    }

    private async void OnBuiltInGrid(object sender, RoutedEventArgs e)
    {
        if (Presenter is not { } presenter)
            return;

        Directory.CreateDirectory(SampleTownFiles.Folder);

        var path = Path.Combine(SampleTownFiles.Folder, "elevation.asc");

        await File.WriteAllTextAsync(path, SampleTownData.ElevationGridText());

        // an Esri ASCII grid names no CRS: the caller says which (the import options dialog asks the user)
        await presenter.AddElevationGrid(path, SridHelper.GeodeticWGS84);

        presenter.ZoomToExtent(OpenFileSample.TownExtent, isExactExtent: false, isNewExtent: true);

        status.Text = "Lowest green, highest white, lit from the north-west; the top-left corner has no data.";
    }

    private async void OnOpenGrid(object sender, RoutedEventArgs e)
    {
        if (Presenter is { } presenter)
            await presenter.AddDataFromFile(Owner);
    }

    private async void OnOpenMbTiles(object sender, RoutedEventArgs e)
    {
        if (Presenter is { } presenter)
            await presenter.AddMBTiles(Owner);
    }

    private async void OnOpenWorldfile(object sender, RoutedEventArgs e)
    {
        if (Presenter is { } presenter)
            await presenter.AddWgs84Worldfile(Owner);
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        Presenter?.Clear((Predicate<IRI.Maptor.Presentation.Core.Layers.ILayer>)(l => l.CanUserDelete), remove: true);

        status.Text = string.Empty;
    }
}
