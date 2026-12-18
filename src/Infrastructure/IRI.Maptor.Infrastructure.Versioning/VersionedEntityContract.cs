using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Versioning;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace IRI.Maptor.Infrastructure.Versioning;

/// <summary>
/// One job: what a feature table (its EF entity) must have before it can be under versioning, and the
/// check of it. The services find a table's columns by these rules, so a table that breaks one would
/// fail in the middle of a review or a commit; here it is refused when the layer is switched on or a
/// session is submitted, with the reason.
/// <list type="bullet">
/// <item>a key of one whole-number column (the feature id);</item>
/// <item>a <c>RowVersion</c> column that is the row's concurrency token (SQL Server <c>rowversion</c>);</item>
/// <item>exactly one geometry column (<c>Geometry&lt;Point&gt;</c>, stored as <c>geography</c>).</item>
/// </list>
/// The audit columns named in <see cref="VersioningSystemAttributes"/> are optional: a commit stamps the
/// ones the table has.
/// </summary>
public static class VersionedEntityContract
{
    private static readonly HashSet<Type> _keyTypes = new() { typeof(short), typeof(int), typeof(long) };

    /// <summary>What is wrong with the table for versioning; empty when it can be versioned.</summary>
    public static IReadOnlyList<string> FindProblems(IEntityType entityType)
    {
        var problems = new List<string>();

        var key = entityType.FindPrimaryKey();

        if (key is null || key.Properties.Count != 1 || !_keyTypes.Contains(key.Properties[0].ClrType))
            problems.Add("the key must be one whole-number column");

        var rowVersion = entityType.FindProperty(VersioningSystemAttributes.RowVersion);

        if (rowVersion is null || rowVersion.ClrType != typeof(byte[]) || !rowVersion.IsConcurrencyToken)
            problems.Add($"a '{VersioningSystemAttributes.RowVersion}' column that is the row's concurrency token is required");

        var geometryCount = entityType.GetProperties().Count(p => p.ClrType == typeof(Geometry<Point>));

        if (geometryCount != 1)
            problems.Add($"exactly one geometry column is required, the table has {geometryCount}");

        return problems;
    }

    /// <summary>Throws <c>LayerNotVersionable</c> (with the entity name) when the table cannot be versioned.</summary>
    public static void Require(IEntityType entityType)
    {
        var problems = FindProblems(entityType);

        if (problems.Count > 0)
            throw new VersioningException(
                "LayerNotVersionable",
                $"'{entityType.ClrType.Name}' cannot be under versioning: {string.Join("; ", problems)}.",
                [entityType.ClrType.Name]);
    }

    /// <summary>Throws when the registered entity is not in the model or its table cannot be versioned.</summary>
    public static IEntityType Require(DbContext context, string entityName)
    {
        var entityType = Services.LiveFeatureReader.FindEntityType(context, entityName)
            ?? throw new VersioningException("UnknownVersionedLayer", $"entity '{entityName}' is not in the model.");

        Require(entityType);

        return entityType;
    }

    /// <summary>
    /// The registered layers whose table cannot be versioned, with the reasons (an entity that is not in
    /// the model is one). For a start-up log: a problem found here would otherwise show at the first submit.
    /// </summary>
    public static async Task<Dictionary<string, IReadOnlyList<string>>> FindProblemsAsync(
        DbContext context, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>();

        var entityNames = await context.Set<VersionedLayer>().AsNoTracking()
            .Select(l => l.EntityName)
            .ToListAsync(cancellationToken);

        foreach (var entityName in entityNames)
        {
            var entityType = Services.LiveFeatureReader.FindEntityType(context, entityName);

            var problems = entityType is null
                ? new[] { "the entity is not in the model" }
                : FindProblems(entityType);

            if (problems.Count > 0)
                result[entityName] = problems;
        }

        return result;
    }
}
