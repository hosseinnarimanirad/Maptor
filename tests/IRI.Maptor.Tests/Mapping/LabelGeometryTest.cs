using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Labeling;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// Where the label of a polygon or a line goes, which feature is labelled first, and when a text
/// is not written again (step 4 of the labelling work). Screen pixels, Y downwards.
/// </summary>
public class LabelGeometryTest
{
    private static readonly BoundingBox View = new(0, 0, 400, 200);

    private static Point P(double x, double y) => new(x, y);

    private static Geometry<Point> Polygon(params Point[] ring) => Geometry<Point>.CreatePolygon(ring.ToList(), 0);

    private static Geometry<Point> PolygonWithHole(Point[] outer, Point[] hole)
    {
        var polygon = Polygon(outer);

        polygon.Geometries!.Add(Geometry<Point>.CreatePolygonRing(hole.ToList(), 0));

        return polygon;
    }

    private static Geometry<Point> Line(params Point[] points) => Geometry<Point>.CreatePointOrLineString(points.ToList(), 0);

    private static Geometry<Point> Multi(GeometryType type, params Geometry<Point>[] parts)
        => Geometry<Point>.Create(parts.ToList(), type, 0);

    private static Point[] Square(double x, double y, double half)
        => [P(x - half, y - half), P(x + half, y - half), P(x + half, y + half), P(x - half, y + half)];

    private static bool Contains(Geometry<Point> polygon, double x, double y) => polygon.Contains(P(x, y));

    #region Polygons

    /// <summary>The mean of a U's vertices is in its notch; the label point is in one of its arms.</summary>
    [Fact]
    public void UShapedPolygon_IsLabelledInside()
    {
        var u = Polygon(P(100, 20), P(300, 20), P(300, 180), P(260, 180), P(260, 60), P(140, 60), P(140, 180), P(100, 180));

        var mean = u.GetMeanPoint()!;

        Assert.False(Contains(u, mean.X, mean.Y));

        Assert.True(PolygonLabelPoint.TryFind(u, View, out var x, out var y));

        Assert.True(Contains(u, x, y));
    }

    [Fact]
    public void PolygonWithAHole_IsLabelledBesideTheHole()
    {
        var polygon = PolygonWithHole(Square(200, 100, 90), Square(200, 100, 60));

        Assert.True(PolygonLabelPoint.TryFind(polygon, View, out var x, out var y));

        Assert.True(Contains(polygon, x, y));

        // as far as possible from both rings: in the middle of the band, 15 px from each
        var inBand = Math.Max(Math.Abs(x - 200), Math.Abs(y - 100));

        Assert.InRange(inBand, 72, 78);
    }

    /// <summary>A polygon larger than the picture is labelled in the picture, in the middle of what can be seen.</summary>
    [Fact]
    public void PolygonLargerThanThePicture_IsLabelledInIt()
    {
        var polygon = Polygon(P(-2000, -50), P(300, -50), P(300, 250), P(-2000, 250));

        Assert.True(PolygonLabelPoint.TryFind(polygon, View, out var x, out var y));

        Assert.InRange(x, 0, 300);
        Assert.InRange(y, 0, 200);
    }

    [Fact]
    public void MultiPolygon_IsLabelledOnItsLargestVisiblePart()
    {
        // the larger part is mostly outside the picture
        var multi = Multi(GeometryType.MultiPolygon, Polygon(Square(100, 100, 40)), Polygon(Square(1000, 100, 300)));

        Assert.True(PolygonLabelPoint.TryFind(multi, View, out var x, out var y));

        Assert.InRange(x, 60, 140);
        Assert.InRange(y, 60, 140);
    }

    [Fact]
    public void PolygonOutsideThePicture_HasNoLabelPoint()
    {
        Assert.False(PolygonLabelPoint.TryFind(Polygon(Square(1000, 100, 40)), View, out _, out _));
    }

    /// <summary>A polygon smaller than its label is not searched: the label goes at the mean of its corners.</summary>
    [Fact]
    public void PolygonSmallerThanItsLabel_IsLabelledAtTheMeanOfItsCorners()
    {
        var u = Polygon(P(100, 20), P(300, 20), P(300, 180), P(260, 180), P(260, 60), P(140, 60), P(140, 180), P(100, 180));

        Assert.True(PolygonLabelPoint.TryFind(u, View, minWidth: 250, minHeight: 16, out var x, out var y));

        Assert.Equal(200, x, 6);
        Assert.Equal(110, y, 6);

        // one that can hold it is searched
        Assert.True(PolygonLabelPoint.TryFind(u, View, minWidth: 30, minHeight: 16, out x, out y));

        Assert.True(Contains(u, x, y));
    }

