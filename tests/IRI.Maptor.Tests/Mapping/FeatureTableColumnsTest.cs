using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Tests.Common;

using Xunit;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The attribute table must show its columns whenever a table is opened: the first one in a closed card (as the
/// applications host it), the first one after every table was closed, and when the tab changes. Real views in a
/// window off the screen, made-up features.
/// </summary>
[Collection(WpfCollection.Name)]
public class FeatureTableColumnsTest
{
    private static SelectedLayer CreateTable(params string[] fieldNames)
    {
        var row = Geometry<Point>.Create(1, 1, SridHelper.WebMercator).AsFeature();

        row.Attributes = fieldNames.ToDictionary(n => n, n => (object)"a");

        var layer = new VectorLayer(string.Join("-", fieldNames), new MemoryDataSource(new[] { row }, resetIds: false), VisualParameters.CreateNew(1),
                                    LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.GdiPlus,
                                    IRI.Maptor.Presentation.Core.Models.ScaleInterval.All);

        return new SelectedLayer(null!, layer, Field.FromDictionary(row.Attributes))
        {
            Features = new ObservableCollection<Feature<Point>>([row]),
        };
    }

    private static void Pump(DispatcherObject target) => target.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
                yield return match;

            foreach (var deeper in Descendants<T>(child))
                yield return deeper;
        }
    }

    private static int ColumnCount(DependencyObject root) => Descendants<DataGrid>(root).Single(g => g.Name == "grid").Columns.Count;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Columns_AreShown_ForTheFirstTable_AfterAllWereClosed_AndOnTabChange(bool openCardBeforeTable)
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            if (!Application.Current.Resources.Contains("iranSans"))
                Application.Current.Resources["iranSans"] = new FontFamily("Segoe UI");

            _ = Dispatcher.CurrentDispatcher;

            var model = new FakeMap();

            var control = new FeatureTabControl { ShowTabStrip = false, Visibility = Visibility.Collapsed };

            // as the applications host it: in a card that is closed until the first table is opened
            var card = new Expander { Content = control, IsExpanded = false, DataContext = model };

            var window = new Window
            {
                Content = card,
                Width = 600,
                Height = 300,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -10000,
                Top = -10000,
                ShowInTaskbar = false,
                ShowActivated = false,
            };

            try
            {
                window.Show();

                Pump(window);

                void Open(SelectedLayer? table)
                {
                    if (openCardBeforeTable)
                    {
                        card.IsExpanded = true;
                        control.Visibility = Visibility.Visible;
                        model.CurrentLayer = table;
                    }
                    else
                    {
                        model.CurrentLayer = table;
                        card.IsExpanded = true;
                        control.Visibility = Visibility.Visible;
                    }

                    Pump(window);
                }

                Open(CreateTable("name"));

                Assert.Equal(1, ColumnCount(control));

                // another tab
                Open(CreateTable("name", "kind"));

                Assert.Equal(2, ColumnCount(control));

                // every table closed, then one opened again
                model.CurrentLayer = null;
                card.IsExpanded = false;
                control.Visibility = Visibility.Collapsed;

                Pump(window);

                Open(CreateTable("name", "kind", "owner"));

                Assert.Equal(3, ColumnCount(control));
            }
            finally
            {
                window.Close();
            }
        });
    }

    /// <summary>What FeatureTabControl binds to on the map view model: the chosen table.</summary>
    private sealed class FakeMap : INotifyPropertyChanged
    {
        private SelectedLayer? _currentLayer;
        public SelectedLayer? CurrentLayer
        {
            get => _currentLayer;
            set
            {
                _currentLayer = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentLayer)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
