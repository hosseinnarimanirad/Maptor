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

    /// <summary>
    /// For a base map that is not built in: where its tiles are. Null for every other entry. An entry has either
    /// this or <see cref="BaseMap"/>, not both.
    /// </summary>
    public DataCatalogTiles? Tiles { get; set; }

    /// <summary>The description per language (<c>en</c>, <c>fa</c>, …); <c>en</c> is the fallback.</summary>
    public Dictionary<string, string> Description { get; set; } = new();

    /// <summary>The files of this source that can be downloaded and used from the disk; empty when it has none.</summary>
    public List<DataCatalogDownload> Downloads { get; set; } = new();

    /// <summary>
    /// The description for <paramref name="culture"/>: the exact culture, else its language, else English.
    /// </summary>
    public string GetDescription(CultureInfo culture) => PickText(Description, culture);

    /// <summary>The text of <paramref name="texts"/> for a culture: the exact culture, else its language, else English.</summary>
    internal static string PickText(Dictionary<string, string> texts, CultureInfo culture)
    {
        if (texts.TryGetValue(culture.Name, out var exact))
            return exact;

        if (texts.TryGetValue(culture.TwoLetterISOLanguageName, out var language))
            return language;

        return texts.TryGetValue("en", out var english) ? english : string.Empty;
    }
}

/// <summary>The tiles of a base map entry: an address template (see TileServices.TileUrlTemplate) and its server names.</summary>
public class DataCatalogTiles
{
    /// <summary>The tile address with {z}, {x}, {y} and optionally {s}.</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>The server names {s} stands for, one character each; null when the address has no {s}.</summary>
    public string? Subdomains { get; set; }
}

/// <summary>
/// One downloadable file of a catalog entry: where it is, and which file to open once it is on the disk.
/// It only describes the file; <see cref="FileDownloader"/> fetches it and <see cref="LocalDataLibrary"/> keeps it.
/// </summary>
public class DataCatalogDownload
{
    /// <summary>Key of the file, unique in its entry; also its folder name, so only letters, digits, '-' and '_'.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>What the file holds, per language (<c>en</c>, <c>fa</c>, …); <c>en</c> is the fallback.</summary>
    public Dictionary<string, string> Title { get; set; } = new();

    /// <summary>The https address of the file.</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// For a zip archive: the file inside it to open (e.g. <c>countries.shp</c>). Empty for a file that is opened as it
    /// is.
    /// </summary>
    public string Open { get; set; } = string.Empty;

    /// <summary>The download's size in megabytes, shown before it starts; null when not known.</summary>
    public double? SizeMb { get; set; }

    /// <summary>
    /// For a feed, a GeoJSON file that changes: how often, in minutes, a layer made from it fetches it again.
    /// 0 for a file that is downloaded once.
    /// </summary>
    public int RefreshMinutes { get; set; }

    /// <summary>The file is a feed: a layer made from it keeps itself current.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsFeed => RefreshMinutes > 0;

    public string GetTitle(CultureInfo culture) => DataCatalogEntry.PickText(Title, culture);
}
