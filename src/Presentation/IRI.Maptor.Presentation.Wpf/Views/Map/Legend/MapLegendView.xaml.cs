using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using System.Collections.ObjectModel;

using IRI.Maptor.Extensions;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Presentation.Wpf.ViewModels.Map;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Layers;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// Interaction logic for MapLegendWithOptions.xaml
/// </summary>
public partial class MapLegendView : NotifiableUserControl
{
    public MapLegendView()
    {
        InitializeComponent();
    }


    public LegendViewModel LegendViewModel
    {
        get { return (LegendViewModel)GetValue(LegendViewModelProperty); }
        set { SetValue(LegendViewModelProperty, value); }
    }

    public static readonly DependencyProperty LegendViewModelProperty =
        DependencyProperty.Register(nameof(LegendViewModel),
                                    typeof(LegendViewModel),
                                    typeof(MapLegendView),
                                    new PropertyMetadata(new PropertyChangedCallback((dp, dpE) =>
                                    {
                                        var control = dp as MapLegendView;

                                        var obj = dpE.NewValue as LegendViewModel;

                                        if (obj is null || control is null) return;

                                        obj.RequestRefreshView = async () =>
                                        {
                                            var cvs = control.Resources["collectionViewSource"] as CollectionViewSource;

                                            if (cvs?.View != null)
                                            {
                                                await control.Dispatcher.InvokeAsync(() => cvs.View.Refresh(), DispatcherPriority.Normal);
                                            }
                                        };

                                        obj.RequestApplyFilter = async () => await control.Dispatcher.InvokeAsync(
                                            () => (control.Resources["collectionViewSource"] as CollectionViewSource)?.View?.RefreshIfFilterResultChanged(control.PassesFilter),
                                            DispatcherPriority.Normal);

                                        // The filter rejects every layer while LegendViewModel is null. When the layers
                                        // are added in the same turn as the DataContext, the view is built before this
                                        // binding arrives, so they were all filtered out and the list stayed empty.
                                        (control.Resources["collectionViewSource"] as CollectionViewSource)?.View?.Refresh();
                                    })));


    //public string GroupName
    //{
    //    get { return (string)GetValue(GroupNameProperty); }
    //    set { SetValue(GroupNameProperty, value); }
    //}
    //public static readonly DependencyProperty GroupNameProperty =
    //    DependencyProperty.Register(nameof(GroupName), typeof(string), typeof(MapLegendView), new PropertyMetadata("A"));


    //public bool EnableFilterMode
    //{
    //    get { return (bool)GetValue(EnableFilterModeProperty); }
    //    set { SetValue(EnableFilterModeProperty, value); }
    //}
    //public static readonly DependencyProperty EnableFilterModeProperty =
    //    DependencyProperty.Register(nameof(EnableFilterMode), typeof(bool), typeof(MapLegendView), new PropertyMetadata(true));


    public bool ShowVectorLayers
    {
        get { return (bool)GetValue(ShowVectorLayersProperty); }
        set { SetValue(ShowVectorLayersProperty, value); }
    }
    public static readonly DependencyProperty ShowVectorLayersProperty =
        DependencyProperty.Register(nameof(ShowVectorLayers), typeof(bool), typeof(MapLegendView), new PropertyMetadata(true));


    public bool ShowRasterLayers
    {
        get { return (bool)GetValue(ShowRasterLayersProperty); }
        set { SetValue(ShowRasterLayersProperty, value); }
    }
    public static readonly DependencyProperty ShowRasterLayersProperty =
        DependencyProperty.Register(nameof(ShowRasterLayers), typeof(bool), typeof(MapLegendView), new PropertyMetadata(true));


    public double TitleFontSize
    {
        get { return (double)GetValue(TitleFontSizeProperty); }
        set { SetValue(TitleFontSizeProperty, value); }
    }
    public static readonly DependencyProperty TitleFontSizeProperty =
        DependencyProperty.Register(nameof(TitleFontSize), typeof(double), typeof(MapLegendView), new PropertyMetadata(13.0));


    public bool ShowTools
    {
        get { return (bool)GetValue(ShowToolsProperty); }
        set
        {
            SetValue(ShowToolsProperty, value);
            RaisePropertyChanged(nameof(ShowTools));
        }
    }

    public static readonly DependencyProperty ShowToolsProperty =
        DependencyProperty.Register(nameof(ShowTools), typeof(bool), typeof(MapLegendView), new PropertyMetadata(true));


    public bool ShowLayerColors
    {
        get { return (bool)GetValue(ShowLayerColorsProperty); }
        set { SetValue(ShowLayerColorsProperty, value); }
    }
    public static readonly DependencyProperty ShowLayerColorsProperty =
        DependencyProperty.Register(nameof(ShowLayerColors), typeof(bool), typeof(MapLegendView), new PropertyMetadata(true));



    public string TocGroup
    {
        get { return (string)GetValue(TocGroupProperty); }
        set { SetValue(TocGroupProperty, value); }
    }

    public static readonly DependencyProperty TocGroupProperty =
        DependencyProperty.Register(nameof(TocGroup), typeof(string), typeof(MapLegendView), new PropertyMetadata(LegendViewModel.DefaultTocGroup));


    //public ObservableCollection<ILayer> Layers
    //{
    //    get { return (ObservableCollection<ILayer>)GetValue(LayersProperty); }
    //    set { SetValue(LayersProperty, value); }
    //}
    //public static readonly DependencyProperty LayersProperty =
    //    DependencyProperty.Register(nameof(Layers), typeof(ObservableCollection<ILayer>), typeof(MapLegendView), new PropertyMetadata(null));


    // the binding's delay saves a filter run per key typed; there is nothing to wait for once the box is empty
    private void layerNameFilterBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox { Text.Length: 0 } box)
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }


    private void CollectionViewSource_Filter(object sender, FilterEventArgs e) => e.Accepted = PassesFilter(e.Item);

    private bool PassesFilter(object item)
    {
        if (item is not ILayer layer || LegendViewModel is null)
            return false;

        if (string.IsNullOrWhiteSpace(this.TocGroup) || !this.TocGroup.EqualsIgnoreCase(layer.TocGroup))
            return false;

        var passesTypeFilter =
            (ShowVectorLayers && layer.Type == LayerType.VectorLayer) ||
            (ShowRasterLayers && layer.Type == LayerType.Raster) ||
            (ShowRasterLayers && layer.Type == LayerType.ImagePyramid) ||
            layer.Type == LayerType.GroupLayer;

        return passesTypeFilter && LegendViewModel.IsFilterPassedCached(layer);
    }

    //private static bool IsDataSourceKindAllowed(ILayer layer, List<DataSourceKind> allowedKinds)
    //{
    //    var kind = layer.DataSource?.DataSourceKind ?? DataSourceKind.Other;
    //    return allowedKinds.Contains(kind);
    //}
}
