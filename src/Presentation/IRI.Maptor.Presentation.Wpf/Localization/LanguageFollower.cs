using System;
using System.Windows;

using IRI.Maptor.Presentation.Core.Localization;

namespace IRI.Maptor.Presentation.Wpf.Localization;

/// <summary>
/// Tells a control that builds its own texts when the language changes. It listens only while the control is on screen,
/// as <see cref="LocalizationManager"/> outlives every control and would keep it alive.
/// </summary>
internal static class LanguageFollower
{
    /// <summary>Runs <paramref name="refresh"/> now, each time the control appears, and on each change of language meanwhile.</summary>
    public static void Follow(FrameworkElement control, Action refresh)
    {
        // the change may come from another thread than the control's
        void OnLanguageChanged()
        {
            if (control.CheckAccess())
                refresh();
            else
                control.Dispatcher.BeginInvoke(refresh);
        }

        control.Loaded += (_, _) =>
        {
            LocalizationManager.Instance.LanguageChanged -= OnLanguageChanged;
            LocalizationManager.Instance.LanguageChanged += OnLanguageChanged;

            refresh();
        };

        control.Unloaded += (_, _) => LocalizationManager.Instance.LanguageChanged -= OnLanguageChanged;

        refresh();
    }
}
