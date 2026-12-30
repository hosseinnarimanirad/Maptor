using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// <see cref="MaptorCalendar"/> and <see cref="MaptorDatePicker"/> without the mouse: keys, buttons, typing, limits and
/// a change of language. The pop-up itself is in <c>MapUi/MapUiDatePickerTest</c>.
/// </summary>
[Collection(WpfCollection.Name)]
public class MaptorDatePickerTest
{
    private static readonly DateTime NinthOfDey = new(2026, 12, 30);

    private static void Run(string culture, Action body, string theme = "Light.Green") => WpfTestHost.Run(() =>
    {
        var previous = LocalizationManager.Instance.CurrentCulture;

        foreach (var source in new[]
                 {
                     "pack://application:,,,/MahApps.Metro;component/Styles/Controls.xaml",
                     "pack://application:,,,/MahApps.Metro;component/Styles/Fonts.xaml",
                     $"pack://application:,,,/MahApps.Metro;component/Styles/Themes/{theme}.xaml",
                     "pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Maptor.All.xaml",
                 })
        {
            Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(source) });
        }

        try
        {
            LocalizationManager.Instance.SetCulture(new CultureInfo(culture));
            body();
        }
        finally
        {
            LocalizationManager.Instance.SetCulture(previous);
        }
    });

    private static T LaidOut<T>(T element) where T : FrameworkElement
    {
        // in a parent: an element on its own never looks up its implicit style
        var parent = new Border { Child = element };
        parent.Measure(new Size(400, 400));
        parent.Arrange(new Rect(parent.DesiredSize));
        parent.UpdateLayout();
        return element;
    }

    private static T Part<T>(Control control, string name) where T : class =>
        Assert.IsAssignableFrom<T>(control.Template.FindName(name, control));

    private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));

    private static DateTime Cursor(MaptorCalendar calendar) => calendar.Cells!.Single(cell => cell.IsCursor).Date;

    // ---------------------------------------------------------------- the calendar

    [Fact]
    public void Calendar_ShowsTheMonthOfTheSelectedDate() => Run("fa-IR", () =>
    {
        var calendar = LaidOut(new MaptorCalendar { SelectedDate = NinthOfDey });

        Assert.Equal("دی ۱۴۰۵", calendar.Title);
        Assert.Equal(FlowDirection.RightToLeft, calendar.FlowDirection);
        Assert.Equal("۹", Assert.Single(calendar.Cells!, cell => cell.IsSelected).Text);
        Assert.Equal("30 December 2026", calendar.GregorianText);
    });

    [Fact]
    public void Calendar_ArrowsFollowTheReadingDirection()
    {
        Run("fa-IR", () =>
        {
            var calendar = new MaptorCalendar { SelectedDate = NinthOfDey };
            calendar.HandleKey(Key.Left, ModifierKeys.None);
            Assert.Equal(NinthOfDey.AddDays(1), Cursor(calendar));
        });

        Run("en-US", () =>
        {
            var calendar = new MaptorCalendar { SelectedDate = NinthOfDey };
            calendar.HandleKey(Key.Left, ModifierKeys.None);
            Assert.Equal(NinthOfDey.AddDays(-1), Cursor(calendar));
        });
    }

    [Fact]
    public void Calendar_KeysMoveAndEnterChooses() => Run("fa-IR", () =>
    {
        var calendar = new MaptorCalendar { SelectedDate = NinthOfDey };
        var chosen = 0;
        calendar.DateChosen += (_, _) => chosen++;

        calendar.HandleKey(Key.Home, ModifierKeys.None);
        Assert.Equal(new DateTime(2026, 12, 22), Cursor(calendar));

        calendar.HandleKey(Key.PageDown, ModifierKeys.None);
        Assert.Equal("بهمن ۱۴۰۵", calendar.Title);

        calendar.HandleKey(Key.PageUp, ModifierKeys.Control);
        Assert.Equal("بهمن ۱۴۰۴", calendar.Title);

        Assert.Equal(NinthOfDey, calendar.SelectedDate);   // moving chooses nothing
        Assert.Equal(0, chosen);

        calendar.HandleKey(Key.Enter, ModifierKeys.None);
        Assert.Equal(new DateTime(2026, 1, 21), calendar.SelectedDate);   // 1 Bahman 1404
        Assert.Equal(1, chosen);
    });

    [Fact]
    public void Calendar_TitleGoesToMonthsThenYearsAndBack() => Run("fa-IR", () =>
    {
        var calendar = LaidOut(new MaptorCalendar { SelectedDate = NinthOfDey });
        var title = Part<ButtonBase>(calendar, "PART_TitleButton");

        Click(title);
        Assert.Equal("۱۴۰۵", calendar.Title);
        Assert.Equal("فروردین", calendar.Cells![0].Text);

        Click(title);
        Assert.Equal(12, calendar.Cells!.Count);
        Assert.True(calendar.Cells.Single(cell => cell.Text == "۱۴۰۵").IsSelected);

        calendar.HandleKey(Key.Up, ModifierKeys.None);      // three years back
        calendar.HandleKey(Key.Enter, ModifierKeys.None);
        Assert.Equal((CalendarView.Months, "۱۴۰۲"), (calendar.View, calendar.Title));

        calendar.HandleKey(Key.Enter, ModifierKeys.None);
        Assert.Equal((CalendarView.Days, "دی ۱۴۰۲"), (calendar.View, calendar.Title));

        Assert.Equal(NinthOfDey, calendar.SelectedDate);

        Click(title);
        Assert.True(calendar.HandleKey(Key.Escape, ModifierKeys.None));
        Assert.Equal(CalendarView.Days, calendar.View);
        Assert.False(calendar.HandleKey(Key.Escape, ModifierKeys.None));   // left to the pop-up or the dialog
    });

    [Fact]
    public void Calendar_StaysInsideItsLimits() => Run("en-US", () =>
    {
        var calendar = LaidOut(new MaptorCalendar
        {
            SelectedDate = NinthOfDey,
            EarliestDate = new DateTime(2026, 12, 10),
            LatestDate = new DateTime(2027, 1, 5),
        });

        Assert.False(calendar.CanGoBack);
        Assert.True(calendar.CanGoForward);
        Assert.False(calendar.Cells!.Single(cell => cell.Date == new DateTime(2026, 12, 9)).IsAllowed);
        Assert.True(calendar.Cells!.Single(cell => cell.Date == new DateTime(2026, 12, 10)).IsAllowed);

        calendar.HandleKey(Key.PageDown, ModifierKeys.None);
        Assert.Equal(new DateTime(2027, 1, 5), Cursor(calendar));
        Assert.False(calendar.CanGoForward);
    });

    [Fact]
    public void Calendar_FollowsAChangeOfLanguage() => Run("fa-IR", () =>
    {
        var calendar = new MaptorCalendar { SelectedDate = NinthOfDey };

        calendar.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

        LocalizationManager.Instance.SetCulture(new CultureInfo("en-US"));
        Assert.Equal("December 2026", calendar.Title);
        Assert.Equal(FlowDirection.LeftToRight, calendar.FlowDirection);
        Assert.Null(calendar.GregorianText);

        calendar.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));

        // off screen it listens no more, so the singleton does not keep it alive
        LocalizationManager.Instance.SetCulture(new CultureInfo("fa-IR"));
        Assert.Equal("December 2026", calendar.Title);
    });

    // ---------------------------------------------------------------- the box

    private static (MaptorDatePicker Picker, TextBox Box) Box(DateTime? date)
    {
        var picker = LaidOut(new MaptorDatePicker { SelectedDate = date });
        return (picker, Part<TextBox>(picker, "PART_TextBox"));
    }

    [Fact]
    public void Picker_ShowsAndTakesJalaliText() => Run("fa-IR", () =>
    {
        var (picker, box) = Box(NinthOfDey);

        Assert.Equal("۱۴۰۵/۱۰/۰۹", box.Text);
        Assert.Equal("30 December 2026", picker.Hint);

        box.Text = "1405/10/10";
        Assert.True(picker.CommitText());
        Assert.Equal(NinthOfDey.AddDays(1), picker.SelectedDate);
        Assert.Equal("۱۴۰۵/۱۰/۱۰", box.Text);
    });

    [Fact]
    public void Picker_WrongTextIsMarkedAndTheDateKept() => Run("fa-IR", () =>
    {
        var (picker, box) = Box(NinthOfDey);

        box.Text = "1404/12/30";
        Assert.False(picker.CommitText());
        Assert.True(picker.IsTextInvalid);
        Assert.Equal(NinthOfDey, picker.SelectedDate);
        Assert.NotEqual("30 December 2026", picker.Hint);

        box.Text = "1404/12/2";   // typing on takes the mark away
        Assert.False(picker.IsTextInvalid);

        box.Text = "nonsense";
        box.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, box));
        Assert.Equal("۱۴۰۵/۱۰/۰۹", box.Text);   // left: back to the date there was
        Assert.False(picker.IsTextInvalid);
    });

    [Fact]
    public void Picker_ClearsOnlyWhenItMay() => Run("en-US", () =>
    {
        var (picker, box) = Box(NinthOfDey);
        var changes = 0;
        picker.SelectedDateChanged += (_, _) => changes++;

        Click(Part<ButtonBase>(picker, "PART_ClearButton"));
        Assert.Null(picker.SelectedDate);
        Assert.Equal(string.Empty, box.Text);
        Assert.Equal(1, changes);

        picker.SelectedDate = NinthOfDey;
        picker.AllowsNoDate = false;
        box.Text = string.Empty;
        Assert.False(picker.CommitText());
        Assert.Equal(NinthOfDey, picker.SelectedDate);
    });

    [Fact]
    public void Picker_RefusesATypedDateOutsideItsLimits() => Run("en-US", () =>
    {
        var (picker, box) = Box(NinthOfDey);
        picker.EarliestDate = new DateTime(2026, 12, 1);

        box.Text = "11/30/2026";
        Assert.False(picker.CommitText());

        box.Text = "12/1/2026";
        Assert.True(picker.CommitText());
        Assert.Equal(new DateTime(2026, 12, 1), picker.SelectedDate);
    });

    [Fact]
    public void Picker_TheSameDayKeepsItsTimeOfDay() => Run("en-US", () =>
    {
        var moment = NinthOfDey.AddHours(14.5);
        var (picker, box) = Box(moment);

        box.Text = "2026-12-30";
        Assert.True(picker.CommitText());
        Assert.Equal(moment, picker.SelectedDate);
        Assert.Equal("12/30/2026", box.Text);
    });

    private sealed class Model
    {
        public DateTime? Date { get; set; } = NinthOfDey;
    }

    [Fact]
    public void Picker_IsBoundBothWaysByDefault() => Run("en-US", () =>
    {
        var model = new Model();
        var (picker, box) = Box(null);

        picker.SetBinding(MaptorDatePicker.SelectedDateProperty, new Binding(nameof(Model.Date)) { Source = model });
        Assert.Equal("12/30/2026", box.Text);

        box.Text = "1/2/2027";
        picker.CommitText();
        Assert.Equal(new DateTime(2027, 1, 2), model.Date);
    });

    // ---------------------------------------------------------------- the look

    /// <summary>
    /// The box in its sizes and states over the calendar's three views. The boxes must have the height of the other
    /// inputs, and the calendar one size in every view. With MAPTOR_UI_TEST_SHOTS set the sheet is saved to look at.
    /// </summary>
    [Theory]
    [InlineData("fa-IR", "Light.Green")]
    [InlineData("fa-IR", "Dark.Green")]
    [InlineData("en-US", "Light.Green")]
    [InlineData("en-US", "Dark.Green")]
    [InlineData("ru-RU", "Light.Green")]
    [InlineData("ar-SA", "Light.Green")]
    public void Look(string culture, string theme) => Run(culture, () =>
    {
        var normal = new MaptorDatePicker { SelectedDate = NinthOfDey, Width = 170 };
        var small = new MaptorDatePicker { SelectedDate = NinthOfDey, Width = 130 };
        small.SetResourceReference(FrameworkElement.StyleProperty, "IRI.Maptor.Styles.MaptorDatePicker.Small");
        var wrong = new MaptorDatePicker { SelectedDate = NinthOfDey, Width = 130 };
        var disabled = new MaptorDatePicker { SelectedDate = NinthOfDey, Width = 130, IsEnabled = false };

        var boxes = new StackPanel { Orientation = Orientation.Horizontal, Children = { normal, small, wrong, disabled, new MaptorDatePicker { Width = 130 } } };

        // selected on another day than today, so that both marks are seen
        var calendars = Enum.GetValues<CalendarView>().Select(view =>
        {
            var calendar = new MaptorCalendar { SelectedDate = DateTime.Today.AddDays(4), Margin = new Thickness(12) };
            calendar.Show(view);
            return calendar;
        }).ToList();

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        calendars.ForEach(calendar => row.Children.Add(calendar));

        var sheet = new Border { Child = new StackPanel { Children = { boxes, row } }, Padding = new Thickness(8), FlowDirection = normal.FlowDirection };
        sheet.SetResourceReference(Border.BackgroundProperty, "MahApps.Brushes.ThemeBackground");

        sheet.Measure(new Size(900, 900));
        sheet.Arrange(new Rect(sheet.DesiredSize));

        Part<TextBox>(wrong, "PART_TextBox").Text = "?";
        wrong.CommitText();
        sheet.UpdateLayout();

        Assert.Equal(28, normal.ActualHeight);
        Assert.Equal(24, small.ActualHeight);
        Assert.Single(calendars.Select(calendar => calendar.RenderSize).Distinct());

        if (Environment.GetEnvironmentVariable("MAPTOR_UI_TEST_SHOTS") is not { Length: > 0 } folder)
            return;

        var picture = new RenderTargetBitmap((int)(sheet.ActualWidth * 1.5), (int)(sheet.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
        picture.Render(sheet);

        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var file = File.Create(Path.Combine(folder, $"DatePicker_{culture}_{theme}.png"));
        encoder.Save(file);
    }, theme);
}
