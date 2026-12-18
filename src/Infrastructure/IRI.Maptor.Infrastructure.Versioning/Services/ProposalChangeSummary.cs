using System.Globalization;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Versioning;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Infrastructure.Versioning.Services;

/// <summary>
/// One job: what an update proposal changes against the live feature at the moment it is submitted
/// (geometry or not, and how many attribute values). It is recorded on the proposal then, because the
/// live feature moves on and a rejected proposal's base can no longer be read later. The live rows of a
/// whole session are read in one query per layer.
/// </summary>
public sealed class ProposalChangeSummary
{
    private readonly Dictionary<(Guid LayerKey, long FeatureId), LiveFeatureStateDto> _live = new();

    private ProposalChangeSummary() { }

    public static async Task<ProposalChangeSummary> LoadAsync(
        DbContext context, SessionSubmitDto submission, IReadOnlyDictionary<Guid, VersionedLayer> layers, CancellationToken cancellationToken = default)
    {
        var summary = new ProposalChangeSummary();

        var updatesByLayer = submission.Proposals
            .Where(p => p.ChangeType == ProposalChangeType.Update && p.TargetFeatureId is not null)
            .GroupBy(p => p.LayerKey);

        foreach (var group in updatesByLayer)
        {
            var entityType = LiveFeatureReader.FindEntityType(context, layers[group.Key].EntityName);

            if (entityType is null)
                continue;

            var ids = group.Select(p => p.TargetFeatureId!.Value).ToList();

            foreach (var pair in await LiveFeatureReader.GetSnapshotsAsync(context, entityType, ids, cancellationToken))
                summary._live[(group.Key, pair.Key)] = pair.Value;
        }

        return summary;
    }

    /// <summary>Both null for a create or delete, and when the live feature could not be read.</summary>
    public (bool? GeometryChanged, IReadOnlyList<string>? ChangedAttributes) Of(ProposalSubmitDto proposal, Geometry<Point>? proposedGeometry)
    {
        if (proposal.ChangeType != ProposalChangeType.Update
            || proposal.TargetFeatureId is null
            || !_live.TryGetValue((proposal.LayerKey, proposal.TargetFeatureId.Value), out var live))
            return (null, null);

        return (IsGeometryChanged(proposedGeometry, live), ChangedAttributes(proposal.Attributes, live.Attributes));
    }

    // ------------------------------------------------------------ attributes

    /// <summary>
    /// The proposed values that differ from the live ones. Both sides go through the canonical form
    /// first, so a number or a date written in two ways is not a change. System attributes (key, audit
    /// stamps) are never written from a proposal and a name the live table does not have is not a value.
    /// </summary>
    public static IReadOnlyList<string> ChangedAttributes(IReadOnlyDictionary<string, object?>? proposed, IReadOnlyDictionary<string, object?> live)
    {
        if (proposed is null)
            return Array.Empty<string>();

        var proposedValues = Canonical(proposed);
        var liveValues = new Dictionary<string, object?>(Canonical(live), StringComparer.OrdinalIgnoreCase);

        return proposedValues
            .Where(pair =>
                !VersioningSystemAttributes.Contains(pair.Key)
                && liveValues.TryGetValue(pair.Key, out var liveValue)
                && !SameValue(pair.Value, liveValue))
            .Select(pair => pair.Key)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();
    }

    public static int CountChangedAttributes(IReadOnlyDictionary<string, object?>? proposed, IReadOnlyDictionary<string, object?> live)
        => ChangedAttributes(proposed, live).Count;

    private static Dictionary<string, object?> Canonical(IReadOnlyDictionary<string, object?> attributes)
        => CanonicalAttributeSerializer.Deserialize(CanonicalAttributeSerializer.Serialize(attributes));

    private static bool SameValue(object? a, object? b)
    {
        if (a is null || b is null)
            return a is null && b is null;

        if (a is string textA && b is string textB)
            return textA == textB || (TryDate(textA, out var dateA) && TryDate(textB, out var dateB) && dateA == dateB);

        if (a is bool || b is bool)
            return a.Equals(b);

        if (a is long or double && b is long or double)
            return Convert.ToDouble(a, CultureInfo.InvariantCulture) == Convert.ToDouble(b, CultureInfo.InvariantCulture);

        return string.Equals(Convert.ToString(a, CultureInfo.InvariantCulture), Convert.ToString(b, CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    // one instant may be written with or without the zone suffix
    private static bool TryDate(string text, out DateTime value)
    {
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value))
            return false;

        if (value.Kind == DateTimeKind.Local)
            value = value.ToUniversalTime();

        value = DateTime.SpecifyKind(value, DateTimeKind.Unspecified);

        return true;
    }

    // -------------------------------------------------------------- geometry

    private static bool? IsGeometryChanged(Geometry<Point>? proposed, LiveFeatureStateDto live)
    {
        // an update that carries no geometry leaves the live one as it is
        if (proposed is null)
            return false;

        if (live.GeometryWkb is null || live.GeometryWkb.Length == 0)
            return true;

        if (proposed.Srid != live.Srid)
            return null;

        return !SameShape(proposed, Geometry<Point>.FromWkb(live.GeometryWkb, live.Srid));
    }

    /// <summary>
    /// Same structure and the same coordinates within a billionth of their size: a geometry the editor
    /// did not touch comes back through the map's projection with the last digits changed.
    /// </summary>
    public static bool SameShape(Geometry<Point>? a, Geometry<Point>? b)
    {
        if (a is null || b is null)
            return a is null && b is null;

        if (a.Type != b.Type || a.NumberOfPoints != b.NumberOfPoints || a.NumberOfGeometries != b.NumberOfGeometries)
            return false;

        for (int i = 0; i < a.NumberOfPoints; i++)
        {
            if (!Near(a.Points[i].X, b.Points[i].X) || !Near(a.Points[i].Y, b.Points[i].Y))
                return false;
        }

        for (int i = 0; i < a.NumberOfGeometries; i++)
        {
            if (!SameShape(a.Geometries[i], b.Geometries[i]))
                return false;
        }

        return true;
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(a));
}
