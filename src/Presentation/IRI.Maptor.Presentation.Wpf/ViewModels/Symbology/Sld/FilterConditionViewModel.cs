using System.Linq;

using IRI.Maptor.Core.Ogc;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Symbology;

/// <summary>
/// One condition row of a rule's filter: makes a <see cref="FilterCondition"/> editable and says it in a
/// line ("Voltage ≥ 230", "Name like Park*", "Code is empty"). What the row cannot edit (a loaded Like's pattern characters) stays on the condition.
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
            RaisePropertyChanged(nameof(HasValue));
            RaisePropertyChanged(nameof(IsBetween));
            RaisePropertyChanged(nameof(ValueHint));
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

    /// <summary>The upper limit of "between".</summary>
    public string? UpperValue
    {
        get => Condition.UpperValue;
        set
        {
            Condition.UpperValue = value;
            RaisePropertyChanged();
        }
    }

    /// <summary>The comparison takes a value: all but "is empty" and "is not empty".</summary>
    public bool HasValue => Operator != FilterComparisonOperator.IsNull && Operator != FilterComparisonOperator.IsNotNull;

    /// <summary>"between" takes two values.</summary>
    public bool IsBetween => Operator == FilterComparisonOperator.Between;

    /// <summary>What to type as the value of "like": the two pattern characters, those of the file for a loaded condition.</summary>
    public string? ValueHint => Operator == FilterComparisonOperator.Like
        ? string.Format(LocalizationManager.Instance["sldEditor_filter_likeHint"], Condition.WildCard, Condition.SingleChar)
        : null;

    /// <summary>No field yet: the row says nothing and is left out of the filter.</summary>
    public bool IsEmpty => string.IsNullOrWhiteSpace(PropertyName);

    /// <summary>The condition in a line, with the operator's sign, or its name when it has none.</summary>
    public string Text
    {
        get
        {
            var option = SldEditorOptions.FilterOperators.FirstOrDefault(o => Equals(o.Value, Operator));
            var word = option?.Symbol ?? option?.Name ?? "=";

            if (!HasValue)
                return $"{PropertyName} {word}";

            return IsBetween ? $"{PropertyName} {word} {Value} – {UpperValue}" : $"{PropertyName} {word} {Value}";
        }
    }
}
