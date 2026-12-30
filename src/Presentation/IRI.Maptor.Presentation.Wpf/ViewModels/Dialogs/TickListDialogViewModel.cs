using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Dialogs;

/// <summary>A row that can be ticked, unless it is not available.</summary>
public interface ITickListItem : INotifyPropertyChanged
{
    bool IsAvailable { get; }

    bool IsSelected { get; set; }
}

/// <summary>
/// The ticks of a dialog that offers a list to pick from: how many rows are ticked, "select all", and the footer's
/// line. What the rows are and what is done with the ticked ones is the derived dialog's.
/// </summary>
public abstract class TickListDialogViewModel<TItem> : DialogViewModelBase where TItem : class, ITickListItem
{
    private bool _updatingSelection;

    protected TickListDialogViewModel(IReadOnlyList<TItem> items)
    {
        Items = items;

        foreach (var item in Items)
            item.PropertyChanged += Item_PropertyChanged;

        CancelCommand = new RelayCommand(_ => Close(null));
    }

    public IReadOnlyList<TItem> Items { get; }

    public SrsChoiceViewModel SrsChoice { get; } = new();

    public int SelectedCount => Items.Count(i => i.IsSelected);

    public int AvailableCount => Items.Count(i => i.IsAvailable);

    public string SelectionText => string.Format(LocalizationManager.Instance.CurrentCulture, LocalizationManager.Instance["dialog_fileGdbPicker_selectedCount"], SelectedCount, AvailableCount);

    /// <summary>Every row that can be ticked is ticked (true), none (false), or some (null); setting it ticks all or none.</summary>
    public bool? AreAllSelected
    {
        get
        {
            var selected = SelectedCount;

            return selected == 0 ? false : selected == AvailableCount ? true : null;
        }
        set
        {
            // a tri-state check box clicked while "some" goes to null: tick all then
            var select = value != false;

            _updatingSelection = true;

            try
            {
                foreach (var item in Items)
                    item.IsSelected = select;
            }
            finally
            {
                _updatingSelection = false;
            }

            OnSelectionChanged();
        }
    }

    public string? ValidationMessage => SelectedCount == 0 ? LocalizationManager.Instance["dialog_fileGdbPicker_validationNone"] : null;

    /// <summary>The footer's line: the validation message, else how many are ticked.</summary>
    public string StatusText => ValidationMessage ?? SelectionText;

    public RelayCommand CancelCommand { get; }

    private void Item_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ITickListItem.IsSelected) && !_updatingSelection)
            OnSelectionChanged();
    }

    protected virtual void OnSelectionChanged()
    {
        RaisePropertyChanged(nameof(SelectedCount));
        RaisePropertyChanged(nameof(SelectionText));
        RaisePropertyChanged(nameof(AreAllSelected));
        RaisePropertyChanged(nameof(ValidationMessage));
        RaisePropertyChanged(nameof(StatusText));
    }

    protected void Close(bool? result)
    {
        DialogResult = result;
        RequestClose?.Invoke();
    }
}
