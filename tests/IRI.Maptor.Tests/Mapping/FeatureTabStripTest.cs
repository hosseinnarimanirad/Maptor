using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The tabs of the attribute tables can live apart from the tables (FeatureTabStrip in a card header,
/// FeatureTabControl.ShowTabStrip = false). Both must build, i.e. every StaticResource resolves, and the strip
/// must fit the 28 px header row (Size.Control.Default). Built and laid out off-screen, never shown; the view model is a stand-in.
/// </summary>
[Collection(WpfCollection.Name)]
public class FeatureTabStripTest
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Strip_ShowsOneTabPerTable_AndFitsACardHeader(bool useMultiRowTabs)
    {
        WpfTestHost.Run(() =>
        {
            EnsureMaptorResources();

            var model = new FakeMap("Towers", "Lines");

            var strip = new FeatureTabStrip { DataContext = model, UseMultiRowTabs = useMultiRowTabs, TrackBackground = Brushes.Transparent };

            Layout(strip, 600, 200);

            var tabs = Descendants<TabItem>(strip).ToList();

            Assert.Equal(2, tabs.Count);
            Assert.Same(model.SelectedLayers[0], model.CurrentLayer);
            Assert.True(strip.DesiredSize.Height > 0 && strip.DesiredSize.Height <= 28, $"strip height {strip.DesiredSize.Height}");

            tabs[1].IsSelected = true;

            Assert.Same(model.SelectedLayers[1], model.CurrentLayer);
        });
    }

    /// <summary>
    /// The attribute table's card: CardHeader.IsCompact makes the header row 24 px instead of 28, and the compact
    /// strip in it must not push it higher.
    /// </summary>
    [Theory]
    [InlineData(false, 28)]
    [InlineData(true, 24)]
    public void CompactStrip_InACompactCardHeader_KeepsTheRowAt24(bool isCompact, double expectedHeaderHeight)
    {
        WpfTestHost.Run(() =>
        {
            EnsureMaptorResources();

            var header = new DockPanel();
            header.Children.Add(new FeatureTabStrip { IsCompact = isCompact, TrackBackground = Brushes.Transparent });

            var card = new Expander
            {
                Style = (Style)Application.Current.FindResource("IRI.Maptor.Styles.Expander.Card"),
                ExpandDirection = ExpandDirection.Up,
                IsExpanded = true,
                Header = header,
                Content = new Border(),
                DataContext = new FakeMap("Towers", "Lines"),
            };

            IRI.Maptor.Presentation.Wpf.Helpers.CardHeader.SetIsCompact(card, isCompact);

            Layout(card, 800, 220);

            var toggle = (FrameworkElement)card.Template.FindName("headerToggle", card);
            var strip = Descendants<FeatureTabStrip>(card).Single();

            Assert.Equal(2, Descendants<TabItem>(strip).Count());
            Assert.InRange(toggle.ActualHeight, expectedHeaderHeight - 0.5, expectedHeaderHeight + 0.5);
        });
    }

    [Fact]
    public void Strip_NarrowerThanItsTabs_KeepsItsWidthAndScrolls()
    {
        WpfTestHost.Run(() =>
        {
            EnsureMaptorResources();

            var strip = new FeatureTabStrip { DataContext = new FakeMap(Enumerable.Range(1, 30).Select(i => $"Layer number {i}").ToArray()) };

            Layout(strip, 300, 200);

            Assert.True(strip.DesiredSize.Width <= 300, $"strip width {strip.DesiredSize.Width}");
            Assert.True(Descendants<ScrollViewer>(strip).First().ScrollableWidth > 0);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TabControl_ShowsTheTableOfTheChosenTab_WithOrWithoutItsOwnStrip(bool showTabStrip)
    {
        WpfTestHost.Run(() =>
        {
            EnsureMaptorResources();

            var model = new FakeMap("Towers", "Lines");

            var control = new FeatureTabControl { DataContext = model, ShowTabStrip = showTabStrip };

            Layout(control, 800, 220);

            var table = Descendants<FeatureTable>(control).Single();

            // with ShowTabStrip off no strip is built at all: a hidden one would still move CurrentLayer
            Assert.Equal(showTabStrip ? 1 : 0, Descendants<FeatureTabStrip>(control).Count());
            Assert.Same(model.CurrentLayer, table.DataContext);

            // without the strip the table gets the whole height
            if (!showTabStrip)
                Assert.Equal(220, table.ActualHeight, 1);
            else
                Assert.True(table.ActualHeight < 200);

            model.CurrentLayer = model.SelectedLayers[1];
            Layout(control, 800, 220);

            Assert.Same(model.SelectedLayers[1], Descendants<FeatureTable>(control).Single().DataContext);
        });
    }

    /// <summary>
    /// The map view model only removes a closed table from SelectedLayers; choosing the next one is left to the
    /// tabs. With the tabs in a card header and the table below, closing the current table must show its neighbour.
    /// </summary>
    [Fact]
    public void ClosingTheCurrentTable_ShowsItsNeighbour_WithTheStripInAHeader()
    {
        WpfTestHost.Run(() =>
        {
            EnsureMaptorResources();

            var model = new FakeMap("Towers", "Lines", "Posts");

            var strip = new FeatureTabStrip { DataContext = model };
            var control = new FeatureTabControl { DataContext = model, ShowTabStrip = false };

            Layout(strip, 600, 28);
            Layout(control, 800, 220);

            model.CurrentLayer = model.SelectedLayers[1];
            Layout(strip, 600, 28);

            model.SelectedLayers.RemoveAt(1);

            Layout(strip, 600, 28);
            Layout(control, 800, 220);

            Assert.NotNull(model.CurrentLayer);
            Assert.Contains(model.CurrentLayer, model.SelectedLayers);
            Assert.Same(model.CurrentLayer, Descendants<FeatureTable>(control).Single().DataContext);

            model.SelectedLayers.Clear();

            Layout(strip, 600, 28);
            Layout(control, 800, 220);

            Assert.Null(model.CurrentLayer);
            Assert.DoesNotContain(Descendants<FeatureTable>(control), t => IsShown(t, control));
        });
    }

    [Fact]
    public void TabControl_WithNoTableOpen_BuildsNoTable()
    {
        WpfTestHost.Run(() =>
        {
            EnsureMaptorResources();

            var control = new FeatureTabControl { DataContext = new FakeMap(), ShowTabStrip = false };

            Layout(control, 800, 220);

            Assert.DoesNotContain(Descendants<FeatureTable>(control), t => IsShown(t, control));
        });
    }

    private static void EnsureMaptorResources()
    {
        WpfTestHost.EnsureMahAppsResources();

        var resources = Application.Current.Resources;

        if (resources.Contains("IRI.Maptor.Styles.TabItem"))
            return;

        resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Maptor.All.xaml", UriKind.Absolute)
        });
    }

    private static void Layout(FrameworkElement element, double width, double height)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
    }

    // nothing between the element and the root is collapsed or hidden (IsVisible needs a window)
    private static bool IsShown(DependencyObject element, DependencyObject root)
    {
        for (var current = element; current is not null && current != root; current = VisualTreeHelper.GetParent(current))
        {
            if (current is UIElement { Visibility: not Visibility.Visible })
                return false;
        }

        return true;
    }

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

    /// <summary>What the two controls bind to on the map view model: the open tables and the chosen one.</summary>
    private sealed class FakeMap : INotifyPropertyChanged
    {
        public FakeMap(params string[] layerNames)
        {
            SelectedLayers = new ObservableCollection<FakeTable>(layerNames.Select(n => new FakeTable(n)));

            // as the map view model does: the table it opens becomes the current one
            _currentLayer = SelectedLayers.FirstOrDefault();
        }

        public ObservableCollection<FakeTable> SelectedLayers { get; }

        private FakeTable? _currentLayer;
        public FakeTable? CurrentLayer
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

    private sealed class FakeTable
    {
        public FakeTable(string layerName) => LayerName = layerName;

        public string LayerName { get; }

        public List<int> Features { get; } = new() { 1, 2, 3 };
    }
}
