using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.TextFormatting;

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;

namespace IRI.Maptor.Presentation.Wpf.Helpers;

/// <summary>The pages of a Word file as drawings, one unit to a point.</summary>
public sealed record WordPages(Size PageSize, IReadOnlyList<DrawingGroup> Pages);

/// <summary>
/// Lays out a Word file (.docx) in pages without Word, right to left too, to show it or to write it with
/// <see cref="DrawingPdfWriter"/>. For letters and forms: paragraphs, styles, tables (nested ones too), pictures, headers, footers
/// and page numbers. Not followed: lists numbered by Word, tab stops, floating shapes, columns, footnotes, several sections, and
/// cells merged downwards (their text stays in the first row). Lines and pages can break at another place than in Word.
/// </summary>
public sealed class WordPageRenderer
{
    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private const double EmuPerPoint = 12700;

    private readonly WordprocessingDocument _document;

    private readonly Func<string, FontFamily> _font;

    private readonly TextFormatter _formatter = TextFormatter.Create(TextFormattingMode.Ideal);

    private readonly Dictionary<string, OpenXmlElement> _styles = new();

    private readonly OpenXmlElement? _paragraphDefaults, _runDefaults;

    private readonly string? _defaultStyle;

    /// <summary>What the texts being read belong to (body, header or footer): its pictures are found through it.</summary>
    private OpenXmlPart _part;

    private int _page, _pageCount;

    private WordPageRenderer(WordprocessingDocument document, Func<string, FontFamily> font)
    {
        _document = document;
        _font = font;
        _part = document.MainDocumentPart!;

        var styles = document.MainDocumentPart!.StyleDefinitionsPart?.Styles;

        foreach (var style in Children(styles, "style"))
        {
            if (Attr(style, "styleId") is not string id)
                continue;

            _styles[id] = style;

            if (Attr(style, "type") == "paragraph" && Attr(style, "default") is "1" or "true")
                _defaultStyle = id;
        }

        var defaults = Child(styles, "docDefaults");
        _paragraphDefaults = Child(Child(defaults, "pPrDefault"), "pPr");
        _runDefaults = Child(Child(defaults, "rPrDefault"), "rPr");
    }

    /// <param name="font">The font for a name in the file; by default the installed one. Use it to give one instead of a missing font.</param>
    public static WordPages Render(byte[] file, Func<string, FontFamily>? font = null)
    {
        using var stream = new MemoryStream(file);
        using var document = WordprocessingDocument.Open(stream, false);

        if (document.MainDocumentPart?.Document?.Body is null)
            throw new InvalidDataException("The file has no text.");

        return new WordPageRenderer(document, font ?? (name => new FontFamily(name))).Render();
    }

    #region Pages

    private WordPages Render()
    {
        var body = _document.MainDocumentPart!.Document.Body!;
        var section = Child(body, "sectPr");

        double pageSetting(string child, string name, double other) => Twips(Attr(Child(section, child), name)) ?? other;

        var size = new Size(pageSetting("pgSz", "w", 595.3), pageSetting("pgSz", "h", 841.9));
        double left = pageSetting("pgMar", "left", 72), width = size.Width - left - pageSetting("pgMar", "right", 72);
        double top = pageSetting("pgMar", "top", 72), bottom = pageSetting("pgMar", "bottom", 72);
        double headerTop = pageSetting("pgMar", "header", 36), footerBottom = pageSetting("pgMar", "footer", 36);
        bool firstDiffers = IsOn(new[] { section }, "titlePg");

        List<Piece> edge(string kind, int page)
        {
            var type = firstDiffers && page == 1 ? "first" : "default";
            var reference = Children(section, kind + "Reference").FirstOrDefault(r => Attr(r, "type") == type);
            var id = reference?.GetAttributes().FirstOrDefault(a => a.LocalName == "id").Value;

            if (id is null)
                return new();

            _part = _document.MainDocumentPart!.GetPartById(id);
            _page = page;

            var pieces = Blocks(_part.RootElement!, width);

            _part = _document.MainDocumentPart!;

            return pieces;
        }

        double topOf(int page) => Math.Max(top, headerTop + edge("header", page).Sum(p => p.Height));
        double bottomOf(int page) => size.Height - Math.Max(bottom, footerBottom + edge("footer", page).Sum(p => p.Height));

        var pages = Fill(Blocks(body, width), topOf, bottomOf);

        _pageCount = pages.Count;

        var drawings = new List<DrawingGroup>();

        for (int i = 0; i < pages.Count; i++)
        {
            var drawing = new DrawingGroup { ClipGeometry = new RectangleGeometry(new Rect(size)) };

            using (var context = drawing.Open())
            {
                context.DrawRectangle(Brushes.White, null, new Rect(size));

                foreach (var (piece, y) in pages[i])
                    piece.Draw(context, left, y);

                Stack(context, edge("header", i + 1), left, headerTop);

                var footer = edge("footer", i + 1);
                Stack(context, footer, left, size.Height - footerBottom - footer.Sum(p => p.Height));
            }

            drawings.Add(drawing);
        }

        return new WordPages(size, drawings);
    }

