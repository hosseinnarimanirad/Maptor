using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Helpers;
using IRI.Maptor.Core.Ogc.SLD;
using IRI.Maptor.Core.Common.Primitives;

namespace IRI.Maptor.Presentation.Wpf.ViewModels.Symbology;

public class SldEditorViewModel : Notifier
{
    public Action? RequestCloseAction;

    public Action<SldEditorViewModel>? RequestApplyAction;

    // (message, title) — wired by the hosting window; the view model raises
    // these instead of talking to MessageBox so it stays view-free and testable.
    public Action<string, string>? RequestShowWarning;

    public Action<string, string>? RequestShowError;

    /// <summary>
    /// Restores the layer's default symbology and re-seeds the editor from it. Wired by
    /// hosts whose layer carries a captured default (see <see cref="ShowResetOption"/>).
    /// </summary>
    public Action? RequestResetToDefaultAction;

    private bool _showResetOption;

    /// <summary>Shows the reset toolbar button when the host wired <see cref="RequestResetToDefaultAction"/>.</summary>
    public bool ShowResetOption
    {
        get => _showResetOption;
        set
        {
            _showResetOption = value;
            RaisePropertyChanged();
        }
    }

    private string _layerName;
    public string LayerName
    {
        get => _layerName;
        set
        {
            _layerName = value;
            RaisePropertyChanged();
            OnDocumentChanged();
        }
    }

    private string _styleName;
    public string StyleName
    {
        get => _styleName;
        set
        {
            _styleName = value;
            RaisePropertyChanged();
            OnDocumentChanged();
        }
    }

    private string _styleTitle;
    public string StyleTitle
    {
        get => _styleTitle;
        set
        {
            _styleTitle = value;
            RaisePropertyChanged();
            OnDocumentChanged();
        }
    }

    private string _styleAbstract;
    public string StyleAbstract
    {
        get => _styleAbstract;
        set
        {
            _styleAbstract = value;
            RaisePropertyChanged();
            OnDocumentChanged();
        }
    }

    /// <summary>
    /// Attribute field names of the layer being styled; offered as suggestions in the
    /// filter/label property pickers. Empty when the editor is opened without layer context.
    /// </summary>
    public ObservableCollection<string> FieldNames { get; } = new ObservableCollection<string>();

    /// <summary>
    /// The layer's fields with their types and domains, for generating rules from a field's values; empty when the
    /// host gave names only (the generator is then not offered).
    /// </summary>
    public List<Field> Fields { get; } = new();

    /// <summary>The values present in the layer with their counts; null when the host has no data at hand.</summary>
    public Func<string, CancellationToken, Task<IReadOnlyList<SldValueCount>>>? ValuesProvider { get; set; }

    /// <summary>The data model's colours of a domain's values; null takes <see cref="DefaultDomainColorsProvider"/>.</summary>
    public Func<FieldDomain, CancellationToken, Task<IReadOnlyDictionary<string, string>?>>? DomainColorsProvider { get; set; }

    /// <summary>
    /// The application's source of domain colours (e.g. its server's data-model domains), set once at start-up;
    /// null when the application has none.
    /// </summary>
    public static Func<FieldDomain, CancellationToken, Task<IReadOnlyDictionary<string, string>?>>? DefaultDomainColorsProvider { get; set; }

    /// <summary>Shows the rule generator modally; true when rules were generated. Wired by the hosting window.</summary>
    public Func<SldRuleGeneratorViewModel, bool>? RequestShowRuleGenerator;

