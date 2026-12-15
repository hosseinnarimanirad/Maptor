using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Importing;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Spatial.Validation;
using IRI.Maptor.Core.SpatialReferenceSystem;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// The rows of a file as candidates for a layer (<see cref="LayerImportRun"/>): fitting rows in the layer's
/// coordinate system, rows that do not fit, shapes repaired or refused. Made-up rows only.
/// </summary>
public class LayerImportRunTest
{
    private static readonly ImportField Name = new() { Name = "Name", DataType = FieldDataType.Text, Length = 20, IsRequired = true };

    private static readonly ImportField Height = new() { Name = "Height", DataType = FieldDataType.Double };

    private static readonly ImportFieldMapping[] Mappings = { new(Name, "NAME"), new(Height, "H") };

    private static Feature<Point> Row(Geometry<Point> shape, string? name = "T1", object? height = null)
        => new(shape, new Dictionary<string, object> { ["NAME"] = name!, ["H"] = height! });

    private static Geometry<Point> PointAt(double x, double y, int srid = SridHelper.GeodeticWGS84) => Geometry<Point>.Create(x, y, srid);

    private static Geometry<Point> Line(int srid, params (double X, double Y)[] points)
        => Geometry<Point>.Create(points.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, srid);

    private static LayerImportResult Run(GeometryCategory category, int targetSrid, params Feature<Point>[] rows)
        => new LayerImportRun(Mappings, new FeatureImportOptions { GeometryCategory = category }, targetSrid).Run(rows);

    [Fact]
    public void AFittingRow_IsAccepted_WithItsShapeInTheLayersSystem()
    {
        var result = Run(GeometryCategory.Point, SridHelper.WebMercator, Row(PointAt(10, 50), "T1", "12.5"));

        var candidate = Assert.Single(result.Candidates);

        Assert.Equal(1, candidate.RowNumber);
        Assert.False(candidate.IsBlocked);
        Assert.False(candidate.HasWarnings);
        Assert.True(candidate.IsAccepted);

        Assert.Equal(SridHelper.WebMercator, candidate.Shape!.Srid);
        Assert.Equal(1113194.91, candidate.Shape.Points![0].X, 2);
        Assert.Equal(SridHelper.GeodeticWGS84, candidate.Result.Shape!.Srid);

        var feature = candidate.ToFeature();

        Assert.Same(candidate.Shape, feature.TheGeometry);
        Assert.Equal("T1", feature.Attributes["Name"]);
        Assert.Equal(12.5, feature.Attributes["Height"]);

        Assert.Equal(1, result.AcceptedCount);
        Assert.Equal(0, result.BlockedCount);
    }

    [Fact]
    public void ARowThatDoesNotFitTheFields_IsBlocked_AndCounted()
    {
        var result = Run(GeometryCategory.Point, SridHelper.GeodeticWGS84, Row(PointAt(10, 50), name: null), Row(PointAt(11, 50)));

        Assert.True(result.Candidates[0].IsBlocked);
        Assert.Null(result.Candidates[0].Shape);
        Assert.Contains(result.Candidates[0].Result.Issues, i => i.Kind == ImportIssueKind.Required && i.Field == "Name");

        Assert.False(result.Candidates[1].IsBlocked);

        Assert.Equal(2, result.Report.RowCount);
        Assert.Equal(1, result.Report.SkippedCount);
        Assert.Equal(1, result.BlockedCount);
    }

    [Fact]
    public void AShapeOfAnotherKind_IsBlocked()
    {
        var candidate = Assert.Single(Run(GeometryCategory.Point, SridHelper.GeodeticWGS84, Row(Line(SridHelper.GeodeticWGS84, (10, 50), (11, 51)))).Candidates);

        Assert.True(candidate.IsBlocked);
        Assert.Contains(candidate.Result.Issues, i => i.Kind == ImportIssueKind.WrongShapeType);
    }