    [Fact]
    public void LongThinPolygon_IsLabelledOnItsMiddleLine()
    {
        var strip = Polygon(P(10, 95), P(390, 95), P(390, 105), P(10, 105));

        Assert.True(PolygonLabelPoint.TryFind(strip, View, out _, out var y));

        Assert.InRange(y, 99, 101);
    }

    #endregion

    #region Lines

    [Fact]
    public void Line_LabelSitsAboveTheMiddle_Level()
    {
        var path = LineLabelPath.Create(Line(P(0, 100), P(200, 100)), View)!;

        Assert.Equal(200, path.Length, 6);

        Assert.True(path.TryGetPosition(50, 10, out var x, out var y, out var angle));

        Assert.Equal(100, x, 6);
        Assert.Equal(90, y, 6);
        Assert.Equal(0, angle, 6);
    }

    [Fact]
    public void LineDrawnRightToLeft_IsNotLabelledUpsideDown()
    {
        var path = LineLabelPath.Create(Line(P(200, 100), P(0, 100)), View)!;

        Assert.True(path.TryGetPosition(50, 10, out _, out var y, out var angle));

        Assert.Equal(0, angle, 6);
        Assert.Equal(90, y, 6);
    }

    [Fact]
    public void VerticalLine_IsLabelledReadingUpwards()
    {
        var path = LineLabelPath.Create(Line(P(100, 10), P(100, 190)), View)!;

        Assert.True(path.TryGetPosition(50, 10, out var x, out _, out var angle));

        Assert.Equal(-90, angle, 6);

        // the label's top is to the left of a line read upwards
        Assert.Equal(90, x, 6);
    }

    [Fact]
    public void SlantingLine_IsLabelledAlongIt()
    {
        var path = LineLabelPath.Create(Line(P(0, 200), P(200, 0)), View)!;

        Assert.True(path.TryGetPosition(50, 0, out var x, out var y, out var angle));

        Assert.Equal(-45, angle, 6);
        Assert.Equal(100, x, 6);
        Assert.Equal(100, y, 6);
    }

    [Fact]
    public void LabelLongerThanTheVisibleLine_HasNoPosition()
    {
        var path = LineLabelPath.Create(Line(P(0, 100), P(40, 100)), View)!;

        Assert.False(path.TryGetPosition(60, 0, out _, out _, out _));
        Assert.True(path.TryGetPosition(30, 0, out _, out _, out _));
    }

    [Fact]
    public void LinePartlyOutsideThePicture_IsLabelledOnTheVisibleMiddle()
    {
        var path = LineLabelPath.Create(Line(P(-1000, 100), P(400, 100)), View)!;

        Assert.Equal(400, path.Length, 6);

        Assert.True(path.TryGetPosition(50, 0, out var x, out _, out _));

        Assert.Equal(200, x, 6);
    }

    [Fact]
    public void LineThatLeavesThePictureAndComesBack_IsLabelledOnItsLongestVisiblePiece()
    {
        // 160 px visible, out above the picture, then 300 px visible
        var line = Line(P(10, 100), P(70, 100), P(70, -100), P(150, -100), P(150, 100), P(350, 100));

        var path = LineLabelPath.Create(line, View)!;

        Assert.True(path.TryGetPosition(50, 0, out var x, out var y, out _));

        Assert.InRange(x, 150, 350);
        Assert.Equal(100, y, 6);
    }

    [Fact]
    public void MultiLine_IsLabelledOnItsLongestVisiblePart()
    {
        var multi = Multi(GeometryType.MultiLineString, Line(P(10, 50), P(60, 50)), Line(P(100, 150), P(300, 150)));

        var path = LineLabelPath.Create(multi, View)!;

        Assert.Equal(200, path.Length, 6);
    }

    [Fact]
    public void LineOutsideThePicture_HasNoPath()
    {
        Assert.Null(LineLabelPath.Create(Line(P(500, 100), P(700, 100)), View));
    }

