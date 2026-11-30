using System;
using System.IO;

namespace IRI.Maptor.Core.Spatial.IO.CesiumTerrain;

/// <summary>
/// Reader for Cesium Quantized-Mesh terrain tiles (.terrain files)
/// Specification: https://github.com/CesiumGS/quantized-mesh
/// </summary>
public static class QuantizedMeshReader
{
    /// <summary>
    /// Reads a .terrain file and returns the quantized mesh data
    /// </summary>
    /// <param name="filePath">Path to the .terrain file</param>
    /// <returns>Parsed quantized mesh data</returns>
    public static QuantizedMeshData Read(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Terrain file not found: {filePath}");

        return Read(TerrainTileBytes.Read(filePath));
    }

    /// <summary>
    /// Reads quantized mesh data from a stream (gzip-compressed or plain)
    /// </summary>
    /// <param name="stream">Stream containing terrain data</param>
    /// <returns>Parsed quantized mesh data</returns>
    public static QuantizedMeshData Read(Stream stream) => Read(TerrainTileBytes.Read(stream));

    private static QuantizedMeshData Read(byte[] tile)
    {
        using var reader = new BinaryReader(new MemoryStream(tile));

        return Read(reader);
    }

    /// <summary>
    /// Reads quantized mesh data from a binary reader positioned at the start of an uncompressed tile.
    /// Layout (quantized-mesh-1.0): an 88-byte header; the vertex count; the u, v and height arrays, each
    /// vertexCount unsigned 16-bit values holding zig-zag encoded differences; padding to the index size;
    /// the triangle count and the high-water-mark encoded indices; four edge lists (west, south, east,
    /// north); then optional extensions. Indices are 16-bit, or 32-bit when the tile has more than
    /// 65,536 vertices.
    /// </summary>
    /// <param name="reader">Binary reader positioned at the start of terrain data</param>
    /// <returns>Parsed quantized mesh data</returns>
    public static QuantizedMeshData Read(BinaryReader reader)
    {
        long start = reader.BaseStream.Position;

        var data = new QuantizedMeshData
        {
            Header = ReadHeader(reader)
        };

        data.VertexCount = reader.ReadUInt32();

        data.U = ReadQuantizedVertexData(reader, data.VertexCount);
        data.V = ReadQuantizedVertexData(reader, data.VertexCount);
        data.Height = ReadQuantizedVertexData(reader, data.VertexCount);

        bool wideIndices = data.VertexCount > 65536;

        SkipPadding(reader, start, wideIndices ? 4 : 2);

        uint triangleCount = reader.ReadUInt32();
        data.Indices = ReadIndices(reader, triangleCount * 3, wideIndices);

        data.WestIndices = ReadEdgeIndices(reader, wideIndices);
        data.SouthIndices = ReadEdgeIndices(reader, wideIndices);
        data.EastIndices = ReadEdgeIndices(reader, wideIndices);
        data.NorthIndices = ReadEdgeIndices(reader, wideIndices);

        // Read optional extensions if any data remains
        if (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            data.Extensions = ReadExtensions(reader);
        }

        return data;
    }

    /// <summary>
    /// Reads the terrain tile header (88 bytes)
    /// </summary>
    private static QuantizedMeshHeader ReadHeader(BinaryReader reader)
    {
        return new QuantizedMeshHeader
        {
            // Center coordinates (3 doubles = 24 bytes)
            CenterX = reader.ReadDouble(),
            CenterY = reader.ReadDouble(),
            CenterZ = reader.ReadDouble(),

            // Min/Max height (2 floats = 8 bytes)
            MinimumHeight = reader.ReadSingle(),
            MaximumHeight = reader.ReadSingle(),

            // Bounding sphere (4 doubles = 32 bytes)
            BoundingSphereCenterX = reader.ReadDouble(),
            BoundingSphereCenterY = reader.ReadDouble(),
            BoundingSphereCenterZ = reader.ReadDouble(),
            BoundingSphereRadius = reader.ReadDouble(),

            // Horizon occlusion point (3 doubles = 24 bytes)
            HorizonOcclusionPointX = reader.ReadDouble(),
            HorizonOcclusionPointY = reader.ReadDouble(),
            HorizonOcclusionPointZ = reader.ReadDouble()
        };
        // Total: 24 + 8 + 32 + 24 = 88 bytes
    }

