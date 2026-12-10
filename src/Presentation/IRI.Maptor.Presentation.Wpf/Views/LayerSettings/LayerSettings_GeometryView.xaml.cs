using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;

using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.ViewModels.LayerSettings;

namespace IRI.Maptor.Presentation.Wpf.Controls.LayerSettings;

/// <summary>Layer Settings › Geometry (LayerSettings_GeometryViewModel).</summary>
public partial class LayerSettings_GeometryView : UserControl
{
    private LayerSettings_GeometryViewModel? _viewModel;

    public LayerSettings_GeometryView()
    {
        InitializeComponent();

        DataContextChanged += (_, _) =>
        {
            if (_viewModel is not null)
                _viewModel.SelectProblemRequested -= SelectProblem;

            _viewModel = DataContext as LayerSettings_GeometryViewModel;

            if (_viewModel is not null)
                _viewModel.SelectProblemRequested += SelectProblem;
        };
    }

    // a DataGrid's selected rows cannot be bound, so the view hands them over
    private void problemsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_viewModel is not null)
            _viewModel.SelectedProblems = problemsGrid.SelectedItems.OfType<GeometryProblemRow>().ToList();
    }

    // the view model's choice (after a check: the row that was selected before it)
    private void SelectProblem(GeometryProblemRow? row)
    {
        if (ReferenceEquals(problemsGrid.SelectedItem, row) && problemsGrid.SelectedItems.Count <= 1)
            return;

        problemsGrid.SelectedItem = row;

        if (row is not null)
            problemsGrid.ScrollIntoView(row);
    }

    // the menu is for the selected rows: a right-click on a row outside the selection selects that row first
    private void problemsGrid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DataGridRowFinder.RowOf(e.OriginalSource) is { IsSelected: false } row)
            problemsGrid.SelectedItem = row.Item;
    }
}
