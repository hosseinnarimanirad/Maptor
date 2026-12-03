using System;
using System.Linq;
using System.Diagnostics;
using System.ComponentModel;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using IRI.Maptor.Core.Common.Primitives;
using IRI.Maptor.Core.SpatialReferenceSystem;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Models;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Map;

/// <summary>
/// The coordinate panel of one map: the coordinate systems it offers, the one in use, and the
/// position it is showing.
/// </summary>
/// <remarks>
/// <para>
/// Each panel owns its items. <see cref="SpatialReferenceItems"/> hands out a new item on every
/// call, so two maps in one process no longer share one selected flag and one pair of values.
/// </para>
/// <para>
/// There are two notions of "the system": <see cref="SelectedItem"/> is what is shown now, and
/// <see cref="PreferredMode"/> is what the user asked for. They differ only while the preferred
/// system is not offered yet (a host adds its extra systems after the stored choice is read); the
/// panel then shows the first system and switches as soon as the preferred one is added. Falling
/// back never changes the preference, so it is never written over the stored choice.
/// </para>
/// </remarks>
public class CoordinatePanelViewModel : Notifier
{
    private readonly List<SpatialReferenceItem> _trackedItems = new List<SpatialReferenceItem>();

    /// <summary>True while this class sets the items' selected flags itself.</summary>
    private bool _isSyncingSelection;

    /// <summary>The last position handed in (longitude, latitude), null before the first one.</summary>
    private Point? _position;

    public ObservableCollection<SpatialReferenceItem> SpatialReferences { get; } = new ObservableCollection<SpatialReferenceItem>();

    private SpatialReferenceItem? _selectedItem;

    /// <summary>The system in use. Setting it is a choice: it becomes the preferred system too.</summary>
    public SpatialReferenceItem? SelectedItem
    {
        get { return _selectedItem; }
        set
        {
            if (value is null || !SpatialReferences.Contains(value))
                return;

            Show(value);

            Prefer(value.CoordinateDisplayMode);
        }
    }

    private CoordinateDisplayMode _preferredMode = CoordinateDisplayMode.GeodeticDecimal;

    /// <summary>
    /// The system the user wants. The host sets it from its stored settings; the panel sets it when
    /// the user picks a system. Setting it selects that system when it is offered.
    /// </summary>
    public CoordinateDisplayMode PreferredMode
    {
        get { return _preferredMode; }
        set
        {
            Prefer(value);

            ApplyPreferredMode();
        }
    }

    /// <summary>Raised when <see cref="PreferredMode"/> changes, so the host can store it.</summary>
    public event Action<CoordinateDisplayMode>? PreferredModeChanged;


    public CoordinatePanelViewModel()
    {
        SpatialReferences.CollectionChanged += (sender, e) => OnItemsChanged();

        SpatialReferences.Add(SpatialReferenceItems.GeodeticWgs84);
        SpatialReferences.Add(SpatialReferenceItems.GeodeticDmsWgs84);
        SpatialReferences.Add(SpatialReferenceItems.UtmWgs84);
    }


    /// <summary>
    /// Shows a new position (longitude, latitude on WGS84) in the system in use. Called on every
    /// mouse move.
    /// </summary>
    public void SetPosition(Point geodeticPoint)
    {
        _position = geodeticPoint;

        Refresh(_selectedItem);
    }

    /// <summary>Set by <see cref="SetPrecision"/>; null while the items keep their own default.</summary>
    private (int latLong, int xy)? _precision;

    /// <summary>
    /// How many decimals the values show, for degrees and for metres, in every system of this
    /// panel, also those added later. The map passes its copy-to-clipboard precisions, so the panel
    /// shows a position the way it is copied.
    /// </summary>
    public void SetPrecision(int latLongPrecision, int xyPrecision)
    {
        _precision = (latLongPrecision, xyPrecision);

        foreach (var item in SpatialReferences)
            item.SetPrecision(latLongPrecision, xyPrecision);

        Refresh(_selectedItem);
    }

    private void Refresh(SpatialReferenceItem? item)
    {
        if (item is null || _position is null)
            return;

        try
        {
            item.Update(_position);
        }
        catch (Exception ex)
        {
            // A position that cannot be shown leaves the fields empty; keeping the previous numbers
            // would show a wrong place as if it were the current one.
            item.Clear();

            Debug.WriteLine($"Coordinate panel: {ex.Message}");
        }
    }

    private void OnItemsChanged()
    {
        foreach (var item in _trackedItems.Except(SpatialReferences).ToList())
        {
            item.PropertyChanged -= Item_PropertyChanged;

            _trackedItems.Remove(item);
        }

        foreach (var item in SpatialReferences.Except(_trackedItems).ToList())
        {
            if (_precision is not null)
                item.SetPrecision(_precision.Value.latLong, _precision.Value.xy);

            item.PropertyChanged += Item_PropertyChanged;

            _trackedItems.Add(item);
        }

        ApplyPreferredMode();
    }

    /// <summary>
    /// Selects the preferred system when it is offered; otherwise keeps the current one, or falls
    /// back to the first.
    /// </summary>
    private void ApplyPreferredMode()
    {
        var item = SpatialReferences.FirstOrDefault(i => i.CoordinateDisplayMode == _preferredMode);

        if (item is null && (_selectedItem is null || !SpatialReferences.Contains(_selectedItem)))
            item = SpatialReferences.FirstOrDefault();

        if (item is not null)
            Show(item);
        else if (SpatialReferences.Count == 0)
            Show(null);
    }

    private void Prefer(CoordinateDisplayMode mode)
    {
        if (_preferredMode == mode)
            return;

        _preferredMode = mode;

        RaisePropertyChanged(nameof(PreferredMode));

        PreferredModeChanged?.Invoke(mode);
    }

    /// <summary>Makes an item the one in use, with the current position already in it.</summary>
    private void Show(SpatialReferenceItem? item)
    {
        _isSyncingSelection = true;

        try
        {
            foreach (var other in SpatialReferences)
                other.IsSelected = ReferenceEquals(other, item);
        }
        finally
        {
            _isSyncingSelection = false;
        }

        if (ReferenceEquals(_selectedItem, item))
            return;

        // Before the change is announced, so the view never shows the item's old numbers.
        Refresh(item);

        _selectedItem = item;

        RaisePropertyChanged(nameof(SelectedItem));
    }

    /// <summary>The list's radio buttons write an item's selected flag; that is the user's choice.</summary>
    private void Item_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isSyncingSelection || e.PropertyName != nameof(SpatialReferenceItem.IsSelected))
            return;

        if (sender is SpatialReferenceItem item && item.IsSelected)
            SelectedItem = item;
    }
}
