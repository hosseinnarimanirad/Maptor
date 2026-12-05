using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

using IRI.Maptor.Core.Spatial.IO.PmTiles;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// The byte sources a PMTiles archive is read through (a file, memory, a web server with range requests) and the
/// reader on top of them, as a map uses them: many tiles asked for at once. Made-up archives only.
/// </summary>
public sealed class PmTilesSourcesTest : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "maptor-pmtiles-" + Guid.NewGuid().ToString("N"));

    public PmTilesSourcesTest() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    /// <summary>
    /// 65 536 tiles at zoom 8, each holding its own number. With uncompressed directories this needs leaf
    /// directories (see PmTilesTests), so reads go through the leaf cache.
    /// </summary>
    private static readonly Lazy<byte[]> _bigArchive = new(() =>
    {
        var writer = new PmTilesWriter();

        for (var x = 0; x < 256; x++)
            for (var y = 0; y < 256; y++)
                writer.AddTile(8, x, y, BitConverter.GetBytes(x * 256 + y));

        return writer.BuildAsync(new PmTilesWriterOptions
        {
            TileType = PmTilesTileType.RasterPng,
            TileCompression = PmTilesCompression.None,
            InternalCompression = PmTilesCompression.None,
        }).GetAwaiter().GetResult();
    });

    private static async Task<byte[]> SmallArchive(string marker)
    {
        var writer = new PmTilesWriter();

        writer.AddTile(0, 0, 0, System.Text.Encoding.UTF8.GetBytes(marker + "-0"));
        writer.AddTile(1, 1, 0, System.Text.Encoding.UTF8.GetBytes(marker + "-1"));

        return await writer.BuildAsync(new PmTilesWriterOptions { TileType = PmTilesTileType.RasterPng, TileCompression = PmTilesCompression.None });
    }

    private static int Number(PmTilesTile? tile) => BitConverter.ToInt32(tile!.Content.Span);

    /// <summary>Asks for many tiles at once, from many threads, and checks each got its own bytes.</summary>
    private static async Task ReadManyAtOnce(PmTilesReader reader, int count = 3000)
    {
        var random = new Random(7);
        var wanted = Enumerable.Range(0, count).Select(_ => (X: random.Next(256), Y: random.Next(256))).ToList();

        var results = await Task.WhenAll(wanted.Select(w => Task.Run(async () => await reader.GetTileAsync(8, w.X, w.Y))));

        for (var i = 0; i < wanted.Count; i++)
            Assert.Equal(wanted[i].X * 256 + wanted[i].Y, Number(results[i]));
    }

    [Fact]
    public async Task File_ManyTilesAtOnce_EachGetsItsOwnBytes()
    {
        Assert.True(_bigArchive.Value.Length > 0);

        var file = Path.Combine(_folder, "big.pmtiles");
        await File.WriteAllBytesAsync(file, _bigArchive.Value);

        await using var source = new FilePmTilesRangeReader(file);
        await using var reader = new PmTilesReader(source);

        await ReadManyAtOnce(reader);

        Assert.True(reader.Header.LeafDirectoriesLength > 0);
        Assert.Equal(_bigArchive.Value.LongLength, await source.GetLengthAsync());

        // the same ranges straight from the reader of ranges, also at once
        var ranges = await Task.WhenAll(Enumerable.Range(0, 200).Select(i => Task.Run(async () => await source.ReadAsync(i * 50, 50))));

        for (var i = 0; i < ranges.Length; i++)
            Assert.Equal(_bigArchive.Value.Skip(i * 50).Take(50), ranges[i]);

        // a stream of its own over the whole file
        await using (var stream = await ((IPmTilesStreamSource)source).OpenStreamAsync())
        {
            Assert.Equal(_bigArchive.Value.LongLength, stream.Length);
        }
    }

    [Fact]
    public async Task File_DoesNotLockTheFile_AndRefusesReadsOnceDisposed()
    {
        var file = Path.Combine(_folder, "small.pmtiles");
        await File.WriteAllBytesAsync(file, await SmallArchive("a"));

        var source = new FilePmTilesRangeReader(file);
        await using var reader = new PmTilesReader(source);

        Assert.NotNull(await reader.GetTileAsync(0, 0, 0));

        // a server share's file can be replaced while clients have it open
        File.Delete(file);
        Assert.False(File.Exists(file));

        await source.DisposeAsync();
        source.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.ReadAsync(0, 10));
    }

    [Fact]
    public async Task Memory_IsASourceOfItsOwn_AndReadsAtOnce()
    {
        await using var reader = new PmTilesReader(new InMemoryPmTilesRangeReader(_bigArchive.Value));

        await ReadManyAtOnce(reader);
    }

    [Fact]
    public async Task Reader_ReadsTheHeaderAndEachLeafOnce_WhenAskedAtOnce()
    {
        var source = new CountingSource(_bigArchive.Value);
        await using var reader = new PmTilesReader(source);

        await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(async () => await reader.InitializeAsync())));

        Assert.Equal(1, source.ReadsAt(0));

        // 500 tiles of one row of zoom 8: few leaves, each read once
        await Task.WhenAll(Enumerable.Range(0, 500).Select(i => Task.Run(async () => await reader.GetTileAsync(8, i % 256, 3))));

        var leafReads = source.Reads.Where(r => r.Offset >= (long)reader.Header.LeafDirectoriesOffset
                                             && r.Offset < (long)(reader.Header.LeafDirectoriesOffset + reader.Header.LeafDirectoriesLength)).ToList();

        Assert.NotEmpty(leafReads);
        Assert.Equal(leafReads.Count, leafReads.Select(r => r.Offset).Distinct().Count());
    }

    [Fact]
    public async Task Reader_TriesAgain_AfterAFailedFirstRead()
    {
        var source = new CountingSource(await SmallArchive("a")) { FailuresLeft = 1 };
        await using var reader = new PmTilesReader(source);

        await Assert.ThrowsAsync<IOException>(async () => await reader.GetTileAsync(0, 0, 0));

        Assert.Equal("a-0", System.Text.Encoding.UTF8.GetString((await reader.GetTileAsync(0, 0, 0))!.Content.Span));
    }

    [Fact]
    public async Task Http_ReadsRanges_AndManyTilesAtOnce()
    {
        var server = new RangeServer(_bigArchive.Value, etag: "\"v1\"");
        using var client = new HttpClient(server);

        var source = new HttpPmTilesRangeReader(client, new Uri("http://maps.local/tiles/world.pmtiles"));
        await using var reader = new PmTilesReader(source);

        await ReadManyAtOnce(reader, count: 400);

        Assert.Equal(_bigArchive.Value.LongLength, await source.GetLengthAsync());

        // every request asked for a part, and every one after the first carried the archive's ETag
        Assert.All(server.Requests, r => Assert.NotNull(r.Range));
        Assert.True(server.Requests.Skip(1).All(r => r.IfMatch == "\"v1\""));
    }

    [Fact]
    public async Task Http_NoticesAReplacedFile()
    {
        var server = new RangeServer(await SmallArchive("old"), etag: "\"v1\"");
        using var client = new HttpClient(server);

        var source = new HttpPmTilesRangeReader(client, new Uri("https://maps.local/world.pmtiles"));
        await using var reader = new PmTilesReader(source);

        Assert.NotNull(await reader.GetTileAsync(0, 0, 0));

        server.Replace(await SmallArchive("new-and-longer"), "\"v2\"");

        await Assert.ThrowsAsync<PmTilesSourceChangedException>(async () => await reader.GetTileAsync(1, 1, 0));

        // a reader opened again reads the new file
        await using var again = new PmTilesReader(new HttpPmTilesRangeReader(client, new Uri("https://maps.local/world.pmtiles")));
        Assert.Equal("new-and-longer-1", System.Text.Encoding.UTF8.GetString((await again.GetTileAsync(1, 1, 0))!.Content.Span));
    }

    [Fact]
    public async Task Http_RefusesAServerThatIgnoresRanges_AndReportsOtherFailures()
    {
        var archive = await SmallArchive("a");
        var uri = new Uri("http://maps.local/world.pmtiles");

        using (var client = new HttpClient(new RangeServer(archive, etag: null) { IgnoreRanges = true }))
        {
            var error = await Assert.ThrowsAsync<NotSupportedException>(async () => await new HttpPmTilesRangeReader(client, uri).ReadAsync(0, 127));
            Assert.Contains("range", error.Message);
        }

        using (var client = new HttpClient(new RangeServer(archive, etag: null) { Status = HttpStatusCode.NotFound }))
        {
            await Assert.ThrowsAsync<HttpRequestException>(async () => await new HttpPmTilesRangeReader(client, uri).ReadAsync(0, 127));
        }

        // a weak ETag cannot be used with If-Match: not sent
        var weak = new RangeServer(archive, etag: "W/\"v1\"");
        using (var client = new HttpClient(weak))
        {
            var source = new HttpPmTilesRangeReader(client, uri);
            await source.ReadAsync(0, 10);
            await source.ReadAsync(10, 10);
            Assert.All(weak.Requests, r => Assert.Null(r.IfMatch));
        }

        // a range past the end of the file
        using (var client = new HttpClient(new RangeServer(archive, etag: null)))
        {
            await Assert.ThrowsAsync<EndOfStreamException>(async () => await new HttpPmTilesRangeReader(client, uri).ReadAsync(archive.Length - 5, 50));
        }

        Assert.Throws<ArgumentException>(() => new HttpPmTilesRangeReader(new HttpClient(), new Uri("file:///c:/world.pmtiles")));
    }

    /// <summary>Serves an archive from memory and remembers the reads; can fail the first ones.</summary>
    private sealed class CountingSource(byte[] buffer) : IPmTilesStreamSource
    {
        private readonly ConcurrentQueue<(long Offset, int Length)> _reads = new();

        public int FailuresLeft { get; set; }

        public IReadOnlyCollection<(long Offset, int Length)> Reads => _reads;

        public int ReadsAt(long offset) => _reads.Count(r => r.Offset == offset);

        public async ValueTask<ReadOnlyMemory<byte>> ReadAsync(long offset, int length, CancellationToken cancellationToken = default)
        {
            // a little wait, so reads that come at once really overlap
            await Task.Delay(1, cancellationToken);

            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new IOException("made-up failure");
            }

            _reads.Enqueue((offset, length));

            return new ReadOnlyMemory<byte>(buffer, (int)offset, length);
        }

        public ValueTask<Stream> OpenStreamAsync(CancellationToken cancellationToken = default) => new(new MemoryStream(buffer, false));

        public ValueTask DisposeAsync() => default;
    }

    /// <summary>A web server for one file that answers range requests as IIS does (206, Content-Range, ETag, If-Match → 412).</summary>
    internal sealed class RangeServer(byte[] file, string? etag) : HttpMessageHandler
    {
        private byte[] _file = file;
        private string? _etag = etag;

        public ConcurrentQueue<(string? Range, string? IfMatch)> Requests { get; } = new();

        public bool IgnoreRanges { get; set; }

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public void Replace(byte[] file, string etag)
        {
            _file = file;
            _etag = etag;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var ifMatch = request.Headers.IfMatch.FirstOrDefault()?.ToString();

            Requests.Enqueue((request.Headers.Range?.ToString(), ifMatch));

            if (Status != HttpStatusCode.OK)
                return Task.FromResult(new HttpResponseMessage(Status));

            if (ifMatch is not null && ifMatch != _etag)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.PreconditionFailed));

            var range = request.Headers.Range?.Ranges.FirstOrDefault();

            HttpResponseMessage response;

            if (range is null || IgnoreRanges)
            {
                response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(_file) };
            }
            else
            {
                var from = range.From!.Value;
                var to = Math.Min(range.To!.Value, _file.Length - 1);

                response = new HttpResponseMessage(HttpStatusCode.PartialContent)
                {
                    Content = new ByteArrayContent(_file, (int)from, (int)(to - from + 1)),
                };

                response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, to, _file.Length);
            }

            if (_etag is not null)
                response.Headers.ETag = EntityTagHeaderValue.Parse(_etag);

            return Task.FromResult(response);
        }
    }
}
