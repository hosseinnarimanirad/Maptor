using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Topology.Rules;
using IRI.Maptor.Core.Topology.RuleTypes;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;
using IRI.Maptor.Presentation.Wpf.Layers;

using static IRI.Maptor.Samples.Wpf.Gallery.Shell.MadeUpScene;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.Topology;

/// <summary>
/// A made-up water network of about 250 × 155 m: a street with a main under it, a lane with a branch, eight parcels,
/// a service pipe from the main to a meter in each parcel, and valves on the mains. It looks right and is not: nine
/// mistakes are planted, each a few metres large so that it can be seen, one or two of every kind the rules of
/// <see cref="CreateRuleSet"/> look for. It builds the layers and the rule set; it does not touch the map.
/// <para>Positions are written in metres east and north of the scene's origin and returned in Web Mercator.</para>
/// </summary>
public static class TopologyScene
{
    public const string StreetLayer = "Street";
    public const string ParcelsLayer = "Parcels";
    public const string MainsLayer = "Mains";
    public const string ServicePipesLayer = "Service pipes";
    public const string ValvesLayer = "Valves";
    public const string MetersLayer = "Meters";

    // ---------------------------------------------------------------- the shapes, in metres

    // the street runs west to east, the lane north from it between the second and the third parcel
    private const double StreetY = 75, LaneX = 126;

    private static readonly (double X, double Y)[] Main = [(5, StreetY), (245, StreetY)];

    private static readonly (double X, double Y)[] Branch = [(LaneX, StreetY), (LaneX, 150)];

    // where each parcel's service pipe leaves the main, and its meter inside the parcel: north row, then south row
    private static readonly (double X, double Y)[] Meters =
    [
        (38, 93), (92, 93), (160, 93), (214, 93),
        (50, 57), (104, 57), (150, 57), (220, 57),
    ];

    /// <summary>
    /// The whole scene with a margin.
    /// </summary>
    public static BoundingBox Extent
    {
        get
        {
            var southWest = At(-8, -6);
            var northEast = At(258, 162);

            return new BoundingBox(southWest.X, southWest.Y, northEast.X, northEast.Y);
        }
    }

    // ---------------------------------------------------------------- the planted mistakes

    /// <summary>A valve drawn 4 m north of the main it belongs to.</summary>
    public static Point ValveOffMain => At(182, StreetY + 4);

    /// <summary>A valve drawn 3.5 m east of the branch.</summary>
    public static Point ValveOffBranch => At(LaneX + 3.5, 136);

    /// <summary>The service pipe of the second north parcel stops 4 m short of the main.</summary>
    public static Point ShortPipeEnd => At(Meters[1].X, StreetY + 4);

    /// <summary>The service pipe of the first south parcel stops 3 m short of the main.</summary>
    public static Point SecondShortPipeEnd => At(Meters[4].X, StreetY - 3);

    /// <summary>The service pipe of the third south parcel runs 3.5 m past the main.</summary>
    public static Point LongPipeEnd => At(Meters[6].X, StreetY + 3.5);

    /// <summary>A second meter 2.2 m from the one of the fourth north parcel: one meter entered twice.</summary>
    public static Point ExtraMeter => At(Meters[3].X + 2, Meters[3].Y + 0.9);

    /// <summary>The first north parcel leans up to 6 m into the second: the middle of the overlap.</summary>
    public static Point Overlap => At(67, 125);

    /// <summary>Two south parcels with a wedge of up to 2.5 m between them: the middle of the gap.</summary>
    public static Point Gap => At(127, 30);

    /// <summary>The fourth north parcel leans up to 2.4 m away from the third: the middle of that gap.</summary>
    public static Point SecondGap => At(188, 120);

    // ---------------------------------------------------------------- the layers

    private const string ParcelColor = "#B15B34", MainColor = "#2F6F9F", ServiceColor = "#5B9BC4", MeterColor = "#2E5236";