    [Fact]
    public void AShapeThatCanBeRepaired_IsRepaired_AndTheRowStaysWithAWarning()
    {
        var candidate = Assert.Single(Run(GeometryCategory.Polyline, SridHelper.GeodeticWGS84,
            Row(Line(SridHelper.GeodeticWGS84, (10, 50), (10, 50), (11, 51)))).Candidates);

        Assert.False(candidate.IsBlocked);
        Assert.True(candidate.HasWarnings);
        Assert.True(candidate.IsAccepted);

        var check = Assert.Single(candidate.Checks);

        Assert.Equal(ImportCheckKind.RepairedGeometry, check.Kind);
        Assert.Equal(new[] { GeometryIssueKind.RepeatedPoint }, check.GeometryIssues.ToArray());

        Assert.Equal(2, candidate.Shape!.Points!.Count);
        Assert.Equal(2, candidate.Result.Shape!.Points!.Count);
    }

    [Fact]
    public void AShapeThatCannotBeRepaired_IsBlocked_AndCannotBeAccepted()
    {
        var candidate = Assert.Single(Run(GeometryCategory.Point, SridHelper.WebMercator, Row(PointAt(500, 50))).Candidates);

        Assert.True(candidate.IsBlocked);
        Assert.Null(candidate.Shape);

        var check = Assert.Single(candidate.Checks);

        Assert.Equal(ImportCheckKind.InvalidGeometry, check.Kind);
        Assert.True(check.IsBlocking);
        Assert.Contains(GeometryIssueKind.CoordinateOutOfRange, check.GeometryIssues);

        candidate.IsAccepted = true;

        Assert.False(candidate.IsAccepted);
        Assert.Throws<InvalidOperationException>(() => candidate.ToFeature());
    }

    [Fact]
    public void TheUserCanLeaveOutARowThatFits()
    {
        var result = Run(GeometryCategory.Point, SridHelper.GeodeticWGS84, Row(PointAt(10, 50)), Row(PointAt(11, 50)));

        result.Candidates[1].IsAccepted = false;

        Assert.Equal(1, result.AcceptedCount);
    }

    [Fact]
    public void AShapeWithoutASystem_TakesTheAssumedOne()
    {
        var options = new FeatureImportOptions { GeometryCategory = GeometryCategory.Point, AssumedSourceSrid = SridHelper.WebMercator };

        var candidate = Assert.Single(new LayerImportRun(Mappings, options, SridHelper.GeodeticWGS84).Run(new[] { Row(PointAt(1113194.91, 6446275.84, 0)) }).Candidates);

        Assert.False(candidate.IsBlocked);
        Assert.Equal(10, candidate.Shape!.Points![0].X, 5);
        Assert.Equal(50, candidate.Shape.Points[0].Y, 5);
    }

    [Fact]
    public void ACancelledRun_Stops()
    {
        using var cancellation = new CancellationTokenSource();

        cancellation.Cancel();

        var run = new LayerImportRun(Mappings, new FeatureImportOptions { GeometryCategory = GeometryCategory.Point }, SridHelper.GeodeticWGS84);

        Assert.Throws<OperationCanceledException>(() => run.Run(new[] { Row(PointAt(10, 50)) }, cancellation.Token));
    }

    [Fact]
    public void Progress_IsToldTheRowsDone()
    {
        var reported = new List<int>();

        var run = new LayerImportRun(Mappings, new FeatureImportOptions { GeometryCategory = GeometryCategory.Point }, SridHelper.GeodeticWGS84);

        run.Run(Enumerable.Range(0, LayerImportRun.ProgressStep + 1).Select(i => Row(PointAt(10 + i * 0.001, 50))), default, new Collect(reported));

        Assert.Equal(new[] { 0, LayerImportRun.ProgressStep, LayerImportRun.ProgressStep + 1 }, reported.ToArray());
    }

    private sealed class Collect : IProgress<int>
    {
        private readonly List<int> _values;

        public Collect(List<int> values) => _values = values;

        public void Report(int value) => _values.Add(value);
    }
}
