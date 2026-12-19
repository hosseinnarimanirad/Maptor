using System.Linq;

using IRI.Maptor.Core.Ogc;
using IRI.Maptor.Presentation.Core;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Symbology;

/// <summary>
/// One condition row of a rule's filter: makes a <see cref="FilterCondition"/> editable and says it in a
/// line ("Voltage ≥ 230"). What the row cannot edit (a loaded Like's pattern characters) stays on the condition.
/// </summary>
public class FilterConditionViewModel : Notifier
{
    public FilterConditionViewModel(FilterCondition? condition = null)
    {
        Condition = condition ?? new FilterCondition();
    }

    /// <summary>The condition the row edits.</summary>
    public FilterCondition Condition { get; }

    public string? PropertyName
    {
        get => Condition.PropertyName;
        set
        {
            Condition.PropertyName = value;
            RaisePropertyChanged();
        }
    }

    public FilterComparisonOperator Operator
    {
        get => Condition.Operator;
        set
        {
            Condition.Operator = value;
            RaisePropertyChanged();
        }
    }

    public string? Value
    {
        get => Condition.Value;
        set
        {
            Condition.Value = value;
            RaisePropertyChanged();
        }
    }

    /// <summary>No field yet: the row says nothing and is left out of the filter.</summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(PropertyName);

    /// <summary>The condition in a line, with the operator's sign.</summary>
    public string Text
    {
        get
        {
            var sign = SldEditorOptions.FilterOperators.FirstOrDefault(option => Equals(option.Value, Operator))?.Symbol ?? "=";

            return $"{PropertyName} {sign} {Value}";
        }
    }
}