    /// <summary>
    /// Reads one vertex array: each stored value is the zig-zag encoded difference from the value before it.
    /// </summary>
    private static ushort[] ReadQuantizedVertexData(BinaryReader reader, uint count)
    {
        var result = new ushort[count];
        int value = 0;

        for (int i = 0; i < count; i++)
        {
            value += DecodeZigZag(reader.ReadUInt16());
            result[i] = (ushort)value;
        }

        return result;
    }

    /// <summary>
    /// Reads triangle indices with high water mark encoding: a stored 0 means "the next unused vertex".
    /// </summary>
    private static uint[] ReadIndices(BinaryReader reader, uint count, bool wideIndices)
    {
        var result = new uint[count];
        uint highest = 0;

        for (int i = 0; i < count; i++)
        {
            uint code = ReadIndex(reader, wideIndices);

            result[i] = highest - code;

            if (code == 0)
            {
                highest++;
            }
        }

        return result;
    }

    /// <summary>
    /// Reads the vertices on one edge of the tile, used to stitch neighbouring tiles
    /// </summary>
    private static uint[] ReadEdgeIndices(BinaryReader reader, bool wideIndices)
    {
        uint count = reader.ReadUInt32();
        var indices = new uint[count];

        for (int i = 0; i < count; i++)
        {
            indices[i] = ReadIndex(reader, wideIndices);
        }

        return indices;
    }

    private static uint ReadIndex(BinaryReader reader, bool wideIndices)
        => wideIndices ? reader.ReadUInt32() : reader.ReadUInt16();

    /// <summary>The index data starts on a multiple of its value size, counted from the start of the tile.</summary>
    private static void SkipPadding(BinaryReader reader, long tileStart, int alignment)
    {
        long offset = (reader.BaseStream.Position - tileStart) % alignment;

        if (offset != 0)
            reader.BaseStream.Seek(alignment - offset, SeekOrigin.Current);
    }

    /// <summary>
    /// Reads optional extensions
    /// </summary>
    private static QuantizedMeshExtensions ReadExtensions(BinaryReader reader)
    {
        var extensions = new QuantizedMeshExtensions();

        while (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            byte extensionId = reader.ReadByte();
            uint extensionLength = reader.ReadUInt32();

            switch ((QuantizedMeshExtensionId)extensionId)
            {
                case QuantizedMeshExtensionId.VertexNormals:
                    extensions.VertexNormals = reader.ReadBytes((int)extensionLength);
                    break;

                case QuantizedMeshExtensionId.WaterMask:
                    extensions.WaterMask = reader.ReadBytes((int)extensionLength);
                    break;

                case QuantizedMeshExtensionId.Metadata:
                    // the JSON text follows its own 4-byte length
                    byte[] metadataBytes = reader.ReadBytes((int)extensionLength);
                    int jsonStart = metadataBytes.Length >= 4 ? 4 : 0;
                    extensions.Metadata = System.Text.Encoding.UTF8.GetString(metadataBytes, jsonStart, metadataBytes.Length - jsonStart);
                    break;

                default:
                    // Unknown extension - skip it
                    reader.BaseStream.Seek(extensionLength, SeekOrigin.Current);
                    break;
            }
        }

        return extensions;
    }

    /// <summary>
    /// Decodes a zigzag-encoded signed integer (0, -1, 1, -2, 2 ... stored as 0, 1, 2, 3, 4 ...)
    /// </summary>
    private static int DecodeZigZag(ushort encoded) => (encoded >> 1) ^ -(encoded & 1);

    /// <summary>
    /// Decodes oct-encoded normals to 3D vectors
    /// </summary>
    /// <param name="octX">X component (0-255)</param>
    /// <param name="octY">Y component (0-255)</param>
    /// <returns>Normalized 3D normal vector (x, y, z)</returns>
    public static (double x, double y, double z) DecodeOctNormal(byte octX, byte octY)
    {
        // Convert from [0, 255] to [-1, 1]
        double x = (octX / 255.0) * 2.0 - 1.0;
        double y = (octY / 255.0) * 2.0 - 1.0;

        double z = 1.0 - Math.Abs(x) - Math.Abs(y);

        if (z < 0.0)
        {
            double oldX = x;
            x = (1.0 - Math.Abs(y)) * (x >= 0.0 ? 1.0 : -1.0);
            y = (1.0 - Math.Abs(oldX)) * (y >= 0.0 ? 1.0 : -1.0);
        }

        // Normalize
        double length = Math.Sqrt(x * x + y * y + z * z);
        return (x / length, y / length, z / length);
    }
}

