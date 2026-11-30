using System;
using System.IO;

namespace IRI.Maptor.Core.Spatial.IO.CesiumTerrain;

/// <summary>
/// Reader for heightmap-1.0 format terrain tiles
/// Regular grid of elevation samples (raster heightmap)
/// </summary>
public static class HeightmapReader
{
    /// <summary>Samples along one side of a heightmap-1.0 tile.</summary>
    private const int StandardGridSize = 65;

    /// <summary>A stored value is a number of 1/5 m units above -1000 m.</summary>
    private const float HeightScale = 1f / 5f;

    private const float HeightOffset = -1000f;

    private const int StandardHeightBytes = StandardGridSize * StandardGridSize * 2;

    private const int FullWaterMaskBytes = 256 * 256;

    /// <summary>
    /// Reads a heightmap-1.0 format terrain file (gzip-compressed or plain)
    /// </summary>
    public static HeightmapData Read(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Heightmap file not found: {filePath}");

        return Read(TerrainTileBytes.Read(filePath));
    }

    /// <summary>
    /// Reads heightmap data from a stream (gzip-compressed or plain)
    /// </summary>
    public static HeightmapData Read(Stream stream) => Read(TerrainTileBytes.Read(stream));

    private static HeightmapData Read(byte[] tile)
    {
        using var reader = new BinaryReader(new MemoryStream(tile));

        return Read(reader);
    }

    /// <summary>
    /// Reads heightmap data from a binary reader positioned at the start of an uncompressed tile.
    /// A heightmap-1.0 tile is 65 x 65 unsigned 16-bit heights (north to south, west to east; each is the
    /// number of 1/5 m units above -1000 m), one byte saying which child tiles exist, and a water mask of
    /// one byte or of 256 x 256 bytes. A file that is only a square grid of 16-bit values, with nothing
    /// after it, is read as before: signed values in metres.
    /// </summary>
    public static HeightmapData Read(BinaryReader reader)
    {
        long length = reader.BaseStream.Length - reader.BaseStream.Position;

        if (IsStandardTileLength(length))
            return ReadStandardTile(reader, length);

        int gridSize = DetectGridSize(length);

        if (gridSize == 0)
            throw new InvalidDataException($"Invalid heightmap file size: {length} bytes. Expected a heightmap-1.0 tile ({StandardHeightBytes + 2} or {StandardHeightBytes + 1 + FullWaterMaskBytes} bytes) or a square grid of 16-bit values.");

        return ReadGrid(reader, gridSize, value => (short)value);
    }

    private static bool IsStandardTileLength(long length)
        => length == StandardHeightBytes + 2 || length == StandardHeightBytes + 1 + FullWaterMaskBytes;

    private static HeightmapData ReadStandardTile(BinaryReader reader, long length)
    {
        var data = ReadGrid(reader, StandardGridSize, value => value * HeightScale + HeightOffset);

        data.ChildTileMask = reader.ReadByte();
        data.WaterMask = reader.ReadBytes((int)(length - StandardHeightBytes - 1));

        return data;
    }

    private static HeightmapData ReadGrid(BinaryReader reader, int gridSize, Func<ushort, float> toHeight)
    {
        var data = new HeightmapData
        {
            GridSize = gridSize,
            Heights = new float[gridSize, gridSize]
        };

        float minHeight = float.MaxValue;
        float maxHeight = float.MinValue;

        for (int row = 0; row < gridSize; row++)
        {
            for (int col = 0; col < gridSize; col++)
            {
                float height = toHeight(reader.ReadUInt16());

                data.Heights[row, col] = height;

                minHeight = Math.Min(minHeight, height);
                maxHeight = Math.Max(maxHeight, height);
            }
        }

        data.MinHeight = minHeight;
        data.MaxHeight = maxHeight;

        return data;
    }

    /// <summary>
    /// Detects grid size from file length
    /// Common sizes: 65×65 = 8,450 bytes, 257×257 = 132,098 bytes
    /// </summary>
    private static int DetectGridSize(long fileLength)
    {
        // Each height value is 2 bytes (16-bit signed integer)
        long numValues = fileLength / 2;

        // Check common grid sizes
        int[] commonSizes = { 65, 129, 257, 513, 1025 };

        foreach (int size in commonSizes)
        {
            if (size * size == numValues)
                return size;
        }

        // Try to find perfect square
        double sqrtValues = Math.Sqrt(numValues);
        if (Math.Abs(sqrtValues - Math.Round(sqrtValues)) < 0.001)
        {
            return (int)Math.Round(sqrtValues);
        }

        return 0; // Unknown size
    }

    /// <summary>
    /// Checks if a file is likely a heightmap format based on its (unzipped) size
    /// </summary>
    public static bool IsHeightmapFormat(string filePath)
    {
        if (!File.Exists(filePath))
            return false;

        return IsHeightmapLength(TerrainTileBytes.Read(filePath).LongLength);
    }

    /// <summary>
    /// Checks if a stream contains heightmap format data (the stream must be uncompressed and seekable)
    /// </summary>
    public static bool IsHeightmapFormat(Stream stream) => IsHeightmapLength(stream.Length);

    private static bool IsHeightmapLength(long length)
        => IsStandardTileLength(length) || (length % 2 == 0 && DetectGridSize(length) > 0);
}
