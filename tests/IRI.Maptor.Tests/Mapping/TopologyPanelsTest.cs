using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Core.Topology.Checking;
using IRI.Maptor.Core.Topology.Findings;
using IRI.Maptor.Core.Topology.Fixes;
using IRI.Maptor.Core.Topology.FixTypes;
using IRI.Maptor.Core.Topology.Rules;
using IRI.Maptor.Core.Topology.RuleTypes;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Topology;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Tests.Common;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>The Topology tab's workspace, panels and overlay on synthetic map layers near 51° E, 35.7° N.</summary>
[Collection(WpfCollection.Name)]
public class TopologyPanelsTest : IDisposable
{
    // every rules panel made here is detached afterwards: a panel left subscribed to language switches would
    // rebuild its groups when a later test switches language, on this test's ended thread
    private readonly List<TopologyRulesPanelViewModel> _rulesPanels = new();

    private TopologyRulesPanelViewModel NewRulesPanel(TopologyWorkspace workspace)
    {
        var panel = new TopologyRulesPanelViewModel(workspace);

        _rulesPanels.Add(panel);

        return panel;
    }

    public void Dispose() => _rulesPanels.ForEach(p => p.Detach());

    private sealed class TestMap : MapViewModelBase
    {
    }

    /// <summary>A map whose user may not edit geometries (D34).</summary>
    private sealed class ReadOnlyMap : MapViewModelBase
    {
        public override bool CanEditGeometry => false;
    }

    private const double MetreOfLatitude = 1 / 110_950.0;

    private static Point WebMercator(double longitude, double latitude) => MapProjects.GeodeticWgs84ToWebMercator(new Point(longitude, latitude));

    private static Feature<Point> Tower(int id, double longitude, double latitude)
        => new(Geometry<Point>.Create(new List<Point> { WebMercator(longitude, latitude) }, GeometryType.Point, SridHelper.WebMercator)) { Id = id };

    private static Feature<Point> Route(int id, params (double Longitude, double Latitude)[] points)
        => new(Geometry<Point>.Create(points.Select(p => WebMercator(p.Longitude, p.Latitude)).ToList(), GeometryType.LineString, SridHelper.WebMercator)) { Id = id };

    private static VectorLayer Layer(string name, MemoryDataSource source)
        => new(name, source,
               new IRI.Maptor.Presentation.Wpf.VisualParameters(null, System.Windows.Media.Brushes.Red, 1, 1),
               IRI.Maptor.Presentation.Core.LayerType.VectorLayer, IRI.Maptor.Presentation.Core.RenderMode.Default,
               IRI.Maptor.Presentation.Core.RasterizationMethod.DrawingVisual, IRI.Maptor.Presentation.Core.Models.ScaleInterval.All);

    private static TopologyRuleSet Rules() => new("test", 1,
        new[] { new TopologyLayer("Tower", GeometryType.Point), new TopologyLayer("Route", GeometryType.LineString), new TopologyLayer("Pole", GeometryType.Point) },
        new[]
        {
            new TopologyRule("t.onRoute", PointOnLineRuleType.TypeId, "Tower", "Route"),
            new TopologyRule("t.ends", LineEndCoveredRuleType.TypeId, "Route", "Tower"),
            new TopologyRule("t.poles", DistinctPointsRuleType.TypeId, "Pole"),
        });

    private sealed class Fixture
    {
        public Fixture(MapViewModelBase? map = null)
        {
            Towers = new MemoryDataSource(new[]
            {
                Tower(1, 51.0, 35.7),
                Tower(2, 51.001, 35.7),
                Tower(3, 51.0005, 35.7 + 0.8 * MetreOfLatitude),     // 0.8 m off the route: near line
            }, resetIds: false);

            Routes = new MemoryDataSource(new[] { Route(10, (51.0, 35.7), (51.001, 35.7)) }, resetIds: false);

            var layers = new Dictionary<string, VectorLayer> { ["Tower"] = Layer("towers", Towers), ["Route"] = Layer("routes", Routes) };

            Map = map ?? new TestMap();
            Workspace = new TopologyWorkspace(Map, Rules(), StandardRuleTypes.CreateCatalog(),
                entity => layers.TryGetValue(entity, out var layer) ? new[] { layer } : Array.Empty<VectorLayer>());
            Overlay = new TopologyOverlay(Map);

            // Every rule starts off (2026-12-06); these tests check with all of them, as a user who turned them on.
            TurnOnAllRules();
        }

        public void TurnOnAllRules()
        {
            foreach (var rule in Workspace.RuleSet.Rules)
                Workspace.UpdateRule(rule.WithEnabled(true));
        }

        public MemoryDataSource Towers { get; }

        public MemoryDataSource Routes { get; }

        public MapViewModelBase Map { get; }

        public TopologyWorkspace Workspace { get; }

        public TopologyOverlay Overlay { get; }

        public Task<TopologyCheckResult> CheckAsync() => Workspace.CheckAsync(TopologyCheckScope.WholeData, null, CancellationToken.None);
    }

