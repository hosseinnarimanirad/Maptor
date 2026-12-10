using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;

using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;

namespace IRI.Maptor.Presentation.Wpf.Controls.LayerSettings;

/// <summary>Layer Settings › Track Changes (LayerSettings_TrackChangesViewModel).</summary>
public partial class LayerSettings_TrackChangesView : UserControl
{
    public LayerSettings_TrackChangesView()
    {
        InitializeComponent();
    }

    // a DataGrid's selected rows cannot be bound, so the view hands them over
    private void changesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is LayerSettings_TrackChangesViewModel viewModel)
            viewModel.SelectedRows = changesGrid.SelectedItems.OfType<PendingChangeRow>().ToList();
    }

    // a double-click on a row opens what changed in it (not one on a header or the empty part of the list)
    private void changesGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || DataGridRowFinder.RowOf(e.OriginalSource) is null)
            return;

        if (DataContext is LayerSettings_TrackChangesViewModel viewModel && viewModel.ViewChangesCommand.CanExecute(null))
            viewModel.ViewChangesCommand.Execute(null);
    }

    // the menu is for the selected rows: a right-click on a row outside the selection selects that row first
    private void changesGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DataGridRowFinder.RowOf(e.OriginalSource) is { IsSelected: false } row)
            changesGrid.SelectedItem = row.Item;
    }
}
