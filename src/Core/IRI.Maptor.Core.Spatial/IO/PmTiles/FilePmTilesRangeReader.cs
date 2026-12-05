using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace IRI.Maptor.Core.Spatial.IO.PmTiles;

/// <summary>
/// Reads byte ranges of a PMTiles archive on the disk (or on a network share). Safe to call from many threads at
/// once: the archive is one <see cref="FileStream"/>, and a read (seek, then read) holds it alone. It is also an
/// <see cref="IPmTilesStreamSource"/>, so a <see cref="PmTilesReader"/> can read through it directly.
/// </summary>
public sealed class FilePmTilesRangeReader : IPmTilesRangeReader, IPmTilesStreamSource
{
    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private FileStream? _stream;
    private bool _disposed;

    public FilePmTilesRangeReader(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("File path cannot be null or whitespace.", nameof(filePath));
        }

        _filePath = filePath;
    }

    public string FilePath => _filePath;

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

        var buffer = new byte[length];

        // netstandard2.1 has no positional read: the seek and the read must not interleave with another call's
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var stream = EnsureStream();

            stream.Seek(offset, SeekOrigin.Begin);

            var read = 0;

            while (read < length)
            {
                var result = await stream.ReadAsync(buffer.AsMemory(read, length - read), cancellationToken).ConfigureAwait(false);

                if (result == 0)
                {
                    throw new EndOfStreamException("Reached end of file while reading PMTiles data.");
                }

                read += result;
            }
        }
        finally
        {
            _gate.Release();
        }

        return buffer;
    }

    async ValueTask<ReadOnlyMemory<byte>> IPmTilesStreamSource.ReadAsync(long offset, int length, CancellationToken cancellationToken)
    {
        return await ReadAsync(offset, length, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A stream of its own over the whole file, independent of the range reads.</summary>
    public ValueTask<Stream> OpenStreamAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        Stream stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, useAsync: true);

        return new ValueTask<Stream>(stream);
    }

    public async ValueTask<long> GetLengthAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return EnsureStream().Length;
        }
        finally
        {
            _gate.Release();
        }
    }

    private FileStream EnsureStream()
    {
        ThrowIfDisposed();

        // FileShare.ReadWrite | Delete: a reader must not stop the file being replaced on a server share
        return _stream ??= new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 4096, useAsync: true);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(FilePmTilesRangeReader));
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        _stream?.Dispose();
        _stream = null;
    }

    public ValueTask DisposeAsync()
    {
        Dispose();

        return default;
    }
}
