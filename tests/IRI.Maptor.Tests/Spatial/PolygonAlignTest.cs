using System.Linq;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Primitives;

using Xunit;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// A neighbour made to fit an edited polygon (<see cref="PolygonAlign"/>): overlaps are cut out of it, pockets
/// closed in by the two are given to it, open space (an alley) stays, and the reference is never touched.
/// </summary>
public class PolygonAlignTest
{
    private static Geometry<Point> Wkt(string wkt) => Geometry<Point>.FromWkt(wkt, 0);

    private static double Area(Geometry<Point>? geometry) => geometry is null ? 0 : PolygonMeasure.Area(geometry, isGeodetic: false);

    private static PolygonAlignment<Point> Align(string polygon, string reference) => PolygonAlign.To(Wkt(polygon), Wkt(reference), false, 1e-6);

    // the neighbour: a square to the right of x = 10
    private const string Neighbour = "POLYGON((10 0, 20 0, 20 10, 10 10, 10 0))";

    [Fact]
    public void ASharedEdge_NeedsNothing()
    {
        var aligned = Align(Neighbour, "POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))");

        Assert.Equal(PolygonAlignOutcome.Unchanged, aligned.Outcome);
        Assert.Null(aligned.Result);
    }

    [Fact]
    public void AnOverlap_IsCutOutOfThePolygon()
    {
        // the reference's side was pushed out into the neighbour: a corner at (13, 5)
        var reference = "POLYGON((0 0, 10 0, 13 5, 10 10, 0 10, 0 0))";

        var aligned = Align(Neighbour, reference);

        Assert.Equal(PolygonAlignOutcome.Aligned, aligned.Outcome);
        Assert.Equal(100 - 15, Area(aligned.Result), 6);
        Assert.Equal(15, Area(aligned.Lost), 6);
        Assert.Empty(aligned.Gained);

        // they now meet without overlap
        Assert.Equal(0, PolygonOverlap.Measure(aligned.Result!, Wkt(reference), false, 1e-6).Area, 6);
    }

    [Fact]
    public void APocket_ClosedInByTheTwo_IsGivenToThePolygon()
    {
        // the reference's side was pulled in: a corner at (7, 5), the ends of the side still meet the neighbour
        var reference = "POLYGON((0 0, 10 0, 7 5, 10 10, 0 10, 0 0))";

        var aligned = Align(Neighbour, reference);

        Assert.Equal(PolygonAlignOutcome.Aligned, aligned.Outcome);
        Assert.Equal(100 + 15, Area(aligned.Result), 6);
        Assert.Null(aligned.Lost);
        Assert.Equal(15, Area(Assert.Single(aligned.Gained)), 6);

        // nothing empty is left between them
        Assert.Empty(EnclosedGaps.Find(new Geometry<Point>?[] { aligned.Result, Wkt(reference) }, false, 1e-6));
    }

    [Fact]
    public void AnOverlapAndAPocket_AreBothResolved()
    {
        // the side now runs out at (12, 2.5) and in at (8, 7.5), crossing the old line at (10, 5)
        var reference = "POLYGON((0 0, 10 0, 12 2.5, 8 7.5, 10 10, 0 10, 0 0))";

        var aligned = Align(Neighbour, reference);

        Assert.Equal(PolygonAlignOutcome.Aligned, aligned.Outcome);
        Assert.Equal(5, Area(aligned.Lost), 6);
        Assert.Equal(5, aligned.Gained.Sum(Area), 6);
        Assert.Equal(100, Area(aligned.Result), 6);
    }

    [Fact]
    public void AnAlley_OpenAtItsEnds_IsLeftAlone()
    {
        // one metre of empty space between the two, all along
        var aligned = Align(Neighbour, "POLYGON((0 0, 9 0, 9 10, 0 10, 0 0))");

        Assert.Equal(PolygonAlignOutcome.Unchanged, aligned.Outcome);
    }

    [Fact]
    public void APolygonTheReferenceCovers_IsNotChanged()
    {
        var aligned = Align("POLYGON((2 2, 4 2, 4 4, 2 4, 2 2))", "POLYGON((0 0, 10 0, 10 10, 0 10, 0 0))");

        Assert.Equal(PolygonAlignOutcome.Vanishes, aligned.Outcome);
        Assert.Null(aligned.Result);
    }

    [Fact]
    public void APolygonTheReferenceWouldCutInTwo_IsNotChanged()
    {
        // the reference runs right across the neighbour
        var aligned = Align(Neighbour, "POLYGON((0 4, 30 4, 30 6, 0 6, 0 4))");

        Assert.Equal(PolygonAlignOutcome.Splits, aligned.Outcome);
        Assert.Null(aligned.Result);
    }

    [Fact]
    public void AHoleOfThePolygon_Stays()
    {
        var withHole = "POLYGON((10 0, 20 0, 20 10, 10 10, 10 0), (15 4, 15 6, 17 6, 17 4, 15 4))";

        var aligned = Align(withHole, "POLYGON((0 0, 10 0, 13 5, 10 10, 0 10, 0 0))");

        Assert.Equal(PolygonAlignOutcome.Aligned, aligned.Outcome);
        Assert.Equal(100 - 4 - 15, Area(aligned.Result), 6);
        Assert.Equal(2, aligned.Result!.Geometries!.Count);
    }

    [Fact]
    public void AMultiPolygon_KeepsItsOtherPart()
    {
        var two = "MULTIPOLYGON(((10 0, 20 0, 20 10, 10 10, 10 0)), ((40 0, 50 0, 50 10, 40 10, 40 0)))";

        var aligned = Align(two, "POLYGON((0 0, 10 0, 13 5, 10 10, 0 10, 0 0))");

        Assert.Equal(PolygonAlignOutcome.Aligned, aligned.Outcome);
        Assert.Equal(200 - 15, Area(aligned.Result), 6);
        Assert.Equal(2, PolygonMeasure.PolygonsOf(aligned.Result!).Count);
    }

    [Fact]
    public void TheReference_IsNeverChanged()
    {
        var reference = Wkt("POLYGON((0 0, 10 0, 13 5, 10 10, 0 10, 0 0))");
        var before = reference.AsWkt();

        PolygonAlign.To(Wkt(Neighbour), reference, false, 1e-6);

        Assert.Equal(before, reference.AsWkt());
    }
}
