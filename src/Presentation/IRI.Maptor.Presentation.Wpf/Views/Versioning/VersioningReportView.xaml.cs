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

    // one column list for both grids (and the Excel sheet): VersioningReportColumns
    private static void BuildColumns(DataGrid grid, string nameHeaderKey)
    {
        foreach (var column in VersioningReportColumns.For(nameHeaderKey))
        {
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = column.Header,
                Binding = new Binding(column.Path) { TargetNullValue = "—" },
                Width = column.Path == nameof(VersioningReportRowDto.Name)
                    ? new DataGridLength(1, DataGridLengthUnitType.Star)
                    : DataGridLength.Auto,
            });
        }
    }
}