    /// <summary>Puts the pieces on pages, top to bottom.</summary>
    private static List<List<(Piece Piece, double Y)>> Fill(List<Piece> pieces, Func<int, double> topOf, Func<int, double> bottomOf)
    {
        var pages = new List<List<(Piece, double)>> { new() };
        double y = topOf(1), end = bottomOf(1);

        void turn()
        {
            pages.Add(new());
            y = topOf(pages.Count);
            end = bottomOf(pages.Count);
        }

        for (int i = 0; i < pieces.Count; i++)
        {
            var piece = pieces[i];
            bool isAtTop = pages[^1].Count == 0;

            if (piece.StartsPage && !isAtTop)
            {
                turn();
                isAtTop = true;
            }

            // what must stay together: this piece and those it is tied to
            int last = i;

            while (last < pieces.Count - 1 && pieces[last].KeepsWithNext)
                last++;

            double together = pieces.Skip(i).Take(last - i + 1).Sum(p => p.Height);

            // a hundredth of a point: the heights are sums of fractions
            if (!isAtTop && y + together > end + 0.01 && together <= end - topOf(pages.Count + 1))
            {
                turn();
                isAtTop = true;
            }

            // Word takes the space above the first paragraph of a page only where the page was asked for
            if (isAtTop && pages.Count > 1 && !piece.StartsPage)
                piece.DropSpaceAbove();

            while (y + piece.Height > end + 0.01 && piece.Split(end - y) is var (head, rest))
            {
                pages[^1].Add((head, y));
                turn();
                piece = rest;
            }

            if (y + piece.Height > end + 0.01 && pages[^1].Count > 0)
                turn();

            pages[^1].Add((piece, y));
            y += piece.Height;
        }

        return pages;
    }

    private static void Stack(DrawingContext context, IEnumerable<Piece> pieces, double x, double y)
    {
        foreach (var piece in pieces)
        {
            piece.Draw(context, x, y);
            y += piece.Height;
        }
    }

    /// <summary>A part of a page that is not divided, or knows how to be: a line of text or a table row.</summary>
    private abstract class Piece
    {
        public double Height { get; protected set; }

        public bool KeepsWithNext { get; init; }

        public bool StartsPage { get; init; }

        public abstract void Draw(DrawingContext context, double x, double y);

        /// <summary>The part that fits in the height and the rest, or null.</summary>
        public virtual (Piece Head, Piece Tail)? Split(double height) => null;

        public virtual void DropSpaceAbove() { }
    }

    #endregion

    /// <summary>The paragraphs and tables of a body, header, footer or cell, in pieces.</summary>
    private List<Piece> Blocks(OpenXmlElement holder, double width)
    {
        var pieces = new List<Piece>();
        bool startsPage = false;

        foreach (var block in Flatten(holder))
        {
            if (block.LocalName == "tbl")
            {
                pieces.AddRange(TableRows(block, width));
            }
            else if (block.LocalName == "p")
            {
                pieces.AddRange(Lines(block, width, startsPage));
                startsPage = block.Descendants().Any(e => e.LocalName == "br" && Attr(e, "type") == "page");
            }
        }

        return pieces;
    }

