using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Wpf.Behaviors;
using IRI.Maptor.Tests.Common;
using IRI.Maptor.Tests.Versioning.Scenarios;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// A grid's Auto column grows when its cells' content appears after the first layout (a row button whose visibility
/// binding resolves late). WPF left such a column at its minimum, so the buttons were cut until a window resize.
/// </summary>
[Collection(WpfCollection.Name)]
public class DataGridColumnFitTest
{
    public class Page : Notifier
    {
        private Visibility _buttons = Visibility.Collapsed;

        public Visibility Buttons
        {
            get => _buttons;
            set
            {
                _buttons = value;
                RaisePropertyChanged();
            }
        }

        public ObservableCollection<string> Rows { get; } = new();
    }

    private static async Task<(double Column, double Viewport, double Columns)> LastColumnAfterLateButtons(bool fit)
    {
        var page = new Page();

        var grid = new DataGrid { AutoGenerateColumns = false, HeadersVisibility = DataGridHeadersVisibility.Column };
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(Page.Rows)));
        grid.Columns.Add(new DataGridTextColumn { Header = "Name", Binding = new Binding("."), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });

        var button = new FrameworkElementFactory(typeof(Button));
        button.SetValue(FrameworkElement.WidthProperty, 40.0);
        button.SetBinding(UIElement.VisibilityProperty, new Binding("DataContext." + nameof(Page.Buttons))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(DataGrid), 1),
        });
        grid.Columns.Add(new DataGridTemplateColumn { Width = DataGridLength.Auto, CellTemplate = new DataTemplate { VisualTree = button } });

        DataGridColumnFit.SetIsEnabled(grid, fit);

        await VersioningUi.ShowAsync(new Grid { Children = { grid } }, page);

        // the rows arrive and are laid out, then the buttons appear (their binding settles later)
        foreach (var i in Enumerable.Range(0, 3))
            page.Rows.Add("row " + i);

        await VersioningUi.SettleAsync();

        page.Buttons = Visibility.Visible;
        page.Rows.Add("row 3");

        await VersioningUi.SettleAsync();

        var viewport = VersioningUi.Descendants<ScrollViewer>(grid).First().ViewportWidth;

        return (grid.Columns[1].ActualWidth, viewport, grid.Columns.Sum(c => c.ActualWidth));
    }

    [Fact]
    public void WithoutTheFit_TheButtonColumnStaysAtItsMinimum()
    {
        VersioningUi.Run(async () => Assert.True((await LastColumnAfterLateButtons(fit: false)).Column < 40));
    }

    [Fact]
    public void WithTheFit_TheButtonColumnHoldsItsButtons_AndTheColumnsFillTheGrid()
    {
        VersioningUi.Run(async () =>
        {
            var (column, viewport, columns) = await LastColumnAfterLateButtons(fit: true);

            Assert.True(column >= 40, $"button column {column}");
            Assert.True(System.Math.Abs(columns - viewport) <= 1, $"columns {columns} viewport {viewport}");
        });
    }
}
