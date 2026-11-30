using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Controls.LayerSettings;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;
using IRI.Maptor.Tests.Common;

using Xunit;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// Layer Settings › Track Changes (LayerSettings_TrackChangesViewModel and its view): the list is the data
/// source's unsaved changes and follows them, an undo of a new feature takes it out of the source, and the
/// selected change is shown on the map. Made-up point features.
/// </summary>
[Collection(WpfCollection.Name)]
public class LayerSettingsTrackChangesTabTest
{
    private static Feature<Point> Feature(int id, string name)
    {
        var feature = Geometry<Point>.Create(id, id, SridHelper.WebMercator).AsFeature();

        feature.Id = id;

        feature.Attributes = new Dictionary<string, object> { ["name"] = name, ["size"] = 1 };

        return feature;
    }

    private static (MemoryDataSource Source, List<Feature<Point>> Features, VectorLayer Layer) Create()
    {
        var features = new List<Feature<Point>> { Feature(1, "a"), Feature(2, "b"), Feature(3, "c") };

        var source = new MemoryDataSource(features, resetIds: false);

        var layer = new VectorLayer("towers", source, VisualParameters.CreateNew(1),
                                    LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.GdiPlus,
                                    IRI.Maptor.Presentation.Core.Models.ScaleInterval.All);

        return (source, features, layer);
    }

    // one of each: the first deleted, the second renamed, a fourth added
    private static Feature<Point> MakeOneChangeOfEachKind(MemoryDataSource source, List<Feature<Point>> features)
    {
        source.Remove(features[0]);

        var old = new Dictionary<string, object>(features[1].Attributes);

        features[1].Attributes["name"] = "renamed";

        Assert.True(source.UpdateAttributes(features[1], old));

        var added = Feature(4, "d");

        source.Add(added);

        return added;
    }

