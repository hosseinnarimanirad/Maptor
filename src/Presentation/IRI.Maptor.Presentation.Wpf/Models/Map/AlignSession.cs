using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Persistence.Abstractions;
using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Core.Spatial.Helpers;
using IRI.Maptor.Core.Spatial.Primitives;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>What a click on the map came to while neighbours are picked to align (<see cref="AlignSession"/>).</summary>
public enum AlignPick
{
    /// <summary>No other polygon of the layer is under the click.</summary>
    NoPolygon,

    /// <summary>The polygon under the click is now picked.</summary>
    Picked,

    /// <summary>The polygon under the click was picked and no longer is.</summary>
    Unpicked,

    /// <summary>Not picked: it neither overlaps the reference nor closes a pocket in with it (an alley stays).</summary>
    NothingToAlign,

    /// <summary>Not picked: the reference covers it, nothing of it would be left.</summary>
    WouldVanish,

    /// <summary>Not picked: the reference would cut it into pieces.</summary>
    WouldSplit,
}

/// <summary>A picked neighbour and what aligning makes of it.</summary>
public sealed class AlignedNeighbour
{
    public AlignedNeighbour(Feature<Point> feature, PolygonAlignment<Point> alignment)
    {
        Feature = feature;
        Alignment = alignment;
    }

    public Feature<Point> Feature { get; }

    /// <summary>Its new shape, what it gives up and what it takes (<see cref="PolygonAlign"/>).</summary>
    public PolygonAlignment<Point> Alignment { get; }
}

/// <summary>
/// The picks of one "Align neighbours": the polygon the others are made to fit (the reference, never changed), and
/// which polygons of the same layer the user picked, each with the shape it would get (<see cref="PolygonAlign"/>).
/// The user says which polygons are neighbours; nothing is found for them, so parcels across an alley stay as they
/// are. It changes no feature: whoever started it writes <see cref="Picked"/> to the layer. No UI in here.
/// </summary>
public sealed class AlignSession
{
    // boundaries closer than this are one line (map metres), as in the edit tools
    private const double Tolerance = 1e-6;

    private readonly IVectorDataSource _source;

    private readonly List<AlignedNeighbour> _picked = new();

    // what the last look found, kept while the pointer stays inside that polygon: no read of the layer per move
    private (Feature<Point> Feature, AlignPick Click)? _peeked;

    /// <param name="source">The layer's features (Web Mercator).</param>
    /// <param name="reference">The polygon the others are made to fit.</param>
    public AlignSession(IVectorDataSource source, Feature<Point> reference)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        Reference = reference ?? throw new ArgumentNullException(nameof(reference));
    }

    public Feature<Point> Reference { get; }

    /// <summary>The picked polygons, in the order they were picked.</summary>
    public IReadOnlyList<AlignedNeighbour> Picked => _picked;

    /// <summary>True for a polygon or a multipolygon that has points.</summary>
    public static bool IsPolygon(Geometry<Point>? geometry)
        => geometry is { Type: GeometryType.Polygon or GeometryType.MultiPolygon } && !geometry.IsNullOrEmpty();

    /// <summary>Picks every polygon of the layer that overlaps the reference and can be aligned; returns how many.</summary>
    public async Task<int> PickOverlappingAsync()
    {
        var before = _picked.Count;

        foreach (var feature in await OthersAsync(Reference.TheGeometry.GetBoundingBox().AsGeometry<Point>(Reference.TheGeometry.Srid)))
        {
            if (IsPicked(feature))
                continue;

            var alignment = Align(feature);

            if (alignment is { Outcome: PolygonAlignOutcome.Aligned, Lost: not null })
                _picked.Add(new AlignedNeighbour(feature, alignment));
        }

        return _picked.Count - before;
    }

    /// <summary>
    /// A click at <paramref name="mapPoint"/> (Web Mercator): the polygon under it is picked, or unpicked when it
    /// was picked. One that has nothing to align, would vanish or would be cut in pieces is not picked.
    /// </summary>
    public async Task<AlignPick> ToggleAtAsync(Point mapPoint)
    {
        _peeked = null;

        var (feature, click, alignment) = await FindAtAsync(mapPoint);

        if (click == AlignPick.Unpicked)
            _picked.RemoveAll(p => p.Feature.Id == feature!.Id);

        else if (click == AlignPick.Picked)
            _picked.Add(new AlignedNeighbour(feature!, alignment!));

        return click;
    }

    /// <summary>
    /// What lies at <paramref name="mapPoint"/> (Web Mercator) and what a click there would do, with nothing
    /// changed: the polygon (null when there is none) and the answer <see cref="ToggleAtAsync"/> would give.
    /// </summary>
    public async Task<(Feature<Point>? Feature, AlignPick Click)> PeekAtAsync(Point mapPoint)
    {
        if (_peeked is { } last && TopologyUtility.IsPointInPolygon(last.Feature.TheGeometry, mapPoint))
            return last;

        var (feature, click, _) = await FindAtAsync(mapPoint);

        _peeked = feature is null ? null : (feature, click);

        return (feature, click);
    }

    // the polygon a click at the place is about, what the click would do, and its new shape when it would be picked
    private async Task<(Feature<Point>? Feature, AlignPick Click, PolygonAlignment<Point>? Alignment)> FindAtAsync(Point mapPoint)
    {
        var around = new BoundingBox(mapPoint, Tolerance).AsGeometry<Point>(Reference.TheGeometry.Srid);

        var under = (await OthersAsync(around)).Where(f => TopologyUtility.IsPointInPolygon(f.TheGeometry, mapPoint)).ToList();

        if (under.Count == 0)
            return (null, AlignPick.NoPolygon, null);

        // a click on a picked polygon unpicks it, also where another polygon lies under the same place
        if (under.FirstOrDefault(IsPicked) is { } picked)
            return (picked, AlignPick.Unpicked, null);

        var refusal = AlignPick.NothingToAlign;

        foreach (var feature in under)
        {
            var alignment = Align(feature);

            switch (alignment.Outcome)
            {
                case PolygonAlignOutcome.Aligned:
                    return (feature, AlignPick.Picked, alignment);

                case PolygonAlignOutcome.Vanishes:
                    refusal = AlignPick.WouldVanish;
                    break;

                case PolygonAlignOutcome.Splits when refusal == AlignPick.NothingToAlign:
                    refusal = AlignPick.WouldSplit;
                    break;
            }
        }

        return (under[0], refusal, null);
    }

    private bool IsPicked(Feature<Point> feature) => _picked.Any(p => p.Feature.Id == feature.Id);

    private PolygonAlignment<Point> Align(Feature<Point> feature)
    {
        var alignment = PolygonAlign.To(feature.TheGeometry, Reference.TheGeometry, isGeodetic: false, Tolerance);

        // the new shape stays in the layer's spatial reference
        if (alignment.Result is { } result)
            result.Srid = feature.TheGeometry.Srid;

        return alignment;
    }

    // the layer's other polygons that touch the area: not the reference, not a deleted one
    private async Task<List<Feature<Point>>> OthersAsync(Geometry<Point> area)
    {
        var found = await _source.GetAsFeatureSetAsync(area);

        if (found?.Features is null)
            return new List<Feature<Point>>();

        return found.Features
                    .Where(f => f is not null
                                && f.Id != Reference.Id
                                && f.Status is not (FeatureStatus.Removed or FeatureStatus.CanceledNew)
                                && IsPolygon(f.TheGeometry))
                    .ToList();
    }
}