    /// <summary>Runs the body on an STA thread with a pumping dispatcher, as the map's UI thread has.</summary>
    private static void OnUiThread(Func<Task> body)
    {
        Exception? failure = null;

        WpfTestHost.Run(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

            var frame = new DispatcherFrame();
            var task = body();

            task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);

            Dispatcher.PushFrame(frame);

            failure = task.Exception?.GetBaseException();
        });

        if (failure is not null)
            throw new InvalidOperationException($"Test body threw: {failure}", failure);
    }

    [Fact]
    public void Workspace_ChecksTheLoadedLayers_AndSkipsRulesOfMissingOnes() => OnUiThread(async () =>
    {
        var f = new Fixture();

        var result = await f.CheckAsync();

        var issue = Assert.Single(result.Issues);
        Assert.Equal(PointOnLineRuleType.NearLine, issue.Kind);

        Assert.Equal(new[] { "t.poles" }, f.Workspace.SkippedRules.Select(r => r.Id).ToArray());
        Assert.True(f.Workspace.HasResult);
        Assert.Null(f.Workspace.Comparison);

        Assert.Equal(TopologyLayerState.Loaded, f.Workspace.StateOf("Tower"));
        Assert.Equal(TopologyLayerState.NotLoaded, f.Workspace.StateOf("Pole"));
    });

    [Fact]
    public void Workspace_SecondCheckOfTheSameScope_TellsNewAndGone() => OnUiThread(async () =>
    {
        var f = new Fixture();

        await f.CheckAsync();

        // The near tower is deleted (its issue goes) and a tower far from every route is added (a new issue).
        var near = (await f.Workspace.MapFeaturesAsync("Tower", new long[] { 3 })).Single().Feature;
        f.Towers.Remove(near);
        f.Towers.Add(Tower(4, 51.0005, 35.71));

        await f.CheckAsync();

        Assert.NotNull(f.Workspace.Comparison);
        Assert.Equal(PointOnLineRuleType.FarFromLines, Assert.Single(f.Workspace.Comparison!.New).Kind);
        Assert.Equal(PointOnLineRuleType.NearLine, Assert.Single(f.Workspace.Comparison.Gone).Kind);
    });

    [Fact]
    public void Workspace_SessionSettings_ChangeTheCheck_AndReset() => OnUiThread(async () =>
    {
        var f = new Fixture();

        var rule = f.Workspace.RuleSet.FindRule("t.onRoute")!;
        f.Workspace.UpdateRule(rule.WithParameters(rule.Parameters.With("distance", 1.0)));

        Assert.True(f.Workspace.HasSessionChanges);
        Assert.Empty((await f.CheckAsync()).Issues);
        Assert.True(f.Workspace.CheckedWithSessionChanges);

        f.Workspace.ResetSettings();

        Assert.False(f.Workspace.HasSessionChanges);
        Assert.All(f.Workspace.RuleSet.Rules, r => Assert.False(r.Enabled));

        f.TurnOnAllRules();

        Assert.False(f.Workspace.HasSessionChanges);
        Assert.Single((await f.CheckAsync()).Issues);
        Assert.False(f.Workspace.CheckedWithSessionChanges);
    });

    /// <summary>
    /// Every rule starts off, whatever the app declares, so a long check never starts by mistake (2026-12-06); switching
    /// rules on is not a changed setting, and the Check panel says why it cannot run.
    /// </summary>
    [Fact]
    public void Workspace_StartsWithEveryRuleOff_AndTheCheckPanelSaysSo() => OnUiThread(async () =>
    {
        var map = new TestMap();
        var workspace = new TopologyWorkspace(map, Rules(), StandardRuleTypes.CreateCatalog(), _ => Array.Empty<VectorLayer>());

        Assert.All(Rules().Rules, r => Assert.True(r.Enabled));
        Assert.All(workspace.RuleSet.Rules, r => Assert.False(r.Enabled));
        Assert.False(workspace.HasSessionChanges);
        Assert.False(workspace.CanReset);

        var check = new TopologyCheckPanelViewModel(workspace, () => { });
        await check.RefreshAsync();

        Assert.False(check.CanCheck);
        Assert.Contains(TopologyMessages.Text("topology_check_noRules")!, check.Warning);

        var rules = NewRulesPanel(workspace);
        rules.Rules[0].IsEnabled = true;

        Assert.False(workspace.HasSessionChanges);
        Assert.True(workspace.CanReset);
        Assert.False(rules.Rules[0].IsChanged);
        Assert.True(rules.ResetAllCommand.CanExecute(null));

        rules.ResetAllCommand.Execute(null);
        Assert.All(workspace.RuleSet.Rules, r => Assert.False(r.Enabled));
    });

    [Fact]
    public void IssuesPanel_GroupsFiltersAndDescribesTheIssues() => OnUiThread(async () =>
    {
        var f = new Fixture();
        f.Towers.Add(Tower(4, 51.0005, 35.71));   // far from every route

        var panel = new TopologyIssuesPanelViewModel(f.Workspace, f.Overlay);

        await f.CheckAsync();

        Assert.Equal(2, panel.Rows.Count);
        Assert.Equal(2, panel.ErrorCount);
        Assert.Equal(2, panel.VisibleIssues.Count);
        // one flat list: the rule's header row, then its two issues
        Assert.Equal(3, panel.Items.Count);
        Assert.IsType<TopologyIssueGroupHeader>(panel.Items[0]);
        Assert.Equal(2, panel.VisibleRows.Count);

        // a header row is never the selection
        panel.SelectedItem = panel.Items[0];
        Assert.Null(panel.Selected);

        panel.Search = "4";
        Assert.Single(panel.VisibleIssues);

        panel.Search = string.Empty;
        panel.ShowErrors = false;
        Assert.Empty(panel.VisibleIssues);

        panel.ShowErrors = true;
        panel.Selected = panel.VisibleRows.First(r => r.Issue.Kind == PointOnLineRuleType.NearLine);

        Assert.True(panel.HasSelection);
        Assert.Equal(2, panel.SelectedFeatures.Count);
        Assert.DoesNotContain("{0}", panel.Selected.Sentence);
        Assert.Contains("[3]", panel.Selected.FeaturesText);

        var row = TopologyIssueExport.Row(panel.Selected);
        Assert.Equal(TopologyIssueExport.Headers().Count, row.Count);
    });

    [Fact]
    public void RulesPanel_ChangesLastTheSession_AndResetAllUndoesThem() => OnUiThread(() =>
    {
        var f = new Fixture();
        var panel = NewRulesPanel(f.Workspace);

        var onRoute = panel.Rules.Single(r => r.Rule.Id == "t.onRoute");

        // Only the parameters a rule set gives are listed; this rule relies on its rule type's defaults.
        Assert.Empty(onRoute.Parameters);

        var near = onRoute.Kinds.Single(k => k.Kind == PointOnLineRuleType.NearLine);
        near.Setting = TopologyKindRow.Options.Single(o => o.Value == TopologyKindSetting.Hidden);

        Assert.True(f.Workspace.RuleSet.FindRule("t.onRoute")!.IsHidden(PointOnLineRuleType.NearLine));
        Assert.True(onRoute.IsChanged);
        Assert.True(panel.HasSessionChanges);

        panel.ResetAllCommand.Execute(null);

        Assert.False(f.Workspace.HasSessionChanges);
        Assert.False(f.Workspace.RuleSet.FindRule("t.onRoute")!.IsHidden(PointOnLineRuleType.NearLine));

        return Task.CompletedTask;
    });

    [Fact]
    public void RulesPanel_GuidePages_OnePerRule_OnOrOff_WithTheCurrentSettings() => OnUiThread(() =>
    {
        // every rule off, as a session starts: the main guide still shows them all
        var workspace = new TopologyWorkspace(new TestMap(), Rules(), StandardRuleTypes.CreateCatalog(), _ => Array.Empty<VectorLayer>());
        var panel = NewRulesPanel(workspace);

        // by layer in the panel: the guide is by rule all the same
        panel.IsByLayer = true;

        var pages = panel.GuidePages();

        Assert.Equal(panel.Rules.Select(r => r.Title).Distinct(), pages.Select(p => p.Title));
        Assert.All(pages, p =>
        {
            Assert.False(string.IsNullOrWhiteSpace(p.Summary), p.Title);
            Assert.NotEmpty(p.Cards);
            Assert.All(p.Cards, c => Assert.NotEqual(IRI.Maptor.Presentation.Wpf.Controls.TopologyGuideCase.None, c.Case));
        });

        var onRoute = panel.Rules.Single(r => r.Rule.Id == "t.onRoute");
        var near = onRoute.Kinds.Single(k => k.Kind == PointOnLineRuleType.NearLine);

        near.Setting = TopologyKindRow.Options.Single(o => o.Value == TopologyKindSetting.Info);

        var card = panel.GuidePages().Single(p => p.Title == onRoute.Title).Cards.Single(c => c.Title == near.Text);

        Assert.Equal(IRI.Maptor.Presentation.Wpf.Controls.TopologyGuideBadge.Notice, card.Badge);

        return Task.CompletedTask;
    });

    [Fact]
    public void MapFeatures_OnALiveLayer_UsesWhatIsLoaded_ThenAsksTheServerByIdOnly_NeverTheWholeLayer() => OnUiThread(async () =>
    {
        // towers 1 and 2 were loaded with the checked area; tower 7 is only on the server
        var live = new LiveSource(
            loaded: new[] { Tower(1, 51.0, 35.7), Tower(2, 51.001, 35.7) },
            server: new[] { Tower(7, 51.2, 35.9) });

        var towers = Layer("towers", live);
        var workspace = new TopologyWorkspace(new TestMap(), Rules(), StandardRuleTypes.CreateCatalog(),
            entity => entity == "Tower" ? new[] { towers } : Array.Empty<VectorLayer>());

        var loadedOnly = await workspace.MapFeaturesAsync("Tower", new long[] { 1 });

        Assert.Equal(1, Assert.Single(loadedOnly).Feature.Id);
        Assert.Same(towers, loadedOnly[0].Layer);
        Assert.Equal(0, live.QueryCalls);

        var withServer = await workspace.MapFeaturesAsync("Tower", new long[] { 2, 7 });

        Assert.Equal(new[] { 2, 7 }, withServer.Select(f => f.Feature.Id).OrderBy(id => id).ToArray());
        Assert.Equal(1, live.QueryCalls);
        Assert.Equal(new object?[] { 7L }, live.LastAskedIds);

        Assert.Equal(0, live.FullReads);
    });

    [Fact]
    public void FeatureSourceById_OnALiveLayer_NeverReadsTheWholeLayer_AndReturnsGeodeticCopies() => OnUiThread(async () =>
    {
        // what a fix preview asks for: the issue's features by id
        var live = new LiveSource(
            loaded: new[] { Tower(1, 51.0, 35.7) },
            server: new[] { Tower(7, 51.2, 35.9) });

        var source = new MapLayerFeatureSource(Layer("towers", live), "Tower");

        var found = await source.GetFeaturesByIdsAsync(new long[] { 1, 7, 99 }, Array.Empty<string>(), CancellationToken.None);

        Assert.Equal(new[] { 1, 7 }, found.Select(f => f.Id).OrderBy(id => id).ToArray());
        Assert.All(found, f => Assert.Equal(SridHelper.GeodeticWGS84, f.TheGeometry.Srid));
        Assert.Equal(51.2, found.Single(f => f.Id == 7).TheGeometry.Points[0].X, 9);

        Assert.Equal(1, live.QueryCalls);
        Assert.Equal(new object?[] { 7L, 99L }, live.LastAskedIds);
        Assert.Equal(0, live.FullReads);

        // the layer's own features are not changed by the geodetic copies
        Assert.Equal(SridHelper.WebMercator, live.GetLoadedFeatures().Features.Single(f => f.Id == 1).TheGeometry.Srid);
    });

    /// <summary>A Live source: a whole-layer read would download everything, so it is counted; the server answers id queries.</summary>
    private sealed class LiveSource(IEnumerable<Feature<Point>> loaded, IEnumerable<Feature<Point>> server)
        : MemoryDataSource(loaded, resetIds: false), IRI.Maptor.Core.Persistence.Abstractions.IServerQueryableVectorDataSource
    {
        private readonly List<Feature<Point>> _server = server.ToList();

        public int FullReads { get; private set; }

        public int QueryCalls { get; private set; }

        public IReadOnlyList<object?>? LastAskedIds { get; private set; }

        public bool CanQueryServer => true;

        public bool IsViewTruncated => false;

        public event EventHandler<bool>? ViewTruncatedChanged { add { } remove { } }

        public FeatureSet<Point> GetLoadedFeatures() => _webMercatorFeatureSet;

        public override Task<FeatureSet<Point>> GetAsFeatureSetAsync(Geometry<Point>? geometry)
        {
            if (geometry is null)
                FullReads++;

            return base.GetAsFeatureSetAsync(geometry);
        }

        public Task<IRI.Maptor.Core.Persistence.Abstractions.FeatureQueryPage> QueryPageAsync(IRI.Maptor.Core.Spatial.Dtos.FeatureQueryDto query, CancellationToken cancellationToken = default)
        {
            QueryCalls++;

            var filter = Assert.Single(query.Filters!);
            Assert.Equal(IRI.Maptor.Core.Spatial.Dtos.FeatureFilterOperator.In, filter.Operator);
            Assert.Equal("Id", filter.Field);

            LastAskedIds = filter.Values;

            var ids = filter.Values!.Select(v => Convert.ToInt64(v)).ToHashSet();

            return Task.FromResult(new IRI.Maptor.Core.Persistence.Abstractions.FeatureQueryPage
            {
                Features = _server.Where(f => ids.Contains(f.Id)).ToList(),
                PageSize = query.PageSize,
            });
        }

        public Task<IRI.Maptor.Core.Spatial.Dtos.DistinctValuesDto> GetDistinctValuesAsync(string fieldName, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IRI.Maptor.Core.Spatial.Dtos.FieldStatisticsDto> GetFieldStatisticsAsync(string fieldName, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IRI.Maptor.Core.Spatial.Dtos.GroupStatisticsDto> GetGroupStatisticsAsync(string fieldName, string? sumFieldName, string? measureKind, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IRI.Maptor.Core.Spatial.Dtos.GeometryStatisticsDto> GetGeometryStatisticsAsync(string? measureKind, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    [Fact]
    public void RulesPanel_AllRules_TurnsEveryRuleOffAndOn_AndShowsTheMixedState() => OnUiThread(() =>
    {
        var f = new Fixture();
        var panel = NewRulesPanel(f.Workspace);
        var changed = new List<string?>();
        panel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.True(panel.AreAllEnabled);

        panel.AreAllEnabled = false;

        Assert.False(panel.AreAllEnabled);
        Assert.All(f.Workspace.RuleSet.Rules, r => Assert.False(r.Enabled));
        Assert.All(panel.Rules, r => Assert.False(r.IsEnabled));
        Assert.False(panel.HasSessionChanges);

        // One rule back on: the box shows the mixed state, and setting null changes nothing.
        changed.Clear();
        panel.Rules.Single(r => r.Rule.Id == "t.ends").IsEnabled = true;

        Assert.Null(panel.AreAllEnabled);
        Assert.Contains(nameof(TopologyRulesPanelViewModel.AreAllEnabled), changed);

        panel.AreAllEnabled = null;
        Assert.Single(f.Workspace.RuleSet.Rules, r => r.Enabled);

        panel.AreAllEnabled = true;

        Assert.True(panel.AreAllEnabled);
        Assert.All(f.Workspace.RuleSet.Rules, r => Assert.True(r.Enabled));

        return Task.CompletedTask;
    });

    /// <summary>
    /// The Rules panel's search (2026-12-06): words in any order, by layer (entity or shown name) or rule title, Arabic
    /// ي/ك found by Persian ی/ک; "All rules" then switches only the rules found. Rules start collapsed.
    /// </summary>
    [Fact]
    public void RulesPanel_SearchFindsByLayer_AndAllRulesActsOnTheRulesFound() => OnUiThread(() =>
    {
        var ruleSet = new TopologyRuleSet("t", 1,
            new[] { new TopologyLayer("تيرك", GeometryType.Point), new TopologyLayer("Route", GeometryType.LineString) },
            new[]
            {
                new TopologyRule("t.poles", DistinctPointsRuleType.TypeId, "تيرك"),
                new TopologyRule("t.routes", GeometryValidRuleType.TypeId, "Route"),
            });
        var workspace = new TopologyWorkspace(new TestMap(), ruleSet, StandardRuleTypes.CreateCatalog(), _ => Array.Empty<VectorLayer>());
        var panel = NewRulesPanel(workspace);

        Assert.All(panel.Rules, r => Assert.False(r.IsExpanded));
        Assert.False(panel.IsSearching);

        panel.Search = "تیرک";
        Assert.Equal(new[] { "t.poles" }, panel.Rules.Where(r => r.IsShown).Select(r => r.Rule.Id));
        Assert.True(panel.IsSearching);

        panel.AreAllEnabled = true;
        Assert.True(workspace.RuleSet.FindRule("t.poles")!.Enabled);
        Assert.False(workspace.RuleSet.FindRule("t.routes")!.Enabled);

        panel.Search = "nothing like it";
        Assert.True(panel.HasNoMatch);

        panel.Search = "";
        Assert.All(panel.Rules, r => Assert.True(r.IsShown));
        Assert.Null(panel.AreAllEnabled);

        // a line layer lists no ring kinds
        Assert.DoesNotContain(panel.Rules.Single(r => r.Rule.Id == "t.routes").Kinds, k => k.Kind == "ZeroAreaRing");

        return Task.CompletedTask;
    });

    /// <summary>
    /// The Rules panel's groups (2026-12-09): by rule, the rules with one title share a header and are told apart by
    /// their layers (a title with one rule is a card of its own); by layer, a rule between two layers is under both. A
    /// group's box switches its rules, a search opens the groups found, and "only on" lists what the next check runs.
    /// </summary>
    [Fact]
    public void RulesPanel_GroupsByRuleOrLayer_AndAGroupSwitchesItsRules() => OnUiThread(() =>
    {
        var ruleSet = new TopologyRuleSet("t", 1,
            new[] { new TopologyLayer("Tower", GeometryType.Point), new TopologyLayer("Route", GeometryType.LineString), new TopologyLayer("Pole", GeometryType.Point) },
            new[]
            {
                new TopologyRule("t.towersValid", GeometryValidRuleType.TypeId, "Tower"),
                new TopologyRule("t.routesValid", GeometryValidRuleType.TypeId, "Route"),
                new TopologyRule("t.polesValid", GeometryValidRuleType.TypeId, "Pole"),
                new TopologyRule("t.onRoute", PointOnLineRuleType.TypeId, "Tower", "Route"),
            });
        var workspace = new TopologyWorkspace(new TestMap(), ruleSet, StandardRuleTypes.CreateCatalog(), _ => Array.Empty<VectorLayer>());
        var panel = NewRulesPanel(workspace);

        // by rule
        Assert.True(panel.IsByRule);
        Assert.Equal(2, panel.Groups.Count);

        var valid = panel.Groups[0];
        var single = panel.Groups[1];

        Assert.True(valid.HasHeader);
        Assert.False(valid.IsOpen);
        Assert.Equal(new[] { "Tower", "Route", "Pole" }, valid.Rows.Select(r => r.Caption));
        Assert.All(valid.Rows, r => Assert.False(r.HasSubCaption));

        Assert.False(single.HasHeader);
        Assert.True(single.IsOpen);
        Assert.True(single.Rows[0].IsStandalone);
        Assert.Equal(single.Rows[0].Title, single.Rows[0].Caption);
        Assert.Equal(single.Rows[0].LayersText, single.Rows[0].SubCaption);

        // the guide lamp is where the rule is named: on the header, or on the row that stands alone
        Assert.True(valid.HasGuide);
        Assert.All(valid.Rows, r => Assert.False(r.HasGuide));
        Assert.False(single.HasGuide);
        Assert.True(single.Rows[0].HasGuide);

        // a header's guide shows every kind of its layers once (the line layer adds kinds a point layer cannot have)
        var guide = TopologyRuleGuide.For(valid.Rows)!;
        Assert.Equal(valid.Title, guide.Title);
        Assert.NotEqual(string.Empty, guide.Summary);
        Assert.Equal(valid.Rows.SelectMany(r => r.Kinds).Select(k => k.Kind).Distinct().Count(), guide.Cards.Count);
        Assert.True(guide.Cards.Count > valid.Rows[0].Kinds.Count);
        Assert.All(guide.Cards, c => Assert.NotEqual(string.Empty, c.Text));
        Assert.All(guide.Cards, c => Assert.NotEqual(IRI.Maptor.Presentation.Wpf.Controls.TopologyGuideCase.None, c.Case));
        Assert.Contains(guide.Cards, c => c.Badge == IRI.Maptor.Presentation.Wpf.Controls.TopologyGuideBadge.Error);

        // a group's box and count
        Assert.False(valid.AreAllEnabled);

        valid.Rows[0].IsEnabled = true;
        Assert.Null(valid.AreAllEnabled);
        Assert.Equal(TopologyMessages.Format("topology_rules_groupCount", 1, 3), valid.CountText);

        valid.AreAllEnabled = true;
        Assert.True(valid.AreAllEnabled);
        Assert.Equal(new[] { "t.towersValid", "t.routesValid", "t.polesValid" }, workspace.RuleSet.Rules.Where(r => r.Enabled).Select(r => r.Id));
        Assert.Equal(TopologyMessages.Format("topology_rules_enabledCount", 3, 4), panel.EnabledText);
        Assert.Null(panel.AreAllEnabled);

        // a search opens the groups found; closing one by hand lasts until the search changes
        panel.Search = "pole";
        Assert.True(valid.IsOpen);
        Assert.True(valid.IsShown);
        Assert.False(single.IsShown);
        Assert.Equal(new[] { "t.polesValid" }, valid.Rows.Where(r => r.IsShown).Select(r => r.Rule.Id));

        valid.IsOpen = false;
        Assert.False(valid.IsOpen);

        panel.Search = "";
        Assert.False(valid.IsOpen);

        // only the rules that are on
        panel.OnlyEnabled = true;
        Assert.True(panel.IsFiltering);
        Assert.True(valid.IsOpen);
        Assert.False(single.IsShown);

        panel.OnlyEnabled = false;
        Assert.True(single.IsShown);

        // a group opened by hand stays open when the rows are built again
        valid.IsOpen = true;

        // by layer
        panel.IsByLayer = true;
        Assert.False(panel.IsByRule);
        Assert.All(panel.Groups, g => Assert.False(g.HasGuide));
        Assert.All(panel.Groups.SelectMany(g => g.Rows), r => Assert.True(r.HasGuide));
        // sorted by layer name, not in the rule set's order
        Assert.Equal(new[] { "Pole", "Route", "Tower" }, panel.Groups.Select(g => g.Title));
        Assert.All(panel.Groups, g => Assert.True(g.HasHeader));

        var towers = panel.Groups.Single(g => g.Title == "Tower");
        Assert.Equal(new[] { "t.towersValid", "t.onRoute" }, towers.Rows.Select(r => r.Rule.Id));
        Assert.Equal(new[] { "t.routesValid", "t.onRoute" }, panel.Groups.Single(g => g.Title == "Route").Rows.Select(r => r.Rule.Id));

        var onRoute = towers.Rows[1];
        Assert.Equal(onRoute.Title, onRoute.Caption);
        Assert.Equal(onRoute.LayersText, onRoute.SubCaption);
        Assert.False(towers.Rows[0].HasSubCaption);

        panel.IsByRule = false;   // the unchecked radio button of the pair: nothing happens
        Assert.True(panel.IsByLayer);

        panel.IsByRule = true;
        Assert.Equal(2, panel.Groups.Count);
        Assert.True(panel.Groups[0].IsOpen);

        return Task.CompletedTask;
    });

    [Fact]
    public void RulesPanel_ReadsPersianDigits_AndRefusesBadNumbers() => OnUiThread(() =>
    {
        var map = new TestMap();
        var ruleSet = new TopologyRuleSet("t", 1, new[] { new TopologyLayer("Tower", GeometryType.Point), new TopologyLayer("Route", GeometryType.LineString) },
            new[] { new TopologyRule("t.onRoute", PointOnLineRuleType.TypeId, "Tower", "Route", new RuleParameters(new Dictionary<string, object> { ["distance"] = 0.5, ["nearDistance"] = 50 })) });
        var workspace = new TopologyWorkspace(map, ruleSet, StandardRuleTypes.CreateCatalog(), _ => Array.Empty<VectorLayer>());
        var panel = NewRulesPanel(workspace);

        var distance = panel.Rules[0].Parameters.Single(p => p.Name == "distance");

        distance.Text = "۱٫۵";
        Assert.True(distance.IsValid);
        Assert.Equal(1.5, workspace.RuleSet.Rules[0].Parameters.GetNumber("distance", 0), 9);

        distance.Text = "abc";
        Assert.False(distance.IsValid);
        Assert.Equal(1.5, workspace.RuleSet.Rules[0].Parameters.GetNumber("distance", 0), 9);

        // A near distance below the distance is a setting that cannot be used.
        panel.Rules[0].Parameters.Single(p => p.Name == "nearDistance").Text = "1";
        Assert.True(panel.HasProblems);

        return Task.CompletedTask;
    });

    [Fact]
    public void CheckPanel_ListsTheLayers_AndRunsTheCheck() => OnUiThread(async () =>
    {
        var f = new Fixture();
        var opened = 0;
        var panel = new TopologyCheckPanelViewModel(f.Workspace, () => opened++);

        await panel.RefreshAsync();

        Assert.Equal(new[] { "Tower", "Route", "Pole" }, panel.Layers.Select(l => l.EntityName).ToArray());
        Assert.True(panel.Layers.Single(l => l.EntityName == "Pole").IsMissing);
        Assert.True(panel.CanCheck);
        Assert.True(panel.HasWarning);   // the "not loaded" note

        panel.CheckCommand.Execute(null);

        for (int i = 0; i < 200 && opened == 0; i++)
            await Task.Delay(10);

        Assert.Equal(1, opened);
        Assert.True(f.Workspace.HasResult);
    });

    [Fact]
    public void Overlay_Plan_SplitsBySeverity_AndLimitsToErrors()
    {
        static TopologyIssue Issue(IssueSeverity severity, int id)
        {
            var finding = new TopologyFinding("r", "k", severity, new[] { new FindingFeature("P", id, FeatureRole.A) },
                Geometry<Point>.Create(51, 35.7, SridHelper.GeodeticWGS84));
            return new TopologyIssue(finding, IssueIdentity.Hash(finding), severity);
        }

        var issues = new[] { Issue(IssueSeverity.Error, 1), Issue(IssueSeverity.Warning, 2), Issue(IssueSeverity.Info, 3) };

        var plan = TopologyOverlay.Plan(issues, issues[1], out var limited);

        Assert.False(limited);
        Assert.Equal(new[] { 1, 1, 1, 1 }, plan.Select(p => p.Geometries.Count).ToArray());
        Assert.All(plan.SelectMany(p => p.Geometries), g => Assert.Equal(SridHelper.WebMercator, g.Srid));

        var many = Enumerable.Range(0, TopologyOverlay.Limit + 1).Select(i => Issue(i % 2 == 0 ? IssueSeverity.Error : IssueSeverity.Warning, i)).ToList();

        var limitedPlan = TopologyOverlay.Plan(many, null, out limited);

        Assert.True(limited);
        Assert.Equal(0, limitedPlan[1].Geometries.Count);
        Assert.Equal(many.Count(i => i.Severity == IssueSeverity.Error), limitedPlan[2].Geometries.Count);
    }

    [Fact]
    public void Views_Load() => OnUiThread(async () =>
    {
        var cache = typeof(IRI.Maptor.Presentation.Wpf.Helpers.SharedResourceDictionary)
            .GetField("_cache", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .GetValue(null) as System.Collections.IDictionary;
        lock (cache!)
            cache.Clear();

        var merged = Application.Current.Resources.MergedDictionaries;
        if (!merged.Any(d => d.Source?.OriginalString.EndsWith("Maptor.All.xaml") == true))
        {
            WpfTestHost.EnsureMahAppsResources();
            merged.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Maptor.All.xaml") });
        }

        var f = new Fixture();
        var issues = new TopologyIssuesPanelViewModel(f.Workspace, f.Overlay);

        await f.CheckAsync();

        _ = new TopologyCheckPanelView { DataContext = new TopologyCheckPanelViewModel(f.Workspace, () => { }) };
        _ = new TopologyIssuesPanelView { DataContext = issues };
        _ = new TopologyRulesPanelView { DataContext = NewRulesPanel(f.Workspace) };

        lock (cache)
            cache.Clear();
    });

    #region Fixes (step 5.1)

    [Fact]
    public void FixSession_AppliesTheFix_AsPendingEdits_AndTheNextCheckFindsNothing() => OnUiThread(async () =>
    {
        var f = new Fixture();
        var fixes = new TopologyFixSession(f.Workspace);

        var issue = Assert.Single((await f.CheckAsync()).Issues);
        Assert.True(fixes.HasFixFor(issue));

        var evaluation = Assert.Single(await fixes.EvaluateAsync(issue, CancellationToken.None));

        // Equal ranks in this rule set: the tower moves onto the route.
        Assert.True(evaluation.CanApply);
        Assert.Equal(PointOntoLineFix.MovePoint, evaluation.Offer.Proposal!.Variant);

        await fixes.ApplyAsync(evaluation);

        Assert.Equal(1, f.Towers.NumberOfUpdatedFeatures);
        Assert.Equal(0, f.Routes.NumberOfUpdatedFeatures);
        Assert.True(fixes.IsPending(issue));
        Assert.Equal(1, fixes.PendingCount);

        // The tower is still in Web Mercator, now on the route.
        var tower = (await f.Workspace.MapFeaturesAsync("Tower", new long[] { 3 })).Single().Feature;
        Assert.Equal(SridHelper.WebMercator, tower.TheGeometry.Srid);
        Assert.Equal(WebMercator(51.0005, 35.7).Y, tower.TheGeometry.Points![0].Y, 3);

        Assert.Empty((await f.CheckAsync()).Issues);
        Assert.Equal(0, fixes.PendingCount);
    });

    /// <summary>An app that keeps its features itself: it gets the edits, the map layers do not.</summary>
    private sealed class RecordingTarget : ITopologyFixTarget
    {
        public string? Refuse { get; set; }

        public List<TopologyFixProposal> Applied { get; } = new();

        public Task<(string Reason, string? LayerName)?> CannotApplyAsync(TopologyFixProposal proposal)
            => Task.FromResult<(string, string?)?>(Refuse is null ? null : (Refuse, null));

        public Task ApplyAsync(TopologyFixProposal proposal, string sessionTitle)
        {
            Applied.Add(proposal);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void FixSession_WithItsOwnTarget_HandsItTheFix_AndLeavesTheLayersAlone() => OnUiThread(async () =>
    {
        // a read-only map: the target, not the map's edit permission, decides
        var f = new Fixture(new ReadOnlyMap());
        var target = new RecordingTarget();
        var fixes = new TopologyFixSession(f.Workspace, target);

        var issue = Assert.Single((await f.CheckAsync()).Issues);
        var evaluation = Assert.Single(await fixes.EvaluateAsync(issue, CancellationToken.None));

        Assert.True(evaluation.CanApply);

        await fixes.ApplyAsync(evaluation);

        Assert.Same(evaluation.Offer.Proposal, Assert.Single(target.Applied));
        Assert.Equal(0, f.Towers.NumberOfUpdatedFeatures);
        Assert.True(fixes.IsPending(issue));

        target.Refuse = FixApplyReasons.CannotRemove;
        var refused = Assert.Single(await fixes.EvaluateAsync(issue, CancellationToken.None));
        Assert.False(refused.CanApply);
        Assert.Equal(FixApplyReasons.CannotRemove, refused.CannotApply!.Value.Reason);
    });

    [Fact]
    public void FixSession_WithoutEditPermission_OffersButCannotApply() => OnUiThread(async () =>
    {
        var f = new Fixture(new ReadOnlyMap());
        var fixes = new TopologyFixSession(f.Workspace);

        var issue = Assert.Single((await f.CheckAsync()).Issues);
        var evaluation = Assert.Single(await fixes.EvaluateAsync(issue, CancellationToken.None));

        Assert.True(evaluation.Offer.IsOffered);
        Assert.False(evaluation.CanApply);
        Assert.Equal(FixApplyReasons.NoPermission, evaluation.CannotApply!.Value.Reason);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixes.ApplyAsync(evaluation));
    });

    [Fact]
    public void IssuesPanel_PreviewThenApply_MarksTheRowPending() => OnUiThread(async () =>
    {
        var f = new Fixture();
        var fixes = new TopologyFixSession(f.Workspace);
        var panel = new TopologyIssuesPanelViewModel(f.Workspace, f.Overlay, fixes);

        await f.CheckAsync();

        var row = panel.VisibleRows.Single();
        panel.Selected = row;

        var fix = panel.Fix!;

        for (int i = 0; i < 200 && fix.IsEvaluating; i++)
            await Task.Delay(10);

        Assert.True(fix.IsVisible);
        Assert.True(fix.CanPreview, fix.Note);
        Assert.Contains("[3]", fix.FixText);
        Assert.DoesNotContain("{", fix.FixText);
        Assert.False(fix.ApplyCommand.CanExecute(null));

        fix.PreviewCommand.Execute(null);
        for (int i = 0; i < 100 && !fix.IsPreviewing; i++)
            await Task.Delay(10);

        Assert.True(fix.IsPreviewing);
        Assert.NotNull(f.Overlay.Preview);

        fix.ApplyCommand.Execute(null);
        for (int i = 0; i < 200 && !row.IsFixPending; i++)
            await Task.Delay(10);

        Assert.True(row.IsFixPending);
        Assert.True(panel.HasPendingFixes);
        Assert.DoesNotContain("{", panel.PendingFixText);
        Assert.Null(f.Overlay.Preview);
        Assert.True(fix.IsPending);
        Assert.False(fix.CanPreview);
    });

    [Fact]
    public void Overlay_PreviewPlan_DrawsBeforeAndAfter_OnTheMap()
    {
        var before = Geometry<Point>.Create(51.0005, 35.70001, SridHelper.GeodeticWGS84);
        var after = Geometry<Point>.Create(51.0005, 35.7, SridHelper.GeodeticWGS84);
        var finding = new TopologyFinding("r", PointOnLineRuleType.NearLine, IssueSeverity.Error, new[] { new FindingFeature("Tower", 3, FeatureRole.A) }, before);

        var proposal = new IRI.Maptor.Core.Topology.Fixes.TopologyFixProposal("t", "v", finding,
            new[] { new IRI.Maptor.Core.Topology.Fixes.FeatureEdit("Tower", 3, before, after), new IRI.Maptor.Core.Topology.Fixes.FeatureEdit("Tower", 4, before, null) },
            new BoundingBox(51, 35.6, 51.1, 35.8));

        var (drawnBefore, drawnAfter) = TopologyOverlay.PreviewPlan(proposal);

        Assert.Equal(2, drawnBefore.Count);
        Assert.Single(drawnAfter);   // a removed feature has no "after"
        Assert.All(drawnBefore.Concat(drawnAfter), g => Assert.Equal(SridHelper.WebMercator, g.Srid));
    }

    [Fact]
    public void FixApplier_ToLayer_KeepsTheLayersSrid()
    {
        var geodetic = Geometry<Point>.Create(51, 35.7, SridHelper.GeodeticWGS84);

        var mercator = TopologyFixApplier.ToLayer(geodetic, SridHelper.WebMercator);
        var zero = TopologyFixApplier.ToLayer(geodetic, 0);
        var same = TopologyFixApplier.ToLayer(geodetic, SridHelper.GeodeticWGS84);

        Assert.Equal(SridHelper.WebMercator, mercator.Srid);
        Assert.Equal(WebMercator(51, 35.7).X, mercator.Points![0].X, 3);
        Assert.Equal(0, zero.Srid);
        Assert.Equal(mercator.Points[0].Y, zero.Points![0].Y, 6);
        Assert.Same(geodetic, same);
    }

    [Fact]
    public void IssuesPanel_DuplicateTowers_ListsTheChoices_AndAppliesTheSelectedOne() => OnUiThread(async () =>
    {
        var towers = new MemoryDataSource(new[] { Tower(1, 51.0, 35.7), Tower(2, 51.0, 35.7) }, resetIds: false);
        var layer = Layer("towers", towers);

        var map = new TestMap();
        var ruleSet = new TopologyRuleSet("t", 1, new[] { new TopologyLayer("Tower", GeometryType.Point) },
            new[] { new TopologyRule("t.distinct", DistinctPointsRuleType.TypeId, "Tower") });
        var workspace = new TopologyWorkspace(map, ruleSet, StandardRuleTypes.CreateCatalog(), e => e == "Tower" ? new[] { layer } : Array.Empty<VectorLayer>());
        workspace.UpdateRule(workspace.RuleSet.Rules[0].WithEnabled(true));
        var overlay = new TopologyOverlay(map);
        var panel = new TopologyIssuesPanelViewModel(workspace, overlay, new TopologyFixSession(workspace));

        await workspace.CheckAsync(TopologyCheckScope.WholeData, null, CancellationToken.None);

        panel.Selected = panel.VisibleRows.Single();

        var fix = panel.Fix!;
        for (int i = 0; i < 200 && fix.IsEvaluating; i++)
            await Task.Delay(10);

        Assert.True(fix.HasChoices);
        Assert.Equal(2, fix.Choices.Count);
        Assert.False(fix.HasFixText);   // the sentences are in the list
        Assert.All(fix.Choices, c => Assert.DoesNotContain("{", c.Text));
        Assert.Same(fix.Choices[0], fix.SelectedChoice);

        // Keep tower 2: tower 1 is deleted.
        fix.SelectedChoice = fix.Choices[1];
        fix.PreviewCommand.Execute(null);
        for (int i = 0; i < 100 && !fix.IsPreviewing; i++)
            await Task.Delay(10);

        fix.ApplyCommand.Execute(null);
        for (int i = 0; i < 200 && !fix.IsPending; i++)
            await Task.Delay(10);

        Assert.Equal(1, towers.NumberOfDeletedFeatures);
        Assert.Equal(new[] { 2 }, (await layer.GetFeaturesAsync()).Features.Select(t => t.Id).ToArray());
    });
    #endregion

    /// <summary>
    /// A language switch reaches the rules panel (2026-12-06): the view in a side panel takes the new flow direction (it
    /// kept the old one and was drawn mirrored), and the rows and the severity choices are built in the new language.
    /// </summary>
    [Fact]
    public void RulesPanel_FollowsALanguageSwitch() => OnUiThread(() =>
    {
        WpfTestHost.EnsureMahAppsResources();

        var merged = Application.Current.Resources.MergedDictionaries;
        if (!merged.Any(d => d.Source?.OriginalString.EndsWith("Maptor.All.xaml") == true))
            merged.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Maptor.All.xaml") });

        var localization = IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance;
        var previous = localization.CurrentCulture;

        localization.SetCulture(System.Globalization.CultureInfo.GetCultureInfo("en-US"));

        try
        {
            var f = new Fixture();
            var rules = NewRulesPanel(f.Workspace);
            var view = new TopologyRulesPanelView { DataContext = rules };
            var window = new Window
            {
                Width = 480, Height = 600, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false,
                WindowStyle = WindowStyle.None, FlowDirection = FlowDirection.RightToLeft,
                Content = new MapSidePanel { PanelContent = view, IsOpen = true },
            };

            window.Show();
            window.UpdateLayout();
            Assert.Equal(FlowDirection.RightToLeft, view.FlowDirection);

            window.FlowDirection = FlowDirection.LeftToRight;
            window.UpdateLayout();
            Assert.Equal(FlowDirection.LeftToRight, view.FlowDirection);
            window.Close();

            var english = rules.Rules[0].Kinds[0].SettingOptions[0].Text;

            localization.SetCulture(System.Globalization.CultureInfo.GetCultureInfo("fa-IR"));

            var persian = rules.Rules[0].Kinds[0].SettingOptions[0].Text;
            Assert.NotEqual(english, persian);
            Assert.Equal(TopologyMessages.SeverityText(IssueSeverity.Error), persian);
            Assert.Equal(TopologyMessages.RuleTitle(rules.Rules[0].Rule), rules.Rules[0].Title);
        }
        finally
        {
            localization.SetCulture(previous);
        }

        return Task.CompletedTask;
    });
}