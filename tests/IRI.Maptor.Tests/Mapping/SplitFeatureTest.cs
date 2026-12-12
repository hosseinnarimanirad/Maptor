using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Layers;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Tests.Common;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// A line split in an edit becomes separate features: the longest piece stays the feature that was edited, the
/// others are new features with a copy of its attributes.
/// </summary>
[Collection(WpfCollection.Name)]
public class SplitFeatureTest
{
    private const int Srid = SridHelper.WebMercator;

    private static Geometry<Point> Line(params (double X, double Y)[] points)
        => Geometry<Point>.Create(points.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, Srid);

    private static Geometry<Point> MultiLine(params Geometry<Point>[] lines)
        => Geometry<Point>.Create(lines.ToList(), GeometryType.MultiLineString, Srid);

    private static (SelectedLayer Table, MemoryDataSource Source, Feature<Point> Feature) CreateTable()
    {
        var feature = new Feature<Point>(Line((0, 0), (100, 0)), new Dictionary<string, object> { ["name"] = "a", ["size"] = 5 }) { Id = 7 };

        var source = new MemoryDataSource(new[] { feature }, resetIds: false);

        var layer = new VectorLayer("table", source, VisualParameters.CreateNew(1),
                                    LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.GdiPlus,
                                    IRI.Maptor.Presentation.Core.Models.ScaleInterval.All);

        var table = new SelectedLayer(null!, layer, Field.FromDictionary(feature.Attributes))
        {
            Features = new ObservableCollection<Feature<Point>>(new[] { feature }),
        };

        return (table, source, feature);
    }

    [Fact]
    public void Of_PutsTheFeatureThatStaysFirst_ThenTheOthersLongestFirst()
    {
        // parts of 20, 50 and 30; the last one stays what the feature was
        var after = MultiLine(Line((0, 0), (20, 0)), Line((20, 0), (70, 0)), Line((70, 0), (100, 0)));

        var pieces = SplitPieces.Of(Line((0, 0), (100, 0)), after, new[] { 1, 2, 0 });

        Assert.NotNull(pieces);
        Assert.Equal(3, pieces!.Count);
        Assert.All(pieces, p => Assert.Equal(GeometryType.LineString, p.Type));
        Assert.All(pieces, p => Assert.Equal(Srid, p.Srid));

        Assert.Equal(new[] { 70d, 20d, 0d }, pieces.Select(p => p.Points![0].X));
    }

    [Fact]
    public void Of_AFeatureOfSeveralParts_IsOneGeometry()
    {
        var after = MultiLine(Line((0, 0), (30, 0)), Line((40, 0), (100, 0)), Line((0, 10), (10, 10)));

        var pieces = SplitPieces.Of(after, after, new[] { 0, 0, 1 });

        Assert.Equal(2, pieces!.Count);
        Assert.Equal(GeometryType.MultiLineString, pieces[0].Type);
        Assert.Equal(2, pieces[0].Geometries!.Count);
        Assert.Equal(GeometryType.LineString, pieces[1].Type);
        Assert.Equal(10, pieces[1].Points![1].X);
    }

    [Fact]
    public void Of_IsNull_WhenTheLineStaysOneFeature()
    {
        var line = Line((0, 0), (100, 0));
        var parts = MultiLine(Line((0, 0), (30, 0)), Line((30, 0), (100, 0)));

        // still one line
        Assert.Null(SplitPieces.Of(line, Line((0, 0), (80, 10)), new[] { 0 }));

        // cut into parts only, whatever the line was
        Assert.Null(SplitPieces.Of(line, parts, System.Array.Empty<int>()));
        Assert.Null(SplitPieces.Of(parts, parts, new[] { 0, 0 }));
        Assert.Null(SplitPieces.Of(line, parts, null));

        // numbers that are not those of its parts
        Assert.Null(SplitPieces.Of(line, parts, new[] { 0, 1, 2 }));

        Assert.Null(SplitPieces.Of(null, parts, new[] { 0, 1 }));
        Assert.Null(SplitPieces.Of(line, null, new[] { 0, 1 }));
    }

