using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace IRI.Maptor.Core.Spatial.IO.PmTiles;

/// <summary>
/// Reads byte ranges of a PMTiles archive held in memory. Safe to call from many threads at once (the buffer is
/// only read). It is also an <see cref="IPmTilesStreamSource"/>, so a <see cref="PmTilesReader"/> can read through
/// it directly.
/// </summary>
public sealed class InMemoryPmTilesRangeReader : IPmTilesRangeReader, IPmTilesStreamSource
{
    private readonly byte[] _buffer;

    public InMemoryPmTilesRangeReader(byte[] buffer)
    {
        _buffer = buffer ?? throw new ArgumentNullException(nameof(buffer));
    }

    public ValueTask<byte[]> ReadAsync(long offset, int length, CancellationToken cancellationToken = default)
    {
        CheckRange(offset, length);

        var result = new byte[length];

        Array.Copy(_buffer, offset, result, 0, length);

        return new ValueTask<byte[]>(result);
    }

    ValueTask<ReadOnlyMemory<byte>> IPmTilesStreamSource.ReadAsync(long offset, int length, CancellationToken cancellationToken)
    {
        CheckRange(offset, length);

        return new ValueTask<ReadOnlyMemory<byte>>(new ReadOnlyMemory<byte>(_buffer, (int)offset, length));
    }

    public ValueTask<Stream> OpenStreamAsync(CancellationToken cancellationToken = default)
    {
        Stream stream = new MemoryStream(_buffer, writable: false);

        return new ValueTask<Stream>(stream);
    }

    public ValueTask<long> GetLengthAsync(CancellationToken cancellationToken = default)
    {
        return new ValueTask<long>(_buffer.LongLength);
    }

    private void CheckRange(long offset, int length)
    {
        if (length < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(length));
        }

        if (offset < 0 || offset + length > _buffer.LongLength)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }
    }

    public void Dispose()
    {
        // No resources to dispose.
    }

    public ValueTask DisposeAsync()
    {
        return default;
    }
}
