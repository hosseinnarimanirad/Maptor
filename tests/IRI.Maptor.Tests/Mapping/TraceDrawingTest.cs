using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf.Models.Settings;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Snapping;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The pieces of Trace below the mouse: the way a click would trace (<see cref="DrawingTracer"/>), which runs of a
/// sketch Backspace takes back whole (<see cref="TracedStretches"/>) and one step of undo for many points
/// (<see cref="EditableFeatureLayer.AsOneUndoStep"/>). Made-up Web Mercator shapes. The mouse is in MapUiTraceTest.
/// </summary>
[Collection(WpfCollection.Name)]
public class TraceDrawingTest
{
    private static Point P(double x, double y) => new(x, y);

    // a 100 × 100 square, as the edges in view
    private static readonly IReadOnlyList<(Point A, Point B)> Square = new List<(Point, Point)>
    {
        (P(0, 0), P(100, 0)), (P(100, 0), P(100, 100)), (P(100, 100), P(0, 100)), (P(0, 100), P(0, 0)),
    };

    private static readonly IReadOnlyList<IReadOnlyList<Point>> NoOwnLines = new List<IReadOnlyList<Point>>();

    [Fact]
    public void Tracer_GoesPastTheNearCorner_AndTheOtherWayPastTheFarOnes()
    {
        var tracer = new DrawingTracer();

        var way = tracer.Find(P(50, 0), P(100, 50), Square, NoOwnLines, 0.1, 2);

        Assert.Equal(new[] { (50d, 0d), (100d, 0d), (100d, 50d) }, way!.Select(p => (p.X, p.Y)));
        Assert.True(tracer.HasOtherWay(P(50, 0), P(100, 50), Square, NoOwnLines, 0.1, 2));

        tracer.OtherWay = true;

        way = tracer.Find(P(50, 0), P(100, 50), Square, NoOwnLines, 0.1, 2);

        Assert.Equal(new[] { (50d, 0d), (0d, 0d), (0d, 100d), (100d, 100d), (100d, 50d) }, way!.Select(p => (p.X, p.Y)));
    }

    [Fact]
    public void Tracer_GivesNothing_AlongOneEdge_OffTheEdges_OrPastTheLimit()
    {
        var tracer = new DrawingTracer();

        // straight along one edge: nothing between the ends to place
        Assert.Null(tracer.Find(P(10, 0), P(90, 0), Square, NoOwnLines, 0.1, 2));

        // the end 10 units off the edge, the reach 2
        Assert.Null(tracer.Find(P(50, 0), P(90, 50), Square, NoOwnLines, 0.1, 2));

        // within the reach it is moved onto the edge
        Assert.NotNull(tracer.Find(P(50, 0), P(98.5, 50), Square, NoOwnLines, 0.1, 2));

        // a line of 2,500 points: past the limit
        var zigzag = Enumerable.Range(0, 2500).Select(i => P(i, i % 2)).ToList();
        var edges = zigzag.Zip(zigzag.Skip(1), (a, b) => (a, b)).ToList();

        Assert.Null(tracer.Find(P(0, 0), P(2499, 1), edges, NoOwnLines, 0.01, 0.1));
    }

    [Fact]
    public void Tracer_FollowsTheShapesOwnLines_WhenTheMapHasNoEdges()
    {
        var tracer = new DrawingTracer();

        // a finished part of the sketch: an L
        var own = new List<IReadOnlyList<Point>> { new List<Point> { P(0, 0), P(100, 0), P(100, 100) } };

        var way = tracer.Find(P(50, 0), P(100, 50), new List<(Point, Point)>(), own, 0.1, 2);

        Assert.Equal(new[] { (50d, 0d), (100d, 0d), (100d, 50d) }, way!.Select(p => (p.X, p.Y)));

        // the part moved: built again, not the old network
        own = new List<IReadOnlyList<Point>> { new List<Point> { P(0, 0), P(100, 0), P(100, 200) } };

        Assert.NotNull(tracer.Find(P(50, 0), P(100, 150), new List<(Point, Point)>(), own, 0.1, 2));
    }

    [Fact]
    public void Stretches_AreTakenBackWhole_OnlyWhileTheSketchEndsWithThem()
    {
        var stretches = new TracedStretches();

        // one point, then a traced run to 8 points, then a plain point
        stretches.Add(1, 8);

        // the plain ninth point goes one by one
        Assert.Null(stretches.TakeBack(9));

        // then the run goes whole
        Assert.Equal(1, stretches.TakeBack(8));
        Assert.Null(stretches.TakeBack(1));

        // a run whose points were taken away another way (Ctrl+Z) is forgotten
        stretches.Add(2, 6);
        stretches.Forget(2);

        Assert.Null(stretches.TakeBack(6));

        // a run of no points is not one
        stretches.Add(3, 3);

        Assert.Null(stretches.TakeBack(3));
    }

    [Fact]
    public void AsOneUndoStep_TakesManyPointsBackInOneUndo_AndBringsThemBackInOneRedo() => EditableFeatureLayerEditTest.RunWithOwnStyles(() =>
    {
        using var sketch = new EditableFeatureLayer(
            "draw", new List<Point> { P(0, 0) }, Transform.Identity, d => d, GeometryType.LineString, (_, _) => { },
            EditableFeatureLayerOptions.CreateDefaultForDrawing(true, true));

        sketch.AddVertex(P(10, 0));

        sketch.AsOneUndoStep(() =>
        {
            sketch.AddVertex(P(20, 0));
            sketch.AddVertex(P(20, 10));
            sketch.AddVertex(P(30, 10));
        });

        Assert.Equal(5, sketch.GetCurrentPartPoints().Count);

        Assert.True(sketch.TryUndo());
        Assert.Equal(2, sketch.GetCurrentPartPoints().Count);

        Assert.True(sketch.TryRedo());
        Assert.Equal(5, sketch.GetCurrentPartPoints().Count);

        // after the group each point is a step again
        sketch.AddVertex(P(40, 10));

        Assert.True(sketch.TryUndo());
        Assert.Equal(5, sketch.GetCurrentPartPoints().Count);
    });

    [Fact]
    public void TheTraceSetting_IsOffAtFirst_AndTheModelSaysWhenItChanges()
    {
        var settings = new MapSettings();

        Assert.False(settings.Snapping_Trace);

        var model = new MapSettingsModel(settings);

        var changed = new List<string?>();

        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        model.Snapping_Trace = true;

        Assert.True(settings.Snapping_Trace);
        Assert.Contains(nameof(MapSettingsModel.Snapping_Trace), changed);
    }
}
