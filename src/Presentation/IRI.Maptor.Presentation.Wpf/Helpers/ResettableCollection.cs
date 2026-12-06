using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace IRI.Maptor.Presentation.Wpf.Helpers;

/// <summary>
/// An <see cref="ObservableCollection{T}"/> whose content can be replaced at once with a single Reset notice. A list
/// bound through a sorted or grouped view handles each Add on its own, so thousands of Adds cost time that grows
/// with the square of the count (the Topology issues: 28 s for 60 000 rows, 2026-12-06).
/// </summary>
public sealed class ResettableCollection<T> : ObservableCollection<T>
{
    /// <summary>Replaces every item, then tells the bindings once.</summary>
    public void ReplaceAll(IEnumerable<T> items)
    {
        CheckReentrancy();

        Items.Clear();

        foreach (var item in items)
            Items.Add(item);

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
