using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;

using IRI.Maptor.Core.Spatial.Analysis;
using IRI.Maptor.Extensions;
using IRI.Maptor.Core.Topology.Rules;
using IRI.Maptor.Presentation.Core;
using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.Topology;

/// <summary>How one kind of a rule is reported: a severity, or not at all (D52).</summary>
public enum TopologyKindSetting
{
    Error = 0,
    Warning = 1,
    Info = 2,
    Hidden = 3,
}

/// <summary>One kind of a rule with its setting.</summary>
public sealed class TopologyKindRow : Notifier
{
    private readonly TopologyRuleRow _owner;

    internal TopologyKindRow(TopologyRuleRow owner, string kind, string text, TopologyKindSetting setting)
    {
        _owner = owner;
        Kind = kind;
        Text = text;
        _setting = setting;
    }

    public string Kind { get; }

    public string Text { get; }

    /// <summary>Built on each read, in the current language; options are equal by value.</summary>
    public static IReadOnlyList<TopologyFilterOption<TopologyKindSetting>> Options => new[]
    {
        new TopologyFilterOption<TopologyKindSetting>(TopologyKindSetting.Error, TopologyMessages.SeverityText(IssueSeverity.Error)),
        new TopologyFilterOption<TopologyKindSetting>(TopologyKindSetting.Warning, TopologyMessages.SeverityText(IssueSeverity.Warning)),
        new TopologyFilterOption<TopologyKindSetting>(TopologyKindSetting.Info, TopologyMessages.SeverityText(IssueSeverity.Info)),
        new TopologyFilterOption<TopologyKindSetting>(TopologyKindSetting.Hidden, TopologyMessages.Text("topology_rules_hidden") ?? "Hidden"),
    };

    /// <summary>The combo's items, in the language the row was built in (the rows are built again on a language switch).</summary>
    public IReadOnlyList<TopologyFilterOption<TopologyKindSetting>> SettingOptions { get; } = Options;

    private TopologyKindSetting _setting;

    public TopologyFilterOption<TopologyKindSetting> Setting
    {
        get => Options.First(o => o.Value == _setting);
        set
        {
            if (value is null || value.Value == _setting)
                return;

            _setting = value.Value;
            RaisePropertyChanged();
            _owner.KindChanged(Kind, _setting);
        }
    }
}

/// <summary>One numeric parameter of a rule (a distance, a count).</summary>
public sealed class TopologyParameterRow : Notifier
{
    private readonly TopologyRuleRow _owner;

    internal TopologyParameterRow(TopologyRuleRow owner, string name, double value)
    {
        _owner = owner;
        Name = name;
        Label = TopologyMessages.Text($"topology_parameter_{name}") ?? name;
        _text = value.ToString(CultureInfo.InvariantCulture);
    }

    public string Name { get; }

    public string Label { get; }

    private string _text;

    /// <summary>The value as typed; Latin or Persian digits, a point or a comma.</summary>
    public string Text
    {
        get => _text;
        set
        {
            _text = value ?? string.Empty;
            RaisePropertyChanged();

            var parsed = Parse(_text);

            IsValid = parsed is not null;

            if (parsed is not null)
                _owner.ParameterChanged(Name, parsed.Value);
        }
    }

    private bool _isValid = true;

    public bool IsValid
    {
        get => _isValid;
        private set
        {
            _isValid = value;
            RaisePropertyChanged();
        }
    }

    internal static double? Parse(string text)
    {
        var latin = new string(text.Trim().Select(c => c is >= '۰' and <= '۹' ? (char)('0' + (c - '۰')) : c is '٫' or ',' ? '.' : c).ToArray());

        return double.TryParse(latin, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value >= 0 ? value : null;
    }
}

/// <summary>One rule as the Rules panel shows it.</summary>
public sealed class TopologyRuleRow : Notifier
{
    private readonly TopologyRulesPanelViewModel _owner;