    private SpatialModelMode? _geometryType;
    /// <summary>Geometry type of the layer being styled; null when unknown.</summary>
    public SpatialModelMode? GeometryType
    {
        get => _geometryType;
        set
        {
            _geometryType = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(CanAddRasterSymbolizer));
            RaisePropertyChanged(nameof(CanAddPointSymbolizer));
            RaisePropertyChanged(nameof(CanAddLineSymbolizer));
            RaisePropertyChanged(nameof(CanAddPolygonSymbolizer));
            RaisePropertyChanged(nameof(CanAddTextSymbolizer));
        }
    }

    // The "Add" buttons offer what draws sensibly on the layer's geometry: markers on points, lines on
    // lines, fills and outlines on polygons, labels on any vector layer. Unknown geometry offers all of
    // them. Symbolizers already in the SLD are shown and edited whatever their kind.
    private bool IsVectorOrUnknown => GeometryType is null or SpatialModelMode.None or SpatialModelMode.Complex;

    public bool CanAddPointSymbolizer => IsVectorOrUnknown || GeometryType == SpatialModelMode.Point;

    public bool CanAddLineSymbolizer => IsVectorOrUnknown || GeometryType is SpatialModelMode.Polyline or SpatialModelMode.Polygon;

    public bool CanAddPolygonSymbolizer => IsVectorOrUnknown || GeometryType == SpatialModelMode.Polygon;

    public bool CanAddTextSymbolizer => GeometryType != SpatialModelMode.Raster;

    /// <summary>
    /// Raster symbolizers have no runtime renderer for vector layers (the parser skips
    /// them), so authoring one is only offered when the layer is raster or unknown.
    /// </summary>
    public bool CanAddRasterSymbolizer => GeometryType is null || GeometryType == SpatialModelMode.Raster;

    // Deep clone of the loaded document. Everything the editor cannot represent
    // (UserLayers, additional NamedLayers/UserStyles/FeatureTypeStyles, constraints)
    // is carried through ToStyledLayerDescriptor() unchanged instead of being dropped.
    private StyledLayerDescriptor? _sourceSld;

    // Position of the edited UserStyle in the primary NamedLayer of _sourceSld (-1: none yet). Kept as
    // an index, not a name, so renaming the style in the style panel still saves into the same style.
    private int _editedStyleIndex = -1;

    /// <summary>
    /// The style to edit when the SLD holds several (a layer's alternative symbologies): the layer's
    /// active style. Null, or a name the SLD does not have, edits the default style. The other styles
    /// round-trip unchanged. Set before <see cref="FromStyledLayerDescriptor"/>.
    /// </summary>
    public string? TargetStyleName { get; set; }

    private bool _hasPreservedContent;
    /// <summary>
    /// True when the loaded SLD contains parts beyond the first
    /// NamedLayer/UserStyle/FeatureTypeStyle; they round-trip unchanged but are not
    /// editable here, and the view shows a notice.
    /// </summary>
    public bool HasPreservedContent
    {
        get => _hasPreservedContent;
        private set
        {
            _hasPreservedContent = value;
            RaisePropertyChanged();
        }
    }

    public ObservableCollection<RuleViewModel> Rules { get; } = new ObservableCollection<RuleViewModel>();

    private RuleViewModel _selectedRule;
    public RuleViewModel SelectedRule
    {
        get => _selectedRule;
        set
        {
            _selectedRule = value;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(HasSelectedRule));
        }
    }

    public bool HasSelectedRule => SelectedRule is not null;

    public bool HasRules => Rules.Count > 0;

    /// <summary>"Rules: 3" under the layer name in the window's header.</summary>
    public string RulesCaption => string.Format(LocalizationManager.Instance["sldEditor_rules_count"], Rules.Count);

    private bool _isStylePanelOpen;

    /// <summary>The bottom panel with the style's name, title and abstract. Opening it closes the XML panel.</summary>
    public bool IsStylePanelOpen
    {
        get => _isStylePanelOpen;
        set
        {
            _isStylePanelOpen = value;
            RaisePropertyChanged();

            if (value && IsXmlPanelOpen)
                IsXmlPanelOpen = false;
        }
    }

    private bool _isXmlPanelOpen;

    /// <summary>The bottom panel with the SLD as XML, kept current while open. Opening it closes the style panel.</summary>
    public bool IsXmlPanelOpen
    {
        get => _isXmlPanelOpen;
        set
        {
            _isXmlPanelOpen = value;
            RaisePropertyChanged();

            if (value)
            {
                if (IsStylePanelOpen)
                    IsStylePanelOpen = false;

                RefreshPreview();
            }
        }
    }

    private string _xmlPreview;
    public string XmlPreview
    {
        get => _xmlPreview;
        set
        {
            _xmlPreview = value;
            RaisePropertyChanged();
        }
    }

    public ICommand AddRuleCommand { get; }

    /// <summary>One rule per value of a field (categorized symbology), from the generator dialog.</summary>
    public ICommand GenerateRulesCommand { get; }
    public ICommand DuplicateRuleCommand { get; }
    public ICommand RemoveRuleCommand { get; }
    public ICommand CopyXmlCommand { get; }

    /// <summary>Selects the rule passed as the parameter (the preview's legend rows).</summary>
    public ICommand SelectRuleCommand { get; }
    public ICommand MoveRuleUpCommand { get; }
    public ICommand MoveRuleDownCommand { get; }
    public ICommand ImportSldCommand { get; }
    public ICommand ExportSldCommand { get; }
    public ICommand RefreshPreviewCommand { get; }
    public ICommand OkCommand { get; }
    public ICommand ApplyCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand ResetToDefaultCommand { get; }

    /// <summary>Where the live map stands now; empty when the editor was opened without a map.</summary>
    public MapScaleReadout MapScale { get; } = new MapScaleReadout();

    /// <summary>Makes the map's current scale the selected rule's zoomed-in limit (the map as it is stays inside).</summary>
    public ICommand UseMapScaleAsMinCommand { get; }

    /// <summary>Makes the map's current scale the selected rule's zoomed-out limit (the map as it is stays inside).</summary>
    public ICommand UseMapScaleAsMaxCommand { get; }

    public SldEditorViewModel()
    {
        UseMapScaleAsMinCommand = new RelayCommand(
            _ => SelectedRule.MinScale = Math.Floor(MapScale.ScaleDenominator.Value),
            _ => SelectedRule != null && MapScale.HasValue);
        UseMapScaleAsMaxCommand = new RelayCommand(
            _ => SelectedRule.MaxScale = Math.Ceiling(MapScale.ScaleDenominator.Value),
            _ => SelectedRule != null && MapScale.HasValue);

        AddRuleCommand = new RelayCommand(_ => AddRule());
        GenerateRulesCommand = new RelayCommand(_ => GenerateRules(), _ => Fields.Any(SldRuleGeneratorViewModel.IsCategorizable) && RequestShowRuleGenerator is not null);
        DuplicateRuleCommand = new RelayCommand(_ => DuplicateRule(), _ => SelectedRule != null);
        CopyXmlCommand = new RelayCommand(_ => CopyXml());
        SelectRuleCommand = new RelayCommand(p => { if (p is RuleViewModel rule) SelectedRule = rule; });
        RemoveRuleCommand = new RelayCommand(_ => RemoveRule(), _ => SelectedRule != null);
        MoveRuleUpCommand = new RelayCommand(_ => MoveRuleUp(), _ => SelectedRule != null && Rules.IndexOf(SelectedRule) > 0);
        MoveRuleDownCommand = new RelayCommand(_ => MoveRuleDown(), _ => SelectedRule != null && Rules.IndexOf(SelectedRule) < Rules.Count - 1);
        ImportSldCommand = new RelayCommand(_ => ImportSld());
        ExportSldCommand = new RelayCommand(_ => ExportSld());
        RefreshPreviewCommand = new RelayCommand(_ => RefreshPreview());
        OkCommand = new RelayCommand(_ =>
        {
            RequestApplyAction?.Invoke(this);
            RequestCloseAction?.Invoke();
        });
        ApplyCommand = new RelayCommand(_ => RequestApplyAction?.Invoke(this));
        CancelCommand = new RelayCommand(_ => RequestCloseAction?.Invoke());
        ResetToDefaultCommand = new RelayCommand(_ => RequestResetToDefaultAction?.Invoke());

        Rules.CollectionChanged += OnRulesCollectionChanged;

        // Initialize with default values
        LayerName = "NewLayer";
        StyleName = "default";
        StyleTitle = "Default Style";
    }

    #region Change tracking (XML panel)

    private const int XmlRefreshDebounceMilliseconds = 400;

    private readonly System.Collections.Generic.List<RuleViewModel> _observedRules = new();
    private DispatcherTimer? _xmlRefreshTimer;

    private void OnRulesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // a Reset (Rules.Clear on import) carries no OldItems, so track subscriptions ourselves
        foreach (var rule in _observedRules)
            rule.Changed -= OnRuleChanged;

        _observedRules.Clear();

        foreach (var rule in Rules)
        {
            rule.Changed += OnRuleChanged;
            _observedRules.Add(rule);
        }

        RaisePropertyChanged(nameof(HasRules));
        RaisePropertyChanged(nameof(RulesCaption));
        OnDocumentChanged();
    }

    private void OnRuleChanged(object? sender, EventArgs e) => OnDocumentChanged();

    // Refreshing the XML on every keystroke would serialize the whole document each time; a short
    // debounce keeps the panel current without that cost, and nothing runs while the panel is closed.
    private void OnDocumentChanged()
    {
        if (!IsXmlPanelOpen || Application.Current is null)
            return;

        if (_xmlRefreshTimer is null)
        {
            _xmlRefreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(XmlRefreshDebounceMilliseconds) };
            _xmlRefreshTimer.Tick += (_, _) =>
            {
                _xmlRefreshTimer.Stop();
                RefreshPreview();
            };
        }

        _xmlRefreshTimer.Stop();
        _xmlRefreshTimer.Start();
    }

    #endregion

    /// <summary>
    /// Creates an editor seeded with a layer's current SLD and context. The layer name
    /// falls back to <paramref name="layerName"/> when the SLD carries none, and the
    /// first rule is pre-selected so the editor never opens on a disabled detail pane.
    /// </summary>
    public static SldEditorViewModel Create(string? layerName, StyledLayerDescriptor? sld, IEnumerable<string>? fieldNames = null, SpatialModelMode? geometryType = null, IEnumerable<Field>? fields = null, string? styleName = null)
    {
        var result = new SldEditorViewModel() { GeometryType = geometryType, TargetStyleName = styleName };

        var fieldList = fields?.ToList() ?? new List<Field>();

        result.Fields.AddRange(fieldList);

        foreach (var fieldName in fieldNames ?? fieldList.Select(f => f.Name).Where(n => !string.IsNullOrWhiteSpace(n)))
        {
            result.FieldNames.Add(fieldName);
        }

        if (sld is not null)
        {
            result.FromStyledLayerDescriptor(sld);
            result.RefreshPreview();
        }

        var sldProvidedName = sld?.NamedLayers?.FirstOrDefault()?.Name;

        if (string.IsNullOrWhiteSpace(sldProvidedName) && !string.IsNullOrWhiteSpace(layerName))
        {
            result.LayerName = layerName;
        }

        result.SelectedRule = result.Rules.FirstOrDefault();

        return result;
    }

    private void AddRule()
    {
        var rule = new RuleViewModel
        {
            Name = $"Rule{Rules.Count + 1}",
            Title = string.Format(LocalizationManager.Instance["sldEditor_rule_newTitle"], Rules.Count + 1)
        };
        Rules.Add(rule);
        SelectedRule = rule;
    }

    private void GenerateRules()
    {
        var geometry = SldRuleGeneratorViewModel.ToGeometryKind(GeometryType);

        var generator = new SldRuleGeneratorViewModel(Fields, geometry, GetTemplate(geometry), ValuesProvider, DomainColorsProvider ?? DefaultDomainColorsProvider);

        if (RequestShowRuleGenerator?.Invoke(generator) != true || generator.Result is null)
            return;

        if (generator.ReplaceExisting)
            Rules.Clear();

        RuleViewModel? first = null;

        foreach (var rule in generator.Result)
        {
            // -1: the last FeatureTypeStyle (see ToStyledLayerDescriptor)
            var ruleVm = new RuleViewModel { SourceFeatureTypeStyleIndex = -1 };
            ruleVm.FromRule(rule);
            Rules.Add(ruleVm);
            first ??= ruleVm;
        }

        SelectedRule = first;
        RefreshPreview();
    }

    // the style to repeat per value: the selected rule's symbolizer of the layer's kind, else any rule's
    private Symbolizer? GetTemplate(SldGeometryKind? geometry)
    {
        bool Fits(Symbolizer s) => geometry switch
        {
            SldGeometryKind.Point => s is PointSymbolizer,
            SldGeometryKind.Line => s is LineSymbolizer,
            SldGeometryKind.Polygon => s is PolygonSymbolizer,
            _ => s is PointSymbolizer or LineSymbolizer or PolygonSymbolizer,
        };

        var candidates = (SelectedRule is null ? Enumerable.Empty<RuleViewModel>() : new[] { SelectedRule }).Concat(Rules);

        return candidates.SelectMany(r => r.ToRule().Symbolizers ?? new List<Symbolizer>()).FirstOrDefault(Fits);
    }

    private void DuplicateRule()
    {
        if (SelectedRule is null)
            return;

        var copy = SelectedRule.Clone();
        var suffix = LocalizationManager.Instance["sldEditor_rule_copySuffix"];

        copy.Name = string.IsNullOrWhiteSpace(SelectedRule.Name) ? null : $"{SelectedRule.Name}_copy";
        copy.Title = $"{SelectedRule.DisplayTitle} ({suffix})";

        Rules.Insert(Rules.IndexOf(SelectedRule) + 1, copy);
        SelectedRule = copy;
    }

    private void CopyXml()
    {
        RefreshPreview();

        try
        {
            Clipboard.SetText(XmlPreview ?? string.Empty);
        }
        catch (Exception ex)
        {
            // the clipboard can be held open by another process
            RequestShowError?.Invoke(ex.Message, LocalizationManager.Instance["sldEditor_xml_copy"]);
        }
    }

    private void RemoveRule()
    {
        if (SelectedRule != null)
        {
            var index = Rules.IndexOf(SelectedRule);
            Rules.Remove(SelectedRule);

            if (Rules.Count > 0)
            {
                SelectedRule = Rules[Math.Min(index, Rules.Count - 1)];
            }
        }
    }

    private void MoveRuleUp()
    {
        if (SelectedRule == null) return;

        var index = Rules.IndexOf(SelectedRule);
        if (index > 0)
        {
            Rules.Move(index, index - 1);
        }
    }

    private void MoveRuleDown()
    {
        if (SelectedRule == null) return;

        var index = Rules.IndexOf(SelectedRule);
        if (index < Rules.Count - 1)
        {
            Rules.Move(index, index + 1);
        }
    }

    public StyledLayerDescriptor ToStyledLayerDescriptor()
    {
        // Start from a clone of the loaded document so unedited parts survive; a fresh
        // clone per call keeps repeated Apply/OK/preview calls from aliasing each other.
        var sld = CloneSld(_sourceSld);

        if (sld is null)
            sld = new StyledLayerDescriptor();

        var namedLayer = sld.NamedLayers.FirstOrDefault();
        if (namedLayer is null)
        {
            namedLayer = new NamedLayer();
            sld.NamedLayers.Add(namedLayer);
        }
        namedLayer.Name = LayerName;

        // the style loaded for editing; the document's other styles stay as they were
        var userStyle = _editedStyleIndex >= 0 && _editedStyleIndex < namedLayer.UserStyles.Count
            ? namedLayer.UserStyles[_editedStyleIndex]
            : namedLayer.UserStyles.FirstOrDefault();
        if (userStyle is null)
        {
            userStyle = new UserStyle { IsDefault = true };
            namedLayer.UserStyles.Add(userStyle);
        }
        userStyle.Name = StyleName;
        userStyle.Title = StyleTitle;
        userStyle.Abstract = StyleAbstract;

        var featureTypeStyles = userStyle.FeatureTypeStyles;
        if (featureTypeStyles is null || featureTypeStyles.Count == 0)
        {
            featureTypeStyles = new List<FeatureTypeStyle> { new FeatureTypeStyle() };
            userStyle.FeatureTypeStyles = featureTypeStyles;
        }

        // Distribute the edited rules back into the FeatureTypeStyle each was loaded from,
        // keeping the document's compositing structure; rules created in the editor go to
        // the last FeatureTypeStyle (rendered topmost).
        foreach (var featureTypeStyle in featureTypeStyles)
            featureTypeStyle.Rules = new List<Rule>();

        foreach (var ruleVm in Rules)
        {
            var index = ruleVm.SourceFeatureTypeStyleIndex;

            if (index < 0 || index >= featureTypeStyles.Count)
                index = featureTypeStyles.Count - 1;

            featureTypeStyles[index].Rules.Add(ruleVm.ToRule());
        }

        // an SLD FeatureTypeStyle must carry at least one rule — drop the ones left empty
        // by rule deletion, but keep one (empty) style so the document stays well-formed
        userStyle.FeatureTypeStyles = featureTypeStyles.Where(f => f.Rules.Count > 0).ToList();

        if (userStyle.FeatureTypeStyles.Count == 0)
            userStyle.FeatureTypeStyles.Add(new FeatureTypeStyle());

        return sld;
    }

    public void FromStyledLayerDescriptor(StyledLayerDescriptor sld)
    {
        if (sld == null)
            return;

        _sourceSld = CloneSld(sld);

        _editedStyleIndex = -1;

        HasPreservedContent = CountPreservedParts(sld) > 0;

        Rules.Clear();

        var namedLayer = sld.NamedLayers.FirstOrDefault();
        if (namedLayer is null)
            return;

        LayerName = namedLayer.Name;

        _editedStyleIndex = IRI.Maptor.Extensions.SldStyleExtensions.FindStyleIndex(namedLayer.UserStyles, TargetStyleName);
        if (_editedStyleIndex < 0)
            return;

        var userStyle = namedLayer.UserStyles[_editedStyleIndex];

        StyleName = userStyle.Name;
        StyleTitle = userStyle.Title;
        StyleAbstract = userStyle.Abstract;

        // Surface the rules of EVERY FeatureTypeStyle of the primary style: GeoServer-authored
        // SLDs routinely hold one rule per FeatureTypeStyle, so editing only the first would
        // hide most of the layer's symbology. Each rule remembers its origin for save.
        for (var ftsIndex = 0; ftsIndex < (userStyle.FeatureTypeStyles?.Count ?? 0); ftsIndex++)
        {
            foreach (var rule in userStyle.FeatureTypeStyles![ftsIndex].Rules ?? Enumerable.Empty<Rule>())
            {
                var ruleVm = new RuleViewModel { SourceFeatureTypeStyleIndex = ftsIndex };
                ruleVm.FromRule(rule);
                Rules.Add(ruleVm);
            }
        }
    }

    // Serialize/parse round-trip as a deep clone — the same path every SLD takes anyway,
    // so anything that survives save/load survives the clone.
    private static StyledLayerDescriptor? CloneSld(StyledLayerDescriptor? sld)
        => sld is null ? null : SldHelper.Parse(SldHelper.Serialize(sld, indented: false));

    // Parts of the document the editor does not surface: everything beyond the first
    // NamedLayer → the edited UserStyle (whose FeatureTypeStyles are ALL editable).
    private static int CountPreservedParts(StyledLayerDescriptor sld)
    {
        var count = sld.UserLayers?.Count ?? 0;

        count += Math.Max(0, (sld.NamedLayers?.Count ?? 0) - 1);

        var primaryLayer = sld.NamedLayers?.FirstOrDefault();
        if (primaryLayer is null)
            return count;

        count += primaryLayer.NamedStyles?.Count ?? 0;
        count += Math.Max(0, (primaryLayer.UserStyles?.Count ?? 0) - 1);

        return count;
    }

    public void RefreshPreview()
    {
        XmlPreview = SldHelper.Serialize(ToStyledLayerDescriptor()) ?? string.Empty;
    }

    private void ImportSld()
    {
        var title = LocalizationManager.Instance["sldEditor_common_importTooltip"];

        var dialog = new OpenFileDialog
        {
            Filter = "SLD files (*.sld;*.xml)|*.sld;*.xml|All files (*.*)|*.*",
            Title = title
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            if (!SldHelper.TryParse(File.ReadAllText(dialog.FileName), out var sld, out var error))
            {
                RequestShowWarning?.Invoke($"{LocalizationManager.Instance["sldEditor_message_invalidSldFile"]} {error}", title);
                return;
            }

            FromStyledLayerDescriptor(sld);
            RefreshPreview();
        }
        catch (Exception ex)
        {
            RequestShowError?.Invoke(string.Format(LocalizationManager.Instance["sldEditor_message_importError"], ex.Message), title);
        }
    }

    private void ExportSld()
    {
        var title = LocalizationManager.Instance["sldEditor_common_exportTooltip"];

        var dialog = new SaveFileDialog
        {
            Filter = "SLD files (*.sld)|*.sld|XML files (*.xml)|*.xml|All files (*.*)|*.*",
            Title = title,
            FileName = string.IsNullOrWhiteSpace(StyleName) ? "style.sld" : $"{StyleName}.sld"
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            SldHelper.Save(dialog.FileName, ToStyledLayerDescriptor());
            RefreshPreview();
        }
        catch (Exception ex)
        {
            RequestShowError?.Invoke(string.Format(LocalizationManager.Instance["sldEditor_message_exportError"], ex.Message), title);
        }
    }
}

