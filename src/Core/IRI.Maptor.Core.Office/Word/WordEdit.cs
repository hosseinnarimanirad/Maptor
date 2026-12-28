using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;

using IRI.Maptor.Core.Common.Helpers;

namespace IRI.Maptor.Core.Office.Word;

/// <summary>
/// Small edits on a Word document made from a form: cells, rows, columns and pictures. A form marks the values to fill
/// as highlighted example runs ("Anna", "1500", an example picture), so a value replaces those runs and keeps their
/// formatting without the highlight.
/// </summary>
public static class WordEdit
{
    private const double EmuPerPoint = 12700;

    public static List<TableRow> Rows(Table table) => table.Elements<TableRow>().ToList();

    public static List<TableCell> Cells(TableRow row) => row.Elements<TableCell>().ToList();

    private static bool HasDrawing(Run run) => run.Descendants<Drawing>().Any();

    /// <summary>The form's example values inside <paramref name="element"/>: highlighted runs without a picture.</summary>
    public static List<Run> ExampleRuns(OpenXmlElement element) =>
        element.Descendants<Run>().Where(r => r.RunProperties?.Highlight is not null && !HasDrawing(r)).ToList();

    /// <summary>A copy of <paramref name="run"/>'s formatting without the highlight; null when it has none.</summary>
    public static RunProperties? PlainProperties(Run? run)
    {
        if (run?.RunProperties is null)
            return null;

        var properties = (RunProperties)run.RunProperties.CloneNode(true);

        properties.Highlight = null;

        return properties;
    }

    /// <summary>A copy of <paramref name="properties"/> (or new ones) at <paramref name="sizePt"/>, null to keep the size.</summary>
    public static RunProperties WithSize(RunProperties? properties, double? sizePt)
    {
        var copy = properties is null ? new RunProperties() : (RunProperties)properties.CloneNode(true);

        if (sizePt is { } size)
        {
            string halfPoints = Math.Max(2, (int)Math.Round(size * 2)).ToString(System.Globalization.CultureInfo.InvariantCulture);

            copy.FontSize = new FontSize { Val = halfPoints };
            copy.FontSizeComplexScript = new FontSizeComplexScript { Val = halfPoints };
        }

        return copy;
    }

    public static Run NewRun(string text, RunProperties? properties)
    {
        var run = new Run();

        if (properties is not null)
            run.Append(properties.CloneNode(true));

        run.Append(new Text(text) { Space = SpaceProcessingModeValues.Preserve });

        return run;
    }

    /// <summary>
    /// Fills a cell: the value takes the place of the cell's example runs, or follows its label (after a space); an
    /// empty value only removes the examples, so the label stays alone as on the blank form.
    /// </summary>
    /// <param name="fallback">Formatting for a cell with no example and no text of its own (an empty value cell).</param>
    public static void SetValue(TableCell cell, string? value, RunProperties? fallback = null)
    {
        var examples = ExampleRuns(cell);

        var properties = PlainProperties(examples.FirstOrDefault())
            ?? (fallback?.CloneNode(true) as RunProperties)
            ?? PlainProperties(cell.Descendants<Run>().LastOrDefault(r => r.Descendants<Text>().Any()));

        bool hasValue = !string.IsNullOrWhiteSpace(value);

        if (examples.Count > 0)
        {
            if (hasValue)
                examples[0].InsertBeforeSelf(NewRun(value!.Trim(), properties));

            examples.ForEach(r => r.Remove());

            return;
        }

        if (!hasValue)
            return;

        var paragraph = cell.Elements<Paragraph>().FirstOrDefault(p => p.Descendants<Text>().Any())
            ?? cell.Elements<Paragraph>().FirstOrDefault()
            ?? cell.AppendChild(new Paragraph());

        string existing = string.Concat(paragraph.Descendants<Text>().Select(t => t.Text));

        string text = existing.Length > 0 && !char.IsWhiteSpace(existing[^1]) ? " " + value!.Trim() : value!.Trim();

        paragraph.Append(NewRun(text, properties));
    }

    /// <summary>Replaces a paragraph's runs by one run of <paramref name="text"/> in its first run's formatting (none when empty).</summary>
    public static void SetParagraphText(Paragraph paragraph, string? text)
    {
        var runs = paragraph.Elements<Run>().ToList();

        var properties = PlainProperties(runs.FirstOrDefault(r => r.Descendants<Text>().Any()));

        if (!string.IsNullOrWhiteSpace(text))
        {
            if (runs.Count > 0)
                runs[0].InsertBeforeSelf(NewRun(text!, properties));
            else
                paragraph.Append(NewRun(text!, properties));
        }

        runs.ForEach(r => r.Remove());
    }

    /// <summary>Gives a row a fixed (or minimum) height in points.</summary>
    public static void SetHeight(TableRow row, double heightPt, bool exact)
    {
        var properties = row.TableRowProperties ?? row.PrependChild(new TableRowProperties());

        var height = properties.Elements<TableRowHeight>().FirstOrDefault();

        if (height is null)
        {
            height = new TableRowHeight();

            // trHeight follows cnfStyle … cantSplit in the schema; the forms' rows carry only these few
            var before = properties.ChildElements.LastOrDefault(e => e is ConditionalFormatStyle or GridBefore or GridAfter or WidthBeforeTableRow or WidthAfterTableRow or CantSplit);

            if (before is null)
                properties.PrependChild(height);
            else
                before.InsertAfterSelf(height);
        }

        height.Val = (UInt32Value)(uint)Math.Max(1, Math.Round(heightPt * 20));
        height.HeightType = exact ? HeightRuleValues.Exact : HeightRuleValues.AtLeast;
    }

