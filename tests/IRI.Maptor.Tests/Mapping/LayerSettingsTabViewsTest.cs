using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Controls.LayerSettings;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;
using IRI.Maptor.Tests.Common;

using Xunit;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The views of Layer Settings › Geometry and › Track Changes in a real (off-screen) window: they load, hand the
/// selected rows of their lists to the view models, take the view model's choice of a row, and keep up when
/// the list is replaced. Made-up features.
/// </summary>
[Collection(WpfCollection.Name)]
public class LayerSettingsTabViewsTest
{
    private const int WebMercator = SridHelper.WebMercator;

    private static VectorLayer Layer(MemoryDataSource source)
        => new("layer", source, VisualParameters.CreateNew(1),
               LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.GdiPlus,
               IRI.Maptor.Presentation.Core.Models.ScaleInterval.All);

    private static Window Show(UserControl view)
    {
        var window = new Window
        {
            Content = view,
            Width = 700,
            Height = 500,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = -10000,
            ShowInTaskbar = false,
            ShowActivated = false,
        };

        window.Show();

        return window;
    }

    private static void Pump(Window window) => window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    // lets the window work until the job is done (the tab's jobs come back to this thread)
    private static void Wait(Window window, Task job)
    {
        var limit = DateTime.UtcNow.AddSeconds(30);

        while (!job.IsCompleted)
        {
            Assert.True(DateTime.UtcNow < limit, "the job did not end");

            Pump(window);

            Thread.Sleep(5);
        }

        job.GetAwaiter().GetResult();

        Pump(window);
    }

    private static Feature<Point> NanPoint(string name)
        => new(Geometry<Point>.Create(new List<Point> { new(double.NaN, 5) }, GeometryType.Point, WebMercator),
               new Dictionary<string, object> { ["name"] = name }) { LabelAttribute = "name" };

    [Fact]
    public void GeometryView_HandsOverSeveralRows_AndTakesTheViewModelsChoice()
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            // as on the application's UI thread: what follows an await comes back to this thread
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

            var source = new MemoryDataSource(new List<Feature<Point>> { NanPoint("a"), NanPoint("b"), NanPoint("c") });

            var tab = new LayerSettings_GeometryViewModel(Layer(source), canEditGeometry: true);

            Window? window = null;

            try
            {
                var view = new LayerSettings_GeometryView { DataContext = tab };

                window = Show(view);

                Pump(window);

                var grid = (DataGrid)view.FindName("problemsGrid");

                Assert.Equal(Visibility.Collapsed, grid.Visibility);

                Wait(window, tab.CheckAsync());

                Assert.False(tab.IsBusy);
                Assert.Equal(Visibility.Visible, grid.Visibility);
                Assert.Equal(3, grid.Items.Count);
                Assert.Equal(4, grid.ContextMenu.Items.Count);

                // two rows selected in the list
                grid.SelectedItems.Add(tab.Problems[0]);
                grid.SelectedItems.Add(tab.Problems[2]);

                Pump(window);

                Assert.Equal(new[] { tab.Problems[0], tab.Problems[2] }, tab.SelectedProblems);
                Assert.Null(tab.SelectedProblem);
                Assert.True(tab.DeleteSelectedCommand.CanExecute(null));

                // the view model picks one row: the list selects it alone
                tab.SelectedProblem = tab.Problems[1];

                Pump(window);

                Assert.Same(tab.Problems[1], grid.SelectedItem);
                Assert.Single(grid.SelectedItems);

                // deleting the selected row runs as a job and ends with a new check
                Wait(window, tab.DeleteSelectedAsync());

                Assert.False(tab.IsBusy);
                Assert.Equal(2, grid.Items.Count);
                Assert.Equal(1, source.NumberOfDeletedFeatures);
            }
            finally
            {
                // the host's thread serves other tests: nothing of theirs may come back through this one's dispatcher
                SynchronizationContext.SetSynchronizationContext(null);

                window?.Close();
            }
        });
    }

    [Fact]
    public void TrackChangesView_KeepsUp_WhenTheListIsReplaced()
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            _ = Dispatcher.CurrentDispatcher;

            var features = Enumerable.Range(1, 300).Select(i =>
            {
                var feature = Geometry<Point>.Create(i, i, WebMercator).AsFeature();

                feature.Id = i;

                feature.Attributes = new Dictionary<string, object> { ["name"] = "p" + i };

                return feature;
            }).ToList();

            var source = new MemoryDataSource(features, resetIds: false);

            var tab = new LayerSettings_TrackChangesViewModel(Layer(source));

            Window? window = null;

            try
            {
                var view = new LayerSettings_TrackChangesView { DataContext = tab };

                window = Show(view);

                Pump(window);

                var grid = (DataGrid)view.FindName("changesGrid");

                Assert.Equal(4, grid.ContextMenu.Items.Count);

                // many changes in one burst: the tab replaces its list, and the grid follows
                foreach (var feature in features)
                    source.Remove(feature);

                Pump(window);

                Assert.Equal(300, grid.Items.Count);

                grid.SelectedItems.Add(tab.Changes[0]);
                grid.SelectedItems.Add(tab.Changes[1]);

                Pump(window);

                Assert.Equal(2, tab.SelectedRows.Count);

                // the Deleted chip off: no rows, and nothing stays selected
                tab.ShowDeleted = false;

                Pump(window);

                Assert.Equal(0, grid.Items.Count);
                Assert.Empty(tab.SelectedRows);
                Assert.True(tab.IsFilterEmpty);

                tab.ShowDeleted = true;

                Pump(window);

                Assert.Equal(300, grid.Items.Count);
            }
            finally
            {
                window?.Close();
            }
        });
    }
}
