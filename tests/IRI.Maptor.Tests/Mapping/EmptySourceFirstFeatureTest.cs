using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The first feature of an empty layer: a source that was loaded with nothing holds the shared
/// <see cref="FeatureSet{T}.Empty"/> (no SRID, no geometry type), and adding to it used to throw "wrong SRID".
/// </summary>
public class EmptySourceFirstFeatureTest
{
    private static Feature<Point> CreatePolygon()
    {
        var ring = new List<Point> { new(0, 0), new(100, 0), new(100, 100), new(0, 100) };

        return Geometry<Point>.CreatePolygon(ring, SridHelper.WebMercator).AsFeature();
    }

    [Fact]
    public void FirstFeature_IsAdded_AndTheSourceLearnsItsKind()
    {
        var source = new MemoryDataSource(Array.Empty<Feature<Point>>());

        Assert.Null(source.GeometryType);

        var polygon = CreatePolygon();

        source.Add(polygon);

        Assert.Single(source.GetAsFeatureSetAsync((Geometry<Point>?)null).Result.Features);
        Assert.Equal(SridHelper.WebMercator, source.Srid);
        Assert.Equal(polygon.GeometryType, source.GeometryType);
        Assert.True(source.HasPendingChanges);
    }

    [Fact]
    public void FirstFeature_LeavesTheSharedEmptySetEmpty()
    {
        var first = new MemoryDataSource(Array.Empty<Feature<Point>>());
        var second = new MemoryDataSource(Array.Empty<Feature<Point>>());

        first.Add(CreatePolygon());

        Assert.Empty(FeatureSet<Point>.Empty.GetAllFeatures());
        Assert.Equal(0, FeatureSet<Point>.Empty.Srid);
        Assert.Empty(second.GetAsFeatureSetAsync((Geometry<Point>?)null).Result.Features);
    }

    [Fact]
    public void TheSharedEmptySet_RefusesAFeature()
    {
        Assert.Throws<InvalidOperationException>(() => FeatureSet<Point>.Empty.Add(CreatePolygon()));
    }

    [Fact]
    public void AnEmptySetOfItsOwn_TakesSridAndKindFromTheFirstFeature()
    {
        // what a Live web layer holds before any feature arrives: the SRID, no geometry type
        var set = FeatureSet<Point>.CreateEmpty(SridHelper.WebMercator, GeometryType.None, null);

        var polygon = CreatePolygon();

        set.Add(polygon);

        Assert.Single(set.Features);
        Assert.Equal(polygon.GeometryType, set.GeometryType);

        // from then on the kind is checked as before
        var point = Geometry<Point>.Create(1, 1, SridHelper.WebMercator).AsFeature();

        Assert.Throws<NotImplementedException>(() => set.Add(point));
    }
}
