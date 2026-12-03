using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using IRI.Maptor.Presentation.Wpf.ViewModels.CoordinateEditor;

using Point = IRI.Maptor.Core.Common.Primitives.Point;
using IRI.Maptor.Presentation.Core.Models;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// Interaction logic for LineStringEditorView.xaml
/// </summary>
public partial class GeometryEditorView : NotifiableUserControl
{
    public static readonly DependencyProperty IsEditableProperty =
        DependencyProperty.Register(
            nameof(IsEditable),
            typeof(bool),
            typeof(GeometryEditorView),
            new PropertyMetadata(false, OnIsEditableChanged));

    public bool IsEditable
    {
        get => (bool)GetValue(IsEditableProperty);
        set => SetValue(IsEditableProperty, value);
    }

    private static void OnIsEditableChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is GeometryEditorView view && view.DataContext is GeometryEditorViewModel presenter)
        {
            presenter.IsEditable = (bool)e.NewValue;
            //// Also update CurrentPart if in multi-line mode
            //if (presenter.CurrentPart != null)
            //{
            //    presenter.CurrentPart.IsEditable = (bool)e.NewValue;
            //}
        }
    }

    public event Action<Point>? RequestZoomToPoint;
    public event Action<Point>? RequestFlashPoint;
    public event Action<Point>? RequestPanToPoint;
    public event Action<NotifiablePoint>? RequestCopyCoordinate;

    public GeometryEditorView()
    {
        InitializeComponent();
        this.DataContextChanged += LineStringEditorView_DataContextChanged;

        // (No LanguageChanged handler: it did nothing, and the static event kept every opened view alive.)
    }

    private GeometryEditorViewModel? _currentPresenter;
    //private LineStringEditorPresenter? _currentPartPresenter;

    private void LineStringEditorView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is GeometryEditorViewModel oldPresenter)
        {
            //oldPresenter.RequestPanToPoint -= Presenter_RequestPanToPoint;
            //oldPresenter.RequestZoomToPoint -= Presenter_RequestZoomToPoint;
            //oldPresenter.RequestCopyCoordinate -= Presenter_RequestCopyCoordinate;
            //oldPresenter.PropertyChanged -= Presenter_PropertyChanged;
        }

        if (e.NewValue is GeometryEditorViewModel presenter)
        {
            _currentPresenter = presenter;
            presenter.IsEditable = IsEditable;
            //presenter.RequestPanToPoint += Presenter_RequestPanToPoint;
            //presenter.RequestZoomToPoint += Presenter_RequestZoomToPoint;
            //presenter.RequestCopyCoordinate += Presenter_RequestCopyCoordinate;
            //presenter.PropertyChanged += Presenter_PropertyChanged;

            // Subscribe to CurrentPart if in multi-line mode
            //UpdateCurrentPartSubscription();
        }
    }
      
    private void Presenter_RequestPanToPoint(NotifiablePoint pointInfo)
    {
        var point = new Point(pointInfo.X, pointInfo.Y);
        RequestPanToPoint?.Invoke(point);
    }

    private void Presenter_RequestZoomToPoint(NotifiablePoint pointInfo)
    {
        var point = new Point(pointInfo.X, pointInfo.Y);
        RequestZoomToPoint?.Invoke(point);
    }

    private void Presenter_RequestCopyCoordinate(NotifiablePoint pointInfo)
    {
        RequestCopyCoordinate?.Invoke(pointInfo);
    }

    // the line of a vertex picked on the map may be out of sight in a long list
    private void PartList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (partList.SelectedItem is { } selected)
            partList.ScrollIntoView(selected);
    }

    // a double click on a line of the list: the map goes to that polygon, ring or part (the first click selected it)
    private void PartListItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || sender is not ListBoxItem { DataContext: IRI.Maptor.Presentation.Wpf.Models.CoordinateEditor.GeometryPartNode node })
            return;

        if (DataContext is not GeometryEditorViewModel editor || !ReferenceEquals(editor.SelectedPartNode, node))
            return;

        if (editor.ZoomToSelectedPartNodeCommand.CanExecute(null))
            editor.ZoomToSelectedPartNodeCommand.Execute(null);

        e.Handled = true;
    }

    //
    private void DataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    { 
        // in order to automatically scroll into the selected row
        dataGrid.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (dataGrid.SelectedItem is null)
                return; 

            dataGrid.ScrollIntoView(dataGrid.SelectedItem);
        }), System.Windows.Threading.DispatcherPriority.Background);

    }

    #region X and Y typed in their cells

    // What the cell showed when it was opened (in the grid's coordinate system and precision): the box starts with it,
    // and a box closed with the same text moves nothing (no step of undo for a cell only looked at).
    private string? _cellTextBeforeEdit;

    // a cell is open for typing: Insert belongs to the box then, not to the grid's "insert a point"
    private bool _isTypingInCell;

    private void DataGrid_BeginningEdit(object sender, DataGridBeginningEditEventArgs e)
        => _cellTextBeforeEdit = FindDescendant<TextBlock>(e.Column.GetCellContent(e.Row))?.Text;

    private void DataGrid_PreparingCellForEdit(object sender, DataGridPreparingCellForEditEventArgs e)
    {
        if (FindDescendant<TextBox>(e.EditingElement) is not { } box)
            return;

        _isTypingInCell = true;

        // typing on a cell opens it with what was typed, as in a spreadsheet; F2 and a double-click keep the value
        var typed = (e.EditingEventArgs as TextCompositionEventArgs)?.Text;

        box.Text = string.IsNullOrEmpty(typed) ? _cellTextBeforeEdit ?? string.Empty : typed;

        // once the box is in the tree: focus, and the caret after a typed character or the whole value selected
        box.Dispatcher.BeginInvoke(new Action(() =>
        {
            box.Focus();

            if (string.IsNullOrEmpty(typed))
                box.SelectAll();
            else
                box.CaretIndex = box.Text.Length;
        }), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void DataGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        // Esc: the old value stays
        if (e.EditAction != DataGridEditAction.Commit || (e.Column != xColumn && e.Column != yColumn))
        {
            _isTypingInCell = false;

            return;
        }

        var box = FindDescendant<TextBox>(e.EditingElement);

        var text = box?.Text;

        if (text == _cellTextBeforeEdit ||
            DataContext is not GeometryEditorViewModel editor || e.Row.Item is not IRI.Maptor.Presentation.Wpf.Models.Locateable point ||
            editor.TrySetCoordinate(point, isX: e.Column == xColumn, text))
        {
            _isTypingInCell = false;

            return;
        }

        // not a coordinate: the cell stays open and red until the value is put right, or Esc
        e.Cancel = true;

        if (box is not null)
        {
            box.SetResourceReference(Control.BorderBrushProperty, "IRI.Maptor.Brushes.Invalid");
            box.ToolTip = IRI.Maptor.Presentation.Core.Localization.LocalizationManager.Instance["dialog_goto_statusInvalid"];
            box.SelectAll();
            box.Focus();
        }
    }

    private void DataGrid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_isTypingInCell && e.Key == Key.Insert)
            e.Handled = true;
    }

    private static T? FindDescendant<T>(DependencyObject? root) where T : DependencyObject
    {
        if (root is null)
            return null;

        if (root is T found)
            return found;

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            if (FindDescendant<T>(VisualTreeHelper.GetChild(root, i)) is { } child)
                return child;
        }

        return null;
    }

    #endregion
}