    /// <summary>The children, with what stands in a content control, link or tracked insertion in its place.</summary>
    private static IEnumerable<OpenXmlElement> Flatten(OpenXmlElement holder)
    {
        foreach (var child in holder.ChildElements)
        {
            if (child.LocalName is "sdt" or "sdtContent" or "hyperlink" or "ins" or "smartTag" or "fldSimple")
            {
                foreach (var inner in Flatten(child))
                    yield return inner;
            }
            else
            {
                yield return child;
            }
        }
    }

    #region Paragraphs

    private List<Piece> Lines(OpenXmlElement paragraph, double width, bool startsPage)
    {
        var properties = Child(paragraph, "pPr");
        var styles = StyleChain(Attr(Child(properties, "pStyle"), "val") ?? _defaultStyle).ToList();
        var sources = styles.Select(s => Child(s, "pPr")).Prepend(properties).Append(_paragraphDefaults).ToList();

        bool isRtl = IsOn(sources, "bidi");
        double start = Twips(Find(sources, "ind", "start") ?? Find(sources, "ind", "left")) ?? 0;
        double end = Twips(Find(sources, "ind", "end") ?? Find(sources, "ind", "right")) ?? 0;
        double first = (Twips(Find(sources, "ind", "firstLine")) ?? 0) - (Twips(Find(sources, "ind", "hanging")) ?? 0);

        // in a right-to-left paragraph "left" is its start, which is on the right
        var alignment = Find(sources, "jc", "val") switch
        {
            "center" => TextAlignment.Center,
            "right" or "end" => TextAlignment.Right,
            "both" or "distribute" or "lowKashida" or "mediumKashida" or "highKashida" => TextAlignment.Justify,
            _ => TextAlignment.Left,
        };

        var text = new ParagraphText(this, paragraph, styles.Select(s => Child(s, "rPr")).ToList());
        var formatted = new List<TextLine>();
        TextLineBreak? lineBreak = null;

        for (int index = 0; index < text.Length;)
        {
            double room = Math.Max(1, width - start - end - (index == 0 ? first : 0));
            var line = _formatter.FormatLine(text, index, room, new ParagraphLook(isRtl, alignment, index == 0, text.Default), lineBreak);

            formatted.Add(line);
            lineBreak = line.GetTextLineBreak();
            index += line.Length;
        }

        double? spacing = Twips(Find(sources, "spacing", "line"));
        var rule = Find(sources, "spacing", "lineRule");
        bool keepsNext = IsOn(sources, "keepNext"), keepsLines = IsOn(sources, "keepLines");
        var borders = sources.Select(s => Child(s, "pBdr")).FirstOrDefault(b => b is not null);
        var background = Shade(sources.Select(s => Child(s, "shd")).FirstOrDefault(s => s is not null));

        return formatted.Select((line, i) => (Piece)new LinePiece(line)
        {
            Width = width,
            Left = isRtl ? end : start + (i == 0 ? first : 0),
            LineHeight = rule switch
            {
                "exact" => spacing ?? line.Height,
                "atLeast" => Math.Max(spacing ?? 0, line.Height),

                // Word multiplies the height of the text, not of a picture
                _ => line.Height + (HasPicture(line) ? text.Height : line.Height) * ((spacing ?? 12) / 12 - 1),
            },
            IsExact = rule == "exact",
            Above = i == 0 ? Twips(Find(sources, "spacing", "before")) ?? 0 : 0,
            Below = i == formatted.Count - 1 ? Twips(Find(sources, "spacing", "after")) ?? 0 : 0,
            TopBorder = i == 0 ? Border.Of(Child(borders, "top")) : null,
            BottomBorder = i == formatted.Count - 1 ? Border.Of(Child(borders, "bottom")) : null,
            LeftBorder = Border.Of(Child(borders, "left")),
            RightBorder = Border.Of(Child(borders, "right")),
            Background = background,
            StartsPage = i == 0 && (startsPage || IsOn(sources, "pageBreakBefore")),

            // never one line alone at the foot or the head of a page
            KeepsWithNext = i == formatted.Count - 1 ? keepsNext : keepsLines || keepsNext || i == 0 || i == formatted.Count - 2,
        }.Measured()).ToList();
    }