    internal TopologyRuleRow(TopologyRulesPanelViewModel owner, TopologyRule rule, ITopologyRuleType? ruleType, TopologyRuleSet ruleSet)
    {
        _owner = owner;
        Rule = rule;
        Title = TopologyMessages.RuleTitle(rule);
        LayersText = rule.LayerB is null
            ? TopologyMessages.LayerName(ruleSet, rule.LayerA)
            : $"{TopologyMessages.LayerName(ruleSet, rule.LayerA)} → {TopologyMessages.LayerName(ruleSet, rule.LayerB)}";
        SearchText = TopologyRulesPanelViewModel.ForSearch($"{Title} {LayersText} {rule.LayerA} {rule.LayerB}");

        foreach (var name in rule.Parameters.Names.OrderBy(n => n, StringComparer.Ordinal))
        {
            var text = rule.Parameters.GetText(name);

            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                Parameters.Add(new TopologyParameterRow(this, name, value));
        }

        // only the kinds that can occur on layer A's geometry type (no ring problems on a point layer)
        var layerA = ruleSet.FindLayer(rule.LayerA);
        var kinds = ruleType is null ? Array.Empty<string>() : layerA is null ? ruleType.Kinds : ruleType.KindsFor(layerA.GeometryType);

        foreach (var kind in kinds)
        {
            var setting = rule.IsHidden(kind)
                ? TopologyKindSetting.Hidden
                : (TopologyKindSetting)(2 - (int)rule.SeverityOf(kind, ruleType!.DefaultSeverityOf(kind)));

            // The value is not known here: "{0}" reads as "…".
            Kinds.Add(new TopologyKindRow(this, kind, TopologyMessages.KindText(rule, rule.RuleTypeId, kind).Replace("{0}", "…"), setting));
        }
    }

    public TopologyRule Rule { get; private set; }

    public string Title { get; }

    public string LayersText { get; }

    /// <summary>The title and layer names (shown and entity names) as the search compares them.</summary>
    internal string SearchText { get; }

    private bool _isExpanded;

    /// <summary>The settings (distances, kinds) are shown; a rule starts collapsed, as one line.</summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (value == _isExpanded)
                return;

            _isExpanded = value;
            RaisePropertyChanged();
            _owner.ExpandedChanged(Rule.Id, value);
        }
    }

    private bool _isShown = true;

    /// <summary>Matches the panel's search.</summary>
    public bool IsShown
    {
        get => _isShown;
        internal set
        {
            if (value == _isShown)
                return;

            _isShown = value;
            RaisePropertyChanged();
        }
    }

    /// <summary>Sets the starting state without telling the panel (it is the panel that remembers it).</summary>
    internal void Expand() => _isExpanded = true;

    public ObservableCollection<TopologyParameterRow> Parameters { get; } = new();

    public ObservableCollection<TopologyKindRow> Kinds { get; } = new();

    public bool IsEnabled
    {
        get => Rule.Enabled;
        set
        {
            if (value == Rule.Enabled)
                return;

            Update(Rule.WithEnabled(value));
            RaisePropertyChanged();
        }
    }

    /// <summary>Distances or kind settings differ from the app's (shown with a dot); being on is not a change.</summary>
    public bool IsChanged => !TopologyWorkspace.SameSettings(Rule, _owner.DefaultOf(Rule.Id));

    internal void ParameterChanged(string name, double value) => Update(Rule.WithParameters(Rule.Parameters.With(name, value)));

    internal void KindChanged(string kind, TopologyKindSetting setting)
        => Update(setting == TopologyKindSetting.Hidden
            ? Rule.WithHidden(kind, true)
            : Rule.WithSeverity(kind, (IssueSeverity)(2 - (int)setting)));

    private void Update(TopologyRule rule)
    {
        Rule = rule;
        _owner.RuleChanged(rule);
        RaisePropertyChanged(nameof(IsChanged));
    }
}

/// <summary>
/// The Rules panel (doc 05 §6): every rule of the app's set, what it reads, its distances and its kinds' settings. The
/// expert's changes last this session only (D50); Reset all returns to the app's values.
/// </summary>
public sealed class TopologyRulesPanelViewModel : Notifier
{
    private readonly TopologyWorkspace _workspace;