    /// <summary>On a bend the label's two ends sit on the line: the text is the chord across the middle.</summary>
    [Fact]
    public void BentLine_LabelIsTheChordAcrossTheMiddle()
    {
        var path = LineLabelPath.Create(Line(P(0, 100), P(100, 100), P(100, 0)), View)!;

        Assert.True(path.TryGetPosition(40, 0, out var x, out var y, out var angle));

        // from (80, 100) to (100, 80)
        Assert.Equal(90, x, 6);
        Assert.Equal(90, y, 6);
        Assert.Equal(-45, angle, 6);
    }

    #endregion

    #region Order

    private static Feature<Point> F(Geometry<Point> geometry, object? priority = null)
        => new(geometry, priority is null ? new Dictionary<string, object>() : new Dictionary<string, object> { ["voltage"] = priority });

    [Fact]
    public void LargerFeatures_AreLabelledFirst()
    {
        var features = new List<Feature<Point>>
        {
            F(Polygon(Square(0, 0, 5))),
            F(Polygon(Square(0, 0, 50))),
            F(Polygon(Square(0, 0, 20))),
        };

        Assert.Equal([1, 2, 0], LabelOrder.Create(features, null));

        var lines = new List<Feature<Point>> { F(Line(P(0, 0), P(10, 0))), F(Line(P(0, 0), P(100, 0))) };

        Assert.Equal([1, 0], LabelOrder.Create(lines, null));
    }

    [Fact]
    public void PriorityAttribute_DecidesFirst_AndMissingValuesComeLast()
    {
        var features = new List<Feature<Point>>
        {
            F(Polygon(Square(0, 0, 50)), 20),
            F(Polygon(Square(0, 0, 5)), "400"),
            F(Polygon(Square(0, 0, 50))),
            F(Polygon(Square(0, 0, 5)), 63.0),
            F(Polygon(Square(0, 0, 30)), "n/a"),
        };

        // 400, 63, 20, then the two without a number: the larger first
        Assert.Equal([1, 3, 0, 2, 4], LabelOrder.Create(features, "voltage"));
    }

    [Fact]
    public void PointsWithNoPriority_KeepTheirOrder()
    {
        var features = Enumerable.Range(0, 5).Select(i => F(Geometry<Point>.Create(i, i))).ToList();

        Assert.Null(LabelOrder.Create(features, null));
    }

    [Fact]
    public void EqualFeatures_KeepTheirDataOrder()
    {
        var features = new List<Feature<Point>>
        {
            F(Polygon(Square(0, 0, 5))),
            F(Polygon(Square(9, 9, 10))),
            F(Polygon(Square(0, 0, 10))),
            F(Polygon(Square(5, 5, 10))),
        };

        Assert.Equal([1, 2, 3, 0], LabelOrder.Create(features, null));
    }

    #endregion

    [Fact]
    public void SameTextCloseBy_IsRepeated_FarAwayOrOtherTextIsNot()
    {
        var filter = new RepeatedLabelFilter(300);

        filter.Add("Line 12", 100, 100);

        Assert.True(filter.IsRepeated("Line 12", 350, 100));
        Assert.False(filter.IsRepeated("Line 12", 450, 100));
        Assert.False(filter.IsRepeated("Line 13", 110, 100));
    }

    #region Turned labels

    /// <summary>
    /// A slanting label keeps only the strip under its text: the empty corners of the box around
    /// it stay free for other labels.
    /// </summary>
    [Fact]
    public void TurnedLabel_KeepsItsStripNotItsBox()
    {
        var placer = new LabelPlacer(1000, 1000);

        var options = new LabelPlacementOptions();

        Assert.True(placer.TryPlaceRotated(500, 500, 200, 20, 45, options));

        // in the corner of the turned label's box, far from its text
        Assert.True(placer.TryPlace(560, 440, 10, 10, options, null, out _));

        // on its text
        Assert.False(placer.TryPlace(540, 540, 10, 10, options, null, out _));

        Assert.False(placer.CanPlaceRotated(500, 500, 30, 10, -45, options));

        Assert.Equal(2, placer.PlacedCount);
    }

    [Fact]
    public void TurnedLabel_OutsideThePicture_IsLeftOut()
    {
        var placer = new LabelPlacer(400, 200);

        Assert.False(placer.TryPlaceRotated(900, 100, 100, 20, 30, new LabelPlacementOptions()));
    }

    #endregion
}