    private static bool HasPicture(TextLine line) => line.GetTextRunSpans().Any(s => s.Value is PictureRun);

    private sealed class LinePiece : Piece
    {
        private readonly TextLine _line;

        public LinePiece(TextLine line) => _line = line;

        public double Width { get; init; }

        /// <summary>Of the room of the line, from the paragraph's left edge.</summary>
        public double Left { get; init; }

        public double LineHeight { get; init; }

        public bool IsExact { get; init; }

        public double Above { get; set; }

        public double Below { get; init; }

        public Border? TopBorder { get; init; }

        public Border? BottomBorder { get; init; }

        public Border? LeftBorder { get; init; }

        public Border? RightBorder { get; init; }

        public Brush? Background { get; init; }

        public LinePiece Measured()
        {
            Height = Above + (TopBorder?.Room ?? 0) + LineHeight + (BottomBorder?.Room ?? 0) + Below;

            return this;
        }

        public override void DropSpaceAbove()
        {
            Above = 0;
            Measured();
        }

        public override void Draw(DrawingContext context, double x, double y)
        {
            double top = y + Above, textTop = top + (TopBorder?.Room ?? 0), bottom = y + Height - Below;

            if (Background is not null)
                context.DrawRectangle(Background, null, new Rect(x, top, Width, bottom - top));

            TopBorder?.DrawAcross(context, x, x + Width, top + TopBorder.Width / 2);
            BottomBorder?.DrawAcross(context, x, x + Width, bottom - BottomBorder.Width / 2);
            // Word draws these along the space above and below too
            LeftBorder?.DrawDown(context, x - LeftBorder.Space - LeftBorder.Width / 2, y, y + Height);
            RightBorder?.DrawDown(context, x + Width + RightBorder.Space + RightBorder.Width / 2, y, y + Height);

            // what an exact height adds or takes is shared between above and below the text
            double offset = IsExact ? (LineHeight - _line.Height) / 2 : 0;

            _line.Draw(context, new Point(x + Left, textTop + offset), InvertAxes.None);
        }
    }

    /// <summary>The characters of a paragraph with their fonts, as WPF's line breaker asks for them.</summary>
    private sealed class ParagraphText : TextSource
    {
        private const char LeftToRightMark = (char)0x200E;

        private readonly List<(int Start, TextRun Run, string? Text)> _runs = new();

        public ParagraphText(WordPageRenderer owner, OpenXmlElement paragraph, List<OpenXmlElement?> paragraphStyles)
        {
            Default = owner.Look(paragraphStyles.Append(owner._runDefaults).ToList(), string.Empty);

            // a field: begin, its code, separate, its last result, end
            string code = string.Empty;
            bool isCode = false, isReplaced = false;

            foreach (var run in Flatten(paragraph).Where(e => e.LocalName == "r"))
            {
                var properties = Child(run, "rPr");
                var sources = owner.StyleChain(Attr(Child(properties, "rStyle"), "val")).Select(s => Child(s, "rPr"))
                    .Prepend(properties).Concat(paragraphStyles).Append(owner._runDefaults).ToList();

                if (IsOn(sources, "vanish"))
                    continue;

                foreach (var part in run.ChildElements)
                {
                    switch (part.LocalName)
                    {
                        case "fldChar":
                            var kind = Attr(part, "fldCharType");
                            isCode = kind == "begin";

                            if (isCode)
                                code = string.Empty;

                            if (kind == "separate" && owner.FieldValue(code) is string value)
                            {
                                Add(owner, sources, value);
                                isReplaced = true;
                            }

                            if (kind == "end")
                                isReplaced = false;
                            break;

                        case "instrText":
                            code += part.InnerText;
                            break;

                        case "t" when !isCode && !isReplaced:
                            Add(owner, sources, part.InnerText);
                            break;

                        case "tab":
                            Add(owner, sources, "\t");
                            break;

                        case "noBreakHyphen":
                            Add(owner, sources, ((char)0x2011).ToString());
                            break;

                        case "br" when Attr(part, "type") is null or "textWrapping":
                            _runs.Add((Length, new TextEndOfLine(1), null));
                            Length++;
                            break;

                        case "drawing":
                            if (owner.Picture(part) is { } picture)
                            {
                                _runs.Add((Length, new PictureRun(picture.Image, picture.Size, Default), null));
                                Length++;
                            }

                            break;
                    }
                }
            }

            _runs.Add((Length, new TextEndOfParagraph(1, Default), null));
            Length++;
        }

