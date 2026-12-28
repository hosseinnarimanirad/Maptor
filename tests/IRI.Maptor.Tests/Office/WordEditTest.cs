using System;
using System.IO;
using System.Linq;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;

using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Office.Word;

using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;

namespace IRI.Maptor.Tests.Office;

/// <summary>A small form made in the test: a label with an example, a label alone, an empty cell and a picture.</summary>
public class WordEditTest
{
    private const long PictureBox = 914_400;

    [Fact]
    public void AFilledForm_KeepsTheExamplesLook_AndIsAValidDocument()
    {
        using var stream = new MemoryStream();

        CreateForm(stream);

        using (var document = WordprocessingDocument.Open(stream, true))
        {
            var main = document.MainDocumentPart!;
            var body = main.Document.Body!;
            var table = body.Elements<Table>().Single();
            var rows = WordEdit.Rows(table);
            var cells = WordEdit.Cells(rows[0]);

            WordEdit.SetValue(cells[0], " Berta ");
            WordEdit.SetValue(cells[1], "1200");
            WordEdit.SetValue(cells[2], "x", WordEdit.WithSize(null, 9));

            Assert.Equal(new[] { "Name: Berta", "Area: 1200", "x" }, cells.Take(3).Select(c => c.InnerText));

            // the example's bold stays, its highlight goes
            var value = cells[0].Descendants<Run>().Last();
            Assert.NotNull(value.RunProperties!.Bold);
            Assert.Null(value.RunProperties.Highlight);
            Assert.Equal("18", cells[2].Descendants<FontSize>().Single().Val!.Value);

            // twice as wide as high: fills the box's width
            WordEdit.ReplacePictureInItsBox(main, WordEdit.Pictures(table).Single(), Png(200, 100));
            var extent = table.Descendants<DW.Extent>().Single();
            Assert.Equal((PictureBox, PictureBox / 2), (extent.Cx!.Value, extent.Cy!.Value));
            Assert.Single(main.ImageParts);

            WordEdit.SetHeight(rows[0], 20, exact: true);
            WordEdit.SetWidth(cells[0], 3000);
            WordEdit.SetGrid(table, new double[] { 3000, 2000, 2000, 2000 });

            // an example nobody filled is not printed
            Assert.Contains("example", body.InnerText);
            WordEdit.RemoveLeftoverExamples(body);
            Assert.DoesNotContain("example", body.InnerText);

            main.Document.Save();
        }

        using var saved = WordprocessingDocument.Open(stream, false);
        Assert.Empty(new OpenXmlValidator().Validate(saved).Select(e => e.Description + " " + e.Path?.XPath));
    }

    [Fact]
    public void AnEmptyValue_LeavesTheLabelAlone()
    {
        var cell = new TableCell(new Paragraph(Run("Name: "), Run("Anna", highlighted: true)));

        WordEdit.SetValue(cell, null);

        Assert.Equal("Name: ", cell.InnerText);
    }

    [Fact]
    public void WhatIsNoPicture_IsRefused()
    {
        using var stream = new MemoryStream();

        CreateForm(stream);

        using var document = WordprocessingDocument.Open(stream, true);
        var main = document.MainDocumentPart!;

        Assert.Throws<ArgumentException>(() => WordEdit.ReplacePictureInItsBox(main, WordEdit.Pictures(main.Document.Body!).Single(), new byte[50]));
        Assert.Throws<InvalidDataException>(() => WordEdit.ReplacePicture(main, new Paragraph(), Png(1, 1), 10, 10));
    }

    [Fact]
    public void ImageHeader_ReadsTheSizeOfPngAndJpeg()
    {
        Assert.True(ImageHeader.TryReadSize(Png(640, 480), out int width, out int height));
        Assert.Equal((640, 480), (width, height));

        // start of image, an application segment to step over, then the frame: 300 high, 500 wide
        var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 0, 0, 0xFF, 0xC0, 0, 17, 8, 1, 0x2C, 1, 0xF4, 3, 0, 0, 0, 0, 0, 0, 0, 0 };
        Assert.True(ImageHeader.TryReadSize(jpeg, out width, out height));
        Assert.Equal((500, 300, false), (width, height, ImageHeader.IsPng(jpeg)));

        Assert.False(ImageHeader.TryReadSize(new byte[50], out _, out _));
        Assert.False(ImageHeader.TryReadSize(null, out _, out _));
        Assert.False(ImageHeader.TryReadSize(Png(0, 10), out _, out _));
    }

    private static Run Run(string text, bool highlighted = false)
    {
        var run = new Run(new Text(text) { Space = SpaceProcessingModeValues.Preserve });

        if (highlighted)
            run.PrependChild(new RunProperties { Bold = new Bold(), Highlight = new Highlight { Val = HighlightColorValues.Yellow } });

        return run;
    }

    /// <summary>The start of a PNG file: enough for its size, no picture in it.</summary>
    private static byte[] Png(int width, int height)
    {
        byte[] size(int n) => new[] { (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n };

        return new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52 }
            .Concat(size(width)).Concat(size(height)).ToArray();
    }

    private static void CreateForm(Stream stream)
    {
        using var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document, true);

        var main = document.AddMainDocumentPart();
        var image = main.AddImagePart(ImagePartType.Png);
        image.FeedData(new MemoryStream(Png(1, 1)));

        var picture = new Drawing(new DW.Inline(
            new DW.Extent { Cx = PictureBox, Cy = PictureBox },
            new DW.DocProperties { Id = 1, Name = "logo" },
            new A.Graphic(new A.GraphicData(new PIC.Picture(
                new PIC.NonVisualPictureProperties(new PIC.NonVisualDrawingProperties { Id = 0, Name = "logo" }, new PIC.NonVisualPictureDrawingProperties()),
                new PIC.BlipFill(new A.Blip { Embed = main.GetIdOfPart(image) }, new A.SourceRectangle { Left = 1000 }, new A.Stretch(new A.FillRectangle())),
                new PIC.ShapeProperties(new A.Transform2D(new A.Offset { X = 0, Y = 0 }, new A.Extents { Cx = PictureBox, Cy = PictureBox }),
                    new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
            { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" })));

        TableCell cell(params OpenXmlElement[] runs) => new(new Paragraph(runs));

        main.Document = new Document(new Body(
            new Table(
                new TableProperties(new TableWidth { Width = "0", Type = TableWidthUnitValues.Auto }),
                new TableGrid(Enumerable.Range(0, 4).Select(_ => new GridColumn { Width = "2000" })),
                new TableRow(cell(Run("Name: "), Run("Anna", highlighted: true)), cell(Run("Area:")), cell(), cell(new Run(picture)))),
            new Paragraph(Run("Left over: "), Run("example", highlighted: true))));

        main.Document.Save();
    }
}
