using System.Collections.Generic;
using System.Windows;
using System.Windows.Threading;

using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// MapCapabilities: what the map's own user interface may offer, decided by a rule of the application. Everything is
/// allowed until a rule is given; the sketch bar's geometry details button follows the rule and its refresh.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapCapabilitiesTest
{
    private sealed class TestMap : MapViewModelBase
    {
    }

    [Fact]
    public void WithNoRule_EverythingIsAllowed()
    {
        var capabilities = new MapCapabilities();

        Assert.True(capabilities.Has(MapCapability.GeometryDetails));
        Assert.True(capabilities[nameof(MapCapability.GeometryDetails)]);
    }

    [Fact]
    public void ARule_Decides_AndNullAllowsAgain()
    {
        var capabilities = new MapCapabilities();

        capabilities.SetRule(_ => false);

        Assert.False(capabilities.Has(MapCapability.GeometryDetails));
        Assert.False(capabilities[nameof(MapCapability.GeometryDetails)]);

        capabilities.SetRule(null);

        Assert.True(capabilities.Has(MapCapability.GeometryDetails));
    }

    [Fact]
    public void AnUnknownName_IsNotAllowed()
    {
        var capabilities = new MapCapabilities();

        Assert.False(capabilities["GeometryDetail"]);
        Assert.False(capabilities["999"]);
        Assert.False(capabilities[""]);
    }

    [Fact]
    public void SetRuleAndRefresh_TellTheBindings()
    {
        var capabilities = new MapCapabilities();

        var raised = new List<string?>();

        capabilities.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        capabilities.SetRule(_ => true);
        capabilities.Refresh();

        Assert.Equal(new[] { "Item[]", "Item[]" }, raised);
    }

    [Fact]
    public void TheRule_IsAskedEveryTime()
    {
        var allowed = false;

        var capabilities = new MapCapabilities();

        capabilities.SetRule(_ => allowed);

        Assert.False(capabilities.Has(MapCapability.GeometryDetails));

        allowed = true;

        Assert.True(capabilities.Has(MapCapability.GeometryDetails));
    }

    [Fact]
    public void SketchBarButton_FollowsTheEditAndTheCapability()
    {
        WpfTestHost.Run(() =>
        {
            WpfTestHost.EnsureMahAppsResources();

            // converters, shapes and fonts come from the application, as in the apps
            foreach (var dictionary in new[] { "Assets/IRI.Maptor.Converters.xaml", "Assets/Shapes/Others.xaml", "Assets/IRI.Maptor.Fonts.xaml" })
            {
                Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new System.Uri($"pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/{dictionary}", System.UriKind.Absolute)
                });
            }

            var map = new TestMap();

            // no options yet (nothing is being edited): the bindings must not fail
            map.SketchBar.Options = null!;

            var sketchBar = new SketchBarView { DataContext = map };

            var button = (FrameworkElement)sketchBar.FindName("geometryDetailsButton");

            Assert.NotNull(button);

            void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

            Settle();
            Assert.Equal(Visibility.Collapsed, button.Visibility);

            // editing a measurement: never
            map.SketchBar.Options = EditableFeatureLayerOptions.CreateDefaultForEditingMeasure(false, false);
            Settle();
            Assert.Equal(Visibility.Collapsed, button.Visibility);

            // an ordinary edit, and no rule: shown
            map.SketchBar.Options = EditableFeatureLayerOptions.CreateDefaultForEditing(false, false);
            Settle();
            Assert.Equal(Visibility.Visible, button.Visibility);

            // the application says no
            var allowed = false;
            map.Capabilities.SetRule(_ => allowed);
            Settle();
            Assert.Equal(Visibility.Collapsed, button.Visibility);

            // the user changed (sign-in): the application refreshes
            allowed = true;
            map.Capabilities.Refresh();
            Settle();
            Assert.Equal(Visibility.Visible, button.Visibility);
        });
    }
}
