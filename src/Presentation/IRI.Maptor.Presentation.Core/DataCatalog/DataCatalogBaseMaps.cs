using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Presentation.Core.TileServices;

namespace IRI.Maptor.Presentation.Core.DataCatalog;

/// <summary>
/// The link between catalog entries and base maps, in both directions: the base map a tile entry describes, and the
/// entry a base map came from. A project file uses the second to remember a base map by its catalog id.
/// </summary>
public static class DataCatalogBaseMaps
{
    /// <summary>The base map of an entry that gives a tile address, or null when it gives none or a bad one.</summary>
    public static TemplateTileMapProvider? CreateTemplateProvider(DataCatalogEntry entry)
    {
        if (entry.Tiles is null || string.IsNullOrWhiteSpace(entry.Publisher) || string.IsNullOrWhiteSpace(entry.Title))
            return null;

        return TileUrlTemplate.TryParse(entry.Tiles.Url, entry.Tiles.Subdomains, out var template)
            ? new TemplateTileMapProvider(entry.Publisher, entry.Title, template!)
            : null;
    }

    /// <summary>The entry <paramref name="provider"/> is the base map of, or null when the catalog does not have it.</summary>
    public static DataCatalogEntry? FindEntry(IEnumerable<DataCatalogEntry> entries, TileMapProvider provider)
    {
        if (provider.Type != BaseMapType.Custom)
            return entries.FirstOrDefault(e => e.BaseMap == provider.Type);

        return entries.FirstOrDefault(e => HasName(e, provider.FullName));
    }

    private static bool HasName(DataCatalogEntry entry, string fullName)
    {
        // a provider listens to the language changing until it is disposed
        using var candidate = CreateTemplateProvider(entry);

        return candidate?.Is(fullName) == true;
    }
}
