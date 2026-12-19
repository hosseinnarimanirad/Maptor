using System.Linq;

using IRI.Maptor.Core.Ogc;
using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Symbology;

/// <summary>
/// The filter of one rule as the editor shows it: the outermost <see cref="FilterGroupViewModel"/>, read from
/// and written to the rule's OGC filter (<see cref="OgcFilterConditions"/>). A filter the rows cannot show is
/// kept and written back as it was, until a row names a field.
/// </summary>
public class RuleFilterViewModel : FilterGroupViewModel
{
    // a loaded filter the rows cannot show (spatial, like …)
    private OgcFilter? _kept;

    public RuleFilterViewModel()
    {
        EnsureNotEmpty();
    }

    /// <summary>The rule has a filter the rows cannot show, and no row has replaced it.</summary>
    public bool IsKeptAsLoaded => _kept?.Predicate != null && IsEmpty;

    /// <summary>The filter in words, or that there is none, or that it is one the rows cannot show.</summary>
    public string Description
        => IsEmpty ? LocalizationManager.Instance[IsKeptAsLoaded ? "sldEditor_filter_advancedFilter" : "sldEditor_filter_noFilter"] : Text;

    /// <summary>Shows <paramref name="filter"/>; false when it is no filter at all.</summary>
    public bool Load(OgcFilter? filter)
    {
        if (OgcFilterConditions.TryRead(filter, out var group) && CanShow(group!))
        {
            _kept = null;
            Load(group!);
        }
        else
        {
            _kept = filter;
            Load(new FilterConditionGroup());
        }

        return filter?.Predicate != null;
    }

    /// <summary>The filter of the rows; the kept one when no row names a field; null when there is neither.</summary>
    public OgcFilter? ToFilter() => OgcFilterConditions.ToFilter(ToGroup()) ?? _kept;

    protected override void OnChanged()
    {
        RaisePropertyChanged(nameof(IsKeptAsLoaded));
        RaisePropertyChanged(nameof(Description));
    }

    // rows are single comparisons so far: like / null / between stay kept as loaded
    private static bool CanShow(FilterConditionGroup group) => group.Items.All(item => item switch
    {
        FilterCondition condition => condition.Operator <= FilterComparisonOperator.GreaterThanOrEqual,
        FilterConditionGroup inner => CanShow(inner),
        _ => false,
    });
}
