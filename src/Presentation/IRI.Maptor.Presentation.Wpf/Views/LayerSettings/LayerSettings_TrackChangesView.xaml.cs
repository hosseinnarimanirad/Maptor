using System.Linq;
using System.Windows.Controls;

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
}
