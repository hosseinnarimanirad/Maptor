using System;
using System.Linq;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf.Models;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.Import;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Core.TileServices;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Presentation.Wpf.ViewModels.Dialogs;
using IRI.Maptor.Samples.Wpf.Gallery.Samples.FormatData;
using IRI.Maptor.Samples.Wpf.Gallery.Shell;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.OpenFile;

/// <summary>
/// Adds files to the map through the same commands an application's "Add data" button and drag and drop use:
/// <see cref="MapViewModelBase.AddDataFromFile(string, object)"/> works out the format from the file, and
/// <see cref="MapViewModelBase.AddData"/> takes the answers of the import options dialog (here: WGS 84, which is
/// what the built-in files are in). The panel lists what each new layer holds.
/// </summary>
public partial class OpenFileSample : UserControl
{
    // the sample town (104.47–104.34° W, 39.65–39.74° N) in Web Mercator
    internal static readonly BoundingBox TownExtent = new(-11_631_000, 4_814_000, -11_615_000, 4_830_000);

    private bool _initialized;

    public OpenFileSample()
    {
        InitializeComponent();
    }

    private MapViewModelBase? Presenter => DataContext as MapViewModelBase;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized)
            return; // Loaded fires again each time the gallery re-attaches this view

        _initialized = true;

        var presenter = new GalleryMapViewModel();

        presenter.InitializeSettings(ProxySettings.Default, BaseMapSettings.Default, new MapSettings { InitialExtent = TownExtent }, GeneralSettings.Default);

        await MapInitializationHelper.InitializeMapAsync(map, Window.GetWindow(this)!, presenter);

        DataContext = presenter;

        presenter.SelectedMapProvider = TileMapProviderFactory.GoogleRoadMap;

        status.Text = "Writing the sample town in every format…";

        formats.ItemsSource = await SampleTownFiles.WriteAllAsync();
        formats.SelectedIndex = 0;

        status.Text = $"Files in {SampleTownFiles.Folder}";
    }

    private async void OnAddBuiltIn(object sender, RoutedEventArgs e)
    {
        if (Presenter is not { } presenter || formats.SelectedItem is not SampleFileSet set)
            return;

        await AddAndDescribeAsync(presenter, async () =>
        {
            foreach (var path in set.Paths)
            {
                // a file that names its CRS goes straight in; for the others an application shows the import
                // options dialog, whose answer is what AddData takes
                if (ImportFormatDetector.CanAddWithoutOptions(set.Kind, path))
                    await presenter.AddDataFromFile(path, Window.GetWindow(this)!);
                else
                    await presenter.AddData(new ImportOptionsDialogResult(set.Kind, path, null, 4326, IsLongitudeFirst: true, UseFirstLineAsHeader: true, GeometryType.Point), Window.GetWindow(this)!);
            }
        });

        presenter.ZoomToExtent(TownExtent, isExactExtent: false, isNewExtent: true);
    }

    private async void OnOpenFile(object sender, RoutedEventArgs e)
    {
        if (Presenter is { } presenter)
            await AddAndDescribeAsync(presenter, () => presenter.AddDataFromFile(Window.GetWindow(this)!));
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        Presenter?.Clear((Predicate<IRI.Maptor.Presentation.Core.Layers.ILayer>)(l => l.CanUserDelete), remove: true);

        summary.Text = string.Empty;
    }

    private async Task AddAndDescribeAsync(MapViewModelBase presenter, System.Func<Task> add)
    {
        var before = presenter.AllNonGroupLayers.ToHashSet();

        await add();

        List<ILayer> added = presenter.AllNonGroupLayers.Where(l => !before.Contains(l)).ToList();

        summary.Text = added.Count == 0 ? "Nothing was added." : await LayerSummary.DescribeAsync(added);
    }
}
