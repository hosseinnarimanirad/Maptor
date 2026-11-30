using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using IRI.Maptor.Core.Ogc.Kml;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Core.Common.Abstractions;

namespace IRI.Maptor.Core.Ogc.Kml;

/// <summary>
/// KMZ Reader for parsing KMZ files (compressed KML archives) and extracting geometries
/// KMZ files are ZIP archives containing KML files and optionally embedded resources
/// Supports KML 2.2 specification
/// </summary>
public static class KmzReader
{
    #region Public Methods

    /// <summary>
    /// Reads and parses a KMZ file from the specified path
    /// </summary>
    /// <param name="kmzFilePath">Path to the KMZ file</param>
    /// <param name="targetSrid">Target SRID for the geometries (default: 4326 - WGS84)</param>
    /// <returns>List of geometries extracted from the KMZ file (supports both 2D and 3D geometries)</returns>
    public static List<IGeometry> ReadFromFile(string kmzFilePath, int targetSrid = 4326)
    {
        if (!File.Exists(kmzFilePath))
            throw new FileNotFoundException($"KMZ file not found: {kmzFilePath}", kmzFilePath);

        try
        {
            using (var archive = ZipFile.OpenRead(kmzFilePath))
            {
                var kmlContent = KmzDocuments.ReadMainDocument(archive);

                if (string.IsNullOrWhiteSpace(kmlContent))
                    throw new InvalidOperationException($"No KML file found in KMZ archive: {kmzFilePath}");

                var result = KmlReader.Parse(kmlContent, targetSrid);

                result.AddRange(ReadLinked(archive, text => KmlReader.Parse(text, targetSrid)));

                return result;
            }
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidOperationException($"Invalid KMZ file format: {kmzFilePath}", ex);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to parse KMZ file: {kmzFilePath}", ex);
        }
    }

    /// <summary>
    /// Reads and parses a KMZ file asynchronously
    /// </summary>
    /// <param name="kmzFilePath">Path to the KMZ file</param>
    /// <param name="targetSrid">Target SRID for the geometries (default: 4326 - WGS84)</param>
    /// <returns>List of geometries extracted from the KMZ file (supports both 2D and 3D geometries)</returns>
    public static async Task<List<IGeometry>> ReadFromFileAsync(string kmzFilePath, int targetSrid = 4326)
    {
        if (!File.Exists(kmzFilePath))
            throw new FileNotFoundException($"KMZ file not found: {kmzFilePath}", kmzFilePath);

        return await Task.Run(() => ReadFromFile(kmzFilePath, targetSrid));
    }

    /// <summary>
    /// Parses a KMZ stream and extracts geometries
    /// </summary>
    /// <param name="kmzStream">KMZ content as stream</param>
    /// <param name="targetSrid">Target SRID for the geometries (default: 4326 - WGS84)</param>
    /// <returns>List of geometries extracted from the KMZ stream (supports both 2D and 3D geometries)</returns>
    public static List<IGeometry> Parse(Stream kmzStream, int targetSrid = 4326)
    {
        if (kmzStream == null)
            throw new ArgumentNullException(nameof(kmzStream));

        if (!kmzStream.CanRead)
            throw new ArgumentException("Stream must be readable", nameof(kmzStream));

        try
        {
            using (var archive = new ZipArchive(kmzStream, ZipArchiveMode.Read, leaveOpen: false))
            {
                var kmlContent = KmzDocuments.ReadMainDocument(archive);

                if (string.IsNullOrWhiteSpace(kmlContent))
                    throw new InvalidOperationException("No KML file found in KMZ archive");

                var result = KmlReader.Parse(kmlContent, targetSrid);

                result.AddRange(ReadLinked(archive, text => KmlReader.Parse(text, targetSrid)));

                return result;
            }
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidOperationException("Invalid KMZ file format", ex);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("Failed to parse KMZ stream", ex);
        }
    }