        public int Length { get; private set; }

        public TextRunProperties Default { get; }

        /// <summary>Of a line in the paragraph's own font.</summary>
        public double Height => Default.Typeface.FontFamily.LineSpacing * Default.FontRenderingEmSize;

        private void Add(WordPageRenderer owner, List<OpenXmlElement?> sources, string text)
        {
            if (text.Length == 0)
                return;

            // Word reads a run by its own direction: without the marks the minus of "-8.5" would go to its right
            if (!IsOn(sources, "rtl") && text.Any(char.IsAsciiLetterOrDigit))
                text = LeftToRightMark + text + LeftToRightMark;

            _runs.Add((Length, new TextCharacters(text, owner.Look(sources, text)), text));
            Length += text.Length;
        }

        public override TextRun GetTextRun(int index)
        {
            var (start, run, text) = _runs.FindLast(r => r.Start <= index);

            return text is null || index == start ? run : new TextCharacters(text, index - start, text.Length - (index - start), run.Properties);
        }

        public override TextSpan<CultureSpecificCharacterBufferRange> GetPrecedingText(int limit)
            => new(0, new CultureSpecificCharacterBufferRange(CultureInfo.InvariantCulture, CharacterBufferRange.Empty));

        public override int GetTextEffectCharacterIndexFromTextSourceCharacterIndex(int index) => index;
    }

    private string? FieldValue(string code) => code.Trim().Split(' ')[0].ToUpperInvariant() switch
    {
        "PAGE" when _page > 0 => _page.ToString(CultureInfo.InvariantCulture),
        "NUMPAGES" when _pageCount > 0 => _pageCount.ToString(CultureInfo.InvariantCulture),
        _ => null,
    };

    private RunLook Look(List<OpenXmlElement?> sources, string text)
    {
        // Word keeps a second font, size and weight for right-to-left text
        bool isComplex = IsOn(sources, "rtl") || text.Any(c => (int)c is >= 0x0590 and < 0x06F0 or > 0x06F9 and <= 0x08FF or >= 0xFB1D and <= 0xFEFC);

        var name = Find(sources, "rFonts", isComplex ? "cs" : "ascii") ?? Find(sources, "rFonts", isComplex ? "ascii" : "cs") ?? "Arial";
        double size = Number(Find(sources, isComplex ? "szCs" : "sz", "val")) / 2 ?? 10;
        var weight = IsOn(sources, isComplex ? "bCs" : "b") ? FontWeights.Bold : FontWeights.Normal;
        var style = IsOn(sources, isComplex ? "iCs" : "i") ? FontStyles.Italic : FontStyles.Normal;
        bool isUnderlined = Find(sources, "u", "val") is string u && u != "none";

        return new RunLook(new Typeface(_font(name), style, weight, FontStretches.Normal), size, Paint(Find(sources, "color", "val")) ?? Brushes.Black, isUnderlined);
    }

    private sealed class RunLook(Typeface typeface, double size, Brush color, bool isUnderlined) : TextRunProperties
    {
        public override Typeface Typeface => typeface;
        public override double FontRenderingEmSize => size;
        public override double FontHintingEmSize => size;
        public override TextDecorationCollection? TextDecorations => isUnderlined ? System.Windows.TextDecorations.Underline : null;
        public override Brush ForegroundBrush => color;
        public override Brush? BackgroundBrush => null;
        public override CultureInfo CultureInfo => CultureInfo.InvariantCulture;
        public override TextEffectCollection? TextEffects => null;
    }

