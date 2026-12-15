using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;

using Xunit;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>Several features added to an editable source at once: one change of the source. Made-up points.</summary>
public class MemoryDataSourceBulkAddTest
{
    private static Feature<Point> PointFeature(double x, double y, string name)
    {
        var feature = Geometry<Point>.Create(x, y, SridHelper.WebMercator).AsFeature();

        feature.Attributes = new Dictionary<string, object> { ["Name"] = name };

        return feature;
    }

    private static List<Feature<Point>> Three() => new() { PointFeature(10, 10, "a"), PointFeature(20, 40, "b"), PointFeature(30, 20, "c") };

    [Fact]
    public async Task AddingSeveral_MakesThemNew_AndTellsFollowersOnce()
    {
        var source = new MemoryDataSource(new List<Feature<Point>> { PointFeature(0, 0, "first") });

        var changes = 0;

        source.ChangesChanged += (_, _) => changes++;

        var added = Three();

        source.Add(added);

        Assert.Equal(1, changes);
        Assert.Equal(3, source.NumberOfAddedFeatures);
        Assert.True(source.HasPendingChanges);
        Assert.All(added, f => Assert.Equal(FeatureStatus.New, f.Status));
        Assert.All(added, f => Assert.True(source.Holds(f)));
        Assert.Equal(4, (await source.GetAsFeatureSetAsync((Geometry<Point>?)null)).Features.Count);

        // the extent covers them
        Assert.Equal(30, source.WebMercatorExtent.XMax);
        Assert.Equal(40, source.WebMercatorExtent.YMax);

        // and they are undone together, as before
        source.UndoChanges(added);

        Assert.Equal(0, source.NumberOfAddedFeatures);
        Assert.False(source.HasPendingChanges);
    }

    [Fact]
    public void AddingNone_ChangesNothing()
    {
        var source = new MemoryDataSource(new List<Feature<Point>> { PointFeature(0, 0, "first") });

        var changes = 0;

        source.ChangesChanged += (_, _) => changes++;

        source.Add(new List<Feature<Point>>());
        source.Add((IReadOnlyCollection<Feature<Point>>)null!);

        Assert.Equal(0, changes);
        Assert.False(source.HasPendingChanges);
    }

    [Fact]
    public void AFeatureTheSourceRefuses_StopsThere_AndFollowersStillHear()
    {
        var source = new MemoryDataSource(new List<Feature<Point>> { PointFeature(0, 0, "first") });

        var changes = 0;

        source.ChangesChanged += (_, _) => changes++;

        var line = Geometry<Point>.Create(new List<Point> { new(0, 0), new(5, 5) }, GeometryType.LineString, SridHelper.WebMercator).AsFeature();

        var added = new List<Feature<Point>> { PointFeature(10, 10, "a"), line, PointFeature(30, 20, "c") };

        Assert.ThrowsAny<Exception>(() => source.Add(added));

        // the one before the refused feature is in the source, and the source said so
        Assert.Equal(1, source.NumberOfAddedFeatures);
        Assert.Equal(1, changes);
    }
}
