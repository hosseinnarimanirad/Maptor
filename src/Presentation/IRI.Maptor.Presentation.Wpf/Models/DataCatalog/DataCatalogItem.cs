using System;
using System.Collections.Generic;
using System.Linq;

using IRI.Maptor.Presentation.Core.DataCatalog;
using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.Models.DataCatalog;

/// <summary>
/// One row of the data catalog dialog: a catalog entry with its texts in the UI language current when the row is made.
/// </summary>
public class DataCatalogItem
{
    /// <param name="downloads">The rows of the entry's downloadable files; none when downloads are not offered.</param>
    public DataCatalogItem(DataCatalogEntry entry, IReadOnlyList<DataCatalogDownloadItem>? downloads = null)
    {
        Entry = entry;
        Downloads = downloads ?? Array.Empty<DataCatalogDownloadItem>();

        var l = LocalizationManager.Instance;

        CategoryText = l[CategoryKey(entry.Category)];
        ModeText = l[$"dialog_dataCatalog_mode_{ToCamel(entry.Mode.ToString())}"];
        Description = entry.GetDescription(l.CurrentCulture);
    }

    public DataCatalogEntry Entry { get; }

    public string Title => Entry.Title;

    public string Publisher => Entry.Publisher;

    public string Format => Entry.Format;

    public string Licence => Entry.Licence;

    public string Attribution => Entry.Attribution;

    public string HomePage => Entry.HomePage;

    public string CategoryText { get; }

    public string ModeText { get; }

    public string Description { get; }

    /// <summary>The entry is one of the built-in base maps, so it can be put on the map as it is.</summary>
    public bool CanAddToMap => Entry.BaseMap is not null || Entry.Tiles is not null;

    /// <summary>The entry's files that can be downloaded and then put on the map.</summary>
    public IReadOnlyList<DataCatalogDownloadItem> Downloads { get; }

    public bool HasDownloads => Downloads.Count > 0;

    /// <summary>The entry reaches the map from the dialog one way or the other; the list marks such rows.</summary>
    public bool IsUsableFromHere => CanAddToMap || HasDownloads;

    /// <summary>The entry's page can be opened: an http(s) address, nothing else is ever started.</summary>
    public bool HasHomePage => Uri.TryCreate(Entry.HomePage, UriKind.Absolute, out var uri)
                               && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    /// <summary>The search box looks in the title, the publisher, the format and the description.</summary>
    public bool Matches(string text) =>
        Contains(Title, text) || Contains(Publisher, text) || Contains(Format, text) || Contains(Description, text);

    public static string CategoryKey(DataCatalogCategory category) => $"dialog_dataCatalog_category_{ToCamel(category.ToString())}";

    private static bool Contains(string value, string text) => value.Contains(text, StringComparison.CurrentCultureIgnoreCase);

    private static string ToCamel(string name) => char.ToLowerInvariant(name[0]) + name[1..];
}
