using System;
using System.Linq;
using System.Windows.Input;
using System.ComponentModel;
using System.Collections.ObjectModel;

using IRI.Maptor.Core.Ogc;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Symbology;

/// <summary>
/// The filter of one rule as the editor shows it: condition rows, all of which or any of which must hold.
/// Reading and writing the OGC filter is <see cref="OgcFilterConditions"/>; a filter the rows cannot show is
/// kept and written back as it was, until a row names a field.
/// </summary>
public class RuleFilterViewModel : Notifier
{
    // a loaded filter the rows cannot show (spatial, groups, like …)
    private OgcFilter? _kept;

    public RuleFilterViewModel()
    {
        AddConditionCommand = new RelayCommand(_ => Add(new FilterConditionViewModel()));
        RemoveConditionCommand = new RelayCommand(row => Remove(row as FilterConditionViewModel), row => row is FilterConditionViewModel);

        Add(new FilterConditionViewModel());
    }

    /// <summary>The rows, never none: an empty one waits for a field.</summary>
    public ObservableCollection<FilterConditionViewModel> Conditions { get; } = new ObservableCollection<FilterConditionViewModel>();

    public ICommand AddConditionCommand { get; }

    /// <summary>Removes the row passed as the parameter.</summary>
    public ICommand RemoveConditionCommand { get; }

    /// <summary>Raised when what <see cref="ToFilter"/> returns may have changed.</summary>
    public event EventHandler? Changed;

    private FilterConditionJoin _join = FilterConditionJoin.All;
    public FilterConditionJoin Join
    {
        get => _join;
        set
        {
            if (_join == value)
                return;

            _join = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(MatchAll));
            RaisePropertyChanged(nameof(MatchAny));
            RaiseChanged();
        }
    }

    // the two sides of the all / any switch; a side switching off is the other one switching on
    public bool MatchAll
    {
        get => Join == FilterConditionJoin.All;
        set { if (value) Join = FilterConditionJoin.All; }
    }

    public bool MatchAny
    {
        get => Join == FilterConditionJoin.Any;
        set { if (value) Join = FilterConditionJoin.Any; }
    }

    /// <summary>More than one row: only then does all / any mean something.</summary>
    public bool HasSeveralConditions => Conditions.Count > 1;

    /// <summary>The rule has a filter the rows cannot show, and no row has replaced it.</summary>
    public bool IsKeptAsLoaded => _kept?.Predicate != null && Conditions.All(row => row.IsEmpty);

    /// <summary>The filter in words: the rows joined by "and" / "or".</summary>
    public string Description
    {
        get
        {
            var rows = Conditions.Where(row => !row.IsEmpty).Select(row => row.Text).ToList();

            if (rows.Count > 0)
            {
                var word = LocalizationManager.Instance[Join == FilterConditionJoin.Any ? "sldEditor_filter_or" : "sldEditor_filter_and"];

                return string.Join($" {word} ", rows);
            }

            return LocalizationManager.Instance[IsKeptAsLoaded ? "sldEditor_filter_advancedFilter" : "sldEditor_filter_noFilter"];
        }
    }

    /// <summary>Shows <paramref name="filter"/>; false when it is no filter at all.</summary>
    public bool Load(OgcFilter? filter)
    {
        foreach (var row in Conditions.ToList())
            Detach(row);

        _kept = null;

        if (OgcFilterConditions.TryRead(filter, out var group) && CanShow(group!))
        {
            Join = group!.Join;

            foreach (var condition in group.Items.OfType<FilterCondition>())
                Add(new FilterConditionViewModel(condition));
        }
        else
        {
            _kept = filter;
            Join = FilterConditionJoin.All;
        }

        if (Conditions.Count == 0)
            Add(new FilterConditionViewModel());

        RaiseChanged();

        return filter?.Predicate != null;
    }

    /// <summary>The filter of the rows; the kept one when no row names a field; null when there is neither.</summary>
    public OgcFilter? ToFilter()
    {
        var group = new FilterConditionGroup { Join = Join, Items = Conditions.Select(row => (FilterNode)row.Condition).ToList() };

        return OgcFilterConditions.ToFilter(group) ?? _kept;
    }

    // rows are single comparisons so far: groups and like / null / between stay kept as loaded
    private static bool CanShow(FilterConditionGroup group)
        => group.Items.All(item => item is FilterCondition condition && condition.Operator <= FilterComparisonOperator.GreaterThanOrEqual);

    private void Add(FilterConditionViewModel row)
    {
        row.PropertyChanged += OnRowChanged;
        Conditions.Add(row);
        RaiseChanged();
    }

    private void Remove(FilterConditionViewModel? row)
    {
        if (row is null || !Conditions.Contains(row))
            return;

        Detach(row);

        if (Conditions.Count == 0)
            Add(new FilterConditionViewModel());

        RaiseChanged();
    }

    private void Detach(FilterConditionViewModel row)
    {
        row.PropertyChanged -= OnRowChanged;
        Conditions.Remove(row);
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e) => RaiseChanged();

    private void RaiseChanged()
    {
        RaisePropertyChanged(nameof(HasSeveralConditions));
        RaisePropertyChanged(nameof(IsKeptAsLoaded));
        RaisePropertyChanged(nameof(Description));
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
