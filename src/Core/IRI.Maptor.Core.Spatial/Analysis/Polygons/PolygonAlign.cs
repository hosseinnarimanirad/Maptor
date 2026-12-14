using IRI.Maptor.Core.Common.Abstractions;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>What aligning a polygon to a reference comes to.</summary>
public enum PolygonAlignOutcome
{
    /// <summary>The polygon neither overlaps the reference nor closes a pocket in with it: nothing to do.</summary>
    Unchanged,

    /// <summary>The polygon was changed (<see cref="PolygonAlignment{T}.Result"/>).</summary>
    Aligned,

    /// <summary>Not done: the reference covers the whole polygon, nothing of it would be left.</summary>
    Vanishes,

    /// <summary>Not done: the reference would cut the polygon into more parts than it has.</summary>
    Splits,
}

/// <summary>A polygon aligned to a reference: what it becomes, what it gave up and what it took.</summary>
public sealed class PolygonAlignment<T> where T : IPoint, new()
{
    public PolygonAlignment(PolygonAlignOutcome outcome, Geometry<T>? result, Geometry<T>? lost, IReadOnlyList<Geometry<T>> gained)
    {
        Outcome = outcome;
        Result = result;
        Lost = lost;
        Gained = gained;
    }

    public PolygonAlignOutcome Outcome { get; }

    /// <summary>The polygon after aligning; null unless <see cref="Outcome"/> is <see cref="PolygonAlignOutcome.Aligned"/>.</summary>
    public Geometry<T>? Result { get; }

    /// <summary>The area it shared with the reference and gave up; null when there was none.</summary>
    public Geometry<T>? Lost { get; }

    /// <summary>The pockets between it and the reference that it took, one polygon each; empty when there were none.</summary>
    public IReadOnlyList<Geometry<T>> Gained { get; }
}

/// <summary>
/// Makes a polygon fit a reference polygon beside it, as a neighbour is made to fit a parcel that was just edited.
/// The reference is never changed. Of the polygon:
/// <list type="bullet">
/// <item>what it shares with the reference is cut out of it (<see cref="PolygonBoolean.Difference{T}"/>);</item>
/// <item>empty space wholly closed in by the two is added to it (<see cref="EnclosedGaps"/>,
/// <see cref="PolygonBoolean.Union{T}"/>).</item>
/// </list>
/// Space that is open at an end (an alley between two parcels, the strip left where a whole side moved away) is not
/// closed in and is left alone: whether it is meant cannot be told from the shapes. A polygon that would vanish, or
/// come apart into more parts than it has, is not changed.
/// </summary>
public static class PolygonAlign
{
    /// <param name="polygon">The polygon or multipolygon to change.</param>
    /// <param name="reference">The polygon or multipolygon it is made to fit.</param>
    /// <param name="isGeodetic">True for WGS84 longitude/latitude.</param>
    /// <param name="tolerance">Boundaries closer than this (metres) are one line; keep it tiny (e.g. 1e-6).</param>
    public static PolygonAlignment<T> To<T>(Geometry<T> polygon, Geometry<T> reference, bool isGeodetic, double tolerance) where T : IPoint, new()
    {
        if (polygon is null)
            throw new ArgumentNullException(nameof(polygon));

        if (reference is null)
            throw new ArgumentNullException(nameof(reference));

        var none = Array.Empty<Geometry<T>>();

        var overlaps = PolygonOverlap.Measure(polygon, reference, isGeodetic, tolerance).Area > 0;

        var cut = overlaps ? PolygonBoolean.Difference(polygon, reference, isGeodetic, tolerance) : polygon;

        if (cut is null)
            return new PolygonAlignment<T>(PolygonAlignOutcome.Vanishes, null, null, none);

        var pockets = EnclosedGaps.Find(new Geometry<T>?[] { cut, reference }, isGeodetic, tolerance).Select(gap => gap.Outline).ToList();

        if (!overlaps && pockets.Count == 0)
            return new PolygonAlignment<T>(PolygonAlignOutcome.Unchanged, null, null, none);

        var result = cut;

        foreach (var pocket in pockets)
            result = PolygonBoolean.Union(result, pocket, isGeodetic, tolerance) ?? result;

        if (PolygonMeasure.PolygonsOf(result).Count > PolygonMeasure.PolygonsOf(polygon).Count)
            return new PolygonAlignment<T>(PolygonAlignOutcome.Splits, null, null, none);

        var lost = overlaps ? PolygonBoolean.Difference(polygon, cut, isGeodetic, tolerance) : null;

        return new PolygonAlignment<T>(PolygonAlignOutcome.Aligned, result, lost, pockets);
    }
}
