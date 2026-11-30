using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using IRI.Maptor.Core.Spatial.IO.CesiumTerrain;

namespace IRI.Maptor.Tests.Spatial;

/// <summary>
/// The Cesium terrain readers against tiles built here, byte by byte, from the published layouts
/// (quantized-mesh-1.0 and heightmap-1.0). No files are read from the repository.
/// </summary>
public class CesiumTerrainTests
{
    // a 3 x 3 grid of vertices, numbered in the order the triangles first use them
    private static readonly ushort[] U = { 0, 16383, 0, 16383, 32767, 32767, 0, 16383, 32767 };
    private static readonly ushort[] V = { 0, 0, 16383, 16383, 0, 16383, 32767, 32767, 32767 };
    private static readonly ushort[] H = { 0, 3277, 9830, 32767, 6553, 16384, 19660, 22937, 26214 };
    private static readonly uint[] Triangles = { 0, 1, 2, 1, 3, 2, 1, 4, 3, 4, 5, 3, 2, 3, 6, 3, 7, 6, 3, 5, 7, 5, 8, 7 };
    private static readonly ushort[][] Edges = { new ushort[] { 0, 2, 6 }, new ushort[] { 0, 1, 4 }, new ushort[] { 4, 5, 8 }, new ushort[] { 6, 7, 8 } };

