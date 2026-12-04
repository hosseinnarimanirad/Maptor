using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// What a geometry being drawn or made longer offers to snapping of its own next point: its lines and rings as they
/// are now, each as an open line, without the point the new segment starts from (a point on it would be the same
/// point twice, and the edge behind it lies along the way back). It only builds that list; <see cref="MapSnapper"/>
/// snaps to it.
/// </summary>
public static class OwnSnapTargets
{
    /// <param name="parts">The points of every line and ring, in the order of the parts (Web Mercator).</param>
    /// <param name="growingPart">The part the next point is added to, or -1 when it starts a part of its own.</param>
    /// <param name="growsAtStart">True when the next point goes before the first point of that part, false when after its last.</param>
    public static IReadOnlyList<Geometry<Point>> Of(IReadOnlyList<IReadOnlyList<Point>> parts, int growingPart, bool growsAtStart)
    {
        var result = new List<Geometry<Point>>();

        for (int p = 0; p < parts.Count; p++)
        {
            IEnumerable<Point> points = parts[p];

            if (p == growingPart)
                points = growsAtStart ? points.Skip(1) : points.Take(parts[p].Count - 1);

            var kept = points.ToList();

            if (kept.Count == 0)
                continue;

            result.Add(Geometry<Point>.Create(kept, kept.Count == 1 ? GeometryType.Point : GeometryType.LineString, SridHelper.WebMercator));
        }

        return result;
    }
}
