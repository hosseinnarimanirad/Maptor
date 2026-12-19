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

    private static FilterConditionViewModel Row(FilterGroupViewModel group, int index) => (FilterConditionViewModel)group.Items[index];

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
        Assert.True(rule.Filter.IsEmpty);
        Assert.Single(rule.Filter.Items);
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

        Row(filter, 0).PropertyName = "Voltage";
        Row(filter, 0).Operator = FilterComparisonOperator.GreaterThanOrEqual;
        Row(filter, 0).Value = "230";

        Assert.IsType<OgcPropertyIsGreaterThanOrEqualTo>(rule.ToRule().Filter.Predicate);

        filter.AddConditionCommand.Execute(null);
        Row(filter, 1).PropertyName = "Status";
        Row(filter, 1).Value = "active";

        Assert.IsType<OgcAnd>(rule.ToRule().Filter.Predicate);

        filter.ToggleJoinCommand.Execute(null);

        Assert.Equal(FilterConditionJoin.Any, filter.Join);
        Assert.IsType<OgcOr>(rule.ToRule().Filter.Predicate);
        Assert.Contains("Voltage ≥ 230", rule.FilterDescription);
        Assert.Contains("Status = active", rule.FilterDescription);

        var copy = rule.Clone();

        Assert.True(copy.HasFilter);
        Assert.Equal(FilterConditionJoin.Any, copy.Filter.Join);
        Assert.Equal(new[] { "Voltage", "Status" }, copy.Filter.Items.Cast<FilterConditionViewModel>().Select(row => row.PropertyName));
        Assert.Equal(new[] { "230", "active" }, copy.Filter.Items.Cast<FilterConditionViewModel>().Select(row => row.Value));
    }

    [Fact]
    public void RowsAndSwitch_TellTheRuleItChanged()
    {
        var rule = new RuleViewModel { HasFilter = true };
        var changes = 0;

        rule.Changed += (_, _) => changes++;

        Row(rule.Filter, 0).PropertyName = "Status";
        Assert.Equal(1, changes);

        rule.Filter.AddConditionCommand.Execute(null);
        Assert.True(changes > 1);

        var before = changes;
        rule.Filter.ToggleJoinCommand.Execute(null);
        Assert.True(changes > before);

        before = changes;
        rule.Filter.RemoveCommand.Execute(Row(rule.Filter, 1));
        Assert.True(changes > before);
    }

    [Fact]
    public void RemovingTheLastRow_LeavesAnEmptyOne()
    {
        var rule = Load(Equal("Status", "active"));

        Assert.True(rule.HasFilter);

        rule.Filter.RemoveCommand.Execute(Row(rule.Filter, 0));

        Assert.True(rule.Filter.IsEmpty);
        Assert.Single(rule.Filter.Items);
        Assert.Null(rule.ToRule().Filter);
    }

    [Fact]
    public void FilterTheRowsCannotShow_IsKept_UntilARowNamesAField()
    {
        var spatial = new OgcBBOX();
        var rule = Load(new OgcAnd { Predicates = { Equal("Status", "active"), spatial } });

        Assert.True(rule.HasFilter);
        Assert.True(rule.IsAdvancedFilter);
        Assert.True(rule.Filter.IsEmpty);
        Assert.Single(rule.Filter.Items);

        // saved as it was
        var kept = Assert.IsType<OgcAnd>(rule.ToRule().Filter.Predicate);
        Assert.Same(spatial, kept.Predicates[1]);

        Row(rule.Filter, 0).PropertyName = "Voltage";
        Row(rule.Filter, 0).Value = "400";

        Assert.False(rule.IsAdvancedFilter);
        Assert.IsType<OgcPropertyIsEqualTo>(rule.ToRule().Filter.Predicate);
    }

    [Fact]
    public void Group_IsSavedInsideTheOtherJoin_ReadBack_AndGoesWithItsLastRow()
    {
        var rule = new RuleViewModel { HasFilter = true };
        var filter = rule.Filter;

        Row(filter, 0).PropertyName = "Voltage";
        Row(filter, 0).Value = "400";

        filter.AddGroupCommand.Execute(null);

        var group = Assert.IsType<FilterGroupViewModel>(filter.Items[1]);

        // two rows to fill, joined the other way; a group holds no groups
        Assert.Equal(2, group.Items.Count);
        Assert.Equal(FilterConditionJoin.Any, group.Join);
        Assert.False(group.CanHoldGroups);
        Assert.False(group.AddGroupCommand.CanExecute(null));

        // still empty: one condition, written bare
        Assert.IsType<OgcPropertyIsEqualTo>(rule.ToRule().Filter.Predicate);

        Row(group, 0).PropertyName = "Status";
        Row(group, 0).Value = "active";
        Row(group, 1).PropertyName = "Status";
        Row(group, 1).Value = "planned";

        var and = Assert.IsType<OgcAnd>(rule.ToRule().Filter.Predicate);

        Assert.IsType<OgcOr>(and.Predicates[1]);
        Assert.Equal($"Voltage = 400 {filter.JoinWord} (Status = active {group.JoinWord} Status = planned)", rule.FilterDescription);

        var copy = rule.Clone();
        var copied = Assert.IsType<FilterGroupViewModel>(copy.Filter.Items[1]);

        Assert.False(copy.IsAdvancedFilter);
        Assert.Equal(FilterConditionJoin.Any, copied.Join);
        Assert.Equal(new[] { "active", "planned" }, copied.Items.Cast<FilterConditionViewModel>().Select(row => row.Value));

        // a change inside the group reaches the rule
        var changes = 0;
        copy.Changed += (_, _) => changes++;
        Row(copied, 0).Value = "built";
        Assert.True(changes > 0);

        // the group goes with its last row, or as a whole
        copied.RemoveCommand.Execute(copied.Items[0]);
        Assert.Contains(copied, copy.Filter.Items);
        copied.RemoveCommand.Execute(copied.Items[0]);
        Assert.DoesNotContain(copied, copy.Filter.Items);

        filter.RemoveCommand.Execute(group);
        Assert.Single(filter.Items);
    }

    [Fact]
    public void View_ShowsRowsAndGroups_WithTheJoinWordBeforeAllButTheFirst()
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

            // a group: two more rows, with the group's own word before its second row
            Assert.Single(Buttons("filterAddGroup")).Command.Execute(null);
            Settle(view);

            var group = (FilterGroupViewModel)rule.Filter.Items[2];

            Assert.Equal(8, SldEditorTipsTest.Descendants<ComboBox>(view).Count());
            Assert.Equal(3, Buttons("filterJoin").Count(join => join.IsVisible));
            Assert.Equal(new[] { rule.Filter.JoinWord, rule.Filter.JoinWord, group.JoinWord }, Buttons("filterJoin").Where(join => join.IsVisible).Select(join => join.Content));

            // the group's own remove takes the group and its rows away
            var removeGroup = Assert.Single(Buttons("filterRemoveGroup"));

            removeGroup.Command.Execute(removeGroup.CommandParameter);
            Settle(view);

            Assert.Equal(2, rule.Filter.Items.Count);
            Assert.Equal(4, SldEditorTipsTest.Descendants<ComboBox>(view).Count());

            // one row left: no word at all
            rule.Filter.RemoveCommand.Execute(rule.Filter.Items[0]);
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
