using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace IRI.Maptor.Core.Spatial.IO.PmTiles;

/// <summary>
/// Reads byte ranges of a PMTiles archive on a web server with HTTP range requests (<c>Range: bytes=a-b</c>), the
/// way a client reads one base map file from an IIS server on a LAN. Safe to call from many threads at once.
/// <para>
/// The server must answer with <c>206 Partial Content</c>; a <c>200</c> means it ignored the range and would send the
/// whole file, which fails with a clear message instead. The first answer's ETag is sent with every later request
/// as <c>If-Match</c>, so a file replaced on the server is noticed (<c>412</c>) and raised as
/// <see cref="PmTilesSourceChangedException"/>, instead of mixing bytes of two files.
/// </para>
/// It is also an <see cref="IPmTilesStreamSource"/>, so a <see cref="PmTilesReader"/> can read through it directly.
/// It does not own the <see cref="HttpClient"/>.
/// </summary>
public sealed class HttpPmTilesRangeReader : IPmTilesRangeReader, IPmTilesStreamSource
{
    private readonly HttpClient _client;
    private readonly Uri _address;
    private readonly object _lock = new();

    private EntityTagHeaderValue? _etag;
    private long? _length;

    public HttpPmTilesRangeReader(HttpClient client, Uri address)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _address = address ?? throw new ArgumentNullException(nameof(address));

        if (!address.IsAbsoluteUri || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("The archive address must be an absolute http or https address.", nameof(address));
        }
    }

    public Uri Address => _address;

    public async ValueTask<byte[]> ReadAsync(long offset, int length, CancellationToken cancellationToken = default)
    {
        if (length < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(length));
        }

        if (offset < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        if (length == 0)
        {
            return Array.Empty<byte>();
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, _address);

        request.Headers.Range = new RangeHeaderValue(offset, offset + length - 1);

        AddIfMatch(request);

        using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            throw new PmTilesSourceChangedException($"The PMTiles archive at {_address} was replaced while it was being read.");
        }

        if (response.StatusCode == HttpStatusCode.OK)
        {
            throw new NotSupportedException(
                $"The server of {_address} does not answer range requests (it sent the whole file instead of a part), so the archive cannot be read from it.");
        }

        if (response.StatusCode != HttpStatusCode.PartialContent)
        {
            throw new HttpRequestException($"Reading the PMTiles archive at {_address} failed: {(int)response.StatusCode} {response.ReasonPhrase}.");
        }

        Remember(response);

        var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);

        // a range that runs past the end comes back shorter: the archive is not what its header says
        if (bytes.Length != length)
        {
            throw new EndOfStreamException($"The server sent {bytes.Length} bytes of the {length} asked for from {_address}.");
        }

        return bytes;
    }

    async ValueTask<ReadOnlyMemory<byte>> IPmTilesStreamSource.ReadAsync(long offset, int length, CancellationToken cancellationToken)
    {
        return await ReadAsync(offset, length, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The whole archive as one download; for tools, not for showing tiles.</summary>
    public async ValueTask<Stream> OpenStreamAsync(CancellationToken cancellationToken = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, _address);

        AddIfMatch(request);

        var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            response.Dispose();
            request.Dispose();

            throw new PmTilesSourceChangedException($"The PMTiles archive at {_address} was replaced while it was being read.");
        }

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
    }

    /// <summary>The archive's size in bytes, from the server's answer to a range request for its first byte.</summary>
    public async ValueTask<long> GetLengthAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            if (_length is { } known)
            {
                return known;
            }
        }

        await ReadAsync(0, 1, cancellationToken).ConfigureAwait(false);

        lock (_lock)
        {
            return _length ?? throw new NotSupportedException($"The server of {_address} does not say how large the archive is.");
        }
    }

    private void AddIfMatch(HttpRequestMessage request)
    {
        lock (_lock)
        {
            if (_etag is not null)
            {
                request.Headers.IfMatch.Add(_etag);
            }
        }
    }

    private void Remember(HttpResponseMessage response)
    {
        lock (_lock)
        {
            // a weak ETag cannot be used with If-Match (RFC 9110): such a server's swaps go unnoticed
            if (_etag is null && response.Headers.ETag is { IsWeak: false } etag)
            {
                _etag = etag;
            }

            if (_length is null && response.Content.Headers.ContentRange?.Length is { } length)
            {
                _length = length;
            }
        }
    }

    public void Dispose()
    {
        // The client is the caller's.
    }

    public ValueTask DisposeAsync()
    {
        return default;
    }
}
