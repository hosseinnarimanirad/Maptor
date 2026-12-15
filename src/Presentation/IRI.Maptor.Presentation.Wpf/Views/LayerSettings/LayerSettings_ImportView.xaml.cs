using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Data;

using IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;

namespace IRI.Maptor.Presentation.Wpf.Controls.LayerSettings;

/// <summary>Layer Settings › Import (LayerSettings_ImportViewModel).</summary>
public partial class LayerSettings_ImportView : UserControl
{
    // the preview's own columns (state, tick, row number, findings); the layer's fields follow them
    private readonly int _fixedColumnCount;

    public LayerSettings_ImportView()
    {
        InitializeComponent();

        _fixedColumnCount = previewGrid.Columns.Count;

        previewPanel.DataContextChanged += (_, _) => ShowFieldColumns(previewPanel.DataContext as ImportPreviewViewModel);
    }

    // one column per field of the layer that gets a value: they differ from layer to layer, so they cannot be in the XAML
    private void ShowFieldColumns(ImportPreviewViewModel? preview)
    {
        while (previewGrid.Columns.Count > _fixedColumnCount)
            previewGrid.Columns.RemoveAt(previewGrid.Columns.Count - 1);

        foreach (var field in preview?.Fields ?? [])
        {
            previewGrid.Columns.Add(new DataGridTextColumn
            {
                Header = string.IsNullOrWhiteSpace(field.Alias) ? field.Name : field.Alias,
                Binding = new Binding($"[{Regex.Replace(field.Name, @"[\^\],\[=]", "^$0")}]") { Mode = BindingMode.OneWay },
                MaxWidth = 240,
            });
        }
    }

    // a DataGrid's selected rows cannot be bound, so the view hands them over
    private void previewGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (previewPanel.DataContext is ImportPreviewViewModel preview)
            preview.SelectedRows = previewGrid.SelectedItems.OfType<ImportCandidateRow>().ToList();
    }
}
