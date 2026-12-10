using IRI.Maptor.Core.Versioning;
using Microsoft.EntityFrameworkCore;

namespace IRI.Maptor.Infrastructure.Versioning;

/// <summary>
/// The direct-sync write gate: layers with versioning enabled must reject the ordinary
/// sync path so every live change provably went through review. Consulted on every sync,
/// so the enabled set is cached per process.
/// <para>
/// The cached set is read again after 60 seconds. So a change of
/// <see cref="VersionedLayer.IsVersioningEnabled"/> made in the database takes up to 60 seconds
/// to apply in each process: after switching a layer on, direct saves to it are still accepted
/// (and skip review) during that time; after switching it off, they are still refused. Code that
/// changes the flag should call <see cref="InvalidateCache"/> in the same process; with several
/// API processes the others still wait, so restart them when the switch must apply at once.
/// </para>
/// </summary>
public static class VersionedLayerGate
{
    private static readonly object _lock = new();
    private static readonly TimeSpan _cacheDuration = TimeSpan.FromSeconds(60);

    private static HashSet<string>? _enabledEntityNames;
    private static DateTime _loadedAtUtc;

    public static async Task<bool> IsVersioningEnabledAsync(DbContext context, string entityName, CancellationToken cancellationToken = default)
    {
        var cache = _enabledEntityNames;

        if (cache is null || DateTime.UtcNow - _loadedAtUtc > _cacheDuration)
        {
            try
            {
                var enabled = await context.Set<VersionedLayer>()
                    .Where(l => l.IsVersioningEnabled)
                    .Select(l => l.EntityName)
                    .ToListAsync(cancellationToken);

                cache = new HashSet<string>(enabled, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (IsMissingTable(ex))
            {
                // Pre-migration database (registry table absent): nothing is under
                // versioning, so non-versioned deployments keep working.
                cache = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
            catch when (cache is not null)
            {
                // The registry could not be read (timeout, dropped connection): keep judging
                // by the last list that was read, and ask again on the next write.
                return cache.Contains(entityName);
            }

            // No list was ever read and the registry cannot be read now: the exception goes
            // to the caller, so the write is refused instead of skipping review.

            lock (_lock)
            {
                _enabledEntityNames = cache;
                _loadedAtUtc = DateTime.UtcNow;
            }
        }

        return cache.Contains(entityName);
    }

    /// <summary>"Invalid object name" on SQL Server (208), "undefined table" on PostgreSQL (42P01).</summary>
    private static bool IsMissingTable(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is Microsoft.Data.SqlClient.SqlException { Number: 208 })
                return true;

            if (current is System.Data.Common.DbException { SqlState: "42P01" })
                return true;
        }

        return false;
    }

    /// <summary>Call after any registry-admin change so the gate reflects it immediately (in this process only).</summary>
    public static void InvalidateCache()
    {
        lock (_lock)
        {
            _enabledEntityNames = null;
        }
    }
}
