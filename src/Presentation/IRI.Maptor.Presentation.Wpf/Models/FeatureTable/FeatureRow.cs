using System;
using System.Collections.Generic;

using IRI.Maptor.Core.Common.Enums;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.Spatial.Primitives;
using IRI.Maptor.Presentation.Core;

namespace IRI.Maptor.Presentation.Wpf.Models;

/// <summary>
/// One row of the attribute table: a feature of the layer's data source, as the grid sees it. A feature
/// tells nobody when its state or values change (it is a plain data object, with no UI in it), so the table
/// keeps one of these per visible row and calls <see cref="Refresh"/> when the data source announces a change:
/// the row's colour, icon and cells then follow without the grid being rebuilt. It holds no data of its own.
/// </summary>
public sealed class FeatureRow : Notifier
{
    public FeatureRow(Feature<Point> feature)
    {
        Feature = feature ?? throw new ArgumentNullException(nameof(feature));
    }

    /// <summary>The data source's own feature object.</summary>
    public Feature<Point> Feature { get; }

    public FeatureStatus Status => Feature.Status;

    /// <summary>The feature's own dictionary: the grid's columns read and write it (<c>Attributes[name]</c>).</summary>
    public Dictionary<string, object> Attributes => Feature.Attributes;

    public DateTime? LastAddOrUpdate => Feature.LastAddOrUpdate;

    /// <summary>Makes the grid read the feature's state and values again.</summary>
    public void Refresh()
    {
        RaisePropertyChanged(nameof(Status));
        RaisePropertyChanged(nameof(LastAddOrUpdate));
        RaisePropertyChanged(nameof(Attributes));
    }
}
