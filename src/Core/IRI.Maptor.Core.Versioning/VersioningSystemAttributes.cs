using System;
using System.Collections.Generic;

namespace IRI.Maptor.Core.Versioning;

/// <summary>
/// The columns of a feature table that the system owns: the key, the row version and the audit
/// stamps. A proposal never sets them (a commit skips them and writes its own stamps), so they
/// are not part of what an editor changed and are left out when proposals are compared.
/// </summary>
public static class VersioningSystemAttributes
{
    private static readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase)
    {
        "RowVersion", "Id", "OBJECTID", "ObjectId",
        "CreatedById", "CreatedByFullName", "CreatedAt",
        "LastUpdatedById", "LastUpdatedByFullName", "LastUpdatedAt",
    };

    public static bool Contains(string attributeName) => _names.Contains(attributeName);
}