    private sealed class ParagraphLook(bool isRtl, TextAlignment alignment, bool isFirst, TextRunProperties text) : TextParagraphProperties
    {
        public override FlowDirection FlowDirection => isRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        public override TextAlignment TextAlignment => alignment;
        public override double LineHeight => 0;
        public override bool FirstLineInParagraph => isFirst;
        public override TextRunProperties DefaultTextRunProperties => text;
        public override TextWrapping TextWrapping => TextWrapping.Wrap;
        public override TextMarkerProperties? TextMarkerProperties => null;
        public override double Indent => 0;
    }

    private sealed class PictureRun(BitmapSource image, Size size, TextRunProperties properties) : TextEmbeddedObject
    {
        public override CharacterBufferReference CharacterBufferReference => new(" ", 0);
        public override int Length => 1;
        public override TextRunProperties Properties => properties;
        public override LineBreakCondition BreakBefore => LineBreakCondition.BreakPossible;
        public override LineBreakCondition BreakAfter => LineBreakCondition.BreakPossible;
        public override bool HasFixedSize => true;

        public override TextEmbeddedObjectMetrics Format(double remainingParagraphWidth) => new(size.Width, size.Height, size.Height);

        public override Rect ComputeBoundingBox(bool rightToLeft, bool sideways) => new(rightToLeft ? -size.Width : 0, -size.Height, size.Width, size.Height);

        public override void Draw(DrawingContext context, Point origin, bool rightToLeft, bool sideways)
            => context.DrawImage(image, new Rect(origin.X - (rightToLeft ? size.Width : 0), origin.Y - size.Height, size.Width, size.Height));
    }

