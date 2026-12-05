namespace IRI.Maptor.Presentation.Core.Models.Project;

/// <summary>
/// Names a feed of the data catalog by its two ids. The address and the refresh interval are not saved: they are
/// taken from the catalog of the application that opens the project, so a project file cannot make it fetch an
/// address of its own.
/// </summary>
public class CatalogFeedReference
{
    public string EntryId { get; set; } = string.Empty;

    public string DownloadId { get; set; } = string.Empty;
}
