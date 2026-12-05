namespace IRI.Maptor.Presentation.Core.DataCatalog;

/// <summary>How far a download is: the bytes received, and the whole size when the server gave it.</summary>
public readonly record struct FileDownloadProgress(long BytesReceived, long? TotalBytes)
{
    /// <summary>0..1, or null when the whole size is not known.</summary>
    public double? Fraction => TotalBytes is > 0 ? Math.Min(1.0, (double)BytesReceived / TotalBytes.Value) : null;
}

/// <summary>
/// Downloads one https address to a file, reporting progress, with cancel and a size limit. The bytes go to a
/// <c>.part</c> file beside the target, which becomes the target only when the download is whole, so a target file is
/// never half a download.
/// </summary>
public sealed class FileDownloader
{
    /// <summary>The largest download accepted unless the caller gives another limit: 4 GB.</summary>
    public const long DefaultMaxBytes = 4L * 1024 * 1024 * 1024;

    private const int BufferSize = 81920;

    private readonly HttpClient _client;

    /// <param name="client">
    /// The client to use; it should have no short <see cref="HttpClient.Timeout"/>, a download is ended with the
    /// cancellation token.
    /// </param>
    public FileDownloader(HttpClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    /// <summary>
    /// Downloads <paramref name="url"/> to <paramref name="targetFile"/>, replacing a file already there.
    /// </summary>
    /// <exception cref="ArgumentException">The address is not an absolute https address.</exception>
    /// <exception cref="HttpRequestException">The server refused, or the connection failed.</exception>
    /// <exception cref="InvalidDataException">The download is larger than <paramref name="maxBytes"/>, or ended short of the size the server gave.</exception>
    public async Task DownloadAsync(string url, string targetFile, IProgress<FileDownloadProgress>? progress = null, long maxBytes = DefaultMaxBytes, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("A download address must be an absolute https address.", nameof(url));

        var partFile = targetFile + ".part";

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(targetFile))!);

        try
        {
            using var response = await _client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

            response.EnsureSuccessStatusCode();

            var total = response.Content.Headers.ContentLength;

            if (total > maxBytes)
                throw new InvalidDataException($"The download is larger than the limit of {maxBytes} bytes.");

            long received = 0;

            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
            await using (var target = new FileStream(partFile, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, useAsync: true))
            {
                var buffer = new byte[BufferSize];
                var lastReported = -1.0;

                progress?.Report(new FileDownloadProgress(0, total));

                int read;

                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    received += read;

                    // a server that gave no size, or a wrong one, is still held to the limit
                    if (received > maxBytes)
                        throw new InvalidDataException($"The download is larger than the limit of {maxBytes} bytes.");

                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);

                    // one report per megabyte is plenty for a progress bar
                    var megabytes = Math.Floor(received / 1048576.0);

                    if (megabytes > lastReported)
                    {
                        lastReported = megabytes;
                        progress?.Report(new FileDownloadProgress(received, total));
                    }
                }
            }

            if (total is { } expected && received != expected)
                throw new InvalidDataException($"The download ended after {received} of {expected} bytes.");

            File.Move(partFile, targetFile, overwrite: true);

            progress?.Report(new FileDownloadProgress(received, total ?? received));
        }
        catch
        {
            TryDelete(partFile);

            throw;
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            if (File.Exists(file))
                File.Delete(file);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
