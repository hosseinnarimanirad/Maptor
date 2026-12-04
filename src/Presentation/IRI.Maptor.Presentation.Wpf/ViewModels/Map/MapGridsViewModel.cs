using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows.Threading;

using IRI.Maptor.Core.Persistence.DataSources;
using IRI.Maptor.Core.Spatial.Helpers.MapGrids;

using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models.Map;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Map;

/// <summary>
/// The grids on offer and which of them are on the map — the model behind the ribbon's
/// multi-select drop-down.
/// </summary>
/// <remarks>
/// <para>
/// Several grids may be on at once, which is the point of the feature, and the one thing that has
/// to be managed centrally is where each grid's numbers sit. Every grid writes its values in the
/// same collar along the edges of the view, so the grids are laid out together, through one
/// <see cref="MapGridComposer"/>: where two values would meet, the grid switched on first keeps
/// its own. Tiers are that order of precedence; they are handed out as grids are switched on and
/// re-packed when one is switched off.
/// </para>
/// <para>
/// Checked state is <em>derived</em> from whether the layer is still on the map, never cached as a
/// separate flag. A grid's group layer is user-deletable, so it can leave by the legend as well as
/// by this menu, and a cached flag would then be wrong — the menu would claim the grid was on and
/// the next click would remove nothing. That is exactly the bug the MGRS toggle had.
/// </para>
/// </remarks>
public class MapGridsViewModel : Notifier
{
    private readonly MapViewModelBase _map;

    /// <summary>The grids drawn on the map, laid out together so they share one collar.</summary>
    private readonly MapGridComposer _composer = new MapGridComposer();

    public MapGridsViewModel(MapViewModelBase map)
    {
        _map = map;

        Items = new ObservableCollection<MapGridItemViewModel>(
            MapGridCatalog.CreateDefaults().Select(definition => new MapGridItemViewModel(this, definition)));

        MgrsItem = new MapGridItemViewModel(
            this, MapGridDefinition.Mgrs(Core.Localization.LocalizationManager.Instance["layer_mgrsGrid_title"]));
    }

    /// <summary>
    /// Takes the user's choices for how grids are drawn (the <c>Grid_*</c> map settings) and draws
    /// the grids on the map again with them.
    /// </summary>
    public void ApplySettings(IMapSettings settings)
    {
        _composer.Options = new MapGridOptions
        {
            ShowInnerValues = settings.Grid_ShowInnerValues,
            GraticuleTicks = settings.Grid_ShowGraticuleTicks,
            LabelMinorLines = settings.Grid_LabelSubdivisions,
            TurnSideValues = settings.Grid_TurnSideValues,
        };

        if (GetDrawn().Any())
            RefreshLater();
    }

    /// <summary>One entry per offered grid, checked when it is on the map.</summary>
    public ObservableCollection<MapGridItemViewModel> Items { get; }

    /// <summary>
    /// The MGRS grid. It has its own toggle on the ribbon rather than an entry in the drop-down, and
    /// it is not remembered between runs, but it is a grid like the others on the map: it writes in
    /// the same collar and never prints over another grid's values.
    /// </summary>
    public MapGridItemViewModel MgrsItem { get; }

    /// <summary>The grids of the drop-down currently drawn.</summary>
    public int ActiveCount => Items.Count(item => item.Layer is not null);

    /// <summary>Every grid that can be on the map: the drop-down's, then MGRS.</summary>
    private IEnumerable<MapGridItemViewModel> AllItems => Items.Append(MgrsItem);

    /// <summary>Every grid on the map right now.</summary>
    private List<MapGridItemViewModel> GetDrawn() => AllItems.Where(item => item.Layer is not null).ToList();

    #region Persistence

    private const char KeySeparator = ',';

    /// <summary>True while a restore is running, so the restore does not write itself back.</summary>
    private bool _isRestoring;

