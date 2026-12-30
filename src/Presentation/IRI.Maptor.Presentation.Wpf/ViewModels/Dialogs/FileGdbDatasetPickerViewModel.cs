using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Data;

using IRI.Maptor.Core.FileGdb;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Models.FileGdb;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Dialogs;

/// <summary>
/// The file geodatabase picker: which datasets to add, grouped by feature dataset, with the reason for the ones that
/// cannot be added, and one coordinate-system choice for the ticked ones the geodatabase gives none for.
/// </summary>
public class FileGdbDatasetPickerViewModel : TickListDialogViewModel<FileGdbDatasetPickerItem>
{
    /// <summary>Up to this many datasets that can be added are all ticked at first; above it, none.</summary>
    public const int PreselectLimit = 20;

    /// <param name="geodatabaseName">The folder's name, shown in the header.</param>
    /// <param name="items">One row per dataset (<see cref="FileGdbDatasetPickerItem.Create"/>).</param>
    public FileGdbDatasetPickerViewModel(string geodatabaseName, IReadOnlyList<FileGdbDatasetPickerItem> items)
        : base(Sort(items))
    {
        GeodatabaseName = geodatabaseName;

        // before the first ticks: they refresh it
        AddCommand = new RelayCommand(_ => Add(), _ => SelectedCount > 0);

        var available = Items.Where(i => i.IsAvailable).ToList();

        if (available.Count <= PreselectLimit)
            available.ForEach(i => i.IsSelected = true);

        View = CollectionViewSource.GetDefaultView(Items);
        View.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FileGdbDatasetPickerItem.GroupName)));
    }

    // the root first, then the feature datasets by name; the catalog order within each
    private static List<FileGdbDatasetPickerItem> Sort(IReadOnlyList<FileGdbDatasetPickerItem> items)
        => items.OrderBy(i => i.FeatureDatasetName is null ? 0 : 1)
                .ThenBy(i => i.FeatureDatasetName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

    public string Title => LocalizationManager.Instance["dialog_fileGdbPicker_title"];

    public string GeodatabaseName { get; }

    public ICollectionView View { get; }

    /// <summary>The coordinate-system choice is shown, and used, when a ticked dataset needs it.</summary>
    public bool ShowsSrsChoice => Items.Any(i => i.IsSelected && i.NeedsSrs);

    public RelayCommand AddCommand { get; }

    /// <summary>The ticked datasets, and the SRID for those that need one (null when none does).</summary>
    public (IReadOnlyList<FileGdbDataset> Datasets, int? FallbackSrid)? Result { get; private set; }

    protected override void OnSelectionChanged()
    {
        base.OnSelectionChanged();

        RaisePropertyChanged(nameof(ShowsSrsChoice));
        AddCommand.RaiseCanExecuteChanged();
    }

    private void Add()
    {
        if (SelectedCount == 0)
            return;

        Result = (Items.Where(i => i.IsSelected).Select(i => i.Dataset).ToList(), ShowsSrsChoice ? SrsChoice.EffectiveSrid : null);

        Close(true);
    }
}
