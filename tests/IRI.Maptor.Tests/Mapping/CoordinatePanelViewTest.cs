using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.ViewModels.Map;
using IRI.Maptor.Tests.Common;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The coordinate panel's list of coordinate systems: a button with the name of the system in use
/// opens it above the panel, and a row picked there becomes the system in use.
/// </summary>
/// <remarks>
/// The panel is shown in a real window off the screen, without the MahApps styles: the panel must
/// load in a host that has not merged them.
/// </remarks>
[Collection(WpfCollection.Name)]
public class CoordinatePanelViewTest
{
    private static void Pump(DispatcherObject target) => target.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static void WithPanel(Action<CoordinatePanelView, CoordinatePanelViewModel, ToggleButton, Popup> body)
    {
        WpfTestHost.Run(() =>
        {
            var presenter = new CoordinatePanelViewModel();

            var panel = new CoordinatePanelView { DataContext = presenter };

            var window = new Window
            {
                Content = panel,
                Width = 700,
                Height = 300,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -10000,
                Top = -10000,
                ShowInTaskbar = false,
                ShowActivated = false,
            };

            window.Show();

            try
            {
                Pump(window);

                body(panel, presenter, (ToggleButton)panel.FindName("systemToggle"), (Popup)panel.FindName("systemsPopup"));
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static List<RadioButton> Rows(Popup popup)
    {
        var rows = new List<RadioButton>();

        Collect(popup.Child, rows);

        return rows;
    }

    private static void Collect(DependencyObject parent, List<RadioButton> rows)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);

            if (child is RadioButton row)
                rows.Add(row);
            else
                Collect(child, rows);
        }
    }

    private static List<RadioButton> Open(ToggleButton toggle, Popup popup)
    {
        toggle.IsChecked = true;

        Pump(toggle);

        return Rows(popup);
    }

    [Fact]
    public void TheList_IsClosedUntilTheButtonIsPressed()
    {
        WithPanel((panel, presenter, toggle, popup) =>
        {
            Assert.False(popup.IsOpen);
            Assert.True(toggle.IsHitTestVisible);

            // The mouse leaving the panel used to be what closed the list; it has no part now.
            panel.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseLeaveEvent });

            Assert.False(popup.IsOpen);
        });
    }

    [Fact]
    public void TheButton_OpensTheListAbove_WithOneRowPerSystem()
    {
        WithPanel((panel, presenter, toggle, popup) =>
        {
            var rows = Open(toggle, popup);

            Assert.True(popup.IsOpen);
            Assert.Equal(PlacementMode.Top, popup.Placement);
            Assert.Equal(presenter.SpatialReferences.Count, rows.Count);

            var ticked = Assert.Single(rows, row => row.IsChecked == true);

            Assert.Same(presenter.SelectedItem, ticked.DataContext);
        });
    }

    /// <summary>
    /// The list closes when the mouse goes down outside it, and that includes the button; if the
    /// button then took its click, the list would open again at once.
    /// </summary>
    [Fact]
    public void WhileTheListIsOpen_TheButtonTakesNoClick()
    {
        WithPanel((panel, presenter, toggle, popup) =>
        {
            Open(toggle, popup);

            Assert.False(toggle.IsHitTestVisible);

            popup.IsOpen = false;

            Pump(toggle);

            Assert.True(toggle.IsHitTestVisible);
            Assert.False(toggle.IsChecked);
        });
    }

    [Fact]
    public void PickingARow_MakesItTheSystemInUse_AndClosesTheList()
    {
        WithPanel((panel, presenter, toggle, popup) =>
        {
            var rows = Open(toggle, popup);

            var utm = rows.Single(row => row.DataContext == presenter.SpatialReferences.Single(i => i.CoordinateDisplayMode == CoordinateDisplayMode.UTM));

            // What a click does to a radio button: it is checked, then Click is raised.
            utm.IsChecked = true;
            utm.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, utm));

            Pump(toggle);

            Assert.Equal(CoordinateDisplayMode.UTM, presenter.SelectedItem!.CoordinateDisplayMode);
            Assert.False(popup.IsOpen);
            Assert.False(toggle.IsChecked);

            // Open again: the tick has moved, and only one row has it.
            rows = Open(toggle, popup);

            var ticked = Assert.Single(rows, row => row.IsChecked == true);

            Assert.Same(presenter.SelectedItem, ticked.DataContext);
        });
    }

    /// <summary>Picking the system already in use changes nothing, but it still closes the list.</summary>
    [Fact]
    public void PickingTheSystemInUse_ClosesTheList()
    {
        WithPanel((panel, presenter, toggle, popup) =>
        {
            var rows = Open(toggle, popup);

            var current = rows.Single(row => row.IsChecked == true);

            current.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, current));

            Pump(toggle);

            Assert.False(popup.IsOpen);
            Assert.Equal(CoordinateDisplayMode.GeodeticDecimal, presenter.SelectedItem!.CoordinateDisplayMode);
        });
    }

    [Fact]
    public void Escape_ClosesTheList_WithoutChangingTheSystem()
    {
        WithPanel((panel, presenter, toggle, popup) =>
        {
            Open(toggle, popup);

            var source = PresentationSource.FromVisual(popup.Child)!;

            popup.Child.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Escape) { RoutedEvent = UIElement.PreviewKeyDownEvent });

            Pump(toggle);

            Assert.False(popup.IsOpen);
            Assert.False(toggle.IsChecked);
            Assert.Equal(CoordinateDisplayMode.GeodeticDecimal, presenter.SelectedItem!.CoordinateDisplayMode);
        });
    }

    /// <summary>Enter picks a row as Space does; a radio button does not take Enter unless told to.</summary>
    [Fact]
    public void ARow_AcceptsEnter()
    {
        WithPanel((panel, presenter, toggle, popup) =>
        {
            var rows = Open(toggle, popup);

            Assert.All(rows, row => Assert.True(KeyboardNavigation.GetAcceptsReturn(row)));
        });
    }

    /// <summary>
    /// The panel must not grow and shrink while the mouse moves: every value field is as wide as
    /// its widest value, whatever the digits.
    /// </summary>
    [Theory]
    [InlineData(CoordinateDisplayMode.GeodeticDecimal)]
    [InlineData(CoordinateDisplayMode.GeodeticDms)]
    [InlineData(CoordinateDisplayMode.UTM)]
    public void ThePanel_KeepsOneWidth_WhileThePositionChanges(CoordinateDisplayMode mode)
    {
        WithPanel((panel, presenter, toggle, popup) =>
        {
            panel.HorizontalAlignment = HorizontalAlignment.Left;
            panel.VerticalAlignment = VerticalAlignment.Top;

            presenter.SelectedItem = presenter.SpatialReferences.Single(i => i.CoordinateDisplayMode == mode);

            var widths = new HashSet<double>();

            foreach (var position in new[] { new Point(1.1, 1.1), new Point(-179.123456, -84.5), new Point(51.3, 35.7), new Point(-0.5, 0.25) })
            {
                panel.Position = position;

                Pump(panel);

                widths.Add(Math.Round(panel.ActualWidth, 2));
            }

            Assert.Single(widths);
        });
    }

    private sealed class CountingCommand : ICommand
    {
        public int Count { get; private set; }

        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => Count++;
    }

    /// <summary>The Go To button is the host's choice: without a command there is no button.</summary>
    [Fact]
    public void TheGoToButton_IsThereOnlyWhenTheHostGivesACommand()
    {
        WithPanel((panel, presenter, toggle, popup) =>
        {
            var button = (Button)panel.FindName("goToButton");

            Assert.Equal(Visibility.Collapsed, button.Visibility);

            var command = new CountingCommand();

            panel.GoToCommand = command;

            Pump(panel);

            Assert.Equal(Visibility.Visible, button.Visibility);

            // A real press: a raised Click event alone does not run a button's command.
            var peer = new System.Windows.Automation.Peers.ButtonAutomationPeer(button);

            ((System.Windows.Automation.Provider.IInvokeProvider)peer.GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)).Invoke();

            Pump(panel);

            Assert.Equal(1, command.Count);

            panel.GoToCommand = null;

            Pump(panel);

            Assert.Equal(Visibility.Collapsed, button.Visibility);
        });
    }

    /// <summary>Only the surface lets the map through; the text on it is not faded with it.</summary>
    [Fact]
    public void OnlyTheSurface_IsTranslucent()
    {
        WithPanel((panel, presenter, toggle, popup) =>
        {
            var surface = (Border)panel.FindName("surface");

            Assert.Equal(0.8, surface.Opacity, 3);
            Assert.Null(surface.Child);

            for (DependencyObject? element = toggle; element is not null && element != panel; element = VisualTreeHelper.GetParent(element))
                Assert.Equal(1.0, ((UIElement)element).Opacity);
        });
    }

    /// <summary>The button names the system in use, and follows it.</summary>
    [Fact]
    public void TheButton_NamesTheSystemInUse()
    {
        WithPanel((panel, presenter, toggle, popup) =>
        {
            var utm = presenter.SpatialReferences.Single(i => i.CoordinateDisplayMode == CoordinateDisplayMode.UTM);

            presenter.SelectedItem = utm;

            Pump(toggle);

            Assert.Equal(utm.TitleItem, toggle.ToolTip);
            Assert.Equal(utm.TitleItem, System.Windows.Automation.AutomationProperties.GetName(toggle));
        });
    }
}
