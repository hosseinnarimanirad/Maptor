using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;

using Xunit;
using Xunit.Abstractions;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// Layer Settings › Track Changes with very many unsaved changes: opening the tab, following one more edit and
/// undoing must not take the time of a walk over every feature per change. 100,000 made-up lines, all moved.
/// The limits are loose (a slow machine passes); the measured times are written to the test output.
/// </summary>
public class LayerSettingsTrackChangesScaleTest
{
    private const int Count = 100_000;

    private readonly ITestOutputHelper _output;

    public LayerSettingsTrackChangesScaleTest(ITestOutputHelper output) => _output = output;

    private static Geometry<Point> Line(int i, double shift)
    {
        var points = new List<Point>();

        for (int p = 0; p < 6; p++)
            points.Add(new Point(i * 10 + p + shift, i + p * 2 + shift));

        return Geometry<Point>.CreatePointOrLineString(points, SridHelper.WebMercator);
    }

    private static (MemoryDataSource Source, List<Feature<Point>> Features, VectorLayer Layer) CreateAllMoved()
    {
        var features = new List<Feature<Point>>(Count);

        for (int i = 1; i <= Count; i++)
        {
            var feature = Line(i, 0).AsFeature();

            feature.Id = i;

            feature.Attributes = new Dictionary<string, object> { ["name"] = "line " + i, ["size"] = i };

            features.Add(feature);
        }

        var source = new MemoryDataSource(features, resetIds: false);

        // straight on the feature: the source's own update looks the feature up in its list each time
        for (int i = 0; i < features.Count; i++)
            features[i].UpdateGeometry(Line(i + 1, 0.5));

        var layer = new VectorLayer("lines", source, VisualParameters.CreateNew(1),
                                    LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.GdiPlus,
                                    IRI.Maptor.Presentation.Core.Models.ScaleInterval.All);

        return (source, features, layer);
    }

    private TimeSpan Time(string what, Action action)
    {
        var watch = Stopwatch.StartNew();

        action();

        watch.Stop();

        _output.WriteLine($"{what}: {watch.ElapsedMilliseconds:#,0} ms");

        return watch.Elapsed;
    }

    [Fact]
    public void ManyChanges_OpenFollowAndUndo_StayFast()
    {
        var (source, features, layer) = CreateAllMoved();

        LayerSettings_TrackChangesViewModel tab = null!;

        var open = Time("open the tab", () => tab = new LayerSettings_TrackChangesViewModel(layer));

        Assert.Equal(Count, tab.Changes.Count);
        Assert.Equal(Count, tab.UpdatedCount);

        // The edit itself is the source's and is only written out: a geometry update works out the extent of the
        // whole set again, about 0.3 s here and over a second while other tests run. The tab's part is the reload.
        Time("one more edit (the source)", () => Assert.True(source.UpdateGeometry(features[0], Line(1, 0.75))));

        var follow = Time("following it (the tab)", () => tab.Reload());

        Assert.Equal(Count, tab.Changes.Count);

        tab.SelectedRows = tab.Changes.Take(10_000).ToList();

        var undoSome = Time("undo 10,000 selected", () => tab.UndoSelected());

        Assert.Equal(Count - 10_000, tab.Changes.Count);

        var undoAll = Time("undo all", () => tab.UndoAllAsync().GetAwaiter().GetResult());

        Assert.True(tab.IsEmpty);
        Assert.False(source.HasPendingChanges);
        Assert.All(features, f => Assert.Equal(FeatureStatus.Unchanged, f.Status));

        Assert.True(open < TimeSpan.FromSeconds(2), $"opening took {open}");
        Assert.True(follow < TimeSpan.FromSeconds(1), $"following one edit took {follow}");
        Assert.True(undoSome < TimeSpan.FromSeconds(3), $"undoing 10,000 took {undoSome}");
        Assert.True(undoAll < TimeSpan.FromSeconds(3), $"undoing all took {undoAll}");
    }
}