    /// <summary>
    /// Puts back the grids that were on when the application last closed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Called once the map can accept layers — <c>MapInitializationHelper.InitializeMapAsync</c>,
    /// after <c>MapViewer.Register</c> has wired the layer delegates. Doing it in the constructor
    /// instead would depend on this view model being built late enough, which nothing guarantees:
    /// it is created the first time the ribbon binds to it.
    /// </para>
    /// <para>Safe to call twice; the second call finds the grids already on and does nothing.</para>
    /// </remarks>
    public void RestoreFromSettings()
    {
        var stored = _map.GeneralSettings?.MapGrids_SelectedKeys;

        if (string.IsNullOrWhiteSpace(stored))
            return;

        var wanted = stored!
            .Split(new[] { KeySeparator }, StringSplitOptions.RemoveEmptyEntries)
            .Select(key => key.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        _isRestoring = true;

        try
        {
            // In catalogue order rather than in the stored order, so the label tiers come back the
            // same way round however the keys were written.
            foreach (var item in Items)
            {
                // A key from a catalogue that has since changed simply finds no item and is dropped.
                if (wanted.Contains(item.Key) && item.Layer is null)
                    Show(item);
            }
        }
        finally
        {
            _isRestoring = false;
        }
    }

    /// <summary>
    /// Writes the checked grids back to the settings. The host saves off the settings'
    /// <c>PropertyChanged</c>, so this is the whole of the save path.
    /// </summary>
    private void Persist()
    {
        if (_isRestoring || _map.GeneralSettings is null)
            return;

        var keys = string.Join(KeySeparator.ToString(), Items.Where(item => item.Layer is not null).Select(item => item.Key));

        if (_map.GeneralSettings.MapGrids_SelectedKeys == keys)
            return;

        _map.GeneralSettings.MapGrids_SelectedKeys = keys;
    }

    #endregion

    internal void Show(MapGridItemViewModel item)
    {
        if (item.Layer is not null)
            return;

        // Last in the order of precedence: the grids already on the map keep the values they have,
        // so nothing of theirs has to be drawn again.
        item.Definition.LabelTier = GetDrawn().Count;

        var layer = MapGridLayers.Create(item.Definition, composer: _composer);

        Attach(item, layer);

        // Before the layer goes on the map, so its first render is already laid out with the others.
        Compose();

        _map.AddLayer(layer);

        item.NotifyCheckedChanged();

        RaisePropertyChanged(nameof(ActiveCount));

        Persist();
    }

    internal void Hide(MapGridItemViewModel item)
    {
        var layer = item.Layer;

        if (layer is null)
            return;

        // Cleared first, so the removal this triggers finds nothing left to reconcile.
        Detach(item);

        // ClearLayer rather than RequestRemoveLayer: the latter only drops the layer from the layer
        // manager and leaves what is already drawn on the canvas, so the grid stayed visible after
        // it had been switched off. ClearLayer clears the visuals as well.
        _map.ClearLayer(layer, remove: true, forceRemove: true);

        item.NotifyCheckedChanged();

        RepackTiers();

        RaisePropertyChanged(nameof(ActiveCount));

        Persist();
    }

    /// <summary>
    /// Called when the map's layer collection changes, so a grid deleted from the legend unchecks
    /// itself here.
    /// </summary>
    /// <remarks>
    /// This runs <em>inside</em> the collection's change event, where the collection must not be
    /// touched: a redraw adds and removes layers, so it is never asked for from here directly, only
    /// posted. And a layer that leaves may be on its way back: the symbology dialog applies a
    /// change by taking the layer off the map and putting the same one on again. That grid is taken
    /// up again in the place it had, so it stays checked and keeps its precedence.
    /// </remarks>
    internal void OnLayersChanged()
    {
        var changed = false;

        foreach (var item in AllItems)
        {
            if (item.Layer is null || _map.Layers?.Contains(item.Layer) == true)
                continue;

            Detach(item);

            item.NotifyCheckedChanged();

            changed = true;
        }

        foreach (var item in AllItems)
        {
            if (item.Layer is not null || FindOwnLayerOnTheMap(item) is not { } layer)
                continue;

            // Back in at the tier it left from: the grids that closed the gap move out again.
            var tier = Math.Min(Math.Max(0, item.Definition.LabelTier), GetDrawn().Count);

            foreach (var other in GetDrawn().Where(other => other.Definition.LabelTier >= tier))
            {
                other.Definition.LabelTier++;
            }

            item.Definition.LabelTier = tier;

            Attach(item, layer);

            item.NotifyCheckedChanged();

            changed = true;
        }

        if (!changed)
            return;

        RepackTiers(isInsideALayerChange: true);

        RaisePropertyChanged(nameof(ActiveCount));

        // A grid deleted from the legend is still the user switching it off, so it must not come
        // back on the next start.
        Persist();
    }

    /// <summary>
    /// Closes the gap a removed grid leaves in the tiers, so the remaining rows of numbers sit
    /// against the edge rather than floating one row in.
    /// </summary>
    private void RepackTiers(bool isInsideALayerChange = false)
    {
        var tier = 0;

        var moved = false;

        // In the order they already have, so the grid that had precedence keeps it.
        foreach (var item in GetDrawn().OrderBy(item => item.Definition.LabelTier))
        {
            if (item.Definition.LabelTier != tier)
            {
                item.Definition.LabelTier = tier;

                moved = true;
            }

            tier++;
        }

        Compose();

        // A grid that moved up may now write values it had given way on, and may be the one that
        // draws the collar; the map just has to be asked to draw again. Same extent, so nothing is
        // refetched.
        if (!moved)
            return;

        if (isInsideALayerChange)
            RefreshLater();
        else
            _map.Refresh(false);
    }

    private bool _isRefreshPosted;

    /// <summary>
    /// Asks the map to draw again once the current layer change is over. A redraw changes the
    /// layer collection, and that throws while the collection is still reporting a change.
    /// </summary>
    private void RefreshLater()
    {
        if (_isRefreshPosted)
            return;

        _isRefreshPosted = true;

        Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() =>
        {
            _isRefreshPosted = false;

            _map.Refresh(false);
        }));
    }

    /// <summary>A layer on the map that this view model made for the grid, and no longer holds.</summary>
    private VectorLayer? FindOwnLayerOnTheMap(MapGridItemViewModel item)
        => _map.Layers?
            .OfType<VectorLayer>()
            .FirstOrDefault(layer => layer.DataSource is MapGridDataSource source
                && ReferenceEquals(source.Composer, _composer)
                && ReferenceEquals(source.Definition, item.Definition));

    #region The shared collar

    private void Attach(MapGridItemViewModel item, VectorLayer layer)
    {
        item.SetLayer(layer);

        layer.PropertyChanged += OnGridLayerPropertyChanged;
    }

    private void Detach(MapGridItemViewModel item)
    {
        if (item.Layer is not null)
            item.Layer.PropertyChanged -= OnGridLayerPropertyChanged;

        item.SetLayer(null);
    }

    /// <summary>
    /// Tells the composer which grids share the collar: the ones that are drawn and not hidden, in
    /// their order of precedence.
    /// </summary>
    private void Compose()
    {
        _composer.SetGrids(GetDrawn()
            .Where(item => item.Layer!.IsVisible)
            .OrderBy(item => item.Definition.LabelTier)
            .Select(item => item.Definition));
    }

    /// <summary>
    /// A grid hidden from the legend is still on the map but writes nothing, so it gives its room
    /// in the collar to the others, and takes it back when it is shown again.
    /// </summary>
    private void OnGridLayerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(VectorLayer.IsVisible) && e.PropertyName != nameof(VectorLayer.Visibility))
            return;

        var before = _composer.Definitions;

        Compose();

        if (!before.SequenceEqual(_composer.Definitions))
            _map.Refresh(false);
    }

    #endregion
}
