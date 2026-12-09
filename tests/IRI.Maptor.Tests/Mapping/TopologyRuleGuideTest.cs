using System.Linq;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Topology.RuleTypes;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Topology;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>The guide a rule's lamp opens in the Rules panel: every kind of every standard rule has a figure and a text.</summary>
public class TopologyRuleGuideTest
{
    [Fact]
    public void EveryStandardKind_HasAFigure_AndItsTexts()
    {
        foreach (var ruleType in StandardRuleTypes.CreateCatalog().RuleTypes)
        {
            Assert.False(string.IsNullOrWhiteSpace(TopologyMessages.Text(TopologyRuleGuide.SummaryKey(ruleType.Id))), ruleType.Id);

            foreach (var kind in ruleType.Kinds)
            {
                Assert.True(TopologyRuleGuide.CaseOf(ruleType.Id, kind) != TopologyGuideCase.None, $"{ruleType.Id}/{kind}: no figure");
                Assert.False(string.IsNullOrWhiteSpace(TopologyMessages.Text(TopologyRuleGuide.KindKey(ruleType.Id, kind))), $"{ruleType.Id}/{kind}: no text");
            }
        }
    }

    [Fact]
    public void AKindTheLibraryDoesNotKnow_GetsTheEmptyFigure()
        => Assert.Equal(TopologyGuideCase.None, TopologyRuleGuide.CaseOf("someAppRule", "someKind"));

    [Fact]
    public void GeometryValid_OnAPointLayer_HasNoRingKinds_ButItsFiguresAreThere()
    {
        var geometry = new GeometryValidRuleType();

        // a point layer can have no ring problem; a polygon layer can
        Assert.DoesNotContain(GeometryValidRuleType.RingSelfIntersection, geometry.KindsFor(GeometryType.Point));
        Assert.Contains(GeometryValidRuleType.RingSelfIntersection, geometry.KindsFor(GeometryType.Polygon));

        // nine kinds, and only "no geometry" reuses the general figure
        var cases = geometry.Kinds.Select(k => TopologyRuleGuide.CaseOf(geometry.Id, k)).ToList();

        Assert.Equal(cases.Count, cases.Distinct().Count());
    }
}
