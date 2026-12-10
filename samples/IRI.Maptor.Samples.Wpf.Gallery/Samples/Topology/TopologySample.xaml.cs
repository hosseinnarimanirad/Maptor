using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using IRI.Maptor.Core.Topology.RuleTypes;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Data;
using IRI.Maptor.Presentation.Core.Models;
using IRI.Maptor.Presentation.Wpf;
using IRI.Maptor.Presentation.Wpf.Controls;
using IRI.Maptor.Presentation.Wpf.Layers;
using IRI.Maptor.Presentation.Wpf.Models;
using IRI.Maptor.Presentation.Wpf.Topology;
using IRI.Maptor.Presentation.Wpf.ViewModels;
using IRI.Maptor.Samples.Wpf.Gallery.Shell;

namespace IRI.Maptor.Samples.Wpf.Gallery.Samples.Topology;

/// <summary>
/// Topology on its own: a made-up water network with planted mistakes (<see cref="TopologyScene"/>), a rule set of
/// five rules, and Maptor's Rules, Check and Issues panels beside the map, hosted as an application hosts them. No
/// base map and no data file.
/// </summary>
public partial class TopologySample : UserControl
{
    private bool _initialized;

    private SceneFit? _sceneFit;

    private IReadOnlyList<VectorLayer> _layers = Array.Empty<VectorLayer>();

    private TopologyOverlay? _overlay;

    private TopologyCheckPanelViewModel? _check;

    public TopologySample()
    {
        InitializeComponent();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized)
            return; // Loaded fires again each time the gallery re-attaches this view

        _initialized = true;

        var presenter = new GalleryMapViewModel();

        presenter.InitializeSettings(
            ProxySettings.Default,
            // no base map: the scene is drawn on the frame's own colour, with nothing to download
            new BaseMapSettings { InitialBaseMap = BaseMapType.None },
            new MapSettings { InitialExtent = TopologyScene.Extent },
            GeneralSettings.Default);

        // Connects the MapViewer to the view model and wires the default dialogs to the owner window.
        await MapInitializationHelper.InitializeMapAsync(map, Window.GetWindow(this)!, presenter);

        DataContext = presenter;

        StartSession(presenter);

        presenter.AddLayer(LabelsLayer());

        _sceneFit = new SceneFit(map, presenter, TopologyScene.Extent);
    }

    /// <summary>
    /// The scene's layers with their mistakes, and a new topology session over them: one workspace that the three
    /// panels and the map overlay share, and the fixes that go to the layers as edits.
    /// </summary>
    private void StartSession(MapViewModelBase presenter)
    {
        _overlay?.Clear();

        foreach (var layer in _layers)
            presenter.ClearLayer(layer, remove: true, forceRemove: true);

        _layers = TopologyScene.CreateLayers();

        foreach (var layer in _layers)
            presenter.AddLayer(layer);

        // 1. the workspace: the rule set, the rule types it uses, and which map layer holds each layer of the rule set
        var workspace = new TopologyWorkspace(
            presenter,
            TopologyScene.CreateRuleSet(),
            StandardRuleTypes.CreateCatalog(),
            name => _layers.Where(layer => layer.LayerName == name).ToList());

        // 2. the issues on the map, and the fixes (by default they become edits of the map layers)
        _overlay = new TopologyOverlay(presenter) { IsShown = true };

        var fixes = new TopologyFixSession(workspace);

        // 3. one view model per panel; when a check ends, the Issues panel opens
        _check = new TopologyCheckPanelViewModel(workspace, () =>
        {
            issuesButton.IsEnabled = true;

            Open(issuesPanel);
        });

        ViewOf(rulesPanel).DataContext = new TopologyRulesPanelViewModel(workspace);
        ViewOf(checkPanel).DataContext = _check;
        ViewOf(issuesPanel).DataContext = new TopologyIssuesPanelViewModel(workspace, _overlay, fixes);

        overlayButton.Tag = true;
        issuesButton.IsEnabled = false;

        Open(null);
    }

    /// <summary>The view a panel holds. (A name cannot be given to it in XAML: it sits inside another control's content.)</summary>
    private static FrameworkElement ViewOf(MapSidePanel panel) => (FrameworkElement)panel.PanelContent;

    /// <summary>One panel beside the map at a time; null closes them all.</summary>
    private void Open(MapSidePanel? panel)
    {
        foreach (var other in new[] { rulesPanel, checkPanel, issuesPanel })
            other.IsOpen = ReferenceEquals(other, panel);

        // the layers are read again each time the Check panel opens
        if (ReferenceEquals(panel, checkPanel))
            _ = _check?.RefreshAsync();
    }

    private void Toggle(MapSidePanel panel) => Open(panel.IsOpen ? null : panel);

    private void OnRules(object sender, RoutedEventArgs e) => Toggle(rulesPanel);

    private void OnCheck(object sender, RoutedEventArgs e) => Toggle(checkPanel);

    private void OnIssues(object sender, RoutedEventArgs e) => Toggle(issuesPanel);

    private void OnShowOnMap(object sender, RoutedEventArgs e)
    {
        if (_overlay is null)
            return;

        _overlay.IsShown = !_overlay.IsShown;

        overlayButton.Tag = _overlay.IsShown;
    }

    /// <summary>Puts the mistakes back, forgets the last check and shows the whole scene.</summary>
    private void OnStartOver(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MapViewModelBase presenter)
            return;

        StartSession(presenter);

        _sceneFit?.Reset();
    }

    /// <summary>
    /// The layer names written on the map, so a rule ("Valves", "Mains") can be matched to what is drawn. They are WPF
    /// elements at map positions, not features: no rule reads them.
    /// </summary>
    private static SpecialPointLayer LabelsLayer()
    {
        var labels = TopologyScene.Labels
            .Select(label => new Locateable(label.Position, AnchorFunctionHandlers.CenterCenter)
            {
                Element = new TextBlock
                {
                    Text = label.Text,
                    FontSize = 12,
                    FontStyle = FontStyles.Italic,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(label.Color)),
                    IsHitTestVisible = false,

                    // the map places an element through a TransformGroup that starts with its scale; the built-in
                    // markers come with one, a plain element has to bring it
                    RenderTransform = new TransformGroup { Children = { new ScaleTransform(1, 1) } },
                },
            })
            .ToList();

        return new SpecialPointLayer("Labels", labels, opacity: 0.85, visibleRange: ScaleInterval.All, type: LayerType.Complex);
    }
}
