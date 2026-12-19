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
/// Condition rows joined by one word, "and" (all must hold) or "or" (any): makes a
/// <see cref="FilterConditionGroup"/> editable. The outermost group may hold groups among its rows, one
/// level deep; a group inside it holds rows only and goes away with its last row.
/// </summary>
public class FilterGroupViewModel : Notifier
{
    private readonly FilterGroupViewModel? _parent;

    public FilterGroupViewModel() : this(null) { }

    private FilterGroupViewModel(FilterGroupViewModel? parent)
    {
        _parent = parent;

        AddConditionCommand = new RelayCommand(_ => Add(new FilterConditionViewModel()));
        AddGroupCommand = new RelayCommand(_ => AddGroup(), _ => CanHoldGroups);
        RemoveCommand = new RelayCommand(item => Remove(item as Notifier), item => item is Notifier);
        ToggleJoinCommand = new RelayCommand(_ => Join = Opposite(Join));
    }

    /// <summary>The rows (<see cref="FilterConditionViewModel"/>) and groups, in the order they are written.</summary>
    public ObservableCollection<Notifier> Items { get; } = new ObservableCollection<Notifier>();

    public ICommand AddConditionCommand { get; }

    /// <summary>Adds a group of two empty rows, joined the other way than this one: the only way a group says something new.</summary>
    public ICommand AddGroupCommand { get; }

    /// <summary>Removes the row or group passed as the parameter.</summary>
    public ICommand RemoveCommand { get; }

    /// <summary>Switches between "and" and "or".</summary>
    public ICommand ToggleJoinCommand { get; }

    /// <summary>Raised when the conditions this group stands for may have changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Only the outermost group: groups are one level deep.</summary>
    public bool CanHoldGroups => _parent is null;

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
            RaisePropertyChanged(nameof(JoinWord));
            RaiseChanged();
        }
    }

    /// <summary>"and" or "or" in the user's language: shown before the rows and in <see cref="Text"/>.</summary>
    public string JoinWord => LocalizationManager.Instance[Join == FilterConditionJoin.Any ? "sldEditor_filter_or" : "sldEditor_filter_and"];

    /// <summary>No row names a field: the group says nothing.</summary>
    public bool IsEmpty => Items.All(item => item is FilterGroupViewModel group ? group.IsEmpty : ((FilterConditionViewModel)item).IsEmpty);

    /// <summary>The conditions in a line: "a = 1 and (b = 2 or c = 3)".</summary>
    public string Text => string.Join($" {JoinWord} ", Items.Select(PartText).Where(part => part.Length > 0));

    /// <summary>The conditions as they stand, empty rows included (the filter writer leaves those out).</summary>
    public FilterConditionGroup ToGroup() => new FilterConditionGroup
    {
        Join = Join,
        Items = Items.Select(item => item is FilterGroupViewModel group ? group.ToGroup() : (FilterNode)((FilterConditionViewModel)item).Condition).ToList(),
    };

    /// <summary>Shows <paramref name="group"/> in place of what was here.</summary>
    public void Load(FilterConditionGroup group)
    {
        foreach (var item in Items.ToList())
            Detach(item);

        Join = group.Join;

        foreach (var node in group.Items)
        {
            if (node is FilterCondition condition)
            {
                Add(new FilterConditionViewModel(condition));
            }
            else if (node is FilterConditionGroup inner && CanHoldGroups)
            {
                var child = new FilterGroupViewModel(this);

                child.Load(inner);
                Add(child);
            }
        }

        EnsureNotEmpty();
        RaiseChanged();
    }

    /// <summary>A group never stays without rows: the outermost gets an empty one to type in, an inner one is removed.</summary>
    protected void EnsureNotEmpty()
    {
        if (Items.Count > 0)
            return;

        if (_parent is null)
            Add(new FilterConditionViewModel());
        else
            _parent.Remove(this);
    }

    /// <summary>Called with every change, before <see cref="Changed"/>.</summary>
    protected virtual void OnChanged() { }

    private static FilterConditionJoin Opposite(FilterConditionJoin join)
        => join == FilterConditionJoin.All ? FilterConditionJoin.Any : FilterConditionJoin.All;

    private static string PartText(Notifier item)
    {
        if (item is FilterConditionViewModel row)
            return row.IsEmpty ? string.Empty : row.Text;

        var group = (FilterGroupViewModel)item;
        var text = group.Text;

        // brackets only where there is something to hold together
        return text.Contains($" {group.JoinWord} ") ? $"({text})" : text;
    }

    private void AddGroup()
    {
        if (!CanHoldGroups)
            return;

        var group = new FilterGroupViewModel(this) { Join = Opposite(Join) };

        group.Add(new FilterConditionViewModel());
        group.Add(new FilterConditionViewModel());

        Add(group);
    }

    private void Add(Notifier item)
    {
        if (item is FilterGroupViewModel group)
            group.Changed += OnItemChanged;
        else
            item.PropertyChanged += OnItemChanged;

        Items.Add(item);
        RaiseChanged();
    }

    private void Remove(Notifier? item)
    {
        if (item is null || !Items.Contains(item))
            return;

        Detach(item);
        EnsureNotEmpty();
        RaiseChanged();
    }

    private void Detach(Notifier item)
    {
        if (item is FilterGroupViewModel group)
            group.Changed -= OnItemChanged;
        else
            item.PropertyChanged -= OnItemChanged;

        Items.Remove(item);
    }

    private void OnItemChanged(object? sender, EventArgs e) => RaiseChanged();

    private void RaiseChanged()
    {
        RaisePropertyChanged(nameof(IsEmpty));
        RaisePropertyChanged(nameof(Text));
        OnChanged();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
