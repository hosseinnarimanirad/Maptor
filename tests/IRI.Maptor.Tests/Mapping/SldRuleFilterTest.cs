using System.Linq;
using System.Collections.Generic;
using System.Windows.Controls;

using IRI.Maptor.Core.Ogc;
using IRI.Maptor.Core.Ogc.SLD;
using IRI.Maptor.Presentation.Wpf.Controls.Symbology.Sld;
using IRI.Maptor.Presentation.Wpf.ViewModels.Symbology;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// The filter card of the SLD editor: a rule's filter as condition rows joined by all / any
/// (<see cref="RuleFilterViewModel"/>), and the view that shows them, off-screen.
/// </summary>
[Collection(WpfCollection.Name)]
public class SldRuleFilterTest
{
    private static OgcFilterBase Equal(string field, string value)
        => new OgcPropertyIsEqualTo { Expressions = { new OgcPropertyName { Value = field }, new OgcLiteral { Value = value } } };

    private static RuleViewModel Load(OgcFilterBase? predicate)
    {
        var rule = new RuleViewModel();

        rule.FromRule(new Rule { Name = "r", Filter = predicate is null ? null : new OgcFilter { Predicate = predicate } });

        return rule;
    }

    [Fact]
    public void NewRule_HasOneEmptyRow_AndNoFilter()
    {
        var rule = new RuleViewModel();

        Assert.False(rule.HasFilter);
        Assert.True(Assert.Single(rule.Filter.Conditions).IsEmpty);
        Assert.Null(rule.ToRule().Filter);

        // ticking the box without naming a field is still no filter
        rule.HasFilter = true;

        Assert.Null(rule.ToRule().Filter);
        Assert.False(rule.IsAdvancedFilter);
    }

    [Fact]
    public void TwoRows_AreSavedAsAndOrOr_AndReadBack()
    {
        var rule = new RuleViewModel { HasFilter = true };
        var filter = rule.Filter;

        filter.Conditions[0].PropertyName = "Voltage";
        filter.Conditions[0].Operator = FilterComparisonOperator.GreaterThanOrEqual;
        filter.Conditions[0].Value = "230";

        Assert.IsType<OgcPropertyIsGreaterThanOrEqualTo>(rule.ToRule().Filter.Predicate);

        filter.AddConditionCommand.Execute(null);
        filter.Conditions[1].PropertyName = "Status";
        filter.Conditions[1].Value = "active";

        Assert.IsType<OgcAnd>(rule.ToRule().Filter.Predicate);

        filter.ToggleJoinCommand.Execute(null);

        Assert.Equal(FilterConditionJoin.Any, filter.Join);
        Assert.IsType<OgcOr>(rule.ToRule().Filter.Predicate);
        Assert.Contains("Voltage ≥ 230", rule.FilterDescription);
        Assert.Contains("Status = active", rule.FilterDescription);

        var copy = rule.Clone();

        Assert.True(copy.HasFilter);
        Assert.Equal(FilterConditionJoin.Any, copy.Filter.Join);
        Assert.Equal(new[] { "Voltage", "Status" }, copy.Filter.Conditions.Select(row => row.PropertyName));
        Assert.Equal(new[] { "230", "active" }, copy.Filter.Conditions.Select(row => row.Value));
    }

    [Fact]
    public void RowsAndSwitch_TellTheRuleItChanged()
    {
        var rule = new RuleViewModel { HasFilter = true };
        var changes = 0;

        rule.Changed += (_, _) => changes++;

        rule.Filter.Conditions[0].PropertyName = "Status";
        Assert.Equal(1, changes);

        rule.Filter.AddConditionCommand.Execute(null);
        Assert.True(changes > 1);

        var before = changes;
        rule.Filter.ToggleJoinCommand.Execute(null);
        Assert.True(changes > before);

        before = changes;
        rule.Filter.RemoveConditionCommand.Execute(rule.Filter.Conditions[1]);
        Assert.True(changes > before);
    }

    [Fact]
    public void RemovingTheLastRow_LeavesAnEmptyOne()
    {
        var rule = Load(Equal("Status", "active"));

        Assert.True(rule.HasFilter);

        rule.Filter.RemoveConditionCommand.Execute(rule.Filter.Conditions[0]);

        Assert.True(Assert.Single(rule.Filter.Conditions).IsEmpty);
        Assert.Null(rule.ToRule().Filter);
    }

    [Fact]
    public void FilterTheRowsCannotShow_IsKept_UntilARowNamesAField()
    {
        var spatial = new OgcBBOX();
        var rule = Load(new OgcAnd { Predicates = { Equal("Status", "active"), spatial } });

        Assert.True(rule.HasFilter);
        Assert.True(rule.IsAdvancedFilter);
        Assert.True(Assert.Single(rule.Filter.Conditions).IsEmpty);

        // saved as it was
        var kept = Assert.IsType<OgcAnd>(rule.ToRule().Filter.Predicate);
        Assert.Same(spatial, kept.Predicates[1]);

        rule.Filter.Conditions[0].PropertyName = "Voltage";
        rule.Filter.Conditions[0].Value = "400";

        Assert.False(rule.IsAdvancedFilter);
        Assert.IsType<OgcPropertyIsEqualTo>(rule.ToRule().Filter.Predicate);
    }

    [Fact]
    public void View_ShowsARowPerCondition_AndTheJoinWordBeforeAllButTheFirst()
    {
        var rule = Load(new OgcOr { Predicates = { Equal("Status", "active"), Equal("Status", "planned") } });

        SldEditorTipsTest.Show(() => new RuleFilterEditorView { DataContext = rule }, view =>
        {
            static void Settle(System.Windows.FrameworkElement element)
                => element.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);

            List<Button> Buttons(string id) => SldEditorTipsTest.Descendants<Button>(view)
                .Where(button => System.Windows.Automation.AutomationProperties.GetAutomationId(button) == id)
                .ToList();

            // a row: field box, operator box, value box, remove
            Assert.Equal(4, SldEditorTipsTest.Descendants<ComboBox>(view).Count());
            Assert.Equal(2, Buttons("filterRemove").Count);

            // the word stands before the second row only, and a click switches it
            var joins = Buttons("filterJoin");

            Assert.Equal(new[] { false, true }, joins.Select(join => join.IsVisible));
            Assert.Equal(rule.Filter.JoinWord, joins[1].Content);

            var or = rule.Filter.JoinWord;

            joins[1].Command.Execute(null);
            Settle(view);

            Assert.Equal(FilterConditionJoin.All, rule.Filter.Join);
            Assert.NotEqual(or, joins[1].Content);

            // one row left: no word at all
            rule.Filter.RemoveConditionCommand.Execute(rule.Filter.Conditions[0]);
            Settle(view);

            Assert.Equal(2, SldEditorTipsTest.Descendants<ComboBox>(view).Count());
            Assert.False(Assert.Single(Buttons("filterJoin")).IsVisible);

            // unticked: the rows are gone, not greyed
            rule.HasFilter = false;
            Settle(view);

            Assert.All(SldEditorTipsTest.Descendants<ComboBox>(view), box => Assert.False(box.IsVisible));
        });
    }
}
