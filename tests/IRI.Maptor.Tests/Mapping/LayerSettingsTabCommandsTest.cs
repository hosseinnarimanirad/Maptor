using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Exceptions;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Spatial.Validation;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;
using IRI.Maptor.Presentation.Wpf.ViewModels.Map;

using Xunit;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// What the Layer Settings tabs Track Changes and Geometry can do with their selected rows since 2026-12-10:
/// open the changes window, show the features in the attribute table, show several on the map, filter the list
/// by kind; and for Geometry: several rows at once, a list that follows edits made elsewhere, and an honest
/// save message. Made-up features.
/// </summary>
public class LayerSettingsTabCommandsTest
{
    private const int WebMercator = SridHelper.WebMercator;

    #region Track Changes

    private static Feature<Point> PointFeature(int id, string name)
    {
        var feature = Geometry<Point>.Create(id * 10, id * 10, WebMercator).AsFeature();

        feature.Id = id;

        feature.Attributes = new Dictionary<string, object> { ["name"] = name, ["size"] = 1 };

        return feature;
    }

    private static VectorLayer Layer(MemoryDataSource source)
        => new("towers", source, VisualParameters.CreateNew(1),
               LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.GdiPlus,
               IRI.Maptor.Presentation.Core.Models.ScaleInterval.All);

    // three saved features; the first deleted, the second renamed, a fourth added
    private static (MemoryDataSource Source, Feature<Point> Deleted, Feature<Point> Updated, Feature<Point> Added, LayerSettings_TrackChangesViewModel Tab) ChangesTab()
    {
        var features = new List<Feature<Point>> { PointFeature(1, "a"), PointFeature(2, "b"), PointFeature(3, "c") };

        var source = new MemoryDataSource(features, resetIds: false);

        source.Remove(features[0]);

        var old = new Dictionary<string, object>(features[1].Attributes);

        features[1].Attributes["name"] = "renamed";

        Assert.True(source.UpdateAttributes(features[1], old));

        var added = PointFeature(4, "d");

        source.Add(added);

        // its own thread has no dispatcher, so the tab reads the source at once
        LayerSettings_TrackChangesViewModel tab = null!;

        OnPlainThread(() => tab = new LayerSettings_TrackChangesViewModel(Layer(source)));

        return (source, features[0], features[1], added, tab);
    }

