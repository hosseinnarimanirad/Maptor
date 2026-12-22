using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Presentation.Wpf.Cartography.Symbologies;

/// <summary>
/// Names the attributes a layer is drawn with: what its symbolizers read (rule filters, label texts), among the
/// layer's fields. It does not fetch or hold anything; a source that keeps only these attributes for the map
/// (<c>IServerQueryableVectorDataSource.SetDrawColumns</c>) is told by the layer.
/// </summary>
public static class DrawColumns
{
    /// <summary>
    /// The fields of <paramref name="fields"/> that <paramref name="symbolizers"/> read, in the fields' order;
    /// null when a symbolizer cannot tell what it reads or the fields are not known, which means: every attribute.
    /// </summary>
    public static IReadOnlyCollection<string>? Of(IEnumerable<ISymbolizer> symbolizers, IReadOnlyCollection<Field>? fields)
    {
        if (fields is null || fields.Count == 0)
            return null;

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var symbolizer in symbolizers)
        {
            if (symbolizer.UsedFields is not { } read)
                return null;

            used.UnionWith(read);
        }

        return fields.Select(field => field.Name).Where(used.Contains).ToList();
    }
}