    private static byte[] QuantizedMeshTile(bool withMetadataExtension = false)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);

        // header, 88 bytes: centre, min and max height, bounding sphere, horizon occlusion point
        w.Write(1d); w.Write(2d); w.Write(3d);
        w.Write(1200f); w.Write(1300f);
        w.Write(0d); w.Write(0d); w.Write(0d); w.Write(1d);
        w.Write(0d); w.Write(0d); w.Write(1d);

        w.Write((uint)U.Length);
        foreach (var array in new[] { U, V, H })
        {
            int previous = 0;
            foreach (var value in array)
            {
                int delta = value - previous;
                w.Write((ushort)((delta << 1) ^ (delta >> 31)));   // zig-zag
                previous = value;
            }
        }

        // 88 + 4 + 9 * 6 = 146 bytes so far: already on a 2-byte boundary
        w.Write((uint)(Triangles.Length / 3));
        uint highest = 0;
        foreach (var index in Triangles)
        {
            w.Write((ushort)(highest - index));                     // high water mark
            if (index == highest) highest++;
        }

        foreach (var edge in Edges)
        {
            w.Write((uint)edge.Length);
            foreach (var index in edge) w.Write(index);
        }

        if (withMetadataExtension)
        {
            var json = System.Text.Encoding.UTF8.GetBytes("{\"available\":[]}");
            w.Write((byte)4);                                       // metadata extension
            w.Write((uint)(json.Length + 4));
            w.Write((uint)json.Length);
            w.Write(json);
        }

        w.Flush();
        return stream.ToArray();
    }

    private static byte[] HeightmapTile(int waterMaskBytes)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);

        // height in metres = value / 5 - 1000
        for (int row = 0; row < 65; row++)
            for (int col = 0; col < 65; col++)
                w.Write((ushort)((1200 + row + 2 * col + 1000) * 5));

        w.Write((byte)0b1111);                                      // all four child tiles exist
        w.Write(new byte[waterMaskBytes]);

        w.Flush();
        return stream.ToArray();
    }

    private static byte[] Gzip(byte[] bytes)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionMode.Compress))
            gzip.Write(bytes, 0, bytes.Length);
        return output.ToArray();
    }

    private static T WithTempFile<T>(byte[] content, Func<string, T> read)
    {
        var path = Path.Combine(Path.GetTempPath(), $"maptor-test-{Guid.NewGuid():N}.terrain");
        try
        {
            File.WriteAllBytes(path, content);
            return read(path);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void QuantizedMesh_ReadsVerticesTrianglesAndEdges(bool gzip)
    {
        var tile = gzip ? Gzip(QuantizedMeshTile()) : QuantizedMeshTile();

        var mesh = QuantizedMeshReader.Read(new MemoryStream(tile));

        Assert.Equal(9u, mesh.VertexCount);
        Assert.Equal(U, mesh.U);
        Assert.Equal(V, mesh.V);
        Assert.Equal(H, mesh.Height);
        Assert.Equal(8u, mesh.TriangleCount);
        Assert.Equal(Triangles, mesh.Indices);
        Assert.Equal(Edges[0].Select(i => (uint)i), mesh.WestIndices);
        Assert.Equal(Edges[1].Select(i => (uint)i), mesh.SouthIndices);
        Assert.Equal(Edges[2].Select(i => (uint)i), mesh.EastIndices);
        Assert.Equal(Edges[3].Select(i => (uint)i), mesh.NorthIndices);
        Assert.True(mesh.IsValid());

        Assert.Equal(1200f, mesh.Header.MinimumHeight);
        Assert.Equal(1300, mesh.GetHeight(3), 2);      // the vertex stored as 32767 is the highest
        Assert.Equal(1200, mesh.GetHeight(0), 2);
    }

    [Fact]
    public void QuantizedMesh_ReadsTheMetadataExtensionWithoutItsLengthPrefix()
    {
        var mesh = QuantizedMeshReader.Read(new MemoryStream(QuantizedMeshTile(withMetadataExtension: true)));

        Assert.Equal("{\"available\":[]}", mesh.Extensions.Metadata);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(256 * 256, false)]
    public void Heightmap_ReadsAStandardTile(int waterMaskBytes, bool gzip)
    {
        var tile = HeightmapTile(waterMaskBytes);

        var data = HeightmapReader.Read(new MemoryStream(gzip ? Gzip(tile) : tile));

        Assert.Equal(65, data.GridSize);
        Assert.Equal(1200f, data.GetHeight(0, 0), 2);
        Assert.Equal(1200f + 64 + 128, data.GetHeight(64, 64), 2);
        Assert.Equal(1200f + 10 + 40, data.GetHeight(10, 20), 2);
        Assert.Equal(1200f, data.MinHeight, 2);
        Assert.Equal((byte)0b1111, data.ChildTileMask);
        Assert.Equal(waterMaskBytes, data.WaterMask!.Length);
    }

    [Fact]
    public void Heightmap_BareSquareGridIsStillReadAsSignedMetres()
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            for (int i = 0; i < 65 * 65; i++) w.Write((short)(i == 0 ? -12 : 100));
        }
        stream.Position = 0;

        var data = HeightmapReader.Read(stream);

        Assert.Equal(65, data.GridSize);
        Assert.Equal(-12f, data.GetHeight(0, 0));
        Assert.Equal(100f, data.GetHeight(64, 64));
        Assert.Null(data.ChildTileMask);
    }

    [Fact]
    public void Heightmap_OddLengthIsRefused()
    {
        Assert.Throws<InvalidDataException>(() => HeightmapReader.Read(new MemoryStream(new byte[1001])));
    }

    [Fact]
    public void DetectFormat_TellsTheTwoFormatsApart_ZippedOrNot()
    {
        Assert.Equal(TerrainFormat.Heightmap, WithTempFile(HeightmapTile(1), TerrainReader.DetectFormat));
        Assert.Equal(TerrainFormat.Heightmap, WithTempFile(Gzip(HeightmapTile(1)), TerrainReader.DetectFormat));
        Assert.Equal(TerrainFormat.QuantizedMesh, WithTempFile(QuantizedMeshTile(), TerrainReader.DetectFormat));
        Assert.Equal(TerrainFormat.QuantizedMesh, WithTempFile(Gzip(QuantizedMeshTile()), TerrainReader.DetectFormat));
        Assert.Equal(TerrainFormat.Unknown, WithTempFile(new byte[] { 1, 2, 3, 4, 5 }, TerrainReader.DetectFormat));
    }

    [Fact]
    public void ReadAuto_ReturnsTheRightKindOfData()
    {
        var (format, data) = WithTempFile(QuantizedMeshTile(), TerrainReader.ReadAuto);

        Assert.Equal(TerrainFormat.QuantizedMesh, format);
        Assert.IsType<QuantizedMeshData>(data);
    }
}
