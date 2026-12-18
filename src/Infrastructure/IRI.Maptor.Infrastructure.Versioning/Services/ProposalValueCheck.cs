using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Versioning;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace IRI.Maptor.Infrastructure.Versioning.Services;

/// <summary>
/// One job: refuse, at submit, a proposal whose attribute values the live table could not take: a value
/// of the wrong type, no value for a required column, a text longer than its column. The commit would
/// refuse the same proposal, but only after a reviewer and an approver worked on it, and it would stop
/// the approver's whole batch; here the editor is told which field to correct. The values go through
/// the same conversion the commit uses (<see cref="LiveEntityWriter.ConvertValue"/>), so the two agree.
/// What only the database knows (a unique index, a foreign key) is still found at commit.
/// </summary>
public static class ProposalValueCheck
{
    /// <summary>Throws <c>InvalidAttributeValue</c> with the name of the first field that cannot be saved.</summary>
    public static void Check(IEntityType entityType, ProposalSubmitDto proposal)
    {
        if (proposal.ChangeType == ProposalChangeType.Delete || proposal.Attributes is null)
            return;

        // the stored form: what the commit will read back
        var values = new Dictionary<string, object?>(
            CanonicalAttributeSerializer.Deserialize(CanonicalAttributeSerializer.Serialize(proposal.Attributes)),
            StringComparer.OrdinalIgnoreCase);

        var keyProperties = entityType.FindPrimaryKey()?.Properties ?? (IReadOnlyList<IProperty>)Array.Empty<IProperty>();

        // what a new row holds before the proposal is applied, as the commit builds it
        var blank = proposal.ChangeType == ProposalChangeType.Create ? Activator.CreateInstance(entityType.ClrType) : null;

        foreach (var property in entityType.GetProperties())
        {
            if (property.ClrType == typeof(Geometry<Point>)
                || keyProperties.Contains(property)
                || VersioningSystemAttributes.Contains(property.Name))
                continue;

            if (!values.TryGetValue(property.Name, out var value))
            {
                // an update writes only what it carries; a new row needs every required value
                if (blank is not null && IsRequiredWithoutDefault(property) && property.PropertyInfo?.GetValue(blank) is null)
                    throw Refused(proposal, property, "a value is required");

                continue;
            }

            if (value is null)
            {
                if (!property.IsNullable)
                    throw Refused(proposal, property, "a value is required");

                continue;
            }

            object? converted;

            try
            {
                converted = LiveEntityWriter.ConvertValue(value, property.ClrType, property.Name, entityType.ClrType.Name);
            }
            catch (VersioningException ex)
            {
                throw Refused(proposal, property, ex.Message);
            }

            if (converted is string text && property.GetMaxLength() is { } maxLength && text.Length > maxLength)
                throw Refused(proposal, property, $"the text has {text.Length} characters, the column takes {maxLength}");
        }
    }

    /// <summary>
    /// A column the database would refuse to leave empty. A required number or flag left out becomes 0 or
    /// false, as it always did, so only the types without such a value count; and of those only the ones
    /// the entity does not fill by itself.
    /// </summary>
    private static bool IsRequiredWithoutDefault(IProperty property)
        => !property.IsNullable
           && !property.ClrType.IsValueType
           && property.ValueGenerated == ValueGenerated.Never
           && property.GetDefaultValueSql() is null
           && !property.TryGetDefaultValue(out _);

    private static VersioningException Refused(ProposalSubmitDto proposal, IProperty property, string reason)
        => new(
            "InvalidAttributeValue",
            $"field '{property.Name}' of {proposal.ChangeType} {proposal.TargetFeatureId?.ToString() ?? "(new)"} (client key {proposal.ClientKey}): {reason}.",
            [property.Name]);
}
