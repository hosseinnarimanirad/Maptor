using System.Windows.Controls;
using System.Windows.Input;

using IRI.Maptor.Presentation.Wpf.Models.Identify;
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

    /// <summary>Copying an attribute row (Ctrl+C or the row menu) copies its value only, a number without formatting.</summary>
    private void OnAttributeRowCopying(object sender, DataGridRowClipboardEventArgs e)
    {
        if (e.Item is not IdentifyAttributeRow row || e.ClipboardRowContent.Count == 0)
            return;

        var column = e.ClipboardRowContent[e.ClipboardRowContent.Count - 1].Column;

        e.ClipboardRowContent.Clear();
        e.ClipboardRowContent.Add(new DataGridClipboardCellContent(row, column, row.CopyText));
    }

    /// <summary>A right-click selects the row (grid) or node (tree) under the pointer, so its menu acts on that one.</summary>
    private void OnRightButtonDownSelectRow(object sender, MouseButtonEventArgs e)
    {
        var element = e.OriginalSource as System.Windows.DependencyObject;

        while (element is not null and not DataGridRow and not TreeViewItem)
            element = System.Windows.Media.VisualTreeHelper.GetParent(element);

        switch (element)
        {
            case DataGridRow row:
                row.IsSelected = true;
                row.Focus();
                break;

            case TreeViewItem item:
                item.IsSelected = true;
                item.Focus();
                break;
        }
    }

    /// <summary>The tree's menu has only "Copy Id": it opens on a feature, not on a layer or a drawing.</summary>
    private void OnTreeContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (ViewModel?.CopyIdCommand.CanExecute(null) != true)
            e.Handled = true;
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
