using System.Windows.Controls;
using System.Windows.Input;

using IRI.Maptor.Presentation.Wpf.ViewModels.Identify;

namespace IRI.Maptor.Presentation.Wpf.Controls.Identify;

/// <summary>
/// Master–detail presentation of identify results. All state lives in
/// <see cref="IdentifyResultsViewModel"/>; the code-behind only adds mouse gestures.
/// </summary>
public partial class IdentifyResultsView : UserControl
{
    public IdentifyResultsView()
    {
        InitializeComponent();
    }

    public IdentifyResultsViewModel? ViewModel => DataContext as IdentifyResultsViewModel;

    /// <summary>Clears the filter box; returns false when there was nothing to clear.</summary>
    public bool TryClearFilter()
    {
        if (ViewModel is null || string.IsNullOrEmpty(ViewModel.FilterText))
            return false;

        ViewModel.FilterText = string.Empty;

        return true;
    }

    /// <summary>Copying an attribute row (Ctrl+C or the row menu) copies its value only, not "name ⇥ value".</summary>
    private void OnAttributeRowCopying(object sender, DataGridRowClipboardEventArgs e)
    {
        if (e.ClipboardRowContent.Count > 1)
            e.ClipboardRowContent.RemoveRange(0, e.ClipboardRowContent.Count - 1);
    }

    /// <summary>A right-click selects the row under the pointer, so the row menu's Copy copies that row.</summary>
    private void OnAttributeGridRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var element = e.OriginalSource as System.Windows.DependencyObject;

        while (element is not null and not DataGridRow)
            element = System.Windows.Media.VisualTreeHelper.GetParent(element);

        if (element is DataGridRow row)
        {
            row.IsSelected = true;
            row.Focus();
        }
    }

    /// <summary>Double-clicking a feature row zooms to it; layer rows keep the default expand/collapse.</summary>
    private void OnTreeMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel is not { IsFeatureSelected: true } vm)
            return;

        if (vm.ZoomToCommand.CanExecute(null))
        {
            vm.ZoomToCommand.Execute(null);

            e.Handled = true;
        }
    }
}
