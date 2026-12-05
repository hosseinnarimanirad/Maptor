using System.IO.Compression;
using System.Text.Json;

namespace IRI.Maptor.Presentation.Core.DataCatalog;

/// <summary>A downloaded file of the library: the file to open, and when it was downloaded (UTC).</summary>
public sealed record LocalDataFile(string Path, DateTime DownloadedOnUtc);

/// <summary>
/// The downloaded catalog files on this computer: one folder per download under a root folder
/// (<c>{root}/{entry id}/{download id}/</c>), with a small <c>download.json</c> saying which file to open and when it
/// was downloaded. It knows what is there, takes in a finished download (unpacking a zip archive) and removes one; it
/// does not download.
/// </summary>
public sealed class LocalDataLibrary
{
    /// <summary>The most a zip archive may unpack to: 8 GB.</summary>
    public const long MaxUnpackedBytes = 8L * 1024 * 1024 * 1024;

    /// <summary>The most files a zip archive may hold.</summary>
    public const int MaxUnpackedFiles = 10_000;

    private const string MarkerName = "download.json";

    public LocalDataLibrary(string rootFolder)
    {
        if (string.IsNullOrWhiteSpace(rootFolder))
            throw new ArgumentException("The library needs a root folder.", nameof(rootFolder));

        RootFolder = Path.GetFullPath(rootFolder);
    }

    public string RootFolder { get; }

    /// <summary>The default root: <c>%LOCALAPPDATA%\Maptor\DataLibrary</c>, per user and shared by the Maptor applications.</summary>
    public static string DefaultRootFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Maptor", "DataLibrary");

    /// <summary>The downloaded file of <paramref name="download"/>, or null when it is not on the disk.</summary>
    public LocalDataFile? Find(DataCatalogEntry entry, DataCatalogDownload download)
    {
        var folder = GetFolder(entry, download);
        var markerFile = Path.Combine(folder, MarkerName);

        if (!File.Exists(markerFile))
            return null;

        try
        {
            var marker = JsonSerializer.Deserialize<Marker>(File.ReadAllText(markerFile));

            if (marker is null || string.IsNullOrWhiteSpace(marker.Open))
                return null;

            var file = ResolveInside(folder, marker.Open);

            return File.Exists(file) ? new LocalDataFile(file, DateTime.SpecifyKind(marker.DownloadedOnUtc, DateTimeKind.Utc)) : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // a damaged folder counts as not downloaded; downloading again replaces it
            return null;
        }
    }

    /// <summary>
    /// Where a downloader should write the file of <paramref name="download"/> before <see cref="Add"/> takes it in:
    /// a file beside the download's folder, named after the address's last part.
    /// </summary>
    public string GetIncomingFile(DataCatalogEntry entry, DataCatalogDownload download)
    {
        var folder = GetFolder(entry, download);

        return Path.Combine(Path.GetDirectoryName(folder)!, SafeName(download.Id) + ".incoming" + GetExtension(download));
    }

    /// <summary>
    /// Takes the finished download <paramref name="incomingFile"/> into the library, replacing an earlier copy: a zip
    /// archive is unpacked and <see cref="DataCatalogDownload.Open"/> names the file to open; any other file is kept
    /// as it is. The incoming file is gone afterwards.
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// The archive holds a path outside its folder, is too large, or does not hold the file to open.
    /// </exception>
    public LocalDataFile Add(DataCatalogEntry entry, DataCatalogDownload download, string incomingFile)
    {
        var folder = GetFolder(entry, download);

        try
        {
            DeleteFolder(folder);
            Directory.CreateDirectory(folder);

            string open;

            if (IsZip(download))
            {
                if (string.IsNullOrWhiteSpace(download.Open))
                    throw new InvalidDataException("A zip download must name the file to open.");

                Unpack(incomingFile, folder);

                open = download.Open;
            }
            else
            {
                open = SafeName(download.Id) + GetExtension(download);

                File.Move(incomingFile, Path.Combine(folder, open), overwrite: true);
            }

            var file = ResolveInside(folder, open);

            if (!File.Exists(file))
                throw new InvalidDataException($"The download does not hold '{open}'.");

            var result = new LocalDataFile(file, DateTime.UtcNow);

            // written last: a folder without it is not a finished download
            File.WriteAllText(Path.Combine(folder, MarkerName),
                JsonSerializer.Serialize(new Marker { Url = download.Url, Open = open, DownloadedOnUtc = result.DownloadedOnUtc }));

            return result;
        }
        catch
        {
            DeleteFolder(folder);

            throw;
        }
        finally
        {
            if (File.Exists(incomingFile))
                File.Delete(incomingFile);
        }
    }

