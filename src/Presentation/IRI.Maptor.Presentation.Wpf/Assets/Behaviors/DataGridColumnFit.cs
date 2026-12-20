using System;
using System.Collections.Specialized;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace IRI.Maptor.Presentation.Wpf.Behaviors;

/// <summary>
/// Fits a <see cref="DataGrid"/>'s column widths again once its rows have settled. WPF sizes an Auto column from what
/// its cells show at the first layout and does not grow it when a cell's content appears later (a button whose
/// visibility binding resolves after the view is laid out): the column stays at its 20 px minimum and the content is
/// cut until the user resizes the window. After the grid is loaded, becomes visible or its rows change, this sizes
/// the Auto columns from their cells again and shares the rest out among the star (<c>Width="*"</c>) columns. Star
/// columns get a minimum width, so a grid too narrow for its columns scrolls horizontally instead of squeezing them
/// to nothing. On by default in <c>IRI.Maptor.Styles.DataGrid</c>.
/// </summary>
public static class DataGridColumnFit
{
    /// <summary>The narrowest a star column is made when the grid has no room left; WPF's default is 20 px.</summary>
    public const double StarColumnMinWidth = 80;

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(DataGridColumnFit), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject d) => (bool)d.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject d, bool value) => d.SetValue(IsEnabledProperty, value);

    // one queued refit per grid, however many rows arrive in a burst
    private static readonly DependencyProperty IsRefitQueuedProperty = DependencyProperty.RegisterAttached(
        "IsRefitQueued", typeof(bool), typeof(DataGridColumnFit), new PropertyMetadata(false));

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DataGrid grid)
            return;

        var items = (INotifyCollectionChanged)grid.Items;

        if ((bool)e.NewValue)
        {
            grid.Loaded += OnLoaded;
            grid.IsVisibleChanged += OnIsVisibleChanged;
            items.CollectionChanged += (_, _) => QueueRefit(grid);
        }
        else
        {
            grid.Loaded -= OnLoaded;
            grid.IsVisibleChanged -= OnIsVisibleChanged;
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs e) => QueueRefit((DataGrid)sender);

    private static void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
            QueueRefit((DataGrid)sender);
    }

    private static void QueueRefit(DataGrid grid)
    {
        if (!GetIsEnabled(grid) || (bool)grid.GetValue(IsRefitQueuedProperty))
            return;

        grid.SetValue(IsRefitQueuedProperty, true);

        // after the new rows are laid out and their bindings have settled
        grid.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() =>
        {
            grid.SetValue(IsRefitQueuedProperty, false);
            Refit(grid);
        }));
    }

    /// <summary>Sizes the grid's Auto columns from their cells again and shares the free width out among its star columns.</summary>
    public static void Refit(DataGrid grid)
    {
        if (!grid.IsVisible)
            return;

        // setting the same width again does nothing; going through an absolute width makes the grid size the column anew
        foreach (var column in grid.Columns.Where(c => c.Width.IsAuto || c.Width.IsStar))
        {
            if (column.Width.IsStar && column.MinWidth < StarColumnMinWidth)
                column.MinWidth = StarColumnMinWidth;

            var width = column.Width;
            column.Width = new DataGridLength(column.MinWidth);
            column.Width = width;
        }
    }
}
