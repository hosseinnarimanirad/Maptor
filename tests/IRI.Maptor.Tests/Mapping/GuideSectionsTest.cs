using System.Linq;
using System.Windows;
using System.Windows.Documents;

using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// GuideSections: a guide page is split at its main headings for the contents list of GuideWindow. Built from a
/// synthetic page whose heading style is a plain keyed style, as Guide.xaml provides it.
/// </summary>
[Collection(WpfCollection.Name)]
public class GuideSectionsTest
{
    private static FlowDocument Page(params string[] headings)
    {
        var document = new FlowDocument();

        var heading = new Style(typeof(Paragraph));
        var subheading = new Style(typeof(Paragraph));

        document.Resources[GuideSections.HeadingStyleKey] = heading;

        document.Blocks.Add(new Paragraph(new Run("Title")));
        document.Blocks.Add(new Paragraph(new Run("Lead")));

        foreach (var h in headings)
        {
            document.Blocks.Add(new Paragraph(new Run(h)) { Style = heading });
            document.Blocks.Add(new Paragraph(new Run(h + " body")));
            document.Blocks.Add(new Paragraph(new Run(h + " sub")) { Style = subheading });
            document.Blocks.Add(new Paragraph(new Run(h + " sub body")));
        }

        return document;
    }

    private static string[] Texts(FlowDocument document)
        => document.Blocks.OfType<Paragraph>().Select(p => new TextRange(p.ContentStart, p.ContentEnd).Text).ToArray();

    [Fact]
    public void Find_NamesOneSectionPerMainHeading_SubheadingsStayInside() => WpfTestHost.Run(() =>
    {
        var sections = GuideSections.Find(Page("Inputs", "How it works", "Example"));

        Assert.Equal(new[] { "Inputs", "How it works", "Example" }, sections.Select(s => s.Title));
        Assert.All(sections, s => Assert.NotNull(s.Heading));
    });

    [Fact]
    public void Find_PageWithoutHeadings_IsOneSection() => WpfTestHost.Run(() =>
    {
        var sections = GuideSections.Find(Page());

        Assert.Single(sections);
        Assert.Null(sections[0].Heading);
    });

    // Page(...) with every block named after its text, spaces dropped ("A sub" becomes "Asub")
    private static FlowDocument NamedPage(params string[] headings)
    {
        var document = Page(headings);

        foreach (var block in document.Blocks)
            block.Name = new TextRange(block.ContentStart, block.ContentEnd).Text.Replace(" ", string.Empty);

        return document;
    }

    [Fact]
    public void IndexOf_WithDocument_FindsTheSectionThatHoldsANamedSubheading() => WpfTestHost.Run(() =>
    {
        var document = NamedPage("A", "B", "C");
        var sections = GuideSections.Find(document);

        // a main heading as before
        Assert.Equal(1, GuideSections.IndexOf(document, sections, "B"));

        // any other named block: the section it is in
        Assert.Equal(0, GuideSections.IndexOf(document, sections, "Asub"));
        Assert.Equal(1, GuideSections.IndexOf(document, sections, "bsubbody"));
        Assert.Equal(2, GuideSections.IndexOf(document, sections, "Cbody"));

        // the title and lead, before the first heading, open the first section
        Assert.Equal(0, GuideSections.IndexOf(document, sections, "Lead"));

        Assert.Equal(-1, GuideSections.IndexOf(document, sections, "Nothing"));
        Assert.Equal(-1, GuideSections.IndexOf(document, sections, null));
    });

    [Fact]
    public void FindBlock_FindsByName_IgnoringCase() => WpfTestHost.Run(() =>
    {
        var document = NamedPage("A", "B");

        var block = GuideSections.FindBlock(document, "bsub");

        Assert.NotNull(block);
        Assert.Equal("Bsub", block!.Name);

        Assert.Null(GuideSections.FindBlock(document, "Nothing"));
        Assert.Null(GuideSections.FindBlock(document, " "));
    });

    [Fact]
    public void TakeSection_FirstSectionKeepsTitleAndLead_OthersStartAtTheirHeading() => WpfTestHost.Run(() =>
    {
        var first = GuideSections.TakeSection(Page("A", "B", "C"), 0);
        Assert.Equal(new[] { "Title", "Lead", "A", "A body", "A sub", "A sub body" }, Texts(first));

        var middle = GuideSections.TakeSection(Page("A", "B", "C"), 1);
        Assert.Equal(new[] { "B", "B body", "B sub", "B sub body" }, Texts(middle));

        var last = GuideSections.TakeSection(Page("A", "B", "C"), 2);
        Assert.Equal(new[] { "C", "C body", "C sub", "C sub body" }, Texts(last));

        // the section page still finds the page's styles
        Assert.NotNull(last.TryFindResource(GuideSections.HeadingStyleKey));
    });
}
