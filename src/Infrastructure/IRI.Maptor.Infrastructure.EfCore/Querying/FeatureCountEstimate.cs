using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Infrastructure.EfCore.Querying;

/// <summary>
/// About how many rows the tables of some entities hold, from the count the database itself keeps for every table
/// (SQL Server: sys.partitions; PostgreSQL: pg_class.reltuples). One query for all tables; no table is read.
/// Its one job is that estimate: an exact count is <see cref="FeatureQueryExecutor"/>'s (IncludeCount).
/// </summary>
public static class FeatureCountEstimate
{
    /// <summary>
    /// The estimate per entity type. A type is left out when it has no table, or when PostgreSQL has not analyzed its
    /// table yet (it does so by itself some time after the first large load).
    /// </summary>
    public static async Task<Dictionary<Type, long>> ReadAsync(DbContext context, IEnumerable<Type> entities, CancellationToken cancellationToken = default)
    {
        var provider = context.Database.ProviderName ?? string.Empty;

        var (sql, defaultSchema) = provider switch
        {
            // index 0 is a table without a clustered index, 1 the clustered index: either way every row once
            FeatureQueryExecutor.SqlServerProvider => (
                @"SELECT s.name AS SchemaName, t.name AS TableName, SUM(p.rows) AS RowTotal
                  FROM sys.tables t
                  JOIN sys.schemas s ON s.schema_id = t.schema_id
                  JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
                  GROUP BY s.name, t.name", "dbo"),
            // -1: never analyzed
            FeatureQueryExecutor.PostgreSqlProvider => (
                @"SELECT n.nspname::text AS ""SchemaName"", c.relname::text AS ""TableName"", c.reltuples::bigint AS ""RowTotal""
                  FROM pg_class c
                  JOIN pg_namespace n ON n.oid = c.relnamespace
                  WHERE c.relkind = 'r' AND c.reltuples >= 0", "public"),
            _ => throw new NotSupportedException($"Row counts are not supported on provider {provider}."),
        };

        var tables = (await context.Database.SqlQueryRaw<TableRows>(sql).ToListAsync(cancellationToken))
            .ToDictionary(t => (t.SchemaName, t.TableName), t => t.RowTotal);

        var result = new Dictionary<Type, long>();

        foreach (var entity in entities.Distinct())
        {
            var entityType = context.Model.FindEntityType(entity);

            if (entityType?.GetTableName() is string table && tables.TryGetValue((entityType.GetSchema() ?? defaultSchema, table), out var rows))
                result[entity] = rows;
        }

        return result;
    }

    internal sealed class TableRows
    {
        public string SchemaName { get; set; } = string.Empty;

        public string TableName { get; set; } = string.Empty;

        public long RowTotal { get; set; }
    }
}