    /// <summary>Deletes the downloaded copy of <paramref name="download"/>, if there is one.</summary>
    public void Remove(DataCatalogEntry entry, DataCatalogDownload download) => DeleteFolder(GetFolder(entry, download));

    /// <summary>
    /// The id of the catalog entry a file of this library belongs to (the first folder under the root), or null
    /// when <paramref name="filePath"/> is not inside the library.
    /// </summary>
    public string? FindEntryIdOf(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return null;

        try
        {
            var relative = Path.GetRelativePath(Path.GetFullPath(RootFolder), Path.GetFullPath(filePath));

            if (Path.IsPathRooted(relative) || relative.StartsWith("..", StringComparison.Ordinal))
                return null;

            var parts = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            return parts.Length >= 2 && parts[0].Length > 0 ? parts[0] : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private string GetFolder(DataCatalogEntry entry, DataCatalogDownload download) =>
        Path.Combine(RootFolder, SafeName(entry.Id), SafeName(download.Id));

    private static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }

    private static bool IsZip(DataCatalogDownload download) => GetExtension(download).Equals(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>The extension of the address's last part (with the dot), or empty; only letters and digits.</summary>
    private static string GetExtension(DataCatalogDownload download)
    {
        if (!Uri.TryCreate(download.Url, UriKind.Absolute, out var uri))
            return string.Empty;

        var extension = Path.GetExtension(uri.AbsolutePath);

        return extension.Length is > 1 and <= 12 && extension.Skip(1).All(char.IsAsciiLetterOrDigit) ? extension.ToLowerInvariant() : string.Empty;
    }

    /// <summary>
    /// An id used as a folder name. Ids come from a catalog file, so anything but letters, digits, '-' and '_' is
    /// refused: no separators, no dots, no way out of the root folder.
    /// </summary>
    private static string SafeName(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 80 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new InvalidDataException($"'{id}' cannot be used as a folder name.");

        return id.ToLowerInvariant();
    }

    /// <summary>The full path of <paramref name="relativePath"/> under <paramref name="folder"/>; refused when it leads outside it.</summary>
    private static string ResolveInside(string folder, string relativePath)
    {
        var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, relativePath));

        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"'{relativePath}' leads outside its folder.");

        return full;
    }

    private static void Unpack(string zipFile, string folder)
    {
        using var archive = ZipFile.OpenRead(zipFile);

        if (archive.Entries.Count > MaxUnpackedFiles)
            throw new InvalidDataException("The archive holds too many files.");

        long total = 0;

        foreach (var item in archive.Entries)
        {
            // a folder entry
            if (item.FullName.EndsWith('/') || item.FullName.EndsWith('\\'))
                continue;

            var target = ResolveInside(folder, item.FullName);

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);

            using var source = item.Open();
            using var file = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);

            // counted while copying: the sizes in an archive's directory can lie
            var buffer = new byte[81920];
            int read;

            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;

                if (total > MaxUnpackedBytes)
                    throw new InvalidDataException("The archive unpacks to more than the limit.");

                file.Write(buffer, 0, read);
            }
        }
    }

    private sealed class Marker
    {
        public string Url { get; set; } = string.Empty;

        public string Open { get; set; } = string.Empty;

        public DateTime DownloadedOnUtc { get; set; }
    }
}
