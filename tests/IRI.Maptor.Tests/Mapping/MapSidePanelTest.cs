using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Tests.Common;

using MahApps.Metro.IconPacks;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// MapSidePanel as a card (2026-11-10), the panel-close button, the panel splitters and the double-click reset.
/// Built and laid out off-screen, never shown.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapSidePanelTest
{
    [Fact]
    public void Panel_Builds_WithGhostCloseAndIconOnlyWhenSet()
    {
        WpfTestHost.Run(() =>
        {
            var panel = BuildPanel(out _);

            var icon = Assert.IsType<PackIconMaterial>(panel.FindName("headerIcon"));
            Assert.Equal(Visibility.Collapsed, icon.Visibility);

            panel.IconKind = PackIconMaterialKind.TransmissionTower;
            Assert.Equal(Visibility.Visible, icon.Visibility);
            Assert.Equal(PackIconMaterialKind.TransmissionTower, icon.Kind);

            panel.IconKind = PackIconMaterialKind.None;
            Assert.Equal(Visibility.Collapsed, icon.Visibility);
        });
    }

    /// <summary>
    /// The hosted view is the panel's logical child, so it has the panel's DataContext at once, even while the panel
    /// is closed and was never laid out (2026-11-11: an app's map extent panel showed NaN, its view had no data).
    /// </summary>
    [Fact]
    public void PanelContent_IsALogicalChild_AndInheritsTheDataContext()
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            var content = new Border();
            var panel = new MapSidePanel { IsOpen = false, PanelContent = content };

            Assert.Same(panel, LogicalTreeHelper.GetParent(content));

            var data = new object();
            panel.DataContext = data;
            Assert.Same(data, content.DataContext);

            var other = new Border();
            panel.PanelContent = other;
            Assert.Null(LogicalTreeHelper.GetParent(content));
            Assert.Same(panel, LogicalTreeHelper.GetParent(other));
        });
    }

    /// <summary>Every tool panel opens at one width (2026-11-11; they used to carry their flyout widths, 350-900).</summary>
    [Fact]
    public void Panel_DefaultWidth_IsTheSharedOne()
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            Assert.Equal(480, MapSidePanel.DefaultPreferredWidth);
            Assert.Equal(MapSidePanel.DefaultPreferredWidth, new MapSidePanel().PreferredWidth);
        });
    }

    [Fact]
    public void Panel_DoubleClickOnEdge_GoesBackToPreferredWidth()
    {
        WpfTestHost.Run(() =>
        {
            var panel = BuildPanel(out var host);

            Assert.Equal(400, panel.Width);

            var thumb = Assert.IsType<Thumb>(panel.FindName("resizeThumb"));

            // dragging towards the map (negative in the panel's own coordinates) widens it
            thumb.RaiseEvent(new DragDeltaEventArgs(-60, 0) { RoutedEvent = Thumb.DragDeltaEvent });
            Assert.Equal(460, panel.Width);

            thumb.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent });
            Assert.Equal(400, panel.Width);

            // closing and reopening still keeps a dragged width
            thumb.RaiseEvent(new DragDeltaEventArgs(-30, 0) { RoutedEvent = Thumb.DragDeltaEvent });
            panel.IsOpen = false;
            panel.IsOpen = true;
            Assert.Equal(430, panel.Width);
        });
    }

    [Fact]
    public void PanelStyles_Build()
    {
        WpfTestHost.Run(() =>
        {
            var styles = LoadStyles();

            var host = new StackPanel();
            host.Resources.MergedDictionaries.Add(styles);

            var close = new Button { Style = (Style)styles["IRI.Maptor.Styles.Button.PanelClose"] };
            var vertical = new GridSplitter { Style = (Style)styles["IRI.Maptor.Styles.GridSplitter.Panel.Vertical"], Height = 100 };
            var horizontal = new GridSplitter { Style = (Style)styles["IRI.Maptor.Styles.GridSplitter.Panel.Horizontal"] };

            host.Children.Add(close);
            host.Children.Add(vertical);
            host.Children.Add(horizontal);
            Layout(host, 300, 300);

            Assert.True(close.ApplyTemplate() || close.Template is not null);
            Assert.NotNull(vertical.Template.FindName("handle", vertical));
            Assert.NotNull(horizontal.Template.FindName("handle", horizontal));
            Assert.Equal(GridResizeDirection.Columns, vertical.ResizeDirection);
            Assert.Equal(GridResizeDirection.Rows, horizontal.ResizeDirection);
            Assert.NotNull(close.ToolTip);
        });
    }

    [Fact]
    public void GridSplitterReset_ResetsPreviousColumnAndNextRow_WithinLimits()
    {
        WpfTestHost.Run(() =>
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250), MinWidth = 300, MaxWidth = 500 });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.RowDefinitions.Add(new RowDefinition());
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(90) });

            var columns = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };
            Grid.SetColumn(columns, 1);
            GridSplitterReset.SetLength(columns, 400);

            var rows = new GridSplitter { ResizeDirection = GridResizeDirection.Rows };
            Grid.SetRow(rows, 1);
            GridSplitterReset.SetLength(rows, 260);
            GridSplitterReset.SetSide(rows, GridSplitterResetSide.Next);

            var unset = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };
            Grid.SetColumn(unset, 1);

            grid.Children.Add(columns);
            grid.Children.Add(rows);
            grid.Children.Add(unset);

            Assert.True(GridSplitterReset.Reset(columns));
            Assert.Equal(400, grid.ColumnDefinitions[0].Width.Value);

            Assert.True(GridSplitterReset.Reset(rows));
            Assert.Equal(260, grid.RowDefinitions[2].Height.Value);

            // clamped to the column's MaxWidth
            GridSplitterReset.SetLength(columns, 900);
            Assert.True(GridSplitterReset.Reset(columns));
            Assert.Equal(500, grid.ColumnDefinitions[0].Width.Value);

            Assert.False(GridSplitterReset.Reset(unset));

            // the double-click itself
            grid.ColumnDefinitions[0].Width = new GridLength(320);
            GridSplitterReset.SetLength(columns, 400);
            columns.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent });
            Assert.Equal(400, grid.ColumnDefinitions[0].Width.Value);
        });
    }

    /// <summary>The drawings legend after its toolbar became a ghost-button band (2026-11-10) still builds.</summary>
    [Fact]
    public void DrawingLegendView_Builds()
    {
        WpfTestHost.Run(() =>
        {
            var styles = LoadStyles();
            Application.Current.Resources.MergedDictionaries.Add(styles);

            // converters, shapes (json/txt/shp glyphs) and iranSans come from the application, as in the apps
            Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Shapes/Others.xaml", UriKind.Absolute)
            });
            Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/IRI.Maptor.Converters.xaml", UriKind.Absolute)
            });
            Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/IRI.Maptor.Fonts.xaml", UriKind.Absolute)
            });

            var view = new MapDrawingLegendView();

            var host = new Grid { Width = 400, Height = 500 };
            host.Children.Add(view);
            Layout(host, 400, 500);

            Assert.NotNull(view.Content);
        });
    }

    [Fact]
    public void Panel_ShowsGuideCapOnlyWhenGuideSourceIsSet()
    {
        WpfTestHost.Run(() =>
        {
            var panel = BuildPanel(out var host);

            var cap = FindChild<GuideButton>(panel);
            Assert.NotNull(cap);
            Assert.Equal(Visibility.Collapsed, cap!.Visibility);

            panel.GuideSource = "/SomeApp;component/Guides/Tool";
            Layout(host, 1200, 700);

            Assert.Equal(Visibility.Visible, cap.Visibility);
            Assert.Equal("/SomeApp;component/Guides/Tool", cap.Source);
            Assert.Equal("Buffer zone", cap.Title);
        });
    }

    [Fact]
    public void GuidePages_AreLookedUpLikeResxSatellites()
    {
        Assert.Equal(
            new[] { "/A;component/G.fa-IR.xaml", "/A;component/G.fa.xaml", "/A;component/G.xaml" },
            GuideWindow.GetCandidatePaths("/A;component/G", new System.Globalization.CultureInfo("fa-IR")));

        Assert.Equal(
            new[] { "/A;component/G.fr.xaml", "/A;component/G.xaml" },
            GuideWindow.GetCandidatePaths("/A;component/G", new System.Globalization.CultureInfo("fr")));

        Assert.Equal(
            new[] { "/A;component/G.xaml" },
            GuideWindow.GetCandidatePaths("/A;component/G", System.Globalization.CultureInfo.InvariantCulture));
    }

    // Wheel scrolling (2026-12-05): the topology Rules panel did not scroll while the pointer was over its sections.

    /// <summary>A view's own scroll viewer never scrolls inside the panel (it gets all the height it wants), so the
    /// wheel over it scrolls the panel instead of being swallowed.</summary>
    [Fact]
    public void Wheel_OverANestedViewerThatCannotScroll_ScrollsThePanel()
    {
        WpfTestHost.Run(() =>
        {
            var section = new Border { Height = 2000 };
            var panel = BuildPanel(out _, new ScrollViewer { Content = section, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var outer = (ScrollViewer)panel.FindName("scrollViewer");

            Assert.True(outer.ScrollableHeight > 0);

            var args = Wheel(section, -120);
            outer.UpdateLayout();

            Assert.True(args.Handled);
            Assert.True(outer.VerticalOffset > 0);

            Wheel(section, 120);
            outer.UpdateLayout();
            Assert.Equal(0, outer.VerticalOffset);
        });
    }

    /// <summary>A grid with its own height scrolls itself while it can; at its end the wheel goes on to the panel.</summary>
    [Fact]
    public void Wheel_OverAScrollableList_ScrollsTheListUntilItsEnd_ThenThePanel()
    {
        WpfTestHost.Run(() =>
        {
            var rows = new Border { Height = 500 };
            var list = new ScrollViewer { Height = 100, Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var panel = BuildPanel(out _, new StackPanel { Children = { list, new Border { Height = 2000 } } });
            var outer = (ScrollViewer)panel.FindName("scrollViewer");

            Assert.True(list.ScrollableHeight > 0);

            // the list can still move down: the wheel is left to it
            Assert.False(Wheel(rows, -120).Handled);
            Assert.Equal(0, outer.VerticalOffset);

            list.ScrollToBottom();
            list.UpdateLayout();

            // at its end: the panel scrolls
            Assert.True(Wheel(rows, -120).Handled);
            outer.UpdateLayout();
            Assert.True(outer.VerticalOffset > 0);
        });
    }

    /// <summary>A panel that does not scroll its content gives the view its own height, so a long list scrolls (and
    /// virtualizes) by itself; the panel leaves the wheel alone.</summary>
    [Fact]
    public void ScrollsContentOff_GivesTheViewThePanelsHeight()
    {
        WpfTestHost.Run(() =>
        {
            var list = new ListBox { ItemsSource = Enumerable.Range(0, 500).ToList() };
            var panel = BuildPanel(out var host, list);
            panel.ScrollsContent = false;
            Layout(host, 1200, 700);

            var outer = (ScrollViewer)panel.FindName("scrollViewer");

            Assert.Equal(ScrollBarVisibility.Disabled, outer.VerticalScrollBarVisibility);
            Assert.True(list.ActualHeight < 700);

            Assert.False(Wheel(list, -120).Handled);

            panel.ScrollsContent = true;
            Assert.Equal(ScrollBarVisibility.Auto, outer.VerticalScrollBarVisibility);
        });
    }

    private static MouseWheelEventArgs Wheel(UIElement target, int delta)
    {
        var args = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, delta) { RoutedEvent = Mouse.PreviewMouseWheelEvent };

        target.RaiseEvent(args);

        return args;
    }

    private static T? FindChild<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);

            if (child is T match)
                return match;

            if (FindChild<T>(child) is T inner)
                return inner;
        }

        return null;
    }

    private static MapSidePanel BuildPanel(out Grid host, object? content = null)
    {
        var styles = LoadStyles();

        host = new Grid { Width = 1200, Height = 700 };
        host.Resources.MergedDictionaries.Add(styles);

        var panel = new MapSidePanel { Title = "Buffer zone", PreferredWidth = 400, IsOpen = true, PanelContent = content ?? new TextBlock { Text = "content" } };
        host.Children.Add(panel);

        Layout(host, 1200, 700);

        // Loaded does not fire off-screen; the panel measures its host from there
        typeof(MapSidePanel).GetMethod("AttachHost", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(panel, null);

        return panel;
    }

    private static ResourceDictionary LoadStyles()
    {
        var cache = typeof(SharedResourceDictionary)
            .GetField("_cache", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetValue(null) as System.Collections.IDictionary;

        lock (cache!)
            cache.Clear();

        WpfTestHost.EnsureMahAppsResources();

        return new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Styles/Controls.All.xaml", UriKind.Absolute)
        };
    }

    private static void Layout(FrameworkElement element, double width, double height)
    {
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
    }
}
