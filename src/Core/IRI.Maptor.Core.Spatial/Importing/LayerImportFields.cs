using System;
using System.Linq;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Core.Spatial.Importing;

/// <summary>
/// The fields of a layer that an import can fill, as the converter's <see cref="ImportField"/>s: what the layer's own
/// <see cref="Field"/> list says, without the columns the layer fills itself.
/// </summary>
public static class LayerImportFields
{
    /// <param name="fields">The layer's fields.</param>
    /// <param name="leftOut">
    /// More names the import must not fill (the application's audit columns, its row version, ...), compared ignoring
    /// case. The key "Id", fields that cannot be written and fields that hold no plain value (binary, unknown type) are
    /// always left out.
    /// </param>
    public static List<ImportField> FromFields(IEnumerable<Field> fields, IEnumerable<string>? leftOut = null)
    {
        if (fields is null)
            throw new ArgumentNullException(nameof(fields));

        var names = new HashSet<string>(leftOut ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase) { "Id" };

        var result = new List<ImportField>();

        foreach (var field in fields)
        {
            if (field is null || string.IsNullOrWhiteSpace(field.Name) || names.Contains(field.Name) || !field.CanWrite)
                continue;

            var type = field.ResolveDataType();

            if (type == FieldDataType.Unknown || type == FieldDataType.Binary)
                continue;

            result.Add(new ImportField
            {
                Name = field.Name,
                Alias = field.Alias,
                DataType = type,
                Length = field.Length,
                IsRequired = !field.IsNullable,
                DefaultValue = GetDefault(field, type),
                Domain = field.Domain,
            });
        }

        return result;
    }

    // a number or a yes/no that cannot be empty starts at 0 / false, as a new row of the layer does; a date or an
    // identifier has no value that would be right, so such a field stays required
    private static object? GetDefault(Field field, FieldDataType type)
    {
        if (field.IsNullable)
            return null;

        return type switch
        {
            FieldDataType.Integer => 0,
            FieldDataType.Long => 0L,
            FieldDataType.Double => 0.0,
            FieldDataType.Decimal => 0m,
            FieldDataType.Boolean => false,
            _ => null,
        };
    }
}