    private static void OnPlainThread(Action body)
    {
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            try { body(); }
            catch (Exception ex) { failure = ex; }
        });

        thread.Start();
        thread.Join();

        if (failure is not null)
            throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    private static PendingChangeRow Row(LayerSettings_TrackChangesViewModel tab, Feature<Point> feature)
        => tab.Changes.Single(r => ReferenceEquals(r.Feature, feature));

    [Fact]
    public void ViewChanges_OpensForOneRowOfAnyKind_NotForSeveral()
    {
        var (_, deleted, updated, added, tab) = ChangesTab();

        var opened = new List<Feature<Point>>();

        tab.RequestViewChanges = opened.Add;

        Assert.False(tab.ViewChangesCommand.CanExecute(null));

        foreach (var feature in new[] { updated, added, deleted })
        {
            tab.SelectedRows = [Row(tab, feature)];

            Assert.True(tab.ViewChangesCommand.CanExecute(null));

            tab.ViewChangesCommand.Execute(null);
        }

        Assert.Equal(new[] { updated, added, deleted }, opened);

        tab.SelectedRows = tab.Changes.ToList();

        Assert.False(tab.ViewChangesCommand.CanExecute(null));
    }

    [Fact]
    public async Task ShowInTable_SendsTheSelectedRows_WithoutTheDeletedOnes()
    {
        var (_, deleted, updated, added, tab) = ChangesTab();

        IReadOnlyList<Feature<Point>>? sent = null;

        tab.RequestShowInAttributeTable = features => { sent = features; return Task.CompletedTask; };

        // the attribute table does not list a deleted feature
        tab.SelectedRows = [Row(tab, deleted)];

        Assert.False(tab.ShowInTableCommand.CanExecute(null));

        tab.SelectedRows = tab.Changes.ToList();

        Assert.True(tab.ShowInTableCommand.CanExecute(null));

        await tab.ShowInTableAsync();

        Assert.NotNull(sent);
        Assert.Equal(2, sent!.Count);
        Assert.Contains(updated, sent);
        Assert.Contains(added, sent);
        Assert.DoesNotContain(deleted, sent);
    }

    [Fact]
    public void SeveralSelectedRows_AreShownTogether_WhenTheOwnerCan()
    {
        var (_, deleted, updated, _, tab) = ChangesTab();

        var one = new List<Feature<Point>>();

        var many = new List<IReadOnlyList<Feature<Point>>>();

        tab.RequestShowOnMap = f => { one.Add(f); return Task.CompletedTask; };
        tab.RequestShowManyOnMap = f => { many.Add(f); return Task.CompletedTask; };

        tab.SelectedRows = [Row(tab, updated)];
        tab.SelectedRows = [Row(tab, updated), Row(tab, deleted)];

        Assert.Same(updated, Assert.Single(one));
        Assert.Equal(new[] { updated, deleted }, Assert.Single(many));
        Assert.True(tab.HasHighlight);

        // the same selection handed over again zooms nowhere
        tab.SelectedRows = [Row(tab, updated), Row(tab, deleted)];

        Assert.Single(many);
    }

    [Fact]
    public void KindFilters_HideRowsOfThatKind_AndUnselectThem()
    {
        var (_, deleted, updated, added, tab) = ChangesTab();

        tab.SelectedRows = [Row(tab, deleted), Row(tab, updated)];

        tab.ShowDeleted = false;

        Assert.Equal(2, tab.Changes.Count);
        Assert.DoesNotContain(tab.Changes, r => ReferenceEquals(r.Feature, deleted));
        Assert.Same(updated, Assert.Single(tab.SelectedRows).Feature);

        // the counts are of the layer, not of the list
        Assert.Equal(1, tab.DeletedCount);
        Assert.True(tab.HasChanges);
        Assert.False(tab.IsFilterEmpty);

        tab.ShowAdded = false;
        tab.ShowUpdated = false;

        Assert.Empty(tab.Changes);
        Assert.True(tab.IsFilterEmpty);
        Assert.False(tab.IsEmpty);

        tab.ShowAdded = true;

        Assert.Same(added, Assert.Single(tab.Changes).Feature);
    }

    [Fact]
    public void DataSource_UndoesSeveralFeatures_WithOneNotice()
    {
        var (source, deleted, updated, added, _) = ChangesTab();

        var notices = 0;

        source.ChangesChanged += (_, _) => notices++;

        var stranger = PointFeature(99, "of another source");

        source.UndoChanges(new List<Feature<Point>> { deleted, added, stranger });

        Assert.Equal(1, notices);

        // the deleted one is back, the added one left the source, the renamed one is still pending
        Assert.Equal(FeatureStatus.Unchanged, deleted.Status);
        Assert.False(source.Holds(added));
        Assert.Equal(FeatureStatus.CanceledNew, added.Status);
        Assert.Same(updated, Assert.Single(source.GetCurrentChanges()));
    }

    #endregion

    #region The changes window

    [Fact]
    public void ChangesWindow_AddedFeature_ListsEveryValueAsNew()
    {
        var (_, _, _, added, _) = ChangesTab();

        var window = new FeatureChangesViewModel(added);

        Assert.Equal(new[] { "name", "size" }, window.ChangedAttributes.Select(a => a.Name).OrderBy(n => n));
        Assert.All(window.ChangedAttributes, a => { Assert.Null(a.OldValue); Assert.NotNull(a.NewValue); });
    }

    [Fact]
    public void ChangesWindow_DeletedFeature_ListsItsLastValuesAsOld()
    {
        var (_, deleted, _, _, _) = ChangesTab();

        var window = new FeatureChangesViewModel(deleted);

        Assert.Equal("a", window.ChangedAttributes.Single(a => a.Name == "name").OldValue);
        Assert.All(window.ChangedAttributes, a => Assert.Null(a.NewValue));
    }

    #endregion

    #region Geometry

    private static Feature<Point> Polygon(string name, params (double x, double y)[] ring)
    {
        var points = Geometry<Point>.Create(ring.Select(p => new Point(p.x, p.y)).ToList(), GeometryType.LineString, WebMercator);

        return new(Geometry<Point>.Create(new List<Geometry<Point>> { points }, GeometryType.Polygon, WebMercator),
                   new Dictionary<string, object> { ["name"] = name }) { LabelAttribute = "name" };
    }

    private static Feature<Point> NanPoint(string name)
        => new(Geometry<Point>.Create(new List<Point> { new(double.NaN, 5) }, GeometryType.Point, WebMercator),
               new Dictionary<string, object> { ["name"] = name }) { LabelAttribute = "name" };

    // a valid square, two closed rings (fixable) and two NaN points (delete only)
    private static async Task<(MemoryDataSource Source, List<Feature<Point>> Features, LayerSettings_GeometryViewModel Tab)> CheckedGeometryTab()
    {
        var features = new List<Feature<Point>>
        {
            Polygon("valid", (0, 0), (10, 0), (10, 10), (0, 10)),
            Polygon("closed 1", (20, 0), (30, 0), (30, 10), (20, 10), (20, 0)),
            Polygon("closed 2", (40, 0), (50, 0), (50, 10), (40, 10), (40, 0)),
            NanPoint("nan 1"),
            NanPoint("nan 2"),
        };

        var source = new MemoryDataSource(features);

        var layer = new VectorLayer("parcels", source,
                                    new VisualParameters(null, System.Windows.Media.Brushes.Red, 1, 1),
                                    LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.DrawingVisual,
                                    IRI.Maptor.Presentation.Core.Models.ScaleInterval.All);

        LayerSettings_GeometryViewModel tab = null!;

        // its own thread has no dispatcher, so the tab follows the source at once
        OnPlainThread(() => tab = new LayerSettings_GeometryViewModel(layer, canEditGeometry: true));

        await tab.CheckAsync();

        Assert.Equal(4, tab.Problems.Count);

        return (source, features, tab);
    }

    private static GeometryProblemRow Problem(LayerSettings_GeometryViewModel tab, string name)
        => tab.Problems.Single(p => p.FeatureLabel == name);

    [Fact]
    public async Task SeveralSelectedRows_AreFixedAndDeletedTogether()
    {
        var (source, _, tab) = await CheckedGeometryTab();

        var questions = new List<string>();

        tab.RequestConfirmAsync = q => { questions.Add(q); return Task.FromResult(true); };

        tab.SelectedProblems = tab.Problems.ToList();

        Assert.Null(tab.SelectedProblem);
        Assert.True(tab.FixSelectedCommand.CanExecute(null));
        Assert.True(tab.DeleteSelectedCommand.CanExecute(null));

        // the two that cannot be repaired; the question gives their number
        await tab.DeleteSelectedAsync();

        Assert.Contains("2", Assert.Single(questions));
        Assert.Equal(2, source.NumberOfDeletedFeatures);
        Assert.Equal(new[] { "closed 1", "closed 2" }, tab.Problems.Select(p => p.FeatureLabel));
        Assert.False(tab.IsBusy);

        tab.SelectedProblems = tab.Problems.ToList();

        await tab.FixSelectedAsync();

        Assert.Equal(2, source.NumberOfUpdatedFeatures);
        Assert.True(tab.IsClean);
        Assert.False(string.IsNullOrEmpty(tab.StatusMessage));
    }

    [Fact]
    public async Task ShowInTable_SendsTheSelectedFeatures()
    {
        var (_, features, tab) = await CheckedGeometryTab();

        IReadOnlyList<Feature<Point>>? sent = null;

        tab.RequestShowInAttributeTable = f => { sent = f; return Task.CompletedTask; };

        Assert.False(tab.ShowInTableCommand.CanExecute(null));

        tab.SelectedProblems = [Problem(tab, "closed 1"), Problem(tab, "nan 2")];

        Assert.True(tab.ShowInTableCommand.CanExecute(null));

        await tab.ShowInTableAsync();

        Assert.Equal(new[] { features[1], features[4] }, sent);
    }

    [Fact]
    public async Task KindChips_FilterTheList()
    {
        var (_, _, tab) = await CheckedGeometryTab();

        tab.SelectedProblems = [Problem(tab, "nan 1")];

        tab.Groups.Single(g => g.Kind == GeometryIssueKind.InvalidCoordinate).IsShown = false;

        Assert.Equal(new[] { "closed 1", "closed 2" }, tab.Problems.Select(p => p.FeatureLabel));
        Assert.Empty(tab.SelectedProblems);
        Assert.True(tab.HasProblems);

        tab.Groups.Single(g => g.Kind == GeometryIssueKind.ClosedRing).IsShown = false;

        Assert.Empty(tab.Problems);
        Assert.True(tab.IsFilterEmpty);

        // a kind switched off stays off after the next check
        await tab.CheckAsync();

        Assert.Empty(tab.Problems);
        Assert.All(tab.Groups, g => Assert.False(g.IsShown));
    }

    [Fact]
    public async Task EditsMadeElsewhere_DropDeletedRows_AndMarkTheListOutOfDate()
    {
        var (source, features, tab) = await CheckedGeometryTab();

        Assert.False(tab.IsStale);
        Assert.False(tab.SaveCommand.CanExecute(null));

        // deleted on the map: the row goes, and Save follows the source
        source.Remove(features[3]);

        Assert.DoesNotContain(tab.Problems, p => p.FeatureLabel == "nan 1");
        Assert.Equal(3, tab.Problems.Count);
        Assert.True(tab.IsStale);
        Assert.True(tab.SaveCommand.CanExecute(null));

        // redrawn on the map: its repaired geometry belongs to the old one, so a fix leaves the edit alone
        var redrawn = Polygon("redrawn", (20, 0), (35, 0), (35, 15), (20, 15)).TheGeometry;

        Assert.True(source.UpdateGeometry(features[1], redrawn));

        tab.SelectedProblems = [Problem(tab, "closed 1")];

        Assert.False(tab.FixSelectedCommand.CanExecute(null));

        await tab.FixAllAsync();

        Assert.Same(redrawn, features[1].TheGeometry);

        // the fix ended with a new check: the list is current again
        Assert.False(tab.IsStale);
        Assert.Equal(new[] { "nan 2" }, tab.Problems.Select(p => p.FeatureLabel));
    }

    [Fact]
    public async Task Save_ThatLeavesTheChanges_SaysNothing_AndAFailureIsReported()
    {
        var (source, features, tab) = await CheckedGeometryTab();

        source.Remove(features[3]);

        // the owner's save was refused (a versioned layer the user chose not to submit)
        tab.RequestSaveAsync = () => Task.CompletedTask;

        await tab.SaveAsync();

        Assert.Null(tab.StatusMessage);
        Assert.Null(tab.ErrorMessage);
        Assert.True(tab.HasPendingChanges);

        tab.RequestSaveAsync = () => throw new InvalidOperationException("no address");

        await tab.SaveAsync();

        Assert.Contains("no address", tab.ErrorMessage);
        Assert.False(tab.IsBusy);

        tab.RequestSaveAsync = () => source.SaveChangesAsync();

        await tab.SaveAsync();

        Assert.Null(tab.ErrorMessage);
        Assert.False(string.IsNullOrEmpty(tab.StatusMessage));
        Assert.False(tab.HasPendingChanges);
    }

    #endregion

    #region Check: progress and stop

    [Fact]
    public void Validator_ReportsItsCount_AndStopsWhenAsked()
    {
        var features = Enumerable.Range(0, GeometryValidator.ProgressStep * 2 + 5)
                                 .Select(i => Polygon("p" + i, (0, 0), (10, 0), (10, 10), (0, 10)))
                                 .ToList();

        var counts = new List<int>();

        var report = GeometryValidator.Validate(features, CancellationToken.None, new Counter(counts));

        Assert.True(report.IsClean);
        Assert.Equal(new[] { GeometryValidator.ProgressStep, GeometryValidator.ProgressStep * 2, features.Count }, counts);

        using var cancellation = new CancellationTokenSource();

        // stop at the first report
        var stopper = new Counter(new List<int>(), cancellation.Cancel);

        Assert.Throws<OperationCanceledException>(() => GeometryValidator.Validate(features, cancellation.Token, stopper));
    }

    private sealed class Counter : IProgress<int>
    {
        private readonly List<int> _counts;

        private readonly Action? _onReport;

        public Counter(List<int> counts, Action? onReport = null)
        {
            _counts = counts;
            _onReport = onReport;
        }

        public void Report(int value)
        {
            _counts.Add(value);

            _onReport?.Invoke();
        }
    }

    #endregion
}
