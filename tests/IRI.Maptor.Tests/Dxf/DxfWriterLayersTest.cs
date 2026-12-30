using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.IO.Dxf;
using IRI.Maptor.Core.Spatial.IO.OgcSFA;
using IRI.Maptor.Core.Spatial.Primitives;
using Xunit;

namespace IRI.Maptor.Tests.Dxf;

/// <summary>
/// Several named layers with colors and texts in one DXF drawing. All data is made up.
/// </summary>
public class DxfWriterLayersTest
{
    private const int Srid = 32633;

    private const string PolygonWithHole =
        "POLYGON((500000 5400000,500100 5400000,500100 5400100,500000 5400100,500000 5400000)," +
        "(500020 5400020,500040 5400020,500040 5400040,500020 5400040,500020 5400020))";

    private static Geometry<Point> Shape(string wkt, int srid = Srid) => (Geometry<Point>)WktReader.Parse(wkt, srid);

    [Fact]
    public void Write_KeepsTheLayersColorsAndTexts()
    {
        var parcels = new DxfLayer("قطعات زمین", new RgbColor(200, 30, 40));
        parcels.Shapes.Add(new DxfShape(Shape(PolygonWithHole)));
        parcels.Texts.Add(new DxfText(new Point(500070, 5400070), "پلاک ۱۲", 5, rotationDegrees: 30));

        var roads = new DxfLayer("Roads", new RgbColor(0, 0, 255));
        roads.Shapes.Add(new DxfShape(Shape("LINESTRING(500000 5400200,500100 5400210)")));
        roads.Shapes.Add(new DxfShape(Shape("LINESTRING(500000 5400300,500100 5400310)"), new DxfColorInfo(new RgbColor(1, 2, 3), strokeThickness: 0)));

        var features = DxfReader.ReadFeatures(DxfWriter.Write([parcels, roads]), null);

        Assert.Equal(4, features.Count);
        Assert.All(features, f => Assert.Equal(Srid, f.Geometry.Srid));

        var polygon = features.Single(f => f.Geometry.Type == GeometryType.Polygon);
        Assert.Equal("قطعات زمین", polygon.DxfLayerName);
        Assert.Equal("#C81E28", polygon.Color);
        Assert.Equal(2, polygon.Geometry.Geometries.Count);

        var text = features.Single(f => f.EntityType == "MTEXT");
        Assert.Equal("قطعات زمین", text.DxfLayerName);
        Assert.Equal("پلاک ۱۲", text.Text);
        Assert.Equal(500070, text.Geometry.Points[0].X, 6);

        var lines = features.Where(f => f.DxfLayerName == "Roads").ToList();
        Assert.Equal(new[] { "#0000FF", "#010203" }, lines.Select(l => l.Color));
    }

    [Fact]
    public void Write_IsPlainAscii_SoTheFileEncodingDoesNotMatter()
    {
        var layer = new DxfLayer("لایه");
        layer.Texts.Add(new DxfText(new Point(0, 0), "متن é 😀", 1));

        Assert.All(DxfWriter.Write([layer]), c => Assert.True(c < 0x80));
    }

