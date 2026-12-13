using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Analysis;

namespace IRI.Maptor.Presentation.Wpf.Snapping;

/// <summary>
/// The way a click would trace while drawing: along the edges in view (and the drawn shape's own finished parts)
/// from the last placed point to the point under the pointer (<see cref="EdgeTrace{T}"/>). It keeps the network it
/// built while the edges stay the same, and which of the two ways round is wanted (Tab). It does not look for edges,
/// place points or draw (<see cref="TraceMarks"/>).
/// </summary>
public sealed class DrawingTracer
{
    /// <summary>A way of more points than this is not traced: the click draws straight.</summary>
    public const int MaxPoints = 2000;

    private EdgeTrace<Point>? _trace;
    private IReadOnlyList<(Point A, Point B)>? _builtFrom;
    private int _ownKey;
    private double _builtTolerance;

    /// <summary>True for the other way round (Tab); false for the shorter one. Back to false after every placed stretch.</summary>
    public bool OtherWay { get; set; }

    /// <summary>
    /// The way from <paramref name="from"/> to <paramref name="to"/>, both ends included and each on its edge, or
    /// null when there is nothing to trace: an end off every edge, no way between them, a way straight along one
    /// edge (no point between the ends), or more than <see cref="MaxPoints"/> points. With <see cref="OtherWay"/>
    /// it is the other way round, and null when there is no other way.
    /// </summary>
    /// <param name="mapEdges">The edges in view of the layers and drawings (Web Mercator).</param>
    /// <param name="ownLines">The drawn shape's own lines and rings that may be traced (a ring with its first point repeated at the end).</param>
    /// <param name="tolerance">Ends of edges closer than this are one point (about half a pixel).</param>
    /// <param name="reach">How far from an edge an end of the way may be (the snap distance).</param>
    public IReadOnlyList<Point>? Find(Point from, Point to, IReadOnlyList<(Point A, Point B)> mapEdges, IReadOnlyList<IReadOnlyList<Point>> ownLines,
                                     double tolerance, double reach)
        => Find(from, to, OtherWay, mapEdges, ownLines, tolerance, reach);

    /// <summary>True when there is a way round the other side as well (for the hint about Tab).</summary>
    public bool HasOtherWay(Point from, Point to, IReadOnlyList<(Point A, Point B)> mapEdges, IReadOnlyList<IReadOnlyList<Point>> ownLines,
                            double tolerance, double reach)
        => Find(from, to, !OtherWay, mapEdges, ownLines, tolerance, reach) is not null;

    /// <summary>Drops the network: it is built again on the next <see cref="Find"/>.</summary>
    public void Forget()
    {
        _trace = null;
        _builtFrom = null;
        OtherWay = false;
    }

    private IReadOnlyList<Point>? Find(Point from, Point to, bool otherWay, IReadOnlyList<(Point A, Point B)> mapEdges, IReadOnlyList<IReadOnlyList<Point>> ownLines,
                                      double tolerance, double reach)
    {
        if (from is null || to is null || mapEdges is null || !(tolerance > 0))
            return null;

        var key = KeyOf(ownLines);

        if (_trace is null || !ReferenceEquals(_builtFrom, mapEdges) || key != _ownKey || tolerance != _builtTolerance)
        {
            _trace = EdgeTrace.Build(Edges(mapEdges, ownLines), tolerance);
            _builtFrom = mapEdges;
            _ownKey = key;
            _builtTolerance = tolerance;
        }

        var way = _trace.Find(from, to, otherWay, MaxPoints, reach);

        return way is { Count: > 2 } ? way : null;
    }

    private static IEnumerable<(Point A, Point B)> Edges(IReadOnlyList<(Point A, Point B)> mapEdges, IReadOnlyList<IReadOnlyList<Point>> ownLines)
    {
        foreach (var edge in mapEdges)
            yield return edge;

        foreach (var line in ownLines ?? Array.Empty<IReadOnlyList<Point>>())
        {
            for (int i = 1; i < (line?.Count ?? 0); i++)
                yield return (line![i - 1], line[i]);
        }
    }

    // every coordinate goes into the key: a point added, removed or moved gives a new network
    private static int KeyOf(IReadOnlyList<IReadOnlyList<Point>> lines)
    {
        var key = new HashCode();

        key.Add(lines?.Count ?? 0);

        foreach (var line in lines ?? Array.Empty<IReadOnlyList<Point>>())
        {
            key.Add(line?.Count ?? 0);

            foreach (var point in line ?? Array.Empty<Point>())
            {
                key.Add(point.X);
                key.Add(point.Y);
            }
        }

        return key.ToHashCode();
    }
}
