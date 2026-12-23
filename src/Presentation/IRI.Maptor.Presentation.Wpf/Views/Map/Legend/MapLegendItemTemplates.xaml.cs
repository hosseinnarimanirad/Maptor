using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// The event handlers of the legend row templates (<see cref="MapLegendItemView"/>).
/// </summary>
/// <remarks>
/// No constructor that calls InitializeComponent: the dictionary is loaded by its Source, which fills it.
/// </remarks>
public partial class MapLegendItemTemplates : ResourceDictionary
{
    // fires on the same click as the bound MoveLayerUp/DownCommand; after the command has
    // moved the row (live sort), the cursor is placed back on this layer's chevron so the
    // user can click repeatedly without chasing the row
    private void MoveLayerButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && FindRow(button) is { } row)
            ReorderCursorFollower.FollowAfterReorder(button, row);
    }

    private void layerTitle_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            // Move focus to the next focusable element in the tab order
            var request = new TraversalRequest(FocusNavigationDirection.Next);

            (sender as UIElement)?.MoveFocus(request);

            e.Handled = true; // Prevents the Enter key from being treated as input
        }
    }

    private static MapLegendItemView? FindRow(DependencyObject element)
    {
        var node = element;

        while (node is not null and not MapLegendItemView)
            node = VisualTreeHelper.GetParent(node);

        return node as MapLegendItemView;
    }
}
