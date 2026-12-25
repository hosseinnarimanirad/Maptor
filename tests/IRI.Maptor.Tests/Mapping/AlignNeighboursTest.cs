using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Analysis;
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
/// "Align neighbours": the polygons the user picks are made to fit the chosen polygon (<see cref="AlignSession"/>)
/// and written as ordinary pending edits (<see cref="SelectedLayer.AlignNeighbours"/>); the chosen polygon and the
/// polygons nobody picked stay as they are.
/// </summary>
[Collection(WpfCollection.Name)]
public class AlignNeighboursTest
{
    private const int Srid = SridHelper.WebMercator;

    private const int ReferenceId = 1, EastId = 2, WestId = 3, AlleyId = 4, CoveredId = 5, RoadId = 6;

    private static Geometry<Point> Ring(bool reversed, params (double X, double Y)[] points)
    {
        var ring = points.Select(p => new Point(p.X, p.Y)).ToList();

        if (reversed)
            ring.Reverse();

        return Geometry<Point>.CreatePolygon(ring, Srid);
    }

    private static double Area(Geometry<Point>? geometry) => geometry is null ? 0 : PolygonMeasure.Area(geometry, isGeodetic: false);

    // An edited parcel between two neighbours: its east side was pushed 3 into the east parcel (an overlap of 15),
    // its west side was pulled 3 in (a pocket of 15 between it and the west parcel). North of it, across an alley
    // 2 wide, another parcel; inside it a small one; and a road, which is not a polygon.
    private static (SelectedLayer Table, MemoryDataSource Source, Dictionary<int, Feature<Point>> Features) CreateTable(bool reversed = false)
    {
        var features = new Dictionary<int, Feature<Point>>
        {
            [ReferenceId] = new(Ring(reversed, (0, 0), (10, 0), (13, 5), (10, 10), (0, 10), (3, 5))),
            [EastId] = new(Ring(reversed, (10, 0), (20, 0), (20, 10), (10, 10))),
            [WestId] = new(Ring(reversed, (-10, 0), (0, 0), (0, 10), (-10, 10))),
            [AlleyId] = new(Ring(reversed, (0, 12), (10, 12), (10, 20), (0, 20))),
            [CoveredId] = new(Ring(reversed, (5, 4), (7, 4), (7, 6), (5, 6))),
            [RoadId] = new(Geometry<Point>.Create(new List<Point> { new(-20, -5), new(30, -5) }, GeometryType.LineString, Srid)),
        };

        foreach (var (id, feature) in features)
        {
            feature.Id = id;
            feature.Attributes = new Dictionary<string, object> { ["name"] = id.ToString() };
        }

        var source = new MemoryDataSource(features.Values.ToList(), resetIds: false);

        var layer = new VectorLayer("parcels", source, VisualParameters.CreateNew(1),
                                    LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.GdiPlus,
                                    IRI.Maptor.Presentation.Core.Models.ScaleInterval.All);

        var table = new SelectedLayer(null!, layer, Field.FromDictionary(features[ReferenceId].Attributes))
        {
            Features = new ObservableCollection<Feature<Point>>(features.Values),
        };

        return (table, source, features);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePolygonsThatOverlapTheReference_ArePickedFromTheStart(bool reversed)
    {
        var (_, source, features) = CreateTable(reversed);

        var session = new AlignSession(source, features[ReferenceId]);

        Assert.Equal(1, session.PickOverlappingAsync().Result);

        var pick = Assert.Single(session.Picked);

        Assert.Equal(EastId, pick.Feature.Id);
        Assert.Equal(85, Area(pick.Alignment.Result), 6);
        Assert.Equal(15, Area(pick.Alignment.Lost), 6);
        Assert.Equal(Srid, pick.Alignment.Result!.Srid);

        // asked again, nothing is picked twice
        Assert.Equal(0, session.PickOverlappingAsync().Result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClick_PicksAPolygon_WithThePocketItTakes_AndASecondClickUnpicksIt(bool reversed)
    {
        var (_, source, features) = CreateTable(reversed);

        var session = new AlignSession(source, features[ReferenceId]);

        Assert.Equal(AlignPick.Picked, session.ToggleAtAsync(new Point(-5, 5)).Result);

        var pick = Assert.Single(session.Picked);

        Assert.Equal(WestId, pick.Feature.Id);
        Assert.Equal(115, Area(pick.Alignment.Result), 6);
        Assert.Equal(15, Area(Assert.Single(pick.Alignment.Gained)), 6);
        Assert.Null(pick.Alignment.Lost);

        Assert.Equal(AlignPick.Unpicked, session.ToggleAtAsync(new Point(-5, 5)).Result);
        Assert.Empty(session.Picked);
    }

    [Fact]
    public void AClick_ThatCannotAlign_SaysWhy_AndPicksNothing()
    {
        var (_, source, features) = CreateTable();

        var session = new AlignSession(source, features[ReferenceId]);

        // across the alley: it stays an alley
        Assert.Equal(AlignPick.NothingToAlign, session.ToggleAtAsync(new Point(5, 15)).Result);

        // the small parcel inside the reference
        Assert.Equal(AlignPick.WouldVanish, session.ToggleAtAsync(new Point(6, 5)).Result);

        // the reference itself, empty ground, a line
        Assert.Equal(AlignPick.NoPolygon, session.ToggleAtAsync(new Point(5, 1)).Result);
        Assert.Equal(AlignPick.NoPolygon, session.ToggleAtAsync(new Point(50, 50)).Result);
        Assert.Equal(AlignPick.NoPolygon, session.ToggleAtAsync(new Point(0, -5)).Result);

        Assert.Empty(session.Picked);
    }

    [Fact]
    public void ALook_SaysWhatAClickWouldDo_AndPicksNothing()
    {
        var (_, source, features) = CreateTable();

        var session = new AlignSession(source, features[ReferenceId]);

        var west = session.PeekAtAsync(new Point(-5, 5)).Result;

        Assert.Same(features[WestId], west.Feature);
        Assert.Equal(AlignPick.Picked, west.Click);

        // across the alley and inside the reference: the polygon and why it would not be picked
        Assert.Equal((features[AlleyId], AlignPick.NothingToAlign), session.PeekAtAsync(new Point(5, 15)).Result);
        Assert.Equal((features[CoveredId], AlignPick.WouldVanish), session.PeekAtAsync(new Point(6, 5)).Result);

        // the reference itself, empty ground
        Assert.Equal((null, AlignPick.NoPolygon), session.PeekAtAsync(new Point(5, 1)).Result);
        Assert.Equal((null, AlignPick.NoPolygon), session.PeekAtAsync(new Point(50, 50)).Result);

        Assert.Empty(session.Picked);

        // once picked, a look elsewhere in the same polygon says the next click unpicks it, and after that picks again
        Assert.Equal(AlignPick.Picked, session.ToggleAtAsync(new Point(-5, 5)).Result);
        Assert.Equal((features[WestId], AlignPick.Unpicked), session.PeekAtAsync(new Point(-6, 4)).Result);

        Assert.Equal(AlignPick.Unpicked, session.ToggleAtAsync(new Point(-5, 5)).Result);
        Assert.Equal((features[WestId], AlignPick.Picked), session.PeekAtAsync(new Point(-6, 4)).Result);
    }

    [Fact]
    public void APolygonTheReferenceWouldCutInPieces_IsNotPicked()
    {
        var (_, source, features) = CreateTable();

        // a bar from x = -1 to x = 5
        var bar = new Feature<Point>(Ring(false, (-1, 4.5), (5, 4.5), (5, 5.5), (-1, 5.5))) { Id = 9, Attributes = new Dictionary<string, object> { ["name"] = "9" } };

        // a strip across the bar: it would leave the bar's two ends, apart
        var cutter = new Feature<Point>(Ring(false, (1, 3), (2, 3), (2, 7), (1, 7))) { Id = 10, Attributes = new Dictionary<string, object> { ["name"] = "10" } };

        source.Add(bar);

        var session = new AlignSession(source, cutter);

        Assert.Equal(AlignPick.WouldSplit, session.ToggleAtAsync(new Point(0, 5)).Result);
        Assert.Empty(session.Picked);
    }

    [Fact]
    public void ADeletedPolygon_IsNotPicked()
    {
        var (_, source, features) = CreateTable();

        source.Remove(features[EastId]);

        var session = new AlignSession(source, features[ReferenceId]);

        Assert.Equal(0, session.PickOverlappingAsync().Result);
        Assert.Equal(AlignPick.NoPolygon, session.ToggleAtAsync(new Point(18, 5)).Result);
    }

    [Fact]
    public void AlignNeighbours_WritesThePicksAsPendingEdits_AndLeavesTheReference()
    {
        var (table, source, features) = CreateTable();

        var reference = features[ReferenceId];
        var referenceBefore = reference.TheGeometry.AsWkt();
        var alleyBefore = features[AlleyId].TheGeometry.AsWkt();

        var session = new AlignSession(source, reference);

        session.PickOverlappingAsync().Wait();
        session.ToggleAtAsync(new Point(-5, 5)).Wait();

        Assert.Equal(2, table.AlignNeighbours(session));

        Assert.Equal(85, Area(features[EastId].TheGeometry), 6);
        Assert.Equal(115, Area(features[WestId].TheGeometry), 6);
        Assert.Equal(FeatureStatus.Updated, features[EastId].Status);
        Assert.Equal(FeatureStatus.Updated, features[WestId].Status);

        Assert.Equal(referenceBefore, reference.TheGeometry.AsWkt());
        Assert.Equal(alleyBefore, features[AlleyId].TheGeometry.AsWkt());
        Assert.Equal(2, source.NumberOfUpdatedFeatures);

        // nothing overlaps the reference any more, no pocket is left
        Assert.Equal(0, PolygonOverlap.Measure(features[EastId].TheGeometry, reference.TheGeometry, false, 1e-6).Area, 6);
        Assert.Equal(0, new AlignSession(source, reference).PickOverlappingAsync().Result);
        Assert.Equal(AlignPick.NothingToAlign, new AlignSession(source, reference).ToggleAtAsync(new Point(-5, 5)).Result);

        // undone as any edit
        source.UndoAllChanges();

        Assert.Equal(100, Area(features[EastId].TheGeometry), 6);
        Assert.Equal(100, Area(features[WestId].TheGeometry), 6);
    }

    [Fact]
    public void TheCommand_IsForOneChosenPolygon_WhenTheMapCanTakeTheClicks()
    {
        var (table, source, features) = CreateTable();

        table.UpdateHighlightedFeatures(new[] { features[ReferenceId] });

        // no map to click on
        Assert.False(table.AlignNeighboursCommand.CanExecute(null));

        table.RequestPickNeighboursAsync = reference => System.Threading.Tasks.Task.FromResult<AlignSession?>(null);

        Assert.True(table.AlignNeighboursCommand.CanExecute(null));

        table.UpdateHighlightedFeatures(new[] { features[RoadId] });

        Assert.False(table.AlignNeighboursCommand.CanExecute(null));

        table.UpdateHighlightedFeatures(new[] { features[ReferenceId], features[EastId] });

        Assert.False(table.AlignNeighboursCommand.CanExecute(null));
    }
}
