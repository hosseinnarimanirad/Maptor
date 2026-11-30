using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Tests.Common;

using Xunit;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The real attribute-table view (FeatureTable) in a window off the screen, on a made-up feature: the grid
/// and the tab agree on the selected rows, a removed row is not typed into, an open cell keeps Save
/// reachable and is committed before a command runs, and the buttons follow the row.
/// </summary>
[Collection(WpfCollection.Name)]
public class FeatureTableViewTest
{
    // the layer's own feature is the row, so edits on it are tracked by the layer's source
    private static (SelectedLayer Table, Feature<Point> Row) CreateTable()
    {
        var row = Geometry<Point>.Create(1, 1, SridHelper.WebMercator).AsFeature();

        row.Attributes = new Dictionary<string, object> { ["name"] = "a" };

        var layer = new VectorLayer("table", new MemoryDataSource(new[] { row }, resetIds: false), VisualParameters.CreateNew(1),
                                    LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.GdiPlus,
                                    IRI.Maptor.Presentation.Core.Models.ScaleInterval.All);

        var table = new SelectedLayer(null!, layer, Field.FromDictionary(row.Attributes))
        {
            Features = new ObservableCollection<Feature<Point>>([row]),
        };

        return (table, row);
    }

    private static void Pump(DispatcherObject target) => target.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    /// <summary>Builds the table on the UI thread, lets <paramref name="arrange"/> prepare it, shows it, then runs the check.</summary>
    private static void WithTable(Action<SelectedLayer, Feature<Point>>? arrange, Action<SelectedLayer, Feature<Point>, FeatureTable, DataGrid> body)
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            // the applications define this font; the view only needs it to exist
            if (!Application.Current.Resources.Contains("iranSans"))
                Application.Current.Resources["iranSans"] = new FontFamily("Segoe UI");

            // before the table, so that it finds this thread's dispatcher and defers its refreshes as in the application
            _ = Dispatcher.CurrentDispatcher;

            var (table, row) = CreateTable();

            arrange?.Invoke(table, row);

            Window? window = null;