    [Fact]
    public void OfParts_GivesPolygonsWhole_TheBiggestFirst_AndNothingForASinglePart()
    {
        Geometry<Point> Square(double x, double size)
            => Geometry<Point>.Create(
                new[] { Geometry<Point>.Create(new[] { new Point(x, 0), new Point(x + size, 0), new Point(x + size, size), new Point(x, size) }.ToList(), GeometryType.LineString, Srid) }.ToList(),
                GeometryType.Polygon, Srid);

        var multi = Geometry<Point>.Create(new[] { Square(0, 10), Square(100, 30) }.ToList(), GeometryType.MultiPolygon, Srid);

        var parts = SplitPieces.OfParts(multi);

        Assert.Equal(2, parts!.Count);
        Assert.All(parts, p => Assert.Equal(GeometryType.Polygon, p.Type));
        Assert.Equal(900, parts[0].EuclideanArea, 6);

        Assert.Null(SplitPieces.OfParts(Line((0, 0), (100, 0))));
        Assert.Null(SplitPieces.OfParts(Square(0, 10)));
    }

    [Fact]
    public void SeparateParts_MakesEveryPartAFeature_AndIsOfferedOnlyForAMultiPartRow()
    {
        WpfTestHost.Run(() =>
        {
            var (table, source, feature) = CreateTable();

            table.HighlightedFeatures = new ObservableCollection<Feature<Point>> { feature };

            // a single line: nothing to separate
            Assert.False(table.SeparatePartsCommand.CanExecute(null));
            Assert.False(table.SeparateParts(feature));

            table.UpdateGeometry(feature, MultiLine(Line((0, 0), (20, 0)), Line((30, 0), (100, 0))));

            Assert.True(table.SeparatePartsCommand.CanExecute(null));
            Assert.True(table.SeparateParts(feature));

            Assert.Equal(2, table.Features!.Count);
            Assert.Equal(GeometryType.LineString, feature.TheGeometry.Type);
            Assert.Equal(30, feature.TheGeometry.Points![0].X);
            Assert.Equal(7, feature.Id);
            Assert.Equal("a", table.Features[1].Attributes["name"]);

            Assert.Equal(1, source.NumberOfUpdatedFeatures);
            Assert.Equal(1, source.NumberOfAddedFeatures);

            // and no more: each feature is one line now
            Assert.False(table.SeparatePartsCommand.CanExecute(null));
        });
    }

    [Fact]
    public void SplitFeature_KeepsTheFeature_AndAddsTheOtherPieces()
    {
        WpfTestHost.Run(() =>
        {
            var (table, source, feature) = CreateTable();

            var pieces = SplitPieces.Of(feature.TheGeometry, MultiLine(Line((0, 0), (20, 0)), Line((20, 0), (70, 0)), Line((70, 0), (100, 0))), new[] { 1, 0, 2 })!;

            Assert.True(table.SplitFeature(feature, pieces));

            Assert.Equal(3, table.Features!.Count);

            // the feature keeps its ID and gets the longest piece
            Assert.Same(feature, table.Features[0]);
            Assert.Equal(7, feature.Id);
            Assert.Equal(20, feature.TheGeometry.Points![0].X);
            Assert.Equal(70, feature.TheGeometry.Points[1].X);

            var added = table.Features.Skip(1).ToList();

            Assert.Equal(2, added.Select(f => f.Id).Distinct().Count());
            Assert.DoesNotContain(7, added.Select(f => f.Id));

            // a copy of the attributes, not the same dictionary
            Assert.All(added, f => Assert.Equal("a", f.Attributes["name"]));
            Assert.All(added, f => Assert.Equal(5, f.Attributes["size"]));
            Assert.All(added, f => Assert.NotSame(feature.Attributes, f.Attributes));

            // one updated and two added: what an edit and two Adds by hand leave
            Assert.Equal(1, source.NumberOfUpdatedFeatures);
            Assert.Equal(2, source.NumberOfAddedFeatures);
        });
    }

    [Fact]
    public void SplitFeature_WithOnePieceLeft_IsAnOrdinaryEdit()
    {
        WpfTestHost.Run(() =>
        {
            var (table, source, feature) = CreateTable();

            Assert.True(table.SplitFeature(feature, new[] { Line((0, 0), (40, 0)) }));

            Assert.Single(table.Features!);
            Assert.Equal(1, source.NumberOfUpdatedFeatures);
            Assert.Equal(0, source.NumberOfAddedFeatures);
        });
    }
}
