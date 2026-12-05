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
/// the picked one (publisher, licence, credit line), and its two actions: put it on the map, or open its web page.
/// The dialog only returns the picked entry; putting it on the map is the caller's job.
/// </summary>
public class DataCatalogDialogViewModel : DialogViewModelBase
{
    private string _searchText = string.Empty;
    private CategoryOption _selectedCategory;
    private DataCatalogItem? _selectedItem;

    public DataCatalogDialogViewModel(IReadOnlyList<DataCatalogEntry> entries)
    {
        var l = LocalizationManager.Instance;

        Items = entries.Select(e => new DataCatalogItem(e)).ToList();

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
    public bool ShowsNotYetHint => SelectedItem is { CanAddToMap: false };

    /// <summary>The footer's line: how many of the sources the filter shows.</summary>
    public string StatusText => string.Format(LocalizationManager.Instance.CurrentCulture, LocalizationManager.Instance["dialog_dataCatalog_count"], View.Cast<object>().Count(), Items.Count);

    public RelayCommand AddToMapCommand { get; }

    public RelayCommand OpenWebPageCommand { get; }

    public RelayCommand CloseCommand { get; }

    /// <summary>The entry to put on the map, or null when the dialog was only closed.</summary>
    public DataCatalogEntry? Result { get; private set; }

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

        Result = SelectedItem.Entry;

        DialogResult = true;
        RequestClose?.Invoke();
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
        Result = null;
        DialogResult = null;
        RequestClose?.Invoke();
    }

    /// <summary>One choice of the category filter; a null category is "All".</summary>
    public record CategoryOption(DataCatalogCategory? Category, string Title)
    {
        public override string ToString() => Title;
    }
}
