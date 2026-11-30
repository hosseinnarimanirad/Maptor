using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

namespace IRI.Maptor.Core.Ogc.Kml;

/// <summary>
/// Finds the KML documents of a KMZ archive: the main document, and the documents inside the same
/// archive that it links to with <c>NetworkLink</c>. Some writers (GDAL's LIBKML driver for one) put
/// every layer in its own file and leave only links in <c>doc.kml</c>.
/// </summary>
internal static class KmzDocuments
{
    private const string DefaultKmlFileName = "doc.kml";

    // a guard against archives whose documents link to each other in a long chain
    private const int MaxLinkedDocuments = 256;

    /// <summary>The name of the main KML entry: <c>doc.kml</c> if present, otherwise the first <c>.kml</c> entry.</summary>
    public static string? FindMainDocumentName(ZipArchive archive)
    {
        var docKml = archive.Entries.FirstOrDefault(
            e => e.FullName.Equals(DefaultKmlFileName, StringComparison.OrdinalIgnoreCase));

        if (docKml != null)
            return docKml.FullName;

        return archive.Entries.FirstOrDefault(
            e => e.FullName.EndsWith(".kml", StringComparison.OrdinalIgnoreCase))?.FullName;
    }

    /// <summary>The text of the main document; null when the archive has no KML entry.</summary>
    public static string? ReadMainDocument(ZipArchive archive)
    {
        var name = FindMainDocumentName(archive);

        return string.IsNullOrWhiteSpace(name) ? null : ReadEntry(archive, name!);
    }

    /// <summary>
    /// The text of every document that the main document links to inside the archive, directly or through
    /// another linked document, each one once. Links to the web and to entries that do not exist are left out.
    /// </summary>
    public static List<string> ReadLinkedDocuments(ZipArchive archive)
    {
        var result = new List<string>();

        var mainName = FindMainDocumentName(archive);

        if (string.IsNullOrWhiteSpace(mainName))
            return result;

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Normalize(mainName!) };
        var pending = new Queue<(string Name, string Text)>();

        var mainText = ReadEntry(archive, mainName!);

        if (mainText != null)
            pending.Enqueue((mainName!, mainText));

        while (pending.Count > 0 && result.Count < MaxLinkedDocuments)
        {
            var (name, text) = pending.Dequeue();

            foreach (var href in LinkTargets(text))
            {
                var target = Resolve(name, href);

                if (target is null || !visited.Add(target))
                    continue;

                var linkedText = ReadEntry(archive, target);

                if (linkedText is null)
                    continue;

                result.Add(linkedText);
                pending.Enqueue((target, linkedText));
            }
        }

        return result;
    }

    /// <summary>The href of every NetworkLink in a document (<c>Link</c>, or <c>Url</c> in old files).</summary>
    private static IEnumerable<string> LinkTargets(string kmlText)
    {
        XDocument document;

        try
        {
            document = XDocument.Parse(kmlText);
        }
        catch (System.Xml.XmlException)
        {
            // the caller parses the main document itself and reports the error; a broken linked one is skipped
            yield break;
        }

        foreach (var networkLink in document.Descendants().Where(e => e.Name.LocalName == "NetworkLink"))
        {
            var href = networkLink.Elements()
                .Where(e => e.Name.LocalName == "Link" || e.Name.LocalName == "Url")
                .Elements()
                .FirstOrDefault(e => e.Name.LocalName == "href")?.Value?.Trim();

            if (!string.IsNullOrEmpty(href))
                yield return href!;
        }
    }

    /// <summary>
    /// The archive entry a link points to, or null when it points outside the archive. A relative href is
    /// taken from the folder of the document that holds the link.
    /// </summary>
    private static string? Resolve(string linkingEntryName, string href)
    {
        if (href.Contains("://") || href.StartsWith("//", StringComparison.Ordinal) || Path.IsPathRooted(href))
            return null;

        // drop a query or fragment
        var path = href.Split('?', '#')[0];

        if (!path.EndsWith(".kml", StringComparison.OrdinalIgnoreCase))
            return null;

        var folder = Normalize(linkingEntryName);
        var slash = folder.LastIndexOf('/');
        folder = slash >= 0 ? folder.Substring(0, slash + 1) : string.Empty;

        var parts = new List<string>();

        foreach (var part in (folder + Normalize(path)).Split('/'))
        {
            if (part.Length == 0 || part == ".")
                continue;

            if (part == "..")
            {
                // a link may not leave the archive
                if (parts.Count == 0)
                    return null;

                parts.RemoveAt(parts.Count - 1);
                continue;
            }

            parts.Add(part);
        }

        return parts.Count == 0 ? null : string.Join("/", parts);
    }

    private static string Normalize(string entryName) => entryName.Replace('\\', '/');

    private static string? ReadEntry(ZipArchive archive, string name)
    {
        var entry = archive.Entries.FirstOrDefault(
            e => Normalize(e.FullName).Equals(Normalize(name), StringComparison.OrdinalIgnoreCase));

        if (entry is null)
            return null;

        using var stream = entry.Open();
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }
}
