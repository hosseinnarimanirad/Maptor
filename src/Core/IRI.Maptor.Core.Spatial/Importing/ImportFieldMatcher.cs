using System;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;

using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Core.Spatial.Importing;

/// <summary>
/// Proposes the source column of every layer field: the same name first, then the alias. A source column is used
/// once, so a second field never takes a column another field already has.
/// </summary>
public static class ImportFieldMatcher
{
    /// <returns>One mapping per field, in the fields' order; a field with no match has no source column. A field with a domain is mapped with it.</returns>
    public static List<ImportFieldMapping> Match(IReadOnlyList<ImportField> fields, IReadOnlyList<Field> sourceColumns)
    {
        if (fields is null)
            throw new ArgumentNullException(nameof(fields));

        if (sourceColumns is null)
            throw new ArgumentNullException(nameof(sourceColumns));

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var byName = new Dictionary<ImportField, string>();

        // every exact name first, so an alias never takes a column that another field has by name
        foreach (var field in fields)
        {
            var match = sourceColumns.FirstOrDefault(c => string.Equals(c.Name, field.Name, StringComparison.OrdinalIgnoreCase));

            if (match is not null && used.Add(match.Name))
                byName[field] = match.Name;
        }

        var result = new List<ImportFieldMapping>(fields.Count);

        foreach (var field in fields)
        {
            if (!byName.TryGetValue(field, out var source))
            {
                source = FindByAlias(field, sourceColumns, used);

                if (source is not null)
                    used.Add(source);
            }

            result.Add(new ImportFieldMapping(field, source, field.Domain));
        }

        return result;
    }

    private static string? FindByAlias(ImportField field, IReadOnlyList<Field> sourceColumns, HashSet<string> used)
    {
        var names = new[] { field.Alias, field.Name }.Where(n => !string.IsNullOrWhiteSpace(n)).Select(Normalize).Distinct().ToList();

        foreach (var column in sourceColumns)
        {
            if (string.IsNullOrWhiteSpace(column.Name) || used.Contains(column.Name))
                continue;

            if (names.Contains(Normalize(column.Name)) || (!string.IsNullOrWhiteSpace(column.Alias) && names.Contains(Normalize(column.Alias))))
                return column.Name;
        }

        return null;
    }

    // compared ignoring case, Arabic or Persian letter forms and spacing
    private static string Normalize(string? text) => Regex.Replace((text ?? string.Empty).Trim().ArabicToFarsi(), @"\s+", " ").ToUpperInvariant();
}
