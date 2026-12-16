using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Models.Settings;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Mapping;

/// <summary>
/// MapCapabilities: what the map's own user interface may offer, decided by a rule of the application. Everything is
/// allowed until a rule is given; the sketch bar's geometry details button follows the rule and its refresh. The
/// user's simple interface (IMapSettings.IsSimpleMode) leaves the advanced capabilities out on top of the rule.
/// </summary>
[Collection(WpfCollection.Name)]
public class MapCapabilitiesTest
{
    private sealed class TestMap : MapViewModelBase
    {
    }

    private static readonly MapCapability[] All = System.Enum.GetValues<MapCapability>();

    [Fact]
    public void TheSimpleInterface_LeavesTheAdvancedOut_WhateverTheRuleSays()
    {
        var simple = false;

        var capabilities = new MapCapabilities(() => simple);

        Assert.All(All, c => Assert.True(capabilities.Has(c)));

        simple = true;

        Assert.All(All, c => Assert.Equal(!MapCapabilities.IsAdvanced(c), capabilities.Has(c)));
        Assert.False(capabilities[nameof(MapCapability.Trace)]);

        // the rule cannot bring them back
        capabilities.SetRule(_ => true);

        Assert.False(capabilities.Has(MapCapability.AdvancedEditTools));
    }

    [Fact]
    public void TheAdvancedInterface_StillFollowsTheRule()
    {
        var capabilities = new MapCapabilities(() => false);

        capabilities.SetRule(c => c != MapCapability.Trace);

        Assert.False(capabilities.Has(MapCapability.Trace));
        Assert.True(capabilities.Has(MapCapability.AdvancedEditTools));
        Assert.True(capabilities.Has(MapCapability.GeometryDetails));
    }

    [Fact]
    public void GeometryDetails_AdvancedEditTools_AndTrace_AreAdvanced()
    {
        Assert.True(MapCapabilities.IsAdvanced(MapCapability.GeometryDetails));
        Assert.True(MapCapabilities.IsAdvanced(MapCapability.AdvancedEditTools));
        Assert.True(MapCapabilities.IsAdvanced(MapCapability.Trace));
    }

    [Fact]
    public void TheSetting_IsAdvancedAtFirst_AndTheModelSaysWhenItChanges()
    {
        var settings = new MapSettings();

        Assert.False(settings.IsSimpleMode);

        var model = new MapSettingsModel(settings);

        var changed = new List<string?>();

        model.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        model.IsSimpleMode = true;

        Assert.True(settings.IsSimpleMode);
        Assert.Contains(nameof(MapSettingsModel.IsSimpleMode), changed);
    }

    [Fact]
    public void TheMap_FollowsTheSavedSetting_AndItsChange()
    {
        WpfTestHost.Run(() =>
        {
            var map = new TestMap();

            // before any settings: advanced
            Assert.True(map.Capabilities.Has(MapCapability.Trace));

            var raised = 0;

            map.Capabilities.PropertyChanged += (_, e) => { if (e.PropertyName == "Item[]") raised++; };

            map.InitializeSettings(null, null, new MapSettings { IsSimpleMode = true }, null);

            Assert.True(raised > 0);
            Assert.False(map.Capabilities.Has(MapCapability.Trace));
            Assert.False(map.Capabilities.Has(MapCapability.GeometryDetails));

            raised = 0;

            map.MapSettings.IsSimpleMode = false;

            Assert.Equal(1, raised);
            Assert.True(map.Capabilities.Has(MapCapability.Trace));
        });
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

            // the switch between the two interfaces: on is advanced
            map.InitializeSettings(null, null, new MapSettings(), null);
            Settle();

            var toggle = (System.Windows.Controls.Primitives.ToggleButton)sketchBar.FindName("advancedToolsToggle");
            var trace = (FrameworkElement)sketchBar.FindName("traceToggle");
            var advancedTools = new[] { "offset", "rotateShape", "copyShape", "partsTools" }.Select(n => (FrameworkElement)sketchBar.FindName(n)).ToList();
            var move = (FrameworkElement)sketchBar.FindName("moveShape");

            Assert.True(toggle.IsChecked);
            Assert.Equal(Visibility.Visible, trace.Visibility);
            Assert.All(advancedTools, t => Assert.Equal(Visibility.Visible, t.Visibility));

            toggle.IsChecked = false;
            Settle();

            Assert.True(map.MapSettings.IsSimpleMode);
            Assert.Equal(Visibility.Collapsed, button.Visibility);
            Assert.Equal(Visibility.Collapsed, trace.Visibility);
            Assert.All(advancedTools, t => Assert.Equal(Visibility.Collapsed, t.Visibility));
            Assert.Equal(Visibility.Visible, move.Visibility);

            map.MapSettings.IsSimpleMode = false;
            Settle();

            Assert.True(toggle.IsChecked);
            Assert.Equal(Visibility.Visible, button.Visibility);
            Assert.Equal(Visibility.Visible, trace.Visibility);
        });
    }
}
