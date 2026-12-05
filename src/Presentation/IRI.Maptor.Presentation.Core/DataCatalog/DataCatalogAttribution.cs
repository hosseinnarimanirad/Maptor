using System;
using System.Collections.Generic;
using System.Linq;

namespace IRI.Maptor.Presentation.Core.DataCatalog;

/// <summary>
/// Writes the one credit line a map owes to the catalog sources it shows ("© OpenStreetMap contributors | USGS").
/// It only joins the entries' credit texts; which entries are on the map is the caller's knowledge.
/// </summary>
public static class DataCatalogAttribution
{
    public const string Separator = " | ";

    /// <summary>The credits of the entries, each once, in the given order; empty when there is none.</summary>
    public static string Build(IEnumerable<DataCatalogEntry?> entries) =>
        string.Join(Separator, entries
            .Select(e => e?.Attribution?.Trim())
            .Where(text => !string.IsNullOrEmpty(text))
            .Distinct(StringComparer.OrdinalIgnoreCase));
}