    private (BitmapSource Image, Size Size)? Picture(OpenXmlElement drawing)
    {
        var extent = drawing.Descendants().FirstOrDefault(e => e.LocalName == "extent");
        var id = drawing.Descendants().FirstOrDefault(e => e.LocalName == "blip")?.GetAttributes().FirstOrDefault(a => a.LocalName == "embed").Value;

        if (extent is null || id is null || _part.GetPartById(id) is not ImagePart part)
            return null;

        double side(string name) => double.Parse(extent.GetAttributes().First(a => a.LocalName == name).Value!, CultureInfo.InvariantCulture) / EmuPerPoint;

        // a stream of the zip cannot be sought in, and WPF would go on reading it later
        using var picture = new MemoryStream();

        using (var stream = part.GetStream(FileMode.Open, FileAccess.Read))
            stream.CopyTo(picture);

        picture.Position = 0;

        var image = BitmapFrame.Create(picture, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        image.Freeze();

        return (image, new Size(side("cx"), side("cy")));
    }

    #endregion

    #region Tables

    private IEnumerable<Piece> TableRows(OpenXmlElement table, double width)
    {
        var own = Child(table, "tblPr");
        var sources = StyleChain(Attr(Child(own, "tblStyle"), "val")).Select(s => Child(s, "tblPr")).Prepend(own).ToList();

        var columns = Children(Child(table, "tblGrid"), "gridCol").Select(c => Twips(Attr(c, "w")) ?? 0).ToList();
        var rows = Flatten(table).Where(e => e.LocalName == "tr").ToList();
        bool isRtl = IsOn(sources, "bidiVisual");
        double total = columns.Sum(), indent = Twips(Find(sources, "tblInd", "w")) ?? 0;

        double left = Find(sources, "jc", "val") switch
        {
            "center" => (width - total) / 2,
            "right" or "end" => isRtl ? 0 : width - total,
            _ => isRtl ? width - total - indent : indent,
        };

        var borders = sources.Select(s => Child(s, "tblBorders")).FirstOrDefault(b => b is not null);
        var margins = sources.Select(s => Child(s, "tblCellMar")).FirstOrDefault(b => b is not null);

        for (int r = 0; r < rows.Count; r++)
        {
            var properties = Child(rows[r], "trPr");
            var cells = new List<Cell>();
            int column = 0;

            foreach (var element in Flatten(rows[r]).Where(e => e.LocalName == "tc"))
            {
                var look = Child(element, "tcPr");
                int span = (int)(Number(Attr(Child(look, "gridSpan"), "val")) ?? 1);
                double cellWidth = columns.Skip(column).Take(span).Sum(), before = columns.Take(column).Sum();

                double margin(string side, string sameSide, double other)
                    => Twips(Attr(Side(Child(look, "tcMar"), side, sameSide), "w")) ?? Twips(Attr(Side(margins, side, sameSide), "w")) ?? other;

                Border? border(string side, string sameSide, bool isOuter, string inner)
                    => Side(Child(look, "tcBorders"), side, sameSide) is { } own ? Border.Of(own) : Border.Of(isOuter ? Side(borders, side, sameSide) : Child(borders, inner));

                // in a right-to-left table "left" is the start of the row, which is on the right
                double start = margin("start", "left", 5.4), end = margin("end", "right", 5.4);
                var startBorder = border("start", "left", column == 0, "insideV");
                var endBorder = border("end", "right", column + span >= columns.Count, "insideV");

                cells.Add(new Cell
                {
                    X = left + (isRtl ? total - before - cellWidth : before),
                    Width = cellWidth,
                    Padding = new Thickness(isRtl ? end : start, margin("top", "top", 0), isRtl ? start : end, margin("bottom", "bottom", 0)),
                    Left = isRtl ? endBorder : startBorder,
                    Right = isRtl ? startBorder : endBorder,
                    Top = border("top", "top", r == 0, "insideH"),
                    Bottom = border("bottom", "bottom", r == rows.Count - 1, "insideH"),
                    Background = Shade(Child(look, "shd")),
                    Align = Attr(Child(look, "vAlign"), "val"),
                    Pieces = Blocks(element, Math.Max(1, cellWidth - start - end)),
                });

                column += span;
            }

            var height = Child(properties, "trHeight");

            yield return new RowPiece(cells, Twips(Attr(height, "val")) ?? 0, Attr(height, "hRule") == "exact")
            {
                StartsPage = cells.FirstOrDefault()?.Pieces.FirstOrDefault()?.StartsPage ?? false,

                // as in Word: a row stays with the next one when its first paragraph does
                KeepsWithNext = r < rows.Count - 1 && KeepsNext(rows[r]),
            };
        }
    }

    private bool KeepsNext(OpenXmlElement row)
    {
        var paragraph = row.Descendants().FirstOrDefault(e => e.LocalName == "p");
        var properties = Child(paragraph, "pPr");

        return IsOn(StyleChain(Attr(Child(properties, "pStyle"), "val") ?? _defaultStyle).Select(s => Child(s, "pPr")).Prepend(properties).ToList(), "keepNext");
    }

    private static OpenXmlElement? Side(OpenXmlElement? holder, string name, string sameName) => Child(holder, name) ?? Child(holder, sameName);

    private sealed record Cell
    {
        public double X { get; init; }

        public double Width { get; init; }

        public Thickness Padding { get; init; }

        public Border? Left { get; init; }

        public Border? Right { get; init; }

        public Border? Top { get; init; }

        public Border? Bottom { get; init; }

        public Brush? Background { get; init; }

        public string? Align { get; init; }

        public required List<Piece> Pieces { get; init; }

        public double ContentHeight => Pieces.Sum(p => p.Height);
    }

    private sealed class RowPiece : Piece
    {
        private readonly List<Cell> _cells;

        public RowPiece(List<Cell> cells, double height, bool isExact)
        {
            _cells = cells;

            double needed = cells.Select(c => c.ContentHeight + c.Padding.Top + c.Padding.Bottom + (c.Top?.Width ?? 0)).DefaultIfEmpty().Max();

            Height = isExact ? height : Math.Max(height, needed);
        }

        /// <summary>Between the lines of its cells; asked only for a row that is higher than what is left of the page.</summary>
        public override (Piece Head, Piece Tail)? Split(double height)
        {
            var heads = new List<Cell>();
            var rests = new List<Cell>();
            bool hasHead = false;

            foreach (var cell in _cells)
            {
                double room = height - cell.Padding.Top - cell.Padding.Bottom;
                int count = 0;

                for (double used = 0; count < cell.Pieces.Count && (used += cell.Pieces[count].Height) <= room;)
                    count++;

                hasHead |= count > 0;

                heads.Add(cell with { Pieces = cell.Pieces.Take(count).ToList(), Align = null });
                rests.Add(cell with { Pieces = cell.Pieces.Skip(count).ToList(), Align = null });
            }

            return hasHead && rests.Any(c => c.Pieces.Count > 0) ? (new RowPiece(heads, 0, false), new RowPiece(rests, 0, false)) : null;
        }

        public override void Draw(DrawingContext context, double x, double y)
        {
            foreach (var cell in _cells.Where(c => c.Background is not null))
                context.DrawRectangle(cell.Background, null, new Rect(x + cell.X, y, cell.Width, Height));

            foreach (var cell in _cells)
            {
                double spare = Height - cell.Padding.Top - cell.Padding.Bottom - cell.ContentHeight;
                double offset = spare <= 0 ? 0 : cell.Align switch { "center" => spare / 2, "bottom" => spare, _ => 0 };

                Stack(context, cell.Pieces, x + cell.X + cell.Padding.Left, y + cell.Padding.Top + offset);
            }

            foreach (var cell in _cells)
            {
                double left = x + cell.X, right = left + cell.Width, bottom = y + Height;

                cell.Top?.DrawAcross(context, left, right, y);
                cell.Bottom?.DrawAcross(context, left, right, bottom);
                cell.Left?.DrawDown(context, left, y, bottom);
                cell.Right?.DrawDown(context, right, y, bottom);
            }
        }
    }

    #endregion

    #region Reading the file

    private sealed record Border(double Width, double Space, Brush Color)
    {
        public double Room => Width + Space;

        public static Border? Of(OpenXmlElement? element)
        {
            if (element is null || Attr(element, "val") is null or "nil" or "none")
                return null;

            return new Border((Number(Attr(element, "sz")) ?? 4) / 8, Number(Attr(element, "space")) ?? 0, Paint(Attr(element, "color")) ?? Brushes.Black);
        }

        public void DrawAcross(DrawingContext context, double left, double right, double y) => context.DrawRectangle(Color, null, new Rect(left, y - Width / 2, Math.Max(0, right - left), Width));

        public void DrawDown(DrawingContext context, double x, double top, double bottom) => context.DrawRectangle(Color, null, new Rect(x - Width / 2, top, Width, Math.Max(0, bottom - top)));
    }

    /// <summary>The style and those it is based on, nearest first.</summary>
    private IEnumerable<OpenXmlElement> StyleChain(string? id)
    {
        for (int depth = 0; depth < 20 && id is not null && _styles.TryGetValue(id, out var style); depth++)
        {
            yield return style;
            id = Attr(Child(style, "basedOn"), "val");
        }
    }

    private static OpenXmlElement? Child(OpenXmlElement? element, string name) => element?.ChildElements.FirstOrDefault(c => c.LocalName == name && c.NamespaceUri == W);

    private static IEnumerable<OpenXmlElement> Children(OpenXmlElement? element, string name) => element?.ChildElements.Where(c => c.LocalName == name) ?? Enumerable.Empty<OpenXmlElement>();

    private static string? Attr(OpenXmlElement? element, string name) => element?.GetAttributes().FirstOrDefault(a => a.LocalName == name && a.NamespaceUri == W).Value;

    /// <summary>The attribute from the nearest source that has it.</summary>
    private static string? Find(IEnumerable<OpenXmlElement?> sources, string child, string attribute) => sources.Select(s => Attr(Child(s, child), attribute)).FirstOrDefault(v => v is not null);

    /// <summary>A switch such as bold: there without a value means on.</summary>
    private static bool IsOn(IEnumerable<OpenXmlElement?> sources, string child)
        => sources.Select(s => Child(s, child)).FirstOrDefault(e => e is not null) is { } element && Attr(element, "val") is not ("0" or "false" or "off");

    private static double? Number(string? value) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static double? Twips(string? value) => Number(value) / 20;

    private static Brush? Shade(OpenXmlElement? shade) => Paint(Attr(shade, "fill"));

    /// <summary>A colour written RRGGBB; null for none and "auto".</summary>
    private static Brush? Paint(string? color)
    {
        if (color is not { Length: 6 } || !int.TryParse(color, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
            return null;

        var brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
        brush.Freeze();

        return brush;
    }

    #endregion
}
