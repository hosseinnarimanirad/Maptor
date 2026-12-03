using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Media;

using IRI.Maptor.Core.Spatial.Labeling;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Cartography;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Tests.Common;

using Xunit.Abstractions;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// How long the labels of one picture of the map take, against the number of features in view.
/// Made-up points spread over a 1920 x 1080 picture, each with its own text; the GDI+ strategy
/// (the one the applications' layers use), labels only.
/// <para>
/// "every label" is what the map did before labels were kept apart: each feature's text measured
/// and drawn. "placed" is the present default: a label is drawn only where there is room.
/// Not a test: it runs only when the environment variable <c>MAPTOR_LABEL_BENCHMARK</c> is 1, and
/// writes its table to the test output and, when <c>MAPTOR_BENCHMARK_OUT</c> names a file, to it.
/// </para>
/// </summary>
[Collection(WpfCollection.Name)]
public class LabelRenderBenchmark
{
    private const int Width = 1920;

    private const int Height = 1080;

    private readonly ITestOutputHelper _output;

    public LabelRenderBenchmark(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void Measure()
    {
        if (Environment.GetEnvironmentVariable("MAPTOR_LABEL_BENCHMARK") != "1")
            return;

        var report = new StringBuilder();

        report.AppendLine("features in view | every label, no halo ms | placed, no halo ms | placed, halo ms");
        report.AppendLine("---|---|---|---");

        WpfTestHost.Run(() =>
        {
            // warm up fonts and the jit
            Run(CreateFeatures(200), Labels(LabelPlacementOptions.CreateExact(), 0));
            Run(CreateFeatures(200), Labels(null, 1.5));

            foreach (var count in new[] { 1_000, 10_000, 100_000, 1_000_000 })
            {
                var features = CreateFeatures(count);

                var everyLabel = Run(features, Labels(LabelPlacementOptions.CreateExact(), 0));
                var placed = Run(features, Labels(null, 0));
                var placedWithHalo = Run(features, Labels(null, 1.5));

                report.AppendLine($"{count:N0} | {everyLabel:N0} | {placed:N0} | {placedWithHalo:N0}");
            }

            // lines and polygons: "at the mean" is where steps 1-3 put their labels (the mean of
            // the vertices, centred, level); "automatic" is step 4 (inside the visible part of a
            // polygon, along a line, larger features first)
            report.AppendLine();
            report.AppendLine("features in view | kind | every label at the mean, no halo ms | placed at the mean, halo ms | automatic, halo ms");
            report.AppendLine("---|---|---|---|---");

            foreach (var kind in new[] { "lines", "polygons" })
            {
                foreach (var count in new[] { 1_000, 10_000, 100_000 })
                {
                    var features = kind == "lines" ? CreateLines(count) : CreatePolygons(count);

                    var everyLabel = Run(features, Labels(LabelPlacementOptions.CreateExact(), 0));
                    var atTheMean = Run(features, Labels(LabelPlacementOptions.CreateFixed(0.5, 0.5), 1.5));
                    var automatic = Run(features, Labels(null, 1.5));

                    report.AppendLine($"{count:N0} | {kind} | {everyLabel:N0} | {atTheMean:N0} | {automatic:N0}");
                }
            }
        });

        _output.WriteLine(report.ToString());

        if (Environment.GetEnvironmentVariable("MAPTOR_BENCHMARK_OUT") is { Length: > 0 } file)
            File.WriteAllText(file, report.ToString());
    }

    private static List<Feature<Point>> CreateFeatures(int count)
    {
        var random = new Random(7);

        var result = new List<Feature<Point>>(count);

        for (var i = 0; i < count; i++)
        {
            result.Add(new Feature<Point>(
                Geometry<Point>.Create(random.NextDouble() * Width, random.NextDouble() * Height),
                new Dictionary<string, object> { ["name"] = $"T-{i}" }));
        }

        return result;
    }

    // short wandering lines, 8 vertices, 70-280 px long
    private static List<Feature<Point>> CreateLines(int count)
    {
        var random = new Random(11);

        var result = new List<Feature<Point>>(count);

        for (var i = 0; i < count; i++)
        {
            var x = random.NextDouble() * Width;
            var y = random.NextDouble() * Height;
            var heading = random.NextDouble() * Math.PI * 2;

            var points = new List<Point> { new(x, y) };

            for (var k = 0; k < 7; k++)
            {
                heading += (random.NextDouble() - 0.5) * 0.8;

                var step = 10 + random.NextDouble() * 30;

                x += Math.Cos(heading) * step;
                y += Math.Sin(heading) * step;

                points.Add(new Point(x, y));
            }

            result.Add(new Feature<Point>(Geometry<Point>.CreatePointOrLineString(points, 0), new Dictionary<string, object> { ["name"] = $"L-{i}" }));
        }

        return result;
    }

    // irregular polygons of 16 vertices, 4-60 px across in radius, some concave
    private static List<Feature<Point>> CreatePolygons(int count)
    {
        var random = new Random(13);

        var result = new List<Feature<Point>>(count);

        for (var i = 0; i < count; i++)
        {
            var x = random.NextDouble() * Width;
            var y = random.NextDouble() * Height;
            var radius = 4 + random.NextDouble() * 56;

            var points = new List<Point>(16);

            for (var k = 0; k < 16; k++)
            {
                var angle = k * Math.PI * 2 / 16;

                var r = radius * (0.5 + random.NextDouble() * 0.5);

                points.Add(new Point(x + Math.Cos(angle) * r, y + Math.Sin(angle) * r));
            }

            result.Add(new Feature<Point>(Geometry<Point>.CreatePolygon(points, 0), new Dictionary<string, object> { ["name"] = $"P-{i}" }));
        }

        return result;
    }

    private static LabelSymbolizer Labels(LabelPlacementOptions? placement, double haloRadius)
    {
        var parameters = VisualParameters.CreateLabel(ScaleInterval.All, 10, Brushes.Black, new FontFamily("Tahoma"), geometry => geometry.GetCentroidPlusPoint(), isRtl: false);

        parameters.LabelPlacement = placement;
        parameters.HaloRadius = haloRadius;

        return new LabelSymbolizer(parameters, "name");
    }

    // the best of three, in milliseconds
    private static double Run(List<Feature<Point>> features, LabelSymbolizer symbolizer)
    {
        var best = double.MaxValue;

        for (var i = 0; i < 3; i++)
        {
            var watch = Stopwatch.StartNew();

            using var bitmap = new GdiBitmapRenderStrategy([symbolizer]).AsGdiBitmap(features, 1.0 / 1000, Width, Height);

            watch.Stop();

            best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
        }

        return best;
    }
}
