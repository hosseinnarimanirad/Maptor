using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Topology.Checking;
using IRI.Maptor.Core.Topology.Rules;
using IRI.Maptor.Core.Topology.RuleTypes;

using Xunit;

namespace IRI.Maptor.Tests.Topology;

public class TopologySharedWorkTest
{
    private static IReadOnlyList<(string, IReadOnlyCollection<string>)> Later(params (string Type, string[] Layers)[] rules)
        => rules.Select(r => (r.Type, (IReadOnlyCollection<string>)r.Layers)).ToList();

    [Fact]
    public void Work_IsKept_WhileALaterRuleReadsAllItsLayers()
    {
        var work = new TopologySharedWork();

        work.Get("valve on pipe", () => new object(), new[] { "Valve", "PipeLine" });
        work.Get("pipe", () => new object(), new[] { "PipeLine" });

        work.Release(Later(("any", new[] { "PipeLine" })));

        Assert.Equal(1, work.Count);
        Assert.Same(work.Get("pipe", () => new object()), work.Get("pipe", () => new object()));
    }

    [Fact]
    public void Work_ForSomeRuleTypes_IsDropped_WhenOnlyOtherTypesAreLeft()
    {
        var work = new TopologySharedWork();

        work.Get("index", () => new object(), new[] { "PipeLine" }, new[] { PointOnLineRuleType.TypeId });

        work.Release(Later((PointOnLineRuleType.TypeId, new[] { "Marker", "PipeLine" })));
        Assert.Equal(1, work.Count);

        work.Release(Later((LineEndsConnectRuleType.TypeId, new[] { "PipeLine" })));
        Assert.Equal(0, work.Count);
    }

    [Fact]
    public void Work_WithoutLayers_IsKeptToTheEnd()
    {
        var work = new TopologySharedWork();

        work.Get("pairs", () => new object());

        work.Release(Later());

        Assert.Equal(1, work.Count);
    }

    [Fact]
    public async Task SeveralPointLayersOnOneLineLayer_FindTheSame_AsWhenCheckedAlone()
    {
        var pipes = new List<Feature<Point>>
        {
            new(Geometry<Point>.FromWkt("LINESTRING(0 0, 1000 0)", 0)) { Id = 1 },
            new(Geometry<Point>.FromWkt("LINESTRING(1000 0, 1000 1000)", 0)) { Id = 2 },
        };

        Feature<Point> At(int id, double x, double y) => new(Geometry<Point>.Create(x, y, 0)) { Id = id };

        var valves = new List<Feature<Point>> { At(10, 100, 0), At(11, 300, 3), At(12, 500, 80) };
        var markers = new List<Feature<Point>> { At(20, 1000, 500), At(21, 1004, 700), At(22, 2000, 0) };

        TopologyRule OnPipe(string id, string layer) => new(id, PointOnLineRuleType.TypeId, layer, "PipeLine",
            new RuleParameters(new Dictionary<string, object> { ["distance"] = 0.5, ["nearDistance"] = 50.0 }));

        var layers = new[]
        {
            new TopologyLayer("Valve", GeometryType.Point),
            new TopologyLayer("Marker", GeometryType.Point),
            new TopologyLayer("PipeLine", GeometryType.LineString),
        };

        var sources = new ITopologyFeatureSource[]
        {
            new FeatureListSource("PipeLine", 0, pipes), new FeatureListSource("Valve", 0, valves), new FeatureListSource("Marker", 0, markers),
        };

        var runner = new ValidationRunner(StandardRuleTypes.CreateCatalog());

        async Task<List<string>> Run(params TopologyRule[] rules)
            => (await runner.RunAsync(new TopologyRuleSet("t", 1, layers, rules), TopologyCheckScope.WholeData, sources))
                .Issues.Select(i => $"{i.Finding} {i.Finding.Value}").ToList();

        var together = await Run(OnPipe("valve", "Valve"), OnPipe("marker", "Marker"));
        var alone = (await Run(OnPipe("valve", "Valve"))).Concat(await Run(OnPipe("marker", "Marker"))).ToList();

        Assert.Equal(alone, together);
        Assert.Equal(4, together.Count);
    }
}
