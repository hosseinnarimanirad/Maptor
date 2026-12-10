using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace IRI.Maptor.Presentation.Wpf.Helpers;

/// <summary>Finds the grid row a mouse event happened in.</summary>
public static class DataGridRowFinder
{
    /// <summary>
    /// The row that holds <paramref name="source"/> (a mouse event's OriginalSource); null when the event was
    /// on a header, the scroll bar or the empty part of the grid.
    /// </summary>
    public static DataGridRow? RowOf(object? source)
    {
        var element = source as DependencyObject;

        // a text run is not a visual: its parent is found in the logical tree
        while (element is not null and not DataGridRow)
            element = element is Visual or Visual3D ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);

        return element as DataGridRow;
    }
}
