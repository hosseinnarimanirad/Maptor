using System;
using System.Collections.Generic;

namespace IRI.Maptor.Core.Versioning;

/// <summary>
/// The columns of a feature table that the system owns: the key, the row version and the audit
/// stamps. A proposal never sets them (a commit skips them and writes its own stamps), so they
/// are not part of what an editor changed and are left out when proposals are compared.
/// <para>
/// These names are the contract between a feature table and versioning: the services find the
/// columns by them. What a table must have is checked by <c>VersionedEntityContract</c>.
/// </para>
/// </summary>
public static class VersioningSystemAttributes
{
    /// <summary>The concurrency token of a live row; required.</summary>
    public const string RowVersion = "RowVersion";

    // The audit stamps a commit writes with the editor's id and name; each is optional.
    public const string CreatedById = "CreatedById";
    public const string CreatedByFullName = "CreatedByFullName";
    public const string CreatedAt = "CreatedAt";
    public const string LastUpdatedById = "LastUpdatedById";
    public const string LastUpdatedByFullName = "LastUpdatedByFullName";
    public const string LastUpdatedAt = "LastUpdatedAt";

    private static readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase)
    {
        RowVersion, "Id", "OBJECTID", "ObjectId",
        CreatedById, CreatedByFullName, CreatedAt,
        LastUpdatedById, LastUpdatedByFullName, LastUpdatedAt,
    };

    public static bool Contains(string attributeName) => _names.Contains(attributeName);
}
