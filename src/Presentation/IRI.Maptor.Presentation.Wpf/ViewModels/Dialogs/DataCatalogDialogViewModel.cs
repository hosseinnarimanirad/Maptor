using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows.Data;

using IRI.Maptor.Presentation.Core.DataCatalog;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Models.DataCatalog;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Dialogs;

/// <summary>
/// The data catalog dialog: the open data sources of a catalog with a search box and a category filter, the details of
/// the picked one (publisher, licence, credit line) with its downloadable files, and its actions: put it on the map,
/// or open its web page. The dialog only returns what was picked; putting it on the map is the caller's job.
/// </summary>
public class DataCatalogDialogViewModel : DialogViewModelBase
{
    private string _searchText = string.Empty;
    private CategoryOption _selectedCategory;
    private DataCatalogItem? _selectedItem;

    /// <param name="library">Where downloads are kept; without it and <paramref name="downloader"/> no download is offered.</param>
    public DataCatalogDialogViewModel(IReadOnlyList<DataCatalogEntry> entries, LocalDataLibrary? library = null, FileDownloader? downloader = null)
    {
        var l = LocalizationManager.Instance;

        Items = entries.Select(e => new DataCatalogItem(e, library is null || downloader is null
                ? null
                : e.Downloads.Select(d => new DataCatalogDownloadItem(e, d, library, downloader, AddToMap)).ToList()))
            .ToList();

        // "All", then the categories that have an entry, in the enum's order
        Categories = new[] { new CategoryOption(null, l["dialog_dataCatalog_allCategories"]) }
            .Concat(Items.Select(i => i.Entry.Category).Distinct().OrderBy(c => c)
                         .Select(c => new CategoryOption(c, l[DataCatalogItem.CategoryKey(c)])))
            .ToList();

        _selectedCategory = Categories[0];

        View = CollectionViewSource.GetDefaultView(Items);
        View.Filter = o => IsShown((DataCatalogItem)o);
        View.GroupDescriptions.Add(new PropertyGroupDescription(nameof(DataCatalogItem.CategoryText)));

        AddToMapCommand = new RelayCommand(_ => AddToMap(), _ => SelectedItem?.CanAddToMap == true);
        OpenWebPageCommand = new RelayCommand(_ => OpenWebPage(), _ => SelectedItem?.HasHomePage == true);
        CloseCommand = new RelayCommand(_ => Close());

        SelectedItem = Items.FirstOrDefault();
    }

    public string Title => LocalizationManager.Instance["dialog_dataCatalog_title"];

    public IReadOnlyList<DataCatalogItem> Items { get; }

    public ICollectionView View { get; }

    public IReadOnlyList<CategoryOption> Categories { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            _searchText = value ?? string.Empty;
            RaisePropertyChanged();
            RefreshView();
        }
    }

    public CategoryOption SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            // a combo box hands back null while its list changes
            _selectedCategory = value ?? Categories[0];
            RaisePropertyChanged();
            RefreshView();
        }
    }

    public DataCatalogItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            _selectedItem = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(HasSelection));
            RaisePropertyChanged(nameof(ShowsNotYetHint));
            AddToMapCommand.RaiseCanExecuteChanged();
            OpenWebPageCommand.RaiseCanExecuteChanged();
        }
    }

    public bool HasSelection => SelectedItem is not null;

    /// <summary>The picked source cannot be put on the map from here yet; the dialog says so and offers its web page.</summary>
    public bool ShowsNotYetHint => SelectedItem is { IsUsableFromHere: false };

    /// <summary>The footer's line: how many of the sources the filter shows.</summary>
    public string StatusText => string.Format(LocalizationManager.Instance.CurrentCulture, LocalizationManager.Instance["dialog_dataCatalog_count"], View.Cast<object>().Count(), Items.Count);

    public RelayCommand AddToMapCommand { get; }

    public RelayCommand OpenWebPageCommand { get; }

    public RelayCommand CloseCommand { get; }

    /// <summary>What to put on the map, or null when the dialog was only closed.</summary>
    public DataCatalogDialogResult? Result { get; private set; }

    private bool IsShown(DataCatalogItem item)
    {
        if (SelectedCategory.Category is { } category && item.Entry.Category != category)
            return false;

        var text = SearchText.Trim();

        return text.Length == 0 || item.Matches(text);
    }

    private void RefreshView()
    {
        View.Refresh();

        // keep the details on a row that is still listed
        if (SelectedItem is null || !View.Contains(SelectedItem))
            SelectedItem = View.Cast<DataCatalogItem>().FirstOrDefault();

        RaisePropertyChanged(nameof(StatusText));
    }

    private void AddToMap()
    {
        if (SelectedItem?.CanAddToMap != true)
            return;

        Result = new DataCatalogDialogResult(SelectedItem.Entry, null, null);

        DialogResult = true;
        RequestClose?.Invoke();
    }

    /// <summary>A downloaded file's "Add to map".</summary>
    private void AddToMap(DataCatalogDownloadItem download)
    {
        if (download.LocalFile is null)
            return;

        Result = new DataCatalogDialogResult(download.Entry, download.Download, download.LocalFile.Path);

        CancelDownloads();

        DialogResult = true;
        RequestClose?.Invoke();
    }

    /// <summary>
    /// Stops every running download. Downloads belong to the open dialog: the view calls this when the window
    /// closes, however it is closed.
    /// </summary>
    public void CancelDownloads()
    {
        foreach (var download in Items.SelectMany(i => i.Downloads))
            download.Cancel();
    }

    private void OpenWebPage()
    {
        if (SelectedItem?.HasHomePage != true)
            return;

        try
        {
            Process.Start(new ProcessStartInfo(SelectedItem.HomePage) { UseShellExecute = true, Verb = "open" });
        }
        catch (Exception ex)
        {
            // no browser, or the shell refused: nothing to do about it here
            Debug.WriteLine($"DataCatalogDialogViewModel > OpenWebPage: {ex.Message}");
        }
    }

    private void Close()
    {
        CancelDownloads();

        Result = null;
        DialogResult = null;
        RequestClose?.Invoke();
    }

    /// <summary>
    /// What the dialog returns: the entry, and for a downloaded file its description and its path on the disk (both
    /// null for an entry that is put on the map as it is, a base map).
    /// </summary>
    public record DataCatalogDialogResult(DataCatalogEntry Entry, DataCatalogDownload? Download, string? FilePath);

    /// <summary>One choice of the category filter; a null category is "All".</summary>
    public record CategoryOption(DataCatalogCategory? Category, string Title)
    {
        public override string ToString() => Title;
    }
}
