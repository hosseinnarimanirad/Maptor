using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.MapUi;

/// <summary>
/// The pop-up of <see cref="MaptorDatePicker"/> with the real mouse: it opens, a click on a day chooses and closes,
/// a second click on the arrow closes it for good, and inside another pop-up (the attribute table's date filter) it
/// leaves that one open.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapUiDatePickerTest
{
    private static readonly DateTime Date = new(2026, 12, 30);

    [Fact]
    public void ThePopUp_OpensChoosesAndCloses()
    {
        if (!MapUiHost.IsEnabled)
            return;

        RunIn("fa-IR", host =>
        {
            var picker = new MaptorDatePicker { Width = 170, SelectedDate = Date };

            host.AddBesideMap(picker);
            host.Pump(200);

            var open = Part<Button>(picker, "PART_OpenButton");
            var calendar = Part<MaptorCalendar>(picker, "PART_Calendar");

            ClickOn(host, open);
            Assert.True(picker.IsDropDownOpen);
            Assert.True(calendar.IsKeyboardFocusWithin, "the calendar did not take the keyboard");

            // the card starts at the box's reading side: its right edge in Persian
            var card = calendar.PointToScreen(new Point(0, 0)).X - picker.PointToScreen(new Point(0, 0)).X;
            Assert.InRange(card, -40, 40);

            ClickOn(host, Day(calendar, Date.AddDays(3)));
            Assert.False(picker.IsDropDownOpen);
            Assert.Equal(Date.AddDays(3), picker.SelectedDate);
            Assert.True(Part<TextBox>(picker, "PART_TextBox").IsKeyboardFocused, "the box did not get the keyboard back");

            // the arrow again and again: open, closed, open
            ClickOn(host, open);
            Assert.True(picker.IsDropDownOpen);
            ClickOn(host, open);
            Assert.False(picker.IsDropDownOpen, "the click that closes the pop-up opened it again");
            ClickOn(host, open);
            Assert.True(picker.IsDropDownOpen);

            // a click elsewhere closes it and changes nothing
            host.Click(new Point(600, 400));
            Assert.False(picker.IsDropDownOpen);
            Assert.Equal(Date.AddDays(3), picker.SelectedDate);
        });
    }

    [Fact]
    public void InsideAnotherPopUp_TheOuterOneStaysOpen()
    {
        if (!MapUiHost.IsEnabled)
            return;

        RunIn("en-US", host =>
        {
            var picker = new MaptorDatePicker { Width = 170, SelectedDate = Date };
            var owner = new Border { Width = 100, Height = 28 };
            host.AddBesideMap(owner);

            var outer = new Popup
            {
                PlacementTarget = owner,
                Placement = PlacementMode.Bottom,
                StaysOpen = false,
                Child = new Border { Background = Brushes.White, Padding = new Thickness(20), Child = picker },
            };

            host.Pump(200);
            outer.IsOpen = true;
            host.Pump(200);

            ClickOn(host, Part<Button>(picker, "PART_OpenButton"));
            Assert.True(picker.IsDropDownOpen);
            Assert.True(outer.IsOpen, "opening the calendar closed the filter");

            var calendar = Part<MaptorCalendar>(picker, "PART_Calendar");

            ClickOn(host, Part<Button>(calendar, "PART_NextButton"));
            Assert.Equal("January 2027", calendar.Title);

            ClickOn(host, Day(calendar, new DateTime(2027, 1, 15)));
            Assert.Equal(new DateTime(2027, 1, 15), picker.SelectedDate);
            Assert.False(picker.IsDropDownOpen);
            Assert.True(outer.IsOpen, "choosing a day closed the filter");

            // and the outer one still closes on a click outside it
            host.Click(new Point(600, 500));
            Assert.False(outer.IsOpen);
        });
    }

    private sealed class Row
    {
        public DateTime? Date { get; set; } = MapUiDatePickerTest.Date;
    }

    /// <summary>A date cell of the attribute table: choosing a day must reach the row and not end the edit half way.</summary>
    [Fact]
    public void InsideAGridCell_TheChosenDayReachesTheRow()
    {
        if (!MapUiHost.IsEnabled)
            return;

        RunIn("fa-IR", host =>
        {
            var factory = new FrameworkElementFactory(typeof(MaptorDatePicker));
            factory.SetResourceReference(FrameworkElement.StyleProperty, "IRI.Maptor.Styles.MaptorDatePicker.Small");
            factory.SetValue(FrameworkElement.MarginProperty, new Thickness(0));
            factory.SetBinding(MaptorDatePicker.SelectedDateProperty,
                new Binding(nameof(Row.Date)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });

            var row = new Row();
            var column = new DataGridTemplateColumn { Header = "Date", Width = 140, CellEditingTemplate = new DataTemplate { VisualTree = factory } };
            var grid = new DataGrid { AutoGenerateColumns = false, CanUserAddRows = false, Height = 90, Columns = { column }, ItemsSource = new[] { row, new Row() } };

            host.AddBesideMap(grid);
            host.Pump(200);

            grid.CurrentCell = new DataGridCellInfo(row, column);
            Assert.True(grid.BeginEdit());
            host.Pump(100);

            var picker = Assert.IsType<MaptorDatePicker>(VisualTreeHelper.GetChild(column.GetCellContent(row), 0));

            ClickOn(host, Part<Button>(picker, "PART_OpenButton"));
            Assert.True(picker.IsDropDownOpen, "the cell's calendar did not stay open");

            ClickOn(host, Day(Part<MaptorCalendar>(picker, "PART_Calendar"), Date.AddDays(2)));
            Assert.Equal(Date.AddDays(2), row.Date);
        });
    }

    private static void RunIn(string culture, Action<MapUiHost> check) => MapUiHost.Run(host =>
    {
        var previous = LocalizationManager.Instance.CurrentCulture;

        try
        {
            LocalizationManager.Instance.SetCulture(new CultureInfo(culture));
            check(host);
        }
        finally
        {
            LocalizationManager.Instance.SetCulture(previous);
        }
    });

    private static T Part<T>(Control control, string name) where T : class
    {
        control.ApplyTemplate();
        return Assert.IsAssignableFrom<T>(control.Template.FindName(name, control));
    }

    private static Button Day(MaptorCalendar calendar, DateTime day) =>
        Buttons(calendar).Single(button => button.DataContext is CalendarCell cell && cell.Date == day);

    private static System.Collections.Generic.IEnumerable<Button> Buttons(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);

            if (child is Button button)
                yield return button;

            foreach (var inner in Buttons(child))
                yield return inner;
        }
    }

    /// <summary>A click on the middle of an element of any window, the pop-ups included.</summary>
    private static void ClickOn(MapUiHost host, FrameworkElement element)
    {
        var middle = element.PointToScreen(new Point(element.ActualWidth / 2, element.ActualHeight / 2));

        host.Click(host.Map.PointFromScreen(middle));
    }
}