    public TopologyRulesPanelViewModel(TopologyWorkspace workspace)
    {
        _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));

        ResetAllCommand = new RelayCommand(_ =>
        {
            _workspace.ResetSettings();
            Load();
        }, _ => _workspace.CanReset);

        Load();

        // The rows hold their texts; build them again in the new language (from the session's rules, so changes stay).
        LocalizationManager.Instance.LanguageChanged += Load;
    }

    public string Header => TopologyMessages.Format("topology_rules_header", _workspace.RuleSet.Key, _workspace.RuleSet.Version);

    public ObservableCollection<TopologyRuleRow> Rules { get; } = new();

    /// <summary>The rules open in the panel, by id; kept when the rows are built again (language, Reset all).</summary>
    private readonly HashSet<string> _expanded = new(StringComparer.Ordinal);

    private string _search = string.Empty;

    /// <summary>
    /// Words to find in a rule's title or layer names (any order, each one must be there). Persian and Arabic forms of
    /// ی and ک are the same, case and zero-width non-joiners are ignored.
    /// </summary>
    public string Search
    {
        get => _search;
        set
        {
            _search = value ?? string.Empty;
            RaisePropertyChanged();
            ApplySearch();
        }
    }

    public bool IsSearching => Search.Trim().Length > 0;

    /// <summary>"3 of 41 rules", while searching.</summary>
    public string ShownText => TopologyMessages.Format("topology_rules_shown", Rules.Count(r => r.IsShown), Rules.Count);

    public bool HasNoMatch => IsSearching && Rules.Count > 0 && !Rules.Any(r => r.IsShown);

    private IEnumerable<TopologyRuleRow> ShownRules => Rules.Where(r => r.IsShown);

    /// <summary>Text as the search compares it.</summary>
    internal static string ForSearch(string? text)
        => (text ?? string.Empty).ArabicToFarsi().Replace("‌", " ").Replace("‎", string.Empty).ToLowerInvariant();

    private void ApplySearch()
    {
        var words = ForSearch(Search).Split(new[] { ' ', '	' }, StringSplitOptions.RemoveEmptyEntries);

        foreach (var row in Rules)
            row.IsShown = words.All(w => row.SearchText.Contains(w));

        RaisePropertyChanged(nameof(IsSearching));
        RaisePropertyChanged(nameof(ShownText));
        RaisePropertyChanged(nameof(HasNoMatch));
        RaisePropertyChanged(nameof(AreAllEnabled));
    }

    internal void ExpandedChanged(string ruleId, bool isExpanded)
    {
        if (isExpanded)
            _expanded.Add(ruleId);
        else
            _expanded.Remove(ruleId);
    }

    public bool HasSessionChanges => _workspace.HasSessionChanges;

    /// <summary>Settings that cannot be used (e.g. a search distance below the rule distance), one per line.</summary>
    public string Problems => string.Join(Environment.NewLine, _workspace.SettingsProblems);

    public bool HasProblems => _workspace.SettingsProblems.Count > 0;

    public ICommand ResetAllCommand { get; }

    /// <summary>
    /// True when every shown rule is on, false when none is, null when some are. Setting it turns every shown rule
    /// on or off (while searching, only the rules found); null (the mixed state) is only shown, never set.
    /// </summary>
    public bool? AreAllEnabled
    {
        get
        {
            var shown = ShownRules.ToList();

            if (shown.Count == 0)
                return false;

            var enabled = shown.Count(r => r.IsEnabled);

            return enabled == shown.Count ? true : enabled == 0 ? false : null;
        }
        set
        {
            if (value is null)
                return;

            foreach (var row in ShownRules.ToList())
                row.IsEnabled = value.Value;

            RaisePropertyChanged();
        }
    }

    internal TopologyRule? DefaultOf(string ruleId) => _workspace.DefaultRule(ruleId);

    internal void RuleChanged(TopologyRule rule)
    {
        _workspace.UpdateRule(rule);

        RaisePropertyChanged(nameof(AreAllEnabled));
        RaisePropertyChanged(nameof(HasSessionChanges));
        RaisePropertyChanged(nameof(Problems));
        RaisePropertyChanged(nameof(HasProblems));
        CommandManager.InvalidateRequerySuggested();
    }

    private void Load()
    {
        Rules.Clear();

        foreach (var rule in _workspace.RuleSet.Rules)
        {
            var row = new TopologyRuleRow(this, rule, _workspace.Catalog.Find(rule.RuleTypeId), _workspace.RuleSet);

            if (_expanded.Contains(rule.Id))
                row.Expand();

            Rules.Add(row);
        }

        ApplySearch();

        RaisePropertyChanged(nameof(Header));
        RaisePropertyChanged(nameof(AreAllEnabled));
        RaisePropertyChanged(nameof(HasSessionChanges));
        RaisePropertyChanged(nameof(Problems));
        RaisePropertyChanged(nameof(HasProblems));
    }
}