    /// <summary>Sets a cell's width (twips) and, when given, how many grid columns it spans.</summary>
    public static void SetWidth(TableCell cell, double twips, int? gridSpan = null)
    {
        var properties = cell.TableCellProperties ?? cell.PrependChild(new TableCellProperties());

        properties.TableCellWidth = new TableCellWidth { Width = ((int)Math.Round(twips)).ToString(System.Globalization.CultureInfo.InvariantCulture), Type = TableWidthUnitValues.Dxa };

        if (gridSpan is { } span)
            properties.GridSpan = span > 1 ? new GridSpan { Val = span } : null;
    }

    /// <summary>Replaces the table's grid columns (twips, in the table's own order).</summary>
    public static void SetGrid(Table table, IEnumerable<double> widths)
    {
        var grid = table.GetFirstChild<TableGrid>() ?? throw new InvalidDataException("The table has no column grid.");

        grid.RemoveAllChildren<GridColumn>();

        foreach (var width in widths)
            grid.Append(new GridColumn { Width = ((int)Math.Round(width)).ToString(System.Globalization.CultureInfo.InvariantCulture) });
    }

    /// <summary>
    /// Puts <paramref name="png"/> in place of the picture in <paramref name="container"/> (the form's example) at
    /// <paramref name="widthPt"/> × <paramref name="heightPt"/>, and takes the example's highlight off.
    /// </summary>
    public static void ReplacePicture(MainDocumentPart main, OpenXmlElement container, byte[] png, double widthPt, double heightPt)
    {
        var drawing = container.Descendants<Drawing>().FirstOrDefault() ?? throw new InvalidDataException("The document has no picture to replace here.");

        var blip = drawing.Descendants<A.Blip>().First();

        var part = (ImagePart)main.GetPartById(blip.Embed!.Value!);

        using (var stream = new MemoryStream(png))
            part.FeedData(stream);

        ShowWhole(drawing, (long)Math.Round(widthPt * EmuPerPoint), (long)Math.Round(heightPt * EmuPerPoint));

        foreach (var run in container.Descendants<Run>().Where(HasDrawing))
        {
            if (run.RunProperties is { } properties)
                properties.Highlight = null;
        }
    }

    /// <summary>The pictures (not the drawn shapes) inside <paramref name="element"/>, in document order.</summary>
    public static List<Drawing> Pictures(OpenXmlElement element) =>
        element.Descendants<Drawing>().Where(d => d.Descendants<A.Blip>().Any()).ToList();

    /// <summary>
    /// Puts <paramref name="image"/> (a PNG or JPEG file) in place of <paramref name="drawing"/>'s picture, whole and as large as fits the
    /// room the form gives that picture, its proportions kept.
    /// </summary>
    /// <exception cref="ArgumentException">The bytes are neither a PNG nor a JPEG.</exception>
    public static void ReplacePictureInItsBox(MainDocumentPart main, Drawing drawing, byte[] image)
    {
        if (!ImageHeader.TryReadSize(image, out int width, out int height))
            throw new ArgumentException("Not a PNG or JPEG image.", nameof(image));

        var blip = drawing.Descendants<A.Blip>().First();

        string oldId = blip.Embed!.Value!;

        // a part of the picture's own type (the form's part is a PNG)
        var part = main.AddImagePart(ImageHeader.IsPng(image) ? ImagePartType.Png : ImagePartType.Jpeg);

        using (var stream = new MemoryStream(image))
            part.FeedData(stream);

        blip.Embed = main.GetIdOfPart(part);

        if (!main.Document.Descendants<A.Blip>().Any(b => b.Embed?.Value == oldId))
            main.DeletePart(oldId);

        var room = drawing.Descendants<DW.Extent>().First();

        double scale = Math.Min((double)room.Cx!.Value / width, (double)room.Cy!.Value / height);

        ShowWhole(drawing, (long)Math.Round(width * scale), (long)Math.Round(height * scale));
    }

    /// <summary>The picture at this size (EMU), without the crop its predecessor may have had.</summary>
    private static void ShowWhole(Drawing drawing, long cx, long cy)
    {
        foreach (var extent in drawing.Descendants<DW.Extent>())
        {
            extent.Cx = cx;
            extent.Cy = cy;
        }

        foreach (var extent in drawing.Descendants<A.Extents>())
        {
            extent.Cx = cx;
            extent.Cy = cy;
        }

        foreach (var crop in drawing.Descendants<A.SourceRectangle>().ToList())
            crop.Remove();
    }

    /// <summary>Takes out every example run still left (and the highlight of any picture): nothing of the example is printed.</summary>
    public static void RemoveLeftoverExamples(OpenXmlElement body)
    {
        ExampleRuns(body).ForEach(r => r.Remove());

        foreach (var run in body.Descendants<Run>())
        {
            if (run.RunProperties is { Highlight: not null } properties)
                properties.Highlight = null;
        }
    }
}
