using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

using IRI.Maptor.Core.Versioning;
using IRI.Maptor.Presentation.Wpf.ViewModels.Versioning;

namespace IRI.Maptor.Presentation.Wpf.Controls.Versioning;

public partial class VersioningReportView : UserControl
{
    public VersioningReportView()
    {
        InitializeComponent();

        BuildColumns(editorGrid, "versioning_report_editor");
        BuildColumns(layerGrid, "versioning_review_colLayer");
    }

    // one column list for both grids (and the Excel sheet): VersioningReportColumns. A group's first column carries
    // the group's title above its own header and a rule before it; a zero is faint, numbers are centred.
    private static void BuildColumns(DataGrid grid, string nameHeaderKey)
    {
        string? previousGroup = null;

        foreach (var column in VersioningReportColumns.For(nameHeaderKey))
        {
            var isName = column.Path == nameof(VersioningReportRowDto.Name);
            var startsGroup = column.Group is not null && column.Group != previousGroup;

            previousGroup = column.Group;

            var gridColumn = new DataGridTextColumn
            {
                Header = Header(startsGroup ? column.Group : null, column.Header),
                Binding = new Binding(column.Path) { TargetNullValue = "—", StringFormat = column.Path == nameof(VersioningReportRowDto.AverageWaitHours) ? "0.#" : null },
                Width = isName ? new DataGridLength(1, DataGridLengthUnitType.Star) : DataGridLength.Auto,
            };

            if (!isName)
                gridColumn.ElementStyle = NumberStyle(column.Path);

            if (startsGroup)
                gridColumn.CellStyle = GroupStartCellStyle(grid);

            grid.Columns.Add(gridColumn);
        }
    }

    // two lines, so every header has the same height: the group's title (only on its first column), then the column's
    private static object Header(string? group, string header)
    {
        var panel = new StackPanel();

        var groupText = new TextBlock { Text = group ?? " ", FontSize = 10, Opacity = group is null ? 0 : 0.7 };
        panel.Children.Add(groupText);
        panel.Children.Add(new TextBlock { Text = header });

        return panel;
    }

    private static Style NumberStyle(string path)
    {
        var style = new Style(typeof(TextBlock), DataGridTextColumn.DefaultElementStyle);

        style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center));

        var zero = new DataTrigger { Binding = new Binding(path), Value = 0 };
        zero.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4));
        style.Triggers.Add(zero);

        return style;
    }

    private static Style GroupStartCellStyle(DataGrid grid)
    {
        var style = new Style(typeof(DataGridCell), grid.CellStyle ?? grid.TryFindResource(typeof(DataGridCell)) as Style);

        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1, 0, 0, 0)));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, new DynamicResourceExtension("IRI.Maptor.Brushes.Surface.Border")));

        return style;
    }
}
