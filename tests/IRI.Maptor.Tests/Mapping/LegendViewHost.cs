using System;
using System.Windows;
using System.Windows.Threading;

using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>Shows a legend view in an off-screen window, with the resources an application gives it.</summary>
internal static class LegendViewHost
{
    /// <summary>Call from any thread; <paramref name="create"/> and <paramref name="check"/> run on the WPF test thread.</summary>
    public static void Run<TView>(Func<TView> create, Action<TView> check) where TView : FrameworkElement
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Maptor.All.xaml", UriKind.Absolute)
            });

            var view = create();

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

                check(view);
            }
            finally
            {
                window.Close();
            }
        });
    }

    public static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
}