    /// <summary>The layers in drawing order: the street first, the points on top. The street is there for the look.</summary>
    public static IReadOnlyList<VectorLayer> CreateLayers() =>
    [
        Layer(StreetLayer, Streets(), new VisualParameters(Brush("#E6E1D6"), Brush("#D8D2C4"), 1, 1)),
        Layer(ParcelsLayer, Parcels(), new VisualParameters(Brush("#99EBD9C8"), Brush(ParcelColor), 2, 1)),
        Layer(ServicePipesLayer, ServicePipes(), new VisualParameters(null, Brush(ServiceColor), 2.5, 1)),
        Layer(MainsLayer, [Line(Main), Line(Branch)], new VisualParameters(null, Brush(MainColor), 5, 1)),
        Layer(MetersLayer, MeterPoints(), new VisualParameters(Brush(MeterColor), Brush("#F4F1EA"), 1.5, 1) { PointSymbol = new SimplePointSymbolizer(pointSize: 8) }),
        Layer(ValvesLayer, ValvePoints(), new VisualParameters(Brush("#FFFFFF"), Brush(MainColor), 2.5, 1) { PointSymbol = new SimplePointSymbolizer(pointSize: 11) }),
    ];

    /// <summary>The names of the checked layers, each at a spot beside its features and in its colour. Positions are WGS 84.</summary>
    public static IReadOnlyList<(string Text, Point Position, string Color)> Labels { get; } =
    [
        (ParcelsLayer, Geodetic(37, 137), ParcelColor),
        (MainsLayer, Geodetic(232, StreetY + 6), MainColor),
        (ServicePipesLayer, Geodetic(232, 47), ServiceColor),
        (ValvesLayer, Geodetic(24, StreetY - 7), MainColor),
        (MetersLayer, Geodetic(160, 100), MeterColor),
    ];

    /// <summary>A layer in memory whose features are numbered from 1, as a user would expect to read them in an issue.</summary>
    private static VectorLayer Layer(string name, IReadOnlyList<Geometry<Point>> geometries, VisualParameters parameters)
    {
        var features = geometries
            .Select((g, i) => new Feature<Point>(g, new Dictionary<string, object> { ["Name"] = $"{name} {i + 1}" }) { Id = i + 1 })
            .ToList();

        return new VectorLayer(name, new MemoryDataSource(features, resetIds: false), parameters,
            LayerType.VectorLayer, RenderMode.Default, RasterizationMethod.DrawingVisual, ScaleInterval.All);
    }

    private static Geometry<Point> PointAt(double east, double north)
    {
        var point = At(east, north);

        return Geometry<Point>.Create(point.X, point.Y, Srid);
    }

    private static Geometry<Point> PointAt(Point webMercator) => Geometry<Point>.Create(webMercator.X, webMercator.Y, Srid);

    private static List<Geometry<Point>> Streets() =>
    [
        Polygon((-8, StreetY - 8), (258, StreetY - 8), (258, StreetY + 8), (-8, StreetY + 8)),
        Polygon((LaneX - 5, StreetY + 8), (LaneX + 5, StreetY + 8), (LaneX + 5, 162), (LaneX - 5, 162)),
    ];

    /// <summary>
    /// Four parcels north of the street, two on each side of the lane, and four south of it. Three sides are wrong:
    /// one leans into its neighbour, two lean away from theirs.
    /// </summary>
    private static List<Geometry<Point>> Parcels() =>
    [
        // north row; the first leans 6 m into the second at the top
        Polygon((10, 85), (65, 85), (71, 145), (10, 145)),
        Polygon((65, 85), (120, 85), (120, 145), (65, 145)),
        Polygon((132, 85), (187, 85), (187, 145), (132, 145)),
        // the fourth leaves a wedge of 2.4 m beside the third at the top
        Polygon((187, 85), (242, 85), (242, 145), (189.4, 145)),

        // south row; the third leaves a wedge of 2.5 m beside the second at the bottom
        Polygon((10, 5), (68, 5), (68, 65), (10, 65)),
        Polygon((68, 5), (126, 5), (126, 65), (68, 65)),
        Polygon((128.5, 5), (184, 5), (184, 65), (126, 65)),
        Polygon((184, 5), (242, 5), (242, 65), (184, 65)),
    ];

