using System.Globalization;

namespace IRI.Maptor.Presentation.Core.DataCatalog;

/// <summary>What kind of data a catalog entry holds; the catalog dialog filters by it.</summary>
public enum DataCatalogCategory
{
    BaseMap,
    Reference,
    Elevation,
    Live,
    Energy,
}

/// <summary>How a catalog entry reaches the map.</summary>
public enum DataCatalogMode
{
    /// <summary>An online service read while the map is shown (tiles): needs the network.</summary>
    Stream,

    /// <summary>A small file that changes, fetched again from time to time.</summary>
    Feed,

    /// <summary>A file downloaded once and then used from the disk.</summary>
    Download,
}

/// <summary>
/// One open data source in the catalog: what it is, who publishes it, under which licence, and how it is used.
/// It only describes the source; it does not open or download anything.
/// </summary>
public class DataCatalogEntry
{
    /// <summary>Stable key of the entry, unique in a catalog (e.g. <c>natural-earth</c>).</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>The source's own name; a proper name, so it is not translated.</summary>
    public string Title { get; set; } = string.Empty;

    public string Publisher { get; set; } = string.Empty;

    public DataCatalogCategory Category { get; set; }

    public DataCatalogMode Mode { get; set; }

    /// <summary>The format as shown to the user, e.g. <c>XYZ tiles</c> or <c>GeoPackage</c>.</summary>
    public string Format { get; set; } = string.Empty;

    /// <summary>The licence's name, e.g. <c>ODbL 1.0</c>.</summary>
    public string Licence { get; set; } = string.Empty;

    /// <summary>The credit line the licence asks for, as it should appear with the map.</summary>
    public string Attribution { get; set; } = string.Empty;

    /// <summary>The publisher's page about the source.</summary>
    public string HomePage { get; set; } = string.Empty;

    /// <summary>The built-in base map this entry stands for, if it is one; such an entry can be added to the map.</summary>
    public BaseMapType? BaseMap { get; set; }

    /// <summary>The description per language (<c>en</c>, <c>fa</c>, …); <c>en</c> is the fallback.</summary>
    public Dictionary<string, string> Description { get; set; } = new();

    /// <summary>
    /// The description for <paramref name="culture"/>: the exact culture, else its language, else English.
    /// </summary>
    public string GetDescription(CultureInfo culture)
    {
        if (Description.TryGetValue(culture.Name, out var exact))
            return exact;

        if (Description.TryGetValue(culture.TwoLetterISOLanguageName, out var language))
            return language;

        return Description.TryGetValue("en", out var english) ? english : string.Empty;
    }
}
