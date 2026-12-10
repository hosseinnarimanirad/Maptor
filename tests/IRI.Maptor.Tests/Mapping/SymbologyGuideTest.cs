using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Documents;
using System.Windows.Media.Imaging;

using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The symbology guide (Guides/Symbology*.xaml, opened from the SLD editor): every sample style is read and drawn
/// by the map's renderer, no two figures are the same picture, and the English and Persian pages have the same
/// sections and figures. Set <c>MAPTOR_SYMBOLOGY_FIGURES</c> to a folder to get the figures as images, to look at.
/// </summary>
[Collection(WpfCollection.Name)]
public class SymbologyGuideTest
{
    private const string Source = "/IRI.Maptor.Presentation.Wpf;component/Guides/Symbology";

    private static byte[] Pixels(BitmapSource image)
    {
        var converted = new FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4];

        converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);

        return pixels;
    }

    [Fact]
    public void EverySample_IsDrawn_AndNoTwoLookTheSame() => WpfTestHost.Run(() =>
    {
        var folder = Environment.GetEnvironmentVariable("MAPTOR_SYMBOLOGY_FIGURES");

        var pictures = new Dictionary<SymbologyGuideSample, string>();

        foreach (var sample in Enum.GetValues<SymbologyGuideSample>())
        {
            Assert.True(SymbologyGuideSamples.RuleOf(sample) is not null, $"{sample}: SLD not read");

            var image = SymbologyGuideFigure.Render(sample) as BitmapSource;

            Assert.True(image is not null, $"{sample}: not drawn");

            var pixels = Pixels(image!);

            // something is drawn: some pixel is not transparent
            Assert.True(Enumerable.Range(0, pixels.Length / 4).Any(i => pixels[i * 4 + 3] != 0), $"{sample}: empty picture");

            // the samples with a label differ in the label, which is drawn over the picture
            if (SymbologyGuideSamples.LabelOf(sample) is null)
                pictures[sample] = Convert.ToBase64String(pixels);

            if (!string.IsNullOrWhiteSpace(folder))
            {
                Directory.CreateDirectory(folder);

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));

                using var stream = File.Create(Path.Combine(folder, $"{sample}.png"));
                encoder.Save(stream);
            }
        }

        Assert.Equal(pictures.Count, pictures.Values.Distinct().Count());
    });

    private static FlowDocument Load(string culture)
    {
        var document = GuideWindow.LoadDocument(Source, new CultureInfo(culture));

        Assert.True(document is not null, $"no page for {culture}");

        return document!;
    }

    private static IEnumerable<SymbologyGuideSample> Figures(IEnumerable<Block> blocks)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case BlockUIContainer { Child: SymbologyGuideFigure figure }:
                    yield return figure.Sample;
                    break;

                case Section section:
                    foreach (var sample in Figures(section.Blocks))
                        yield return sample;
                    break;

                case Table table:
                    foreach (var sample in table.RowGroups.SelectMany(g => g.Rows).SelectMany(r => r.Cells).SelectMany(c => Figures(c.Blocks)))
                        yield return sample;
                    break;
            }
        }
    }

    [Fact]
    public void BothPages_HaveTheSameSectionsAndFigures_AndEverySampleIsShown() => WpfTestHost.Run(() =>
    {
        WpfTestHost.EnsureMahAppsResources();

        var english = Load("en-US");
        var persian = Load("fa-IR");

        Assert.Equal(System.Windows.FlowDirection.RightToLeft, persian.FlowDirection);

        var englishSections = GuideSections.Find(english);
        var persianSections = GuideSections.Find(persian);

        Assert.True(englishSections.Count >= 2);
        Assert.Equal(englishSections.Count, persianSections.Count);

        // the Persian page is its own text
        Assert.All(persianSections, s => Assert.Contains(s.Title, ch => ch >= 0x0600 && ch <= 0x06FF));

        // the lamps of the editor open a section by its heading's name: the same names in both pages, and one for
        // every kind of symbol (SymbolizerType), the filter and scale tab, the rule generator and the styles panel
        var keys = englishSections.Select(s => s.Heading!.Name).ToList();

        Assert.Equal(keys, persianSections.Select(s => s.Heading!.Name));

        foreach (var key in new[] { "Point", "Line", "Polygon", "Text", "Raster", "FilterScale", "Generator", "Styles" })
        {
            Assert.True(GuideSections.IndexOf(englishSections, key) > 0, $"no section named {key}");
            Assert.Equal(GuideSections.IndexOf(englishSections, key), GuideSections.IndexOf(persianSections, key.ToLowerInvariant()));
        }

        Assert.Equal(-1, GuideSections.IndexOf(englishSections, "NoSuchSection"));
        Assert.Equal(-1, GuideSections.IndexOf(englishSections, null));

        // the tips beside single settings open a subheading of the Lines section by its name, in both pages
        var line = GuideSections.IndexOf(englishSections, "Line");

        foreach (var key in new[] { "LinePattern", "LineEnds", "LineTwoSymbols" })
        {
            Assert.Equal(line, GuideSections.IndexOf(english, englishSections, key));
            Assert.Equal(line, GuideSections.IndexOf(persian, persianSections, key));
        }

        var englishFigures = Figures(english.Blocks).ToList();

        Assert.Equal(englishFigures, Figures(persian.Blocks).ToList());

        // each sample once: none forgotten, none repeated; the tip-only ones are not on the page
        Assert.Equal(Enum.GetValues<SymbologyGuideSample>().Except(SymbologyGuideSamples.TipOnly).OrderBy(s => s), englishFigures.OrderBy(s => s));
    });

    [Fact]
    public void Pages_CanBeRendered() => WpfTestHost.Run(() =>
    {
        var folder = Environment.GetEnvironmentVariable("MAPTOR_SYMBOLOGY_FIGURES");

        if (string.IsNullOrWhiteSpace(folder))
            return;

        WpfTestHost.EnsureMahAppsResources();

        foreach (var culture in new[] { "en-US", "fa-IR" })
        {
            var document = Load(culture);

            document.PageWidth = 780;
            document.PageHeight = 1100;
            document.PagePadding = new System.Windows.Thickness(28);
            document.ColumnWidth = double.PositiveInfinity;
            document.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
            document.FontSize = 14;

            var paginator = ((IDocumentPaginatorSource)document).DocumentPaginator;
            paginator.ComputePageCount();

            Directory.CreateDirectory(folder);

            for (int i = 0; i < paginator.PageCount; i++)
            {
                var host = new System.Windows.Media.DrawingVisual();

                using (var dc = host.RenderOpen())
                {
                    dc.DrawRectangle(System.Windows.Media.Brushes.White, null, new System.Windows.Rect(0, 0, 780, 1100));
                    dc.DrawRectangle(new System.Windows.Media.VisualBrush(paginator.GetPage(i).Visual) { Stretch = System.Windows.Media.Stretch.None, AlignmentX = System.Windows.Media.AlignmentX.Left, AlignmentY = System.Windows.Media.AlignmentY.Top }, null, new System.Windows.Rect(0, 0, 780, 1100));
                }

                var bitmap = new RenderTargetBitmap(780, 1100, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                bitmap.Render(host);

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));

                using var stream = File.Create(Path.Combine(folder, $"page-{culture}-{i + 1:00}.png"));
                encoder.Save(stream);
            }
        }
    });
}