    /// <summary>One pipe per parcel, from the main to the meter; three of them do not end on the main.</summary>
    private static List<Geometry<Point>> ServicePipes()
    {
        var pipes = new List<Geometry<Point>>();

        for (int i = 0; i < Meters.Length; i++)
        {
            var start = i switch
            {
                1 => (Meters[i].X, StreetY + 4),      // short of the main
                4 => (Meters[i].X, StreetY - 3),      // short of the main
                6 => (Meters[i].X, StreetY + 3.5),    // past the main
                _ => (Meters[i].X, StreetY),
            };

            pipes.Add(Line(start, Meters[i]));
        }

        return pipes;
    }

    private static List<Geometry<Point>> MeterPoints()
        => Meters.Select(m => PointAt(m.X, m.Y)).Append(PointAt(ExtraMeter)).ToList();

    private static List<Geometry<Point>> ValvePoints() =>
    [
        PointAt(24, StreetY),
        PointAt(LaneX, StreetY),
        PointAt(238, StreetY),
        PointAt(LaneX, 110),
        PointAt(ValveOffMain),
        PointAt(ValveOffBranch),
    ];

    // ---------------------------------------------------------------- the rules

    /// <summary>
    /// What "right" means for this network, as data: five rules over the five layers. The distances are metres. They
    /// are larger than a real rule set would use (0.5 m is usual), because the planted mistakes are large enough to see.
    /// <para>
    /// Ranks say what moves when two layers disagree: a valve moves onto its main, a service pipe is stretched or cut
    /// to the main, never the other way round.
    /// </para>
    /// </summary>
    public static TopologyRuleSet CreateRuleSet() => new(
        "gallery",
        1,
        [
            new TopologyLayer(MainsLayer, GeometryType.LineString, rank: 2),
            new TopologyLayer(ServicePipesLayer, GeometryType.LineString, rank: 1),
            new TopologyLayer(ValvesLayer, GeometryType.Point),
            new TopologyLayer(MetersLayer, GeometryType.Point),
            new TopologyLayer(ParcelsLayer, GeometryType.Polygon),
        ],
        [
            // a valve stands on a main; one up to 5 m away can be moved onto it
            new TopologyRule("gallery.valves.onMain", PointOnLineRuleType.TypeId, ValvesLayer, MainsLayer,
                Parameters(("distance", 0.5), ("nearDistance", 20.0), (PointOnLineRuleType.FixDistanceParameter, 5.0))),

            // a service pipe starts on a main and ends at a meter
            new TopologyRule("gallery.servicePipes.endsConnect", LineEndsConnectRuleType.TypeId, ServicePipesLayer,
                parameters: Parameters(("distance", 0.5),
                    (LineEndsConnectRuleType.SearchDistanceParameter, 5.0),
                    (LineEndsConnectRuleType.MaxOvershootParameter, 5.0),
                    (LineEndsConnectRuleType.ConnectToParameter, new[] { MainsLayer }),
                    (LineEndsConnectRuleType.EndCoverLayersParameter, new[] { MetersLayer }))),

            // no meter entered twice: two within 3 m are one meter
            new TopologyRule("gallery.meters.distinct", DistinctPointsRuleType.TypeId, MetersLayer,
                parameters: Parameters(("distance", 3.0))),

            // parcels do not overlap ...
            new TopologyRule("gallery.parcels.noOverlap", PolygonsNoOverlapRuleType.TypeId, ParcelsLayer),

            // ... and neighbours leave no strip narrower than 3 m between them (the lane is 12 m wide). With a distance
            // this large, two sides that leave a shared corner also run within it for 3 m; a strip counts from 6 m on.
            new TopologyRule("gallery.parcels.noGap", PolygonsNoGapRuleType.TypeId, ParcelsLayer,
                parameters: Parameters(("distance", 3.0), (PolygonsNoGapRuleType.MinimumLengthParameter, 6.0))),
        ]);

    private static RuleParameters Parameters(params (string Name, object Value)[] values)
        => new(values.ToDictionary(v => v.Name, v => v.Value));
}
