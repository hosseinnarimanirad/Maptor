using System.Linq;
using System.Windows;
using System.Windows.Documents;

using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Topology;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>TopologyGuidePages: the rules' guides written into a main guide page, one section per rule.</summary>
[Collection(WpfCollection.Name)]
public class TopologyGuidePagesTest
{
    private static FlowDocument Page()
    {
        var document = new FlowDocument();

        var heading = new Style(typeof(Paragraph));

        document.Resources[GuideSections.HeadingStyleKey] = heading;

        document.Blocks.Add(new Paragraph(new Run("Title")));
        document.Blocks.Add(new Paragraph(new Run("Written")) { Style = heading });
        document.Blocks.Add(new Paragraph(new Run("Written body")));

        return document;
    }

    private static TopologyRuleGuidePage[] Rules() => new[]
    {
        new TopologyRuleGuidePage("Rule one", "What rule one checks", new[]
        {
            new TopologyRuleGuideCard(TopologyGuideCase.PointsSamePlace, TopologyGuideBadge.Error, "Same place", "Two points at one place."),
            new TopologyRuleGuideCard(TopologyGuideCase.PointsClose, TopologyGuideBadge.Warning, "Close", "Two points close together."),
        }),
        new TopologyRuleGuidePage("Rule two", string.Empty, new[]
        {
            new TopologyRuleGuideCard(TopologyGuideCase.EndFree, TopologyGuideBadge.Notice, "Free end", "An end with nothing near."),
        }),
    };

    [Fact]
    public void AddRules_AddsOneSectionPerRule_AfterTheWrittenOnes() => WpfTestHost.Run(() =>
    {
        WpfTestHost.EnsureMahAppsResources();

        var document = Page();

        TopologyGuidePages.AddRules(document, Rules());

        Assert.Equal(new[] { "Written", "Rule one", "Rule two" }, GuideSections.Find(document).Select(s => s.Title));

        var cards = document.Blocks.OfType<BlockUIContainer>().Select(b => b.Child).OfType<TopologyCaseCard>().ToList();

        Assert.Equal(new[] { TopologyGuideCase.PointsSamePlace, TopologyGuideCase.PointsClose, TopologyGuideCase.EndFree }, cards.Select(c => c.Case));
        Assert.Equal(new[] { TopologyGuideBadge.Error, TopologyGuideBadge.Warning, TopologyGuideBadge.Notice }, cards.Select(c => c.Badge));
        Assert.Equal("Close", cards[1].Title);
    });

    [Fact]
    public void AddRules_ASectionCanBeTakenOnItsOwn_WithItsSummaryAndCards() => WpfTestHost.Run(() =>
    {
        WpfTestHost.EnsureMahAppsResources();

        var document = Page();

        TopologyGuidePages.AddRules(document, Rules());

        var section = GuideSections.TakeSection(document, 1);

        // heading, summary, two cards
        Assert.Equal(4, section.Blocks.Count);
        Assert.Equal(2, section.Blocks.OfType<BlockUIContainer>().Count());

        // a rule without a summary gets no empty paragraph
        var last = GuideSections.TakeSection(document, 1);

        Assert.Equal(2, last.Blocks.Count);
    });

    [Fact]
    public void AddRules_NoRules_LeavesThePageAsItIs() => WpfTestHost.Run(() =>
    {
        var document = Page();

        TopologyGuidePages.AddRules(document, System.Array.Empty<TopologyRuleGuidePage>());

        Assert.Equal(3, document.Blocks.Count);
    });
}
