using System.Data;
using System.Data.Common;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Versioning;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace IRI.Maptor.Infrastructure.Versioning.Services;

/// <summary>
/// Generic reads against live feature tables, resolved from EF metadata (never hardcode
/// schema/table — live tables sit in their own schemas, e.g. <c>sub</c>/<c>tl</c>).
/// Used for stale/orphan flags and the compare view's live side; geometry comes back as
/// OGC WKB via STAsBinary so clients parse it exactly like proposal geometry.
/// </summary>
public static class LiveFeatureReader
{
    public static IEntityType? FindEntityType(DbContext context, string entityName)
        => context.Model.GetEntityTypes()
            .FirstOrDefault(t => string.Equals(t.ClrType.Name, entityName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Live RowVersions for the given ids; a missing id means the feature is orphaned.</summary>
    public static async Task<Dictionary<long, byte[]>> GetRowVersionsAsync(
        DbContext context, IEntityType entityType, IReadOnlyCollection<long> featureIds, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<long, byte[]>();

        if (featureIds.Count == 0 || !TryGetIdentity(entityType, out var schema, out var table, out var keyColumn))
            return result;

        var idList = string.Join(",", featureIds.Distinct());

        await using var command = CreateCommand(
            context,
            $"SELECT [{keyColumn}], [{VersioningSystemAttributes.RowVersion}] FROM [{schema}].[{table}] WHERE [{keyColumn}] IN ({idList})");

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            var id = Convert.ToInt64(reader.GetValue(0));
            result[id] = (byte[])reader.GetValue(1);
        }

        return result;
    }

    /// <summary>Full current state of one live feature; null when it no longer exists.</summary>
    public static async Task<LiveFeatureStateDto?> GetSnapshotAsync(
        DbContext context, IEntityType entityType, long featureId, CancellationToken cancellationToken = default)
        => (await GetSnapshotsAsync(context, entityType, new[] { featureId }, cancellationToken)).GetValueOrDefault(featureId);

    /// <summary>Full current state of several live features (one query per 1000 ids); a missing id is not in the result.</summary>
    public static async Task<Dictionary<long, LiveFeatureStateDto>> GetSnapshotsAsync(
        DbContext context, IEntityType entityType, IReadOnlyCollection<long> featureIds, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<long, LiveFeatureStateDto>();

        if (featureIds.Count == 0 || !TryGetIdentity(entityType, out var schema, out var table, out var keyColumn))
            return result;

        var geometryColumn = entityType.GetProperties()
            .FirstOrDefault(p => p.ClrType == typeof(Geometry<Point>))?
            .GetColumnName();

        var scalarColumns = entityType.GetProperties()
            .Where(p => p.ClrType != typeof(Geometry<Point>))
            .Select(p => p.GetColumnName() ?? p.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var selectList = string.Join(", ", scalarColumns.Select(c => $"[{c}]"));

        if (geometryColumn is not null)
            selectList += $", [{geometryColumn}].STAsBinary() AS [__wkb], [{geometryColumn}].STSrid AS [__srid]";

        selectList += $", [{keyColumn}] AS [__id]";

        foreach (var chunk in featureIds.Distinct().Chunk(1000))
        {
            await using var command = CreateCommand(
                context,
                $"SELECT {selectList} FROM [{schema}].[{table}] WHERE [{keyColumn}] IN ({string.Join(",", chunk)})");

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                var snapshot = new LiveFeatureStateDto();

                for (int i = 0; i < reader.FieldCount; i++)
                {
                    var name = reader.GetName(i);
                    var value = reader.IsDBNull(i) ? null : reader.GetValue(i);

                    switch (name)
                    {
                        case "__id":
                            snapshot.FeatureId = Convert.ToInt64(value);
                            break;
                        case "__wkb":
                            snapshot.GeometryWkb = value as byte[];
                            break;
                        case "__srid":
                            snapshot.Srid = value is null ? 0 : Convert.ToInt32(value);
                            break;
                        case VersioningSystemAttributes.RowVersion:
                            snapshot.RowVersion = value as byte[];
                            break;
                        default:
                            snapshot.Attributes[name] = value;
                            break;
                    }
                }

                result[snapshot.FeatureId] = snapshot;
            }
        }

        return result;
    }

    private static bool TryGetIdentity(IEntityType entityType, out string schema, out string table, out string keyColumn)
    {
        schema = entityType.GetSchema() ?? "dbo";
        table = entityType.GetTableName() ?? string.Empty;
        keyColumn = entityType.FindPrimaryKey()?.Properties.FirstOrDefault()?.GetColumnName() ?? string.Empty;

        return table.Length > 0 && keyColumn.Length > 0;
    }

    internal static DbCommand CreateCommand(DbContext context, string sql)
    {
        var connection = context.Database.GetDbConnection();

        if (connection.State != ConnectionState.Open)
            connection.Open();

        var command = connection.CreateCommand();
        command.CommandText = sql;

        // Joins the ambient transaction when one is active (harnesses roll everything back).
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();

        return command;
    }
}
