using System;
using System.Windows;

using MahApps.Metro.Controls;

using IRI.Maptor.Presentation.Core.Localization;
using IRI.Maptor.Presentation.Wpf.Topology;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// The guide of one topology rule (<see cref="TopologyRuleGuidePage"/>). One window at a time: it stays open beside
/// the app while the user works, and the next lamp changes what it shows. It closes on a language switch, because
/// its page was worded in the old language.
/// </summary>
public partial class TopologyRuleGuideWindow : MetroWindow
{
    private static TopologyRuleGuideWindow? _open;

    public TopologyRuleGuideWindow()
    {
        InitializeComponent();

        LocalizationManager.Instance.LanguageChanged += Localization_LanguageChanged;
    }

    /// <summary>Shows <paramref name="page"/> in the guide window, opening it (centred on <paramref name="owner"/>) when it is not open.</summary>
    public static void Show(TopologyRuleGuidePage page, Window? owner)
    {
        if (page is null)
            return;

        if (_open is null)
        {
            _open = new TopologyRuleGuideWindow();

            if (owner is not null && owner.IsVisible)
                _open.Owner = owner;
            else
                _open.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        _open.DataContext = page;
        _open.Title = page.Title;
        _open.summary.Visibility = string.IsNullOrEmpty(page.Summary) ? Visibility.Collapsed : Visibility.Visible;
        _open.scroll.ScrollToTop();

        if (!_open.IsVisible)
            _open.Show();

        if (_open.WindowState == WindowState.Minimized)
            _open.WindowState = WindowState.Normal;

        _open.Activate();
    }

    private void Localization_LanguageChanged() => Close();

    protected override void OnClosed(EventArgs e)
    {
        LocalizationManager.Instance.LanguageChanged -= Localization_LanguageChanged;

        if (ReferenceEquals(_open, this))
            _open = null;

        base.OnClosed(e);
    }
}