    /// <summary>
    /// Reads KMZ with feature attributes (ExtendedData)
    /// </summary>
    /// <param name="kmzFilePath">Path to the KMZ file</param>
    /// <param name="targetSrid">Target SRID for the geometries (default: 4326 - WGS84)</param>
    /// <returns>List of features with geometries and attributes</returns>
    public static List<KmlFeature> ReadFeaturesFromFile(string kmzFilePath, int targetSrid = 4326)
    {
        if (!File.Exists(kmzFilePath))
            throw new FileNotFoundException($"KMZ file not found: {kmzFilePath}", kmzFilePath);

        try
        {
            using (var archive = ZipFile.OpenRead(kmzFilePath))
            {
                var kmlContent = KmzDocuments.ReadMainDocument(archive);

                if (string.IsNullOrWhiteSpace(kmlContent))
                    throw new InvalidOperationException($"No KML file found in KMZ archive: {kmzFilePath}");

                var result = KmlReader.ParseFeatures(kmlContent, targetSrid);

                result.AddRange(ReadLinked(archive, text => KmlReader.ParseFeatures(text, targetSrid)));

                return result;
            }
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidOperationException($"Invalid KMZ file format: {kmzFilePath}", ex);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to parse KMZ file: {kmzFilePath}", ex);
        }
    }

    /// <summary>
    /// Reads KMZ features asynchronously
    /// </summary>
    /// <param name="kmzFilePath">Path to the KMZ file</param>
    /// <param name="targetSrid">Target SRID for the geometries (default: 4326 - WGS84)</param>
    /// <returns>List of features with geometries and attributes</returns>
    public static async Task<List<KmlFeature>> ReadFeaturesFromFileAsync(string kmzFilePath, int targetSrid = 4326)
    {
        if (!File.Exists(kmzFilePath))
            throw new FileNotFoundException($"KMZ file not found: {kmzFilePath}", kmzFilePath);

        return await Task.Run(() => ReadFeaturesFromFile(kmzFilePath, targetSrid));
    }

    /// <summary>
    /// Gets a list of all resource file names in the KMZ archive (excluding the KML file)
    /// </summary>
    /// <param name="kmzFilePath">Path to the KMZ file</param>
    /// <returns>List of resource file names</returns>
    public static List<string> GetResourceFiles(string kmzFilePath)
    {
        if (!File.Exists(kmzFilePath))
            throw new FileNotFoundException($"KMZ file not found: {kmzFilePath}", kmzFilePath);

        try
        {
            using (var archive = ZipFile.OpenRead(kmzFilePath))
            {
                var kmlFileName = KmzDocuments.FindMainDocumentName(archive);
                return archive.Entries
                    .Where(e => !e.FullName.Equals(kmlFileName, StringComparison.OrdinalIgnoreCase))
                    .Select(e => e.FullName)
                    .ToList();
            }
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidOperationException($"Invalid KMZ file format: {kmzFilePath}", ex);
        }
    }

    /// <summary>
    /// Extracts a resource file from the KMZ archive as a byte array
    /// </summary>
    /// <param name="kmzFilePath">Path to the KMZ file</param>
    /// <param name="resourcePath">Path to the resource file within the archive</param>
    /// <returns>Resource file content as byte array, or null if not found</returns>
    public static byte[]? ExtractResource(string kmzFilePath, string resourcePath)
    {
        if (!File.Exists(kmzFilePath))
            throw new FileNotFoundException($"KMZ file not found: {kmzFilePath}", kmzFilePath);

        if (string.IsNullOrWhiteSpace(resourcePath))
            throw new ArgumentException("Resource path cannot be null or empty", nameof(resourcePath));

        try
        {
            using (var archive = ZipFile.OpenRead(kmzFilePath))
            {
                var entry = archive.Entries.FirstOrDefault(
                    e => e.FullName.Equals(resourcePath, StringComparison.OrdinalIgnoreCase));

                if (entry == null)
                    return null;

                using (var stream = entry.Open())
                using (var memoryStream = new MemoryStream())
                {
                    stream.CopyTo(memoryStream);
                    return memoryStream.ToArray();
                }
            }
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidOperationException($"Invalid KMZ file format: {kmzFilePath}", ex);
        }
    }

    #endregion

    #region Private Helper Methods

    /// <summary>
    /// What the documents linked from the main document hold (see <see cref="KmzDocuments"/>). A linked
    /// document that cannot be parsed is left out: the main document alone decided the result before
    /// links were followed, and it still does.
    /// </summary>
    private static List<T> ReadLinked<T>(ZipArchive archive, Func<string, List<T>> parse)
    {
        var result = new List<T>();

        foreach (var text in KmzDocuments.ReadLinkedDocuments(archive))
        {
            try
            {
                result.AddRange(parse(text));
            }
            catch (Exception)
            {
                // skip this linked document
            }
        }

        return result;
    }

    #endregion
}