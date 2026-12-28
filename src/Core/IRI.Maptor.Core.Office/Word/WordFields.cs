using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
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
    private const string RightToLeft = @"\p{IsHebrew}\p{IsArabic}\p{IsArabicPresentationForms-A}\p{IsArabicPresentationForms-B}";

    /// <summary>From a left-to-right letter to the last such letter or digit before right-to-left text.</summary>
    private static readonly Regex LeftToRightPart = new(
        @"[\p{L}-[" + RightToLeft + "]]([^" + RightToLeft + @"]*[\p{L}\p{Nd}-[" + RightToLeft + "]])?");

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

            var format = runs[0].RunProperties;

            foreach (var (text, isRightToLeft) in Parts(Clean(value)))
            {
                var run = new Run();

                if (format is not null)
                    run.RunProperties = (RunProperties)format.CloneNode(true);

                if (isRightToLeft is bool rtl)
                    (run.RunProperties ??= new RunProperties()).RightToLeftText = rtl ? new RightToLeftText() : null;

                run.AppendChild(new Text(text) { Space = SpaceProcessingModeValues.Preserve });

                runs[0].InsertBeforeSelf(run);
            }

            runs[0].Remove();
        }
    }

    /// <summary>
    /// Word lays out a run in one direction, so text that mixes both (a Latin number in a Persian sentence) needs a run for
    /// each part, or its parts come in the wrong order. Other text is one part in the field's own direction (null).
    /// </summary>
    private static List<(string Text, bool? IsRightToLeft)> Parts(string text)
    {
        var parts = new List<(string, bool?)>();

        if (Regex.IsMatch(text, $"[{RightToLeft}]"))
        {
            int start = 0;

            foreach (Match match in LeftToRightPart.Matches(text))
            {
                if (match.Index > start)
                    parts.Add((text[start..match.Index], true));

                parts.Add((match.Value, false));
                start = match.Index + match.Length;
            }

            if (start > 0 && start < text.Length)
                parts.Add((text[start..], true));
        }

        return parts.Count > 0 ? parts : new List<(string, bool?)> { (text, null) };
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
