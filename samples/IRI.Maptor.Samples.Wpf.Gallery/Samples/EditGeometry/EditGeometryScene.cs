using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;

using static IRI.Maptor.Samples.Wpf.Gallery.Shell.MadeUpScene;

using Point = IRI.Maptor.Core.Common.Primitives.Point;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.EditGeometry;

/// <summary>
/// A made-up edge of town of about 720 × 440 m with room to draw: a main road that runs at a slant, a side road square
/// to it, a block of parcels along the main road, and open ground on both sides of the side road. Nothing here is
/// upright or level, so guides that run parallel and square to a road have something to show. A pond and a wood are
/// there for the look. It builds the layers and names the spots; it does not touch the map.
/// <para>
/// Shapes are written along the main road: metres along it from its west end, and metres off it to the north.
/// </para>
/// </summary>
public static class EditGeometryScene
{
    public const string WaterLayer = "Water";
    public const string WoodLayer = "Wood";
    public const string RoadsLayer = "Roads";
    public const string ParcelsLayer = "Parcels";

    /// <summary>The name of the drawing that is there to be edited.</summary>
    public const string SketchName = "Playground";

    /// <summary>The layers that are there for the look only; the page leaves them out of snapping.</summary>
    public static IReadOnlyList<string> BackdropLayers { get; } = [WaterLayer, WoodLayer];

    // the main road, in metres east and north of the origin: it climbs 6° to the east, so its bearing is a round 84°
    // and a line typed with that bearing runs along it
    private static readonly (double X, double Y) RoadWest = (-30, 70), RoadEast = (670, 70 + 700 * Math.Tan(6 * Math.PI / 180));

    private static readonly double RoadLength = Math.Sqrt(Math.Pow(RoadEast.X - RoadWest.X, 2) + Math.Pow(RoadEast.Y - RoadWest.Y, 2));

    // where the side road leaves the main road, and how far it runs before it bends
    private const double SideRoadAt = 300, SideRoadBend = 190;

    // parcels: 3 × 2 of 60 × 70 m, set back 12 m from the main road
    private const double BlockStart = 450, BlockSetBack = 12, ParcelWidth = 60, ParcelDepth = 70;

    // ---------------------------------------------------------------- the named spots

    /// <summary>The bearing of the main road, clockwise from north, in degrees.</summary>
    public static double RoadBearing => 90 - Math.Atan2(RoadEast.Y - RoadWest.Y, RoadEast.X - RoadWest.X) * 180 / Math.PI;

    /// <summary>A point of the scene: metres along the main road from its west end, and metres off it to the north.</summary>
    public static Point Spot(double along, double off) => At(Local(along, off));

    /// <summary>Where the side road leaves the main road, which has no vertex there.</summary>
    public static Point Junction => Spot(SideRoadAt, 0);

    /// <summary>The bend of the side road: a vertex.</summary>
    public static Point SideRoadCorner => Spot(SideRoadAt, SideRoadBend);

    /// <summary>The corner of the block of parcels nearest the junction: a vertex.</summary>
    public static Point ParcelCorner => Spot(BlockStart, BlockSetBack);

    /// <summary>The whole scene with a margin.</summary>
    public static BoundingBox Extent
    {
        get
        {
            var southWest = At(-40, 35);
            var northEast = At(680, 475);

            return new BoundingBox(southWest.X, southWest.Y, northEast.X, northEast.Y);
        }
    }

    /// <summary>
    /// A playground sketched east of the side road, with five corners: edit it to move, add and remove vertices.
    /// It lies in the upper half of the scene, so the geometry details that open under the map do not cover it.
    /// Rings are not closed.
    /// </summary>
    public static Geometry<Point> Sketch()
        => Polygon(Local(325, 162), Local(445, 157), Local(450, 236), Local(388, 276), Local(322, 240));

    /// <summary>The look of a drawing on this page: the parcels' outline colour, so it reads as part of the scene.</summary>
    public static VisualParameters DrawingStyle() => new(Brush("#33B15B34"), Brush("#B15B34"), 2, 1);

    // ---------------------------------------------------------------- the layers

    /// <summary>The layers in drawing order: the backdrop first, the roads on top.</summary>
    public static IReadOnlyList<VectorLayer> CreateLayers() =>
    [
        Layer(WaterLayer, [Blob(centre: (575, 262), radiusAlong: 78, radiusOff: 46, waves: 2)], new VisualParameters(Brush("#BDD7E5"), Brush("#9CC3D8"), 1, 1)),
        Layer(WoodLayer, [Blob(centre: (60, 318), radiusAlong: 92, radiusOff: 52, waves: 5)], new VisualParameters(Brush("#CFE2C4"), Brush("#A9C99A"), 1, 1)),
        Layer(ParcelsLayer, Parcels(), new VisualParameters(Brush("#EBD9C8"), Brush("#B15B34"), 2, 1)),
        Layer(RoadsLayer,
            [
                Line(RoadWest, RoadEast),
                Line(Local(SideRoadAt, 0), Local(SideRoadAt, SideRoadBend), Local(SideRoadAt + 38, 345)),
            ],
            new VisualParameters(null, Brush("#5E594F"), 5, 1)),
    ];

    private static List<Geometry<Point>> Parcels()
    {
        var parcels = new List<Geometry<Point>>();

        for (int row = 0; row < 2; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                var along = BlockStart + column * ParcelWidth;
                var off = BlockSetBack + row * ParcelDepth;

                parcels.Add(Polygon(
                    Local(along, off), Local(along + ParcelWidth, off), Local(along + ParcelWidth, off + ParcelDepth), Local(along, off + ParcelDepth)));
            }
        }

        return parcels;
    }

    /// <summary>A rounded shape, a little off a plain ellipse.</summary>
    private static Geometry<Point> Blob((double Along, double Off) centre, double radiusAlong, double radiusOff, int waves)
    {
        const int steps = 40;

        var ring = new (double, double)[steps];

        for (int i = 0; i < steps; i++)
        {
            var angle = 2 * Math.PI * i / steps;
            var radius = 1 + 0.08 * Math.Sin(waves * angle);

            ring[i] = Local(centre.Along + radiusAlong * radius * Math.Cos(angle), centre.Off + radiusOff * radius * Math.Sin(angle));
        }

        return Polygon(ring);
    }

    /// <summary>Metres along the main road and off it to the north, as metres east and north of the origin.</summary>
    private static (double X, double Y) Local(double along, double off)
    {
        var ux = (RoadEast.X - RoadWest.X) / RoadLength;
        var uy = (RoadEast.Y - RoadWest.Y) / RoadLength;

        return (RoadWest.X + along * ux - off * uy, RoadWest.Y + along * uy + off * ux);
    }
}
