using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.ViewModels.Map;
using IRI.Maptor.Tests.Common;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>The legend's layer-name box: typing waits for the binding's delay, clearing does not.</summary>
[Collection(WpfCollection.Name)]
public class MapLegendFilterBoxTest
{
    [Fact]
    public void ClearingTheBoxClearsTheFilterAtOnce()
    {
        Run((box, legend) =>
        {
            legend.LayerNameFilterText = "match";
            Pump();

            Assert.Equal("match", box.Text);

            box.Clear();

            Assert.Equal(string.Empty, legend.LayerNameFilterText);
        });
    }

    [Fact]
    public void TypingStillWaits()
    {
        Run((box, legend) =>
        {
            box.Text = "match";

            Assert.Equal(string.Empty, legend.LayerNameFilterText);
        });
    }

    private static void Run(Action<TextBox, LegendViewModel> check)
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Maptor.All.xaml", UriKind.Absolute)
            });

            var legend = new LegendViewModel();
            var view = new MapLegendView { LegendViewModel = legend };

            var window = new Window
            {
                Content = view,
                Width = 400,
                Height = 300,
                Left = -4000,
                ShowActivated = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual
            };

            try
            {
                window.Show();
                Pump();

                check(Assert.IsType<TextBox>(view.FindName("layerNameFilterBox")), legend);
            }
            finally
            {
                window.Close();
            }
        });
    }

    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
}
