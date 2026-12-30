using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Dwg;
using IRI.Maptor.Core.Spatial.IO.Dxf;
using IRI.Maptor.Tests.Assets;
using Xunit;

namespace IRI.Maptor.Tests.Dwg;

/// <summary>
/// The DWG reader must give the same features as the DXF reader for the same drawing.
/// </summary>
public class DwgReaderTest
{
    private const int Srid = 32633;

    [Theory]
    [InlineData("AC1018")] // 2004
    [InlineData("AC1021")] // 2007
    [InlineData("AC1024")] // 2010
    [InlineData("AC1027")] // 2013
    [InlineData("AC1032")] // 2018
    public void ReadFeatures_GivesTheSameFeaturesAsTheDxfReader(string version)
    {
        var expected = DxfReader.ReadFeatures(DwgSamples.Dxf, Srid);
        var actual = DwgReader.ReadFeatures(DwgSamples.Dwg(version), Srid);

        Assert.Equal(51, expected.Count);
        Assert.Equal(expected.Count, actual.Count);

        var unused = new List<DxfFeature>(actual);

        foreach (var feature in expected)
        {
            var match = unused.FirstOrDefault(other => AreSame(feature, other));

            Assert.True(match != null, $"No DWG feature for the DXF {feature.EntityType} on layer {feature.DxfLayerName}.");

            unused.Remove(match!);
        }
    }

    [Theory]
    [InlineData("AC1018")]
    [InlineData("AC1021")]
    [InlineData("AC1032")]
    public void Read_GivesTheGeometriesOfTheFeatures(string version)
    {
        var file = DwgSamples.Dwg(version);

        Assert.True(DwgReader.IsSupported(file));
        Assert.Equal(DwgReader.ReadFeatures(file, Srid).Count, DwgReader.Read(file, Srid).Count);
        Assert.All(DwgReader.Read(file, Srid), g => Assert.Equal(Srid, g.Srid));
    }

    [Theory]
    [InlineData("AC1015")] // 2000
    [InlineData("AC1009")] // R12
    public void Read_VersionThatIsNotSupported_SaysSo(string version)
    {
        var file = new byte[0x200];
        Encoding.ASCII.GetBytes(version).CopyTo(file, 0);

        Assert.False(DwgReader.IsSupported(file));
        Assert.Throws<NotSupportedException>(() => DwgReader.ReadFeatures(file, Srid));
    }

    /// <summary>
    /// A 2007 file that is cut short or has damaged pages must fail with a clear exception or lose
    /// objects, never hang or read outside the file.
    /// </summary>
    [Fact]
    public void Read_Damaged2007File_FailsCleanly()
    {
        var file = DwgSamples.Dwg("AC1021");

        Assert.Throws<InvalidDataException>(() => DwgReader.ReadFeatures(file.Take(0x300).ToArray(), Srid));
        Assert.Throws<InvalidDataException>(() => DwgReader.ReadFeatures(file.Take(file.Length / 2).ToArray(), Srid));

        var random = new Random(1);

        for (int i = 0; i < 200; i++)
        {
            var damaged = (byte[])file.Clone();

            for (int j = 0; j < 20; j++)
                damaged[random.Next(0x80, damaged.Length)] = (byte)random.Next(256);

            var error = Record.Exception(() => DwgReader.ReadFeatures(damaged, Srid));

            Assert.True(error is null or InvalidDataException or NotSupportedException, error?.ToString());
        }
    }

    [Fact]
    public void IsSupported_NotADrawing_IsFalse()
    {
        Assert.False(DwgReader.IsSupported(new byte[] { 1, 2, 3 }));
        Assert.False(DwgReader.IsSupported(Encoding.ASCII.GetBytes("  0\r\nSECTION\r\n  2\r\nHEADER\r\n")));
    }

    /// <summary>
    /// The program that saved the DWG samples changed two things that are not the reader's doing:
    /// an old-style 2D polyline became a light polyline, and an arc drawn on a mirrored plane was
    /// rewritten on the normal plane, which turns its direction around.
    /// </summary>
    private static bool AreSame(DxfFeature a, DxfFeature b)
    {
        static string TypeOf(DxfFeature f) => f.EntityType == "POLYLINE" ? "LWPOLYLINE" : f.EntityType;

        if (TypeOf(a) != TypeOf(b) || a.DxfLayerName != b.DxfLayerName || a.Color != b.Color || a.Text != b.Text ||
            a.IsAnnotation != b.IsAnnotation || a.Geometry.Type != b.Geometry.Type)
            return false;

        var first = a.Geometry.GetAllPoints().ToList();
        var second = b.Geometry.GetAllPoints().ToList();

        if (first.Count != second.Count)
            return false;

        if (AreSame(first, second))
            return true;

        second.Reverse();

        return a.EntityType == "ARC" && AreSame(first, second);
    }

    private static bool AreSame(List<Point> first, List<Point> second)
    {
        for (int i = 0; i < first.Count; i++)
        {
            if (Math.Abs(first[i].X - second[i].X) > 1e-6 || Math.Abs(first[i].Y - second[i].Y) > 1e-6)
                return false;
        }

        return true;
    }
}