    [Fact]
    public void Write_GivesEveryLayerAValidNameOfItsOwn()
    {
        var layers = new[] { "a/b:c", "A_B_C", "", "  ", "0", new string('x', 300), new string('x', 300) }
            .Select(name => new DxfLayer(name)).ToList();

        foreach (var layer in layers)
            layer.Shapes.Add(new DxfShape(Shape("POINT(1 2)")));

        var names = DxfReader.ReadFeatures(DxfWriter.Write(layers), null).Select(f => f.DxfLayerName).ToList();

        Assert.Equal(new[] { "a_b_c", "A_B_C_2", "Layer", "Layer_2", "0_2" }, names.Take(5));
        Assert.All(names, n => Assert.True(n.Length <= 255));
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Write_LongTextWithSpecialCharacters_IsCutBetweenThem()
    {
        var layer = new DxfLayer("texts");
        layer.Texts.Add(new DxfText(new Point(0, 0), "{a\\b}\r\n" + new string('ن', 200), 1));

        var content = DxfWriter.Write([layer]);

        Assert.All(content.Split(Environment.NewLine), line => Assert.True(line.Length <= 250));

        var text = DxfReader.ReadFeatures(content, Srid).Single().Text;
        Assert.Equal(@"\{a\\b\}\P" + new string('ن', 200), text);
    }

    [Fact]
    public void Write_ShapesInDifferentCoordinateSystems_AreRefused()
    {
        var layer = new DxfLayer("mixed");
        layer.Shapes.Add(new DxfShape(Shape("POINT(1 2)")));
        layer.Shapes.Add(new DxfShape(Shape("POINT(1 2)", 4326)));

        Assert.Throws<ArgumentException>(() => DxfWriter.Write([layer]));
    }

    [Fact]
    public void Write_NothingToWrite_IsStillADrawing()
    {
        Assert.EndsWith("EOF" + Environment.NewLine, DxfWriter.Write(new List<DxfLayer>()));
        Assert.Contains("ENTITIES", DxfWriter.Write([new DxfLayer("empty")]));
    }

    [Fact]
    public void Write_FillIsAHatchOfWholeRings()
    {
        var layer = new DxfLayer("filled");
        layer.Shapes.Add(new DxfShape(Shape(PolygonWithHole), new DxfColorInfo(new RgbColor(0, 0, 0), new RgbColor(0, 200, 0), 0, 0.5)));

        var codes = Codes(DxfWriter.Write([layer]));
        int hatch = codes.FindIndex(c => c == ("0", "HATCH"));
        var body = codes.Skip(hatch + 1).TakeWhile(c => c.Code != "0").ToList();

        Assert.Equal("2", body.Single(c => c.Code == "91").Value);
        Assert.Equal(new[] { "3", "18" }, body.Where(c => c.Code == "92").Select(c => c.Value));
        Assert.Equal(new[] { "4", "4" }, body.Where(c => c.Code == "93").Select(c => c.Value));
        Assert.Equal((0x02000000 | 128).ToString(), body.Single(c => c.Code == "440").Value);
        Assert.Equal("filled", body.Single(c => c.Code == "8").Value);
    }

    [Fact]
    public async Task Write_HandlesAreUniqueAndBelowTheNextFreeOne_AlsoWhenDrawingsAreWrittenAtTheSameTime()
    {
        var layer = new DxfLayer("many");

        for (int i = 0; i < 2000; i++)
            layer.Shapes.Add(new DxfShape(Shape("POINT(1 2)")));

        var drawings = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => DxfWriter.Write([layer]))));

        foreach (var drawing in drawings)
        {
            var codes = Codes(drawing);
            int seed = codes.FindIndex(c => c == ("9", "$HANDSEED")) + 1;
            static int Hex(string value) => int.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

            var handles = codes.Where((c, i) => i != seed && c.Code is "5" or "105" && i != seed).Select(c => Hex(c.Value)).ToList();

            Assert.Equal(handles.Count, handles.Distinct().Count());
            Assert.True(handles.Max() < Hex(codes[seed].Value));
        }
    }

    [Theory]
    [InlineData(255, 0, 0, 1)]
    [InlineData(250, 3, 2, 1)]
    [InlineData(255, 255, 255, 7)]
    [InlineData(130, 127, 128, 8)]
    public void FromRgb_IsTheNearestPaletteColor(byte r, byte g, byte b, int expected)
    {
        Assert.Equal(expected, DxfAciColor.FromRgb(r, g, b));
    }

    private static List<(string Code, string Value)> Codes(string drawing)
    {
        var lines = drawing.Split(Environment.NewLine);

        return Enumerable.Range(0, lines.Length / 2).Select(i => (lines[2 * i].Trim(), lines[2 * i + 1])).ToList();
    }
}
