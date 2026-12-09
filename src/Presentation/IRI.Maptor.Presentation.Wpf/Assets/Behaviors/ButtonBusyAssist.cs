using System.Windows;

namespace IRI.Maptor.Presentation.Wpf.Behaviors;

/// <summary>
/// Busy state of a primary button (<c>IRI.Maptor.Styles.Button.Primary</c> and the styles based on it):
/// while <see cref="IsBusyProperty"/> is true the button shows a spinner and <see cref="BusyContentProperty"/>
/// (e.g. "Signing in…") instead of its content, keeps its accent fill and ignores the mouse.
/// <para>
/// The button is deliberately not disabled: a disabled primary button turns grey, which reads as "nothing is
/// happening". The command behind it must therefore ignore a second run itself (Enter still reaches it).
/// </para>
/// </summary>
public static class ButtonBusyAssist
{
    public static readonly DependencyProperty IsBusyProperty =
        DependencyProperty.RegisterAttached("IsBusy", typeof(bool), typeof(ButtonBusyAssist), new PropertyMetadata(false));

    public static bool GetIsBusy(DependencyObject element) => (bool)element.GetValue(IsBusyProperty);

    public static void SetIsBusy(DependencyObject element, bool value) => element.SetValue(IsBusyProperty, value);


    public static readonly DependencyProperty BusyContentProperty =
        DependencyProperty.RegisterAttached("BusyContent", typeof(object), typeof(ButtonBusyAssist), new PropertyMetadata(null));

    public static object GetBusyContent(DependencyObject element) => element.GetValue(BusyContentProperty);

    public static void SetBusyContent(DependencyObject element, object value) => element.SetValue(BusyContentProperty, value);
}
