using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Models.Settings;
using IRI.Maptor.Tests.Common;

using MahApps.Metro.Controls;

using Xunit;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>The shared settings cards in a real (off-screen) window: every binding resolves, and the attribute table card writes the settings.</summary>
[Collection(WpfCollection.Name)]
public class MapSettingsCardsViewTest
{
    [Fact]
    public void Cards_BindToTheSettings_AndWriteTheTablesChoices()
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            var general = new GeneralSettings
            {
                FeatureTable_UseMultiRowTabs = true,
                FeatureTable_ExportCalendar = ExportCalendar.Persian,
                FeatureTable_ExportTimeZone = ExportTimeZone.Iran,
            };

            var context = new { MapSettings = new MapSettingsModel(new MapSettings()), GeneralSettings = new GeneralSettingsModel(general) };

            var view = new MapSettingsCardsView { DataContext = context };

            var window = new Window
            {
                Content = view,
                Width = 560,
                Height = 900,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -10000,
                Top = -10000,
                ShowInTaskbar = false,
                ShowActivated = false,
            };

            var errors = new StringWriter();
            var listener = new TextWriterTraceListener(errors);
            var source = PresentationTraceSources.DataBindingSource;
            var level = source.Switch.Level;

            source.Listeners.Add(listener);
            source.Switch.Level = SourceLevels.Error;

            try
            {
                window.Show();
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

                listener.Flush();

                Assert.DoesNotContain("MapSettings", errors.ToString());
                Assert.DoesNotContain("GeneralSettings", errors.ToString());

                var radios = Descendants(view).OfType<RadioButton>().ToList();

                RadioButton Radio(object value) => Assert.Single(radios, r =>
                    r.GetBindingExpression(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty).ParentBinding.ConverterParameter as string == value.ToString());

                Assert.Equal(5, radios.Count);
                Assert.True(Radio(ExportCalendar.Persian).IsChecked);
                Assert.True(Radio(ExportTimeZone.Iran).IsChecked);

                Radio(ExportCalendar.Gregorian).IsChecked = true;
                Radio(ExportTimeZone.Local).IsChecked = true;

                // the two groups do not untick each other
                Assert.Equal(ExportCalendar.Gregorian, general.FeatureTable_ExportCalendar);
                Assert.Equal(ExportTimeZone.Local, general.FeatureTable_ExportTimeZone);
                Assert.False(Radio(ExportCalendar.Persian).IsChecked);
                Assert.True(Radio(ExportCalendar.Gregorian).IsChecked);

                var tabs = Assert.Single(Descendants(view).OfType<ToggleSwitch>(), s =>
                    s.GetBindingExpression(ToggleSwitch.IsOnProperty).ParentBinding.Path.Path == "GeneralSettings.FeatureTable_UseMultiRowTabs");

                Assert.True(tabs.IsOn);

                tabs.IsOn = false;

                Assert.False(general.FeatureTable_UseMultiRowTabs);
            }
            finally
            {
                source.Listeners.Remove(listener);
                source.Switch.Level = level;
                window.Close();
            }
        });
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);

            yield return child;

            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }
}
