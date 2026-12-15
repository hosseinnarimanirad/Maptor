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
using IRI.Maptor.Core.Topology.Importing;

namespace IRI.Maptor.Tests.Topology;

/// <summary>
/// Import candidates the file or the layer already has (<see cref="ImportDuplicateCheck"/>), found with the library's
/// duplicate rules. Made-up shapes only.
/// </summary>
public class ImportDuplicateCheckTest
{
    private const int Wgs84 = SridHelper.GeodeticWGS84;

    private static Geometry<Point> PointAt(double x, double y) => Geometry<Point>.Create(x, y, Wgs84);

    private static Geometry<Point> Line(params (double X, double Y)[] points)
        => Geometry<Point>.Create(points.Select(p => new Point(p.X, p.Y)).ToList(), GeometryType.LineString, Wgs84);

    private static Geometry<Point> Polygon(params (double X, double Y)[] points)
        => Geometry<Point>.CreatePolygon(points.Select(p => new Point(p.X, p.Y)).ToList(), Wgs84);

    private static IReadOnlyList<ImportCandidate> Candidates(GeometryCategory category, params Geometry<Point>[] shapes)
        => new LayerImportRun(new ImportFieldMapping[0], new FeatureImportOptions { GeometryCategory = category }, Wgs84)
            .Run(shapes.Select(s => new Feature<Point>(s))).Candidates;

    private static ImportCheckKind[] Kinds(ImportCandidate candidate) => candidate.Checks.Select(c => c.Kind).ToArray();

    [Fact]
    public async Task Points_TheLaterRowAtTheSamePlaceIsADuplicate_TheFirstIsNot()
    {
        var candidates = Candidates(GeometryCategory.Point, PointAt(10, 50), PointAt(11, 50), PointAt(10, 50));

        var found = await new ImportDuplicateCheck().FindAsync(candidates, GeometryCategory.Point);

        Assert.Equal(1, found);
        Assert.Empty(candidates[0].Checks);
        Assert.Empty(candidates[1].Checks);

        var check = Assert.Single(candidates[2].Checks);

        Assert.Equal(ImportCheckKind.DuplicateInFile, check.Kind);
        Assert.Equal(1, check.OtherRowNumber);
        Assert.False(check.IsBlocking);

        Assert.True(candidates[2].HasWarnings);
        Assert.True(candidates[2].IsAccepted);
    }

    [Fact]
    public async Task Points_ARowTheLayerAlreadyHas_NamesTheLayersFeature()
    {
        var candidates = Candidates(GeometryCategory.Point, PointAt(10, 50), PointAt(11, 50));

        var layer = new[]
        {
            new Feature<Point>(PointAt(11, 50)) { Id = 7 },
            new Feature<Point>(PointAt(30, 30)) { Id = 8 },
            new Feature<Point>(PointAt(30, 30)) { Id = -1 },        // the layer's own duplicates are passed over
        };

        var found = await new ImportDuplicateCheck().FindAsync(candidates, GeometryCategory.Point, layer);

        Assert.Equal(1, found);
        Assert.Empty(candidates[0].Checks);

        var check = Assert.Single(candidates[1].Checks);

        Assert.Equal(ImportCheckKind.DuplicateInLayer, check.Kind);
        Assert.Equal(7, check.LayerFeatureId);
    }

    [Fact]
    public async Task Points_InTheLayerAndTwiceInTheFile()
    {
        var candidates = Candidates(GeometryCategory.Point, PointAt(10, 50), PointAt(10, 50));

        await new ImportDuplicateCheck().FindAsync(candidates, GeometryCategory.Point, new[] { new Feature<Point>(PointAt(10, 50)) { Id = 3 } });

        Assert.Equal(new[] { ImportCheckKind.DuplicateInLayer }, Kinds(candidates[0]));
        Assert.Equal(new[] { ImportCheckKind.DuplicateInLayer, ImportCheckKind.DuplicateInFile }, Kinds(candidates[1]));
    }

    [Fact]
    public async Task Lines_TheSameVerticesInTheOppositeOrder_AreADuplicate()
    {
        var candidates = Candidates(GeometryCategory.Polyline,
            Line((10, 50), (10.01, 50.01), (10.02, 50)),
            Line((10.02, 50), (10.01, 50.01), (10, 50)),
            Line((10, 50), (10.01, 50.02), (10.02, 50)));

        var found = await new ImportDuplicateCheck().FindAsync(candidates, GeometryCategory.Polyline);

        Assert.Equal(1, found);
        Assert.Equal(new[] { ImportCheckKind.DuplicateInFile }, Kinds(candidates[1]));
        Assert.Empty(candidates[2].Checks);
    }

    [Fact]
    public async Task Polygons_OneThatCoversTheOtherExactlyIsADuplicate_AnOverlapIsNot()
    {
        var candidates = Candidates(GeometryCategory.Polygon,
            Polygon((10, 50), (10.001, 50), (10.001, 50.001), (10, 50.001)),
            Polygon((10.001, 50), (10.001, 50.001), (10, 50.001), (10, 50)),                    // the same ring from another vertex
            Polygon((10.0005, 50), (10.0015, 50), (10.0015, 50.001), (10.0005, 50.001)));       // overlaps the first by half

        var found = await new ImportDuplicateCheck().FindAsync(candidates, GeometryCategory.Polygon);

        Assert.Equal(1, found);
        Assert.Equal(new[] { ImportCheckKind.DuplicateInFile }, Kinds(candidates[1]));
        Assert.Empty(candidates[2].Checks);
    }

    [Fact]
    public async Task ABlockedRowIsPassedOver_AndASecondSearchReplacesTheFirst()
    {
        var candidates = Candidates(GeometryCategory.Point, PointAt(500, 50), PointAt(10, 50), PointAt(10, 50));

        var check = new ImportDuplicateCheck();

        Assert.Equal(1, await check.FindAsync(candidates, GeometryCategory.Point));
        Assert.Equal(1, await check.FindAsync(candidates, GeometryCategory.Point));

        Assert.Equal(new[] { ImportCheckKind.InvalidGeometry }, Kinds(candidates[0]));
        Assert.Equal(new[] { ImportCheckKind.DuplicateInFile }, Kinds(candidates[2]));
    }
}
