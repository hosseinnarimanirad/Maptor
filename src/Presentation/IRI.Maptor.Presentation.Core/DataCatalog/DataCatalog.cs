using System.Text.Json;
using System.Text.Json.Serialization;

namespace IRI.Maptor.Presentation.Core.DataCatalog;

/// <summary>
/// Reads catalogs of open data sources. A catalog is a JSON array of <see cref="DataCatalogEntry"/>; the one
/// shipped with the library is <c>Assets/DataCatalog/catalog.json</c>, so a new source is an edit of that file.
/// </summary>
public static class DataCatalog
{
    private const string BuiltInResourceName = "IRI.Maptor.Presentation.Core.Assets.DataCatalog.catalog.json";

    private static readonly JsonSerializerOptions _options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The catalog shipped with the library.</summary>
    public static IReadOnlyList<DataCatalogEntry> LoadBuiltIn()
    {
        using var stream = typeof(DataCatalog).Assembly.GetManifestResourceStream(BuiltInResourceName)
            ?? throw new InvalidOperationException($"Embedded resource '{BuiltInResourceName}' was not found.");

        using var reader = new StreamReader(stream);

        return Parse(reader.ReadToEnd());
    }

    /// <summary>
    /// The entries of a catalog's JSON text. Entries without an id or a title are left out, and of two entries with
    /// the same id the first one is kept.
    /// </summary>
    public static IReadOnlyList<DataCatalogEntry> Parse(string json)
    {
        var entries = JsonSerializer.Deserialize<List<DataCatalogEntry>>(json, _options) ?? new List<DataCatalogEntry>();

        return entries.Where(e => e is not null && !string.IsNullOrWhiteSpace(e.Id) && !string.IsNullOrWhiteSpace(e.Title))
                      .GroupBy(e => e.Id, StringComparer.OrdinalIgnoreCase)
                      .Select(g => g.First())
                      .ToList();
    }
}
