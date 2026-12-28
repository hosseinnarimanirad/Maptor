using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Tests.Common;

using PdfSharp.Pdf.IO;

using Drawing = System.Windows.Media.Drawing;

namespace IRI.Maptor.Tests.Pdf;

/// <summary>Small Word files made in the test: where the pages break, what is on them, and the PDF of them.</summary>
[Collection(WpfCollection.Name)]
public class WordPageRendererTest
{
    private const string Fields = """
        <w:p><w:r><w:fldChar w:fldCharType="begin"/></w:r><w:r><w:instrText> PAGE </w:instrText></w:r><w:r><w:fldChar w:fldCharType="separate"/></w:r><w:r><w:t>9</w:t></w:r><w:r><w:fldChar w:fldCharType="end"/></w:r>
        <w:r><w:t>of</w:t></w:r>
        <w:r><w:fldChar w:fldCharType="begin"/></w:r><w:r><w:instrText> NUMPAGES </w:instrText></w:r><w:r><w:fldChar w:fldCharType="separate"/></w:r><w:r><w:t>9</w:t></w:r><w:r><w:fldChar w:fldCharType="end"/></w:r></w:p>
        """;

    [Fact]
    public void Lines_FillThePages_AndTheFooterHasTheNumbers() => WpfTestHost.Run(() =>
    {
        // 200 points of room and 20 a line: ten lines a page
        var pages = Render(string.Concat(Enumerable.Range(0, 25).Select(i => Line("L" + (char)('a' + i)))));

        Assert.Equal(new Size(200, 300), pages.PageSize);
        Assert.Equal(3, pages.Pages.Count);
        Assert.Equal(new[] { "1of3", "2of3", "3of3" }, pages.Pages.Select(p => string.Concat(Texts(p).Where(t => !t.StartsWith('L')))));
        Assert.Equal(new[] { 10, 10, 5 }, pages.Pages.Select(p => Texts(p).Count(t => t.StartsWith('L'))));
    });

    [Fact]
    public void AHeadingAndARow_AreNotDivided() => WpfTestHost.Run(() =>
    {
        var lines = string.Concat(Enumerable.Repeat(Line("L"), 9));

        // the heading would be the last line of the page, but stays with the next one
        var heading = Render(lines + Line("Title", "<w:keepNext/>") + Line("Text"));
        Assert.Equal(new[] { 9, 0 }, heading.Pages.Select(p => Texts(p).Count(t => t == "L")));

        var row = Render(lines + $"<w:tbl><w:tblPr/><w:tblGrid><w:gridCol w:w=\"2000\"/></w:tblGrid><w:tr><w:tc>{Line("Ra")}{Line("Rb")}</w:tc></w:tr></w:tbl>");
        Assert.Equal(2, Texts(row.Pages[1]).Count(t => t.StartsWith('R')));

        // a row higher than a page is divided
        var high = Render($"<w:tbl><w:tblPr/><w:tblGrid><w:gridCol w:w=\"2000\"/></w:tblGrid><w:tr><w:tc>{string.Concat(Enumerable.Repeat(Line("L"), 15))}</w:tc></w:tr></w:tbl>");
        Assert.Equal(new[] { 10, 5 }, high.Pages.Select(p => Texts(p).Count(t => t == "L")));

        Assert.Equal(2, Render(Line("L") + Line("L", "<w:pageBreakBefore/>")).Pages.Count);
    });

    [Fact]
    public void ARightToLeftTable_StartsOnTheRight() => WpfTestHost.Run(() =>
    {
        const string Red = "<w:tcPr><w:shd w:val=\"clear\" w:fill=\"FF0000\"/></w:tcPr>";

        Rect first(string direction)
        {
            var page = Render($"<w:tbl><w:tblPr>{direction}</w:tblPr><w:tblGrid><w:gridCol w:w=\"600\"/><w:gridCol w:w=\"2400\"/></w:tblGrid><w:tr><w:tc>{Red}{Line("L")}</w:tc><w:tc>{Line("L")}</w:tc></w:tr></w:tbl>").Pages[0];

            return Parts(page).OfType<GeometryDrawing>().Single(g => g.Brush is SolidColorBrush b && b.Color == Colors.Red).Bounds;
        }

        // 100 points between the margins of 50, the table 150 wide
        Assert.Equal((50.0, 30.0), (first("").Left, first("").Width));
        Assert.Equal(150.0, first("<w:bidiVisual/>").Right);
    });

    [Fact]
    public void ThePdf_HasThePages_AndTheirSize() => WpfTestHost.Run(() =>
    {
        var pages = Render(string.Concat(Enumerable.Repeat(Line("L"), 15)));

        using var pdf = PdfReader.Open(new MemoryStream(DrawingPdfWriter.Write(pages.Pages, pages.PageSize)), PdfDocumentOpenMode.Import);

        Assert.Equal(2, pdf.PageCount);
        Assert.Equal((200.0, 300.0), (pdf.Pages[0].Width.Point, pdf.Pages[0].Height.Point));
    });

    private static string Line(string text, string properties = "")
        => $"<w:p><w:pPr>{properties}<w:spacing w:line=\"400\" w:lineRule=\"exact\"/></w:pPr><w:r><w:rPr><w:rFonts w:ascii=\"Arial\"/></w:rPr><w:t>{text}</w:t></w:r></w:p>";

    /// <summary>A page of 200 by 300 points with margins of 50.</summary>
    private static WordPages Render(string body)
    {
        const string Names = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"";

        using var stream = new MemoryStream();

        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var main = document.AddMainDocumentPart();
            main.AddNewPart<FooterPart>("footer").Footer = new Footer($"<w:ftr {Names}>{Fields}</w:ftr>");
            main.Document = new Document($"""
                <w:document {Names}><w:body>{body}<w:sectPr><w:footerReference w:type="default" r:id="footer"/><w:pgSz w:w="4000" w:h="6000"/>
                <w:pgMar w:top="1000" w:bottom="1000" w:left="1000" w:right="1000" w:header="200" w:footer="200"/></w:sectPr></w:body></w:document>
                """);
        }

        return WordPageRenderer.Render(stream.ToArray());
    }

    /// <summary>What is written on a page, run by run, without the direction marks.</summary>
    private static List<string> Texts(DrawingGroup page)
        => Parts(page).OfType<GlyphRunDrawing>().Select(g => new string(g.GlyphRun.Characters.Where(char.IsAsciiLetterOrDigit).ToArray())).Where(t => t.Length > 0).ToList();

    private static IEnumerable<Drawing> Parts(Drawing drawing) => drawing is DrawingGroup group ? group.Children.SelectMany(Parts) : new[] { drawing };
}
