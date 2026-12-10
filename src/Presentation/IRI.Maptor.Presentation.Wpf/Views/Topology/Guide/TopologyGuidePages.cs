using System.Collections.Generic;
using System.Windows;
using System.Windows.Documents;

using IRI.Maptor.Presentation.Wpf.Topology;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// Writes the rules' guides (<see cref="TopologyRuleGuidePage"/>, what the lamps of the Rules panel show one at a
/// time) into an app's main Topology guide, so the page lists every rule with its figures without repeating their
/// texts by hand (2026-12-10). An app names it with <see cref="GuideWindow.Complete"/>.
/// </summary>
public static class TopologyGuidePages
{
    /// <summary>
    /// Adds one section per rule at the end of <paramref name="document"/>: a main heading with the rule's name (so
    /// the guide's contents list names it), what the rule checks, then a card per kind it reports.
    /// </summary>
    public static void AddRules(FlowDocument document, IReadOnlyList<TopologyRuleGuidePage> pages)
    {
        if (document is null || pages is null)
            return;

        var headingStyle = document.TryFindResource(GuideSections.HeadingStyleKey) as Style;

        foreach (var page in pages)
        {
            var heading = new Paragraph(new Run(page.Title));

            if (headingStyle is not null)
                heading.Style = headingStyle;

            document.Blocks.Add(heading);

            if (!string.IsNullOrWhiteSpace(page.Summary))
                document.Blocks.Add(new Paragraph(new Run(page.Summary)));

            foreach (var card in page.Cards)
            {
                document.Blocks.Add(new BlockUIContainer(new TopologyCaseCard
                {
                    Case = card.Case,
                    Badge = card.Badge,
                    Title = card.Title,
                    Text = card.Text,
                }));
            }
        }
    }
}
