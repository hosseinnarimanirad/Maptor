using System.IO;
using System.Linq;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;

using IRI.Maptor.Core.Office.Word;

namespace IRI.Maptor.Tests.Office;

/// <summary>A small form made in the test: named fields in a paragraph, a table row and the footer.</summary>
public class WordFieldsTest
{
    [Fact]
    public void AFilledForm_HasTheValues_AndIsAValidDocument()
    {
        using var stream = new MemoryStream();

        CreateForm(stream);

        using (var document = WordprocessingDocument.Open(stream, true))
        {
            Assert.Equal(new[] { "name", "code", "note", "no", "area" }, WordFields.Names(document));

            // the same field in the body and in the footer; a control character would make the file unreadable
            WordFields.SetText(document, "code", "A-1" + (char)11 + "x" + (char)0xFFFF);
            WordFields.SetText(document, "name", "Berta & <Co>");

            var rows = WordFields.RepeatRow(document, "no", 3);

            for (int i = 0; i < rows.Count; i++)
                WordFields.SetText(rows[i], "no", (i + 1).ToString());

            WordFields.RemoveParagraph(document, "note");

            document.MainDocumentPart!.Document.Save();
            document.MainDocumentPart.FooterParts.Single().Footer.Save();
        }

        using var saved = WordprocessingDocument.Open(stream, false);
        var body = saved.MainDocumentPart!.Document.Body!;

        Assert.Equal("Berta & <Co>A-1 x", body.Elements<Paragraph>().First().InnerText);
        Assert.Equal("A-1 x", saved.MainDocumentPart.FooterParts.Single().Footer.InnerText);
        Assert.DoesNotContain("note", WordFields.Names(saved));

        // the header row stays, and the value has the look of the field's own text
        Assert.Equal(new[] { "NoArea", "15", "25", "35" }, body.Descendants<TableRow>().Select(r => r.InnerText));
        Assert.NotNull(body.Descendants<Run>().First().RunProperties!.Bold);

        Assert.Empty(new OpenXmlValidator().Validate(saved).Select(e => e.Description + " " + e.Path?.XPath));
    }

    [Fact]
    public void ZeroRows_TakeTheRowOut_AndATableCanBeRemoved()
    {
        using var stream = new MemoryStream();

        CreateForm(stream);

        using var document = WordprocessingDocument.Open(stream, true);

        var body = document.MainDocumentPart!.Document.Body!;

        WordFields.RemoveTable(document, "area");
        Assert.Empty(body.Descendants<Table>());

        Assert.Throws<InvalidDataException>(() => WordFields.RepeatRow(document, "no", 1));
        Assert.Null(WordFields.FindPicture(document, "map"));

        using var other = new MemoryStream();

        CreateForm(other);

        using var second = WordprocessingDocument.Open(other, true);

        Assert.Empty(WordFields.RepeatRow(second, "no", 0));
        Assert.Single(second.MainDocumentPart!.Document.Body!.Descendants<TableRow>());
    }

    /// <summary>In two runs, as Word often leaves a text that was edited.</summary>
    private static SdtRun Field(string name, int id, string text = "0")
        => new(new SdtProperties(new SdtId { Val = id }, new Tag { Val = name }, new ShowingPlaceholder()),
            new SdtContentRun(new Run(new RunProperties(new Bold()), new Text(text)), new Run(new Text(string.Empty))));

    private static void CreateForm(Stream stream)
    {
        using var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document, true);

        var main = document.AddMainDocumentPart();
        var footer = main.AddNewPart<FooterPart>();
        footer.Footer = new Footer(new Paragraph(Field("code", 5)));

        TableCell cell(OpenXmlElement content) => new(new Paragraph(content));

        main.Document = new Document(new Body(
            new Paragraph(Field("name", 1), Field("code", 6)),
            new Paragraph(Field("note", 2)),
            new Table(
                new TableProperties(new TableWidth { Width = "0", Type = TableWidthUnitValues.Auto }),
                new TableGrid(new GridColumn { Width = "2000" }, new GridColumn { Width = "2000" }),
                new TableRow(cell(new Run(new Text("No"))), cell(new Run(new Text("Area")))),
                new TableRow(cell(Field("no", 3)), cell(Field("area", 4, "5")))),
            new Paragraph(),
            new SectionProperties(new FooterReference { Type = HeaderFooterValues.Default, Id = main.GetIdOfPart(footer) })));

        main.Document.Save();
    }
}
