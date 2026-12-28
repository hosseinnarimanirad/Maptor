using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;

namespace IRI.Maptor.Core.Office.Word;

/// <summary>
/// Fills a form by the names in it: a value goes in the content controls with that tag (Word: Developer, Properties, Tag),
/// a picture is found by the name of its drawing (Word: Selection Pane). Fields are found in the body, headers and footers.
/// </summary>
public static class WordFields
{
    /// <summary>Every field name in the document, each once.</summary>
    public static List<string> Names(WordprocessingDocument document) =>
        Roots(document).SelectMany(r => r.Descendants<Tag>()).Select(t => t.Val?.Value).OfType<string>().Distinct().ToList();

    /// <summary>Writes the value in every field with this name; it takes the formatting of the field's own text.</summary>
    public static void SetText(WordprocessingDocument document, string name, string? value)
    {
        foreach (var root in Roots(document).ToList())
            SetText(root, name, value);
    }

    /// <inheritdoc cref="SetText(WordprocessingDocument, string, string?)"/>
    public static void SetText(OpenXmlElement root, string name, string? value)
    {
        foreach (var field in Fields(root, name).ToList())
        {
            // without this Word shows the text as an empty field's hint
            field.SdtProperties?.GetFirstChild<ShowingPlaceholder>()?.Remove();

            var runs = field.Descendants<Run>().ToList();

            if (runs.Count == 0)
                throw new InvalidDataException($"The field '{name}' has no text to replace.");

            foreach (var run in runs.Skip(1))
                run.Remove();

            var properties = runs[0].RunProperties?.CloneNode(true);

            runs[0].RemoveAllChildren();

            if (properties is not null)
                runs[0].AppendChild(properties);

            runs[0].AppendChild(new Text(Clean(value)) { Space = SpaceProcessingModeValues.Preserve });
        }
    }

    /// <summary>
    /// Repeats the table row that holds the field <paramref name="name"/>, and returns the rows to be filled; with a count of
    /// zero the row is taken out.
    /// </summary>
    public static List<TableRow> RepeatRow(WordprocessingDocument document, string name, int count)
    {
        var row = Holder<TableRow>(document, name);

        // Word gives every field a number of its own: a copy must not keep it
        foreach (var id in row.Descendants<SdtId>().ToList())
            id.Remove();

        var rows = Enumerable.Range(0, count).Select(_ => (TableRow)row.CloneNode(true)).ToList();

        foreach (var copy in rows)
            row.InsertBeforeSelf(copy);

        row.Remove();

        return rows;
    }

    /// <summary>Takes out the paragraph that holds the field.</summary>
    public static void RemoveParagraph(WordprocessingDocument document, string name) => Holder<Paragraph>(document, name).Remove();

    /// <summary>Takes out the table that holds the field: the innermost one, when tables are nested.</summary>
    public static void RemoveTable(WordprocessingDocument document, string name) => Holder<Table>(document, name).Remove();

    /// <summary>The picture whose drawing has this name in the body, or null.</summary>
    public static Drawing? FindPicture(WordprocessingDocument document, string name) =>
        document.MainDocumentPart!.Document.Descendants<Drawing>().FirstOrDefault(d => d.Descendants<DW.DocProperties>().FirstOrDefault()?.Name?.Value == name);

    private static T Holder<T>(WordprocessingDocument document, string name) where T : OpenXmlElement =>
        Roots(document).SelectMany(r => Fields(r, name)).SelectMany(f => f.Ancestors<T>().Take(1)).FirstOrDefault()
            ?? throw new InvalidDataException($"The document has no {typeof(T).Name} with the field '{name}'.");

    private static IEnumerable<SdtElement> Fields(OpenXmlElement root, string name) =>
        root.Descendants<SdtElement>().Where(s => s.SdtProperties?.GetFirstChild<Tag>()?.Val?.Value == name);

    private static IEnumerable<OpenXmlElement> Roots(WordprocessingDocument document)
    {
        var main = document.MainDocumentPart!;

        return new OpenXmlElement[] { main.Document }
            .Concat(main.HeaderParts.Select(p => p.Header))
            .Concat(main.FooterParts.Select(p => p.Footer));
    }

    /// <summary>On one line, and without the characters XML cannot hold: one pasted in would make the file unreadable.</summary>
    private static string Clean(string? value) =>
        new((value ?? string.Empty).Select(c => char.IsControl(c) ? ' ' : c).Where(XmlConvert.IsXmlChar).ToArray());
}