            try
            {
                var view = new FeatureTable { CanUserEditAttribute = true, CanUserEditGeometry = true, DataContext = table };

                window = new Window
                {
                    Content = view,
                    Width = 600,
                    Height = 300,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -10000,
                    Top = -10000,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                };

                window.Show();

                Pump(window);

                body(table, row, view, (DataGrid)view.FindName("grid"));
            }
            finally
            {
                window?.Close();
            }
        });
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
                yield return match;

            foreach (var deeper in Descendants<T>(child))
                yield return deeper;
        }
    }

    [Fact]
    public void Grid_ShowsTheRows_TheTabStillHoldsAsSelected()
    {
        // selected before the view was bound to the tab (as when coming back to a tab)
        WithTable((table, row) => table.UpdateHighlightedFeatures([row]), (table, row, _, grid) =>
        {
            Assert.Same(row, Assert.Single(grid.SelectedItems.Cast<FeatureRow>()).Feature);
            Assert.Same(row, Assert.Single(table.HighlightedFeatures));
        });
    }

    [Fact]
    public void RemovedRow_IsNotTypedInto()
    {
        WithTable((table, row) => ((IEditableVectorDataSource)table.AssociatedLayer.DataSource).Remove(row), (table, row, _, grid) =>
        {
            Assert.Equal(FeatureStatus.Removed, row.Status);

            grid.CurrentCell = new DataGridCellInfo(table.FindRow(row), grid.Columns[0]);

            Assert.False(grid.BeginEdit());
            Assert.False(table.IsEditingCell);
        });
    }

    [Fact]
    public void OpenCell_KeepsSaveReachable_AndIsCommittedBeforeACommand()
    {
        WithTable(null, (table, row, _, grid) =>
        {
            Assert.False(table.SaveChangesCommand.CanExecute(null));

            grid.CurrentCell = new DataGridCellInfo(table.FindRow(row), grid.Columns[0]);

            Assert.True(grid.BeginEdit());
            Assert.True(table.IsEditingCell);
            Assert.True(table.SaveChangesCommand.CanExecute(null));

            // what typing does: the column binding writes straight into the feature
            row.Attributes["name"] = "b";

            // what Save, Delete, Undo, Add and Edit do first
            table.RequestCommitEdit!.Invoke();

            Assert.False(table.IsEditingCell);
            Assert.Equal(FeatureStatus.Updated, row.Status);
            Assert.True(table.HasPendingChanges);
            Assert.True(table.SaveChangesCommand.CanExecute(null));
        });
    }

    [Fact]
    public void EditGeometryButton_FollowsTheSelectedRow()
    {
        WithTable(null, (table, row, view, grid) =>
        {
            var edit = Descendants<Button>(view).Single(b => ReferenceEquals(b.Command, table.EditCommand));

            Assert.False(edit.IsEnabled);

            grid.SelectedItem = table.FindRow(row);

            Pump(view);

            Assert.True(edit.IsEnabled);

            ((IEditableVectorDataSource)table.AssociatedLayer.DataSource).Remove(row);

            CommandManager.InvalidateRequerySuggested();

            Pump(view);

            Assert.False(edit.IsEnabled);
        });
    }

    [Fact]
    public void EditOfARow_TheLayerDoesNotHold_IsPutBack()
    {
        // same id, another object: what a server search hands over
        var foreign = Geometry<Point>.Create(1, 1, SridHelper.WebMercator).AsFeature();

        foreign.Attributes = new Dictionary<string, object> { ["name"] = "a" };

        WithTable((table, _) => table.Features = new ObservableCollection<Feature<Point>>([foreign]), (table, _, _, grid) =>
        {
            grid.CurrentCell = new DataGridCellInfo(table.FindRow(foreign), grid.Columns[0]);

            Assert.True(grid.BeginEdit());

            foreign.Attributes["name"] = "b";

            table.RequestCommitEdit!.Invoke();

            Assert.Equal("a", foreign.Attributes["name"]);
            Assert.Equal(FeatureStatus.Unchanged, foreign.Status);
            Assert.False(table.HasPendingChanges);

            // a delete does not mark it either: nothing would be saved
            ((IEditableVectorDataSource)table.AssociatedLayer.DataSource).Remove(foreign);

            Assert.Equal(FeatureStatus.Unchanged, foreign.Status);
        });
    }

    [Fact]
    public void ChangeMadeOutsideTheTable_ReachesTheTable()
    {
        WithTable(null, (table, row, view, grid) =>
        {
            var notified = new List<string?>();

            table.PropertyChanged += (_, e) => notified.Add(e.PropertyName);

            var save = Descendants<Button>(view).Single(b => ReferenceEquals(b.Command, table.SaveChangesCommand));

            Assert.False(save.IsEnabled);

            // as Layer Settings > Geometry or a topology fix does: straight on the data source
            ((IEditableVectorDataSource)table.AssociatedLayer.DataSource).Remove(row);

            Pump(view);

            Assert.Contains(nameof(SelectedLayer.HasPendingChanges), notified);
            Assert.Contains(nameof(SelectedLayer.CurrentPageFeatures), notified);
            Assert.True(save.IsEnabled);
            Assert.Same(row, Assert.Single(table.Features));
        });
    }

    [Fact]
    public void DeletionSavedOutsideTheTable_LeavesTheTable()
    {
        WithTable(null, (table, row, view, grid) =>
        {
            var source = (IEditableVectorDataSource)table.AssociatedLayer.DataSource;

            source.Remove(row);

            Pump(view);

            Assert.Single(table.Features);

            // as the legend's save does when it does not go through the table
            source.SaveChangesAsync().GetAwaiter().GetResult();

            Pump(view);

            Assert.Empty(table.Features);
            Assert.Empty(grid.Items);
            Assert.False(table.HasPendingChanges);
        });
    }

    [Fact]
    public void LegendCounts_FollowEveryChange_NotOnlyTheFirst()
    {
        WithTable(null, (table, row, view, _) =>
        {
            var layer = table.AssociatedLayer;
            var source = (IEditableVectorDataSource)layer.DataSource;

            var second = Geometry<Point>.Create(2, 2, SridHelper.WebMercator).AsFeature();

            second.Attributes = new Dictionary<string, object> { ["name"] = "b" };

            source.Add(second);

            Pump(view);

            Assert.Equal(1, layer.NumberOfAddedFeatures);

            var countNotifications = 0;

            layer.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(layer.NumberOfDeletedFeatures))
                    countNotifications++;
            };

            // "has changes" is already true, so it does not flip: the counts must still be told
            source.Remove(row);

            Pump(view);

            Assert.True(countNotifications > 0);
            Assert.Equal(1, layer.NumberOfDeletedFeatures);
        });
    }

    [Fact]
    public void StateChangeOfARow_ChangesThatRowOnly_AndKeepsTheSelection()
    {
        WithTable(null, (table, row, view, grid) =>
        {
            var gridRow = table.FindRow(row)!;

            var rows = table.CurrentPageRows;

            var listChanges = 0;

            rows.CollectionChanged += (_, _) => listChanges++;

            var told = new List<string?>();

            gridRow.PropertyChanged += (_, e) => told.Add(e.PropertyName);

            grid.SelectedItem = gridRow;

            Pump(view);

            // a delete, then its undo: the row turns red and back
            var source = (IEditableVectorDataSource)table.AssociatedLayer.DataSource;

            source.Remove(row);

            Pump(view);

            Assert.Contains(nameof(FeatureRow.Status), told);
            Assert.Equal(FeatureStatus.Removed, gridRow.Status);

            source.UndoChanges(row);

            Pump(view);

            Assert.Equal(FeatureStatus.Unchanged, gridRow.Status);

            // the grid was not rebuilt: the same list, the same row object, still selected
            Assert.Equal(0, listChanges);
            Assert.Same(rows, table.CurrentPageRows);
            Assert.Same(gridRow, Assert.Single(grid.Items.Cast<FeatureRow>()));
            Assert.Same(gridRow, Assert.Single(grid.SelectedItems.Cast<FeatureRow>()));
            Assert.Same(row, Assert.Single(table.HighlightedFeatures));
        });
    }

    [Fact]
    public void UndoOfAnEdit_ShowsTheOldValueInTheCell()
    {
        WithTable(null, (table, row, view, grid) =>
        {
            var gridRow = table.FindRow(row)!;

            grid.CurrentCell = new DataGridCellInfo(gridRow, grid.Columns[0]);

            Assert.True(grid.BeginEdit());

            row.Attributes["name"] = "b";

            table.RequestCommitEdit!.Invoke();

            Pump(view);

            Assert.Equal(FeatureStatus.Updated, gridRow.Status);

            grid.SelectedItem = gridRow;

            Pump(view);

            table.UndoCurrentRowChangesAsync().GetAwaiter().GetResult();

            Pump(view);

            Assert.Equal(FeatureStatus.Unchanged, gridRow.Status);
            Assert.Equal("a", gridRow.Attributes["name"]);

            var cell = grid.Columns[0].GetCellContent(gridRow) as TextBlock;

            Assert.Equal("a", cell?.Text);
        });
    }

    [Fact]
    public void UnsavedOnly_ListsTheChangedRows_OfAnyEditableLayer_AndSwitchesItselfOff()
    {
        WithTable(null, (table, row, view, grid) =>
        {
            var source = (IEditableVectorDataSource)table.AssociatedLayer.DataSource;

            // nothing unsaved: no switch
            Assert.False(table.ShowUnsavedChangesNote);

            var added = Geometry<Point>.Create(2, 2, SridHelper.WebMercator).AsFeature();

            added.Id = 2;
            added.Attributes = new Dictionary<string, object> { ["name"] = "b" };

            source.Add(added);
            table.Features.Add(added);

            Pump(view);

            Assert.True(table.ShowUnsavedChangesNote);
            Assert.Equal(1, table.UnsavedChangesCount);
            Assert.Equal(2, grid.Items.Count);

            table.ShowUnsavedChangesOnly = true;

            Pump(view);

            Assert.Same(added, Assert.Single(grid.Items.Cast<FeatureRow>()).Feature);

            // the last change undone (from outside the table): the new row leaves, and the whole table is back
            source.UndoChanges(added);

            Pump(view);

            Assert.False(table.ShowUnsavedChangesOnly);
            Assert.False(table.ShowUnsavedChangesNote);
            Assert.Same(row, Assert.Single(grid.Items.Cast<FeatureRow>()).Feature);
            Assert.DoesNotContain(added, table.Features);
        });
    }
}