    // the tab defers its reload to its thread's dispatcher (one reload per burst of changes): let it run
    private static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    // a thread of its own, so that the tab's deferred work is this test's alone
    private static void OffTheUiThread(Action body)
    {
        Exception? failure = null;

        var thread = new System.Threading.Thread(() =>
        {
            try { body(); }
            catch (Exception ex) { failure = ex; }
        });

        thread.Start();
        thread.Join();

        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    [Fact]
    public void List_FollowsTheSource_AndSaysWhatChanged() => OffTheUiThread(() =>
    {
        var (source, features, layer) = Create();

        var tab = new LayerSettings_TrackChangesViewModel(layer);

        Assert.True(tab.IsEmpty);
        Assert.False(tab.SaveCommand.CanExecute(null));

        var added = MakeOneChangeOfEachKind(source, features);

        Settle();

        Assert.Equal(3, tab.Changes.Count);
        Assert.Equal((1, 1, 1), (tab.AddedCount, tab.UpdatedCount, tab.DeletedCount));
        Assert.True(tab.SaveCommand.CanExecute(null));
        Assert.True(tab.UndoAllCommand.CanExecute(null));
        Assert.False(tab.UndoSelectedCommand.CanExecute(null));

        var updated = tab.Changes.Single(r => ReferenceEquals(r.Feature, features[1]));

        // the changed field's name only, never a value
        Assert.Equal("name", updated.ChangedText);
        Assert.Equal(FeatureStatus.Updated, updated.Status);

        Assert.Equal(string.Empty, tab.Changes.Single(r => ReferenceEquals(r.Feature, added)).ChangedText);

        // a later change of the same feature keeps its row
        Assert.True(source.UpdateGeometry(features[1], Geometry<Point>.Create(20, 20, SridHelper.WebMercator)));

        Settle();

        Assert.Same(updated, tab.Changes.Single(r => ReferenceEquals(r.Feature, features[1])));
        Assert.Equal("name, " + LocalizationManager.Instance["layerSettings_trackChanges_geometry"], updated.ChangedText);
    });

    [Fact]
    public void UndoSelected_UndoesThoseChangesOnly() => OffTheUiThread(() =>
    {
        var (source, features, layer) = Create();

        var refreshes = 0;

        var tab = new LayerSettings_TrackChangesViewModel(layer) { RequestRefreshMap = () => refreshes++ };

        var added = MakeOneChangeOfEachKind(source, features);

        Settle();

        tab.SelectedRows = tab.Changes.Where(r => !ReferenceEquals(r.Feature, features[1])).ToList();

        Assert.True(tab.UndoSelectedCommand.CanExecute(null));

        tab.UndoSelected();

        // the deleted feature is back, the added one is gone from the source, the renamed one is still pending
        Assert.Equal(FeatureStatus.Unchanged, features[0].Status);
        Assert.True(source.Holds(features[0]));
        Assert.False(source.Holds(added));
        Assert.Equal(FeatureStatus.CanceledNew, added.Status);

        Assert.Same(features[1], Assert.Single(tab.Changes).Feature);
        Assert.Equal(1, refreshes);
        Assert.False(string.IsNullOrEmpty(tab.StatusMessage));
    });

    [Fact]
    public void UndoAll_AsksFirst_AndLeavesNoNewFeatureBehind() => OffTheUiThread(() =>
    {
        var (source, features, layer) = Create();

        var answer = false;

        var tab = new LayerSettings_TrackChangesViewModel(layer) { RequestConfirmAsync = _ => Task.FromResult(answer) };

        var added = MakeOneChangeOfEachKind(source, features);

        Settle();

        tab.UndoAllAsync().GetAwaiter().GetResult();

        Assert.Equal(3, tab.Changes.Count);

        answer = true;

        tab.UndoAllAsync().GetAwaiter().GetResult();

        Assert.True(tab.IsEmpty);
        Assert.False(source.HasPendingChanges);

        // the source is as it was loaded: three features, the old name, and no trace of the added one
        var all = source.GetAsFeatureSetAsync((Geometry<Point>?)null).GetAwaiter().GetResult().Features;

        Assert.Equal(3, all.Count);
        Assert.DoesNotContain(added, all);
        Assert.Equal("b", features[1].Attributes["name"]);
        Assert.All(features, f => Assert.Equal(FeatureStatus.Unchanged, f.Status));
    });

    [Fact]
    public void Save_GoesThroughTheOwner_AndEmptiesTheList() => OffTheUiThread(() =>
    {
        var (source, features, layer) = Create();

        var saves = 0;

        var tab = new LayerSettings_TrackChangesViewModel(layer)
        {
            RequestSaveAsync = async () => { saves++; await source.SaveChangesAsync(); },
        };

        MakeOneChangeOfEachKind(source, features);

        Settle();

        tab.SaveAsync().GetAwaiter().GetResult();

        Assert.Equal(1, saves);
        Assert.True(tab.IsEmpty);
        Assert.Null(tab.ErrorMessage);
        Assert.False(tab.SaveCommand.CanExecute(null));
    });

    [Fact]
    public void OneSelectedChange_IsShownOnTheMap_AndTheHighlightIsCleared() => OffTheUiThread(() =>
    {
        var (source, features, layer) = Create();

        var shown = new List<Feature<Point>>();

        var clears = 0;

        var tab = new LayerSettings_TrackChangesViewModel(layer)
        {
            RequestShowOnMap = f => { shown.Add(f); return Task.CompletedTask; },
            RequestClearHighlight = () => clears++,
        };

        MakeOneChangeOfEachKind(source, features);

        Settle();

        // a deleted feature can still be shown: it keeps its geometry
        var deleted = tab.Changes.Single(r => ReferenceEquals(r.Feature, features[0]));

        tab.SelectedRows = [deleted];

        Assert.Same(features[0], Assert.Single(shown));
        Assert.True(tab.HasHighlight);

        // several rows: nothing to zoom to
        tab.SelectedRows = tab.Changes.ToList();

        Assert.Equal(1, clears);
        Assert.False(tab.HasHighlight);
        Assert.Single(shown);
    });

    [Fact]
    public void View_ListsTheChanges_AndUndoesTheSelectedRow()
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            // before the tab, so that it finds this thread's dispatcher and defers its reloads as in the application
            _ = Dispatcher.CurrentDispatcher;

            var (source, features, layer) = Create();

            var tab = new LayerSettings_TrackChangesViewModel(layer);

            Window? window = null;

            try
            {
                var view = new LayerSettings_TrackChangesView { DataContext = tab };

                window = new Window
                {
                    Content = view,
                    Width = 650,
                    Height = 400,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -10000,
                    Top = -10000,
                    ShowInTaskbar = false,
                    ShowActivated = false,
                };

                window.Show();

                void Pump() => window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                Pump();

                var grid = (DataGrid)view.FindName("changesGrid");

                Assert.Equal(Visibility.Collapsed, grid.Visibility);

                // changes made elsewhere (the map, the attribute table) reach the open tab
                MakeOneChangeOfEachKind(source, features);

                Pump();

                Assert.Equal(Visibility.Visible, grid.Visibility);
                Assert.Equal(3, grid.Items.Count);

                grid.SelectedItem = tab.Changes.Single(r => ReferenceEquals(r.Feature, features[0]));

                Pump();

                Assert.Same(features[0], Assert.Single(tab.SelectedRows).Feature);
                Assert.True(tab.UndoSelectedCommand.CanExecute(null));

                tab.UndoSelectedCommand.Execute(null);

                Pump();

                Assert.Equal(2, grid.Items.Count);
                Assert.Empty(tab.SelectedRows);
                Assert.Equal(FeatureStatus.Unchanged, features[0].Status);
            }
            finally
            {
                window?.Close();
            }
        });
    }
}
