using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace IRI.Maptor.Presentation.Wpf.Helpers;

/// <summary>Refreshes a filtered collection view only when its filter would show other items than it shows now.</summary>
public static class CollectionViewHelper
{
    /// <summary>
    /// <see cref="ICollectionView.Refresh"/> makes a control build all its rows again, also when the filter lets the
    /// same items through. The order is not compared: it is the sort's job.
    /// </summary>
    /// <param name="passes">What the view's filter answers for an item now.</param>
    public static void RefreshIfFilterResultChanged(this ICollectionView view, Predicate<object> passes)
    {
        var shown = new HashSet<object>(view.Cast<object>(), ReferenceEqualityComparer.Instance);

        if (!shown.SetEquals(view.SourceCollection.Cast<object>().Where(item => passes(item))))
            view.Refresh();
    }
}
