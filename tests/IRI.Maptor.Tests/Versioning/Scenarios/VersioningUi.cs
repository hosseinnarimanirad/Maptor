using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using IRI.Maptor.Tests.Common;

namespace IRI.Maptor.Tests.Versioning.Scenarios;

/// <summary>
/// Runs a versioning scenario on a WPF thread and works the real views the way a person does, without
/// the mouse: a button is found in the window by the command it is bound to and pressed through its
/// automation peer (so a disabled or missing button fails the check), a check box or text box is found by
/// the property it is bound to and set on the control, so the value reaches the view model through the binding.
/// </summary>
internal static class VersioningUi
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(60);

    [ThreadStatic]
    private static List<Window>? _windows;

    /// <summary>Runs <paramref name="scenario"/> on an STA thread; awaits inside it come back to that thread.</summary>
    public static void Run(Func<Task> scenario)
    {
        WpfTestHost.Run(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

            _windows = new List<Window>();

            EnsureResources();

            var frame = new DispatcherFrame();

            Task task;

            try
            {
                task = scenario();
            }
            catch (Exception ex)
            {
                task = Task.FromException(ex);
            }

            task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);

            Dispatcher.PushFrame(frame);

            foreach (var window in _windows)
                window.Close();

            // let what the closed windows queued run before the thread ends
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

            task.GetAwaiter().GetResult();
        });
    }

    /// <summary>Shows a view in a window of its own, off the screen, and waits until it is laid out.</summary>
    public static async Task<Window> ShowAsync(FrameworkElement view, object viewModel)
    {
        view.DataContext = viewModel;

        var window = new Window
        {
            Content = view,
            Width = 1200,
            Height = 760,
            Left = -20000,
            Top = -20000,
            WindowStartupLocation = WindowStartupLocation.Manual,
            ShowInTaskbar = false,
            ShowActivated = false,
        };

        _windows!.Add(window);

        window.Show();

        await SettleAsync();

        return window;
    }

    /// <summary>Waits until the window is idle and none of <paramref name="busy"/> says it is still working.</summary>
    public static async Task SettleAsync(params Func<bool>[] busy)
    {
        var deadline = DateTime.UtcNow + _timeout;
        var calm = 0;

        while (calm < 3)
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await Task.Delay(15);

            calm = busy.Any(b => b()) ? 0 : calm + 1;

            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("The versioning window did not become idle.");
        }
    }

    /// <summary>
    /// Presses the button bound to <paramref name="command"/> (and, for a row button, to that row as its
    /// parameter). Fails when the window has no such button, or it is disabled or hidden.
    /// </summary>
    public static async Task PressAsync(Window window, ICommand command, object? parameter, params Func<bool>[] busy)
    {
        CommandManager.InvalidateRequerySuggested();

        await SettleAsync(busy);

        var buttons = Descendants<ButtonBase>(window)
            .Where(b => ReferenceEquals(b.Command, command) && (parameter is null || ReferenceEquals(b.CommandParameter, parameter)))
            .ToList();

        Assert.True(buttons.Count == 1, $"Expected one button for the command, found {buttons.Count}.");

        var button = buttons[0];

        Assert.True(button.IsVisible, "The button is not visible.");
        Assert.True(button.IsEnabled, "The button is disabled.");

        var peer = UIElementAutomationPeer.CreatePeerForElement(button);

        ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();

        await SettleAsync(busy);
    }

    /// <summary>True when the window shows an enabled button for <paramref name="command"/>.</summary>
    public static async Task<bool> CanPressAsync(Window window, ICommand command, object? parameter = null)
    {
        CommandManager.InvalidateRequerySuggested();

        await SettleAsync();

        return Descendants<ButtonBase>(window).Any(b =>
            ReferenceEquals(b.Command, command)
            && (parameter is null || ReferenceEquals(b.CommandParameter, parameter))
            && b.IsVisible && b.IsEnabled);
    }

    /// <summary>Ticks the check box bound to <paramref name="path"/> of <paramref name="dataContext"/>.</summary>
    public static async Task CheckAsync(Window window, object dataContext, string path, bool value = true)
    {
        var boxes = Descendants<ToggleButton>(window)
            .Where(c => ReferenceEquals(c.DataContext, dataContext) && BoundPath(c, ToggleButton.IsCheckedProperty) == path)
            .ToList();

        Assert.True(boxes.Count == 1, $"Expected one check box bound to {path}, found {boxes.Count}.");
        Assert.True(boxes[0].IsVisible && boxes[0].IsEnabled, $"The check box bound to {path} cannot be used.");

        boxes[0].IsChecked = value;

        await SettleAsync();
    }

    /// <summary>Types into the text box bound to <paramref name="path"/> of <paramref name="dataContext"/>.</summary>
    public static async Task TypeAsync(Window window, object dataContext, string path, string text)
    {
        var boxes = Descendants<TextBox>(window)
            .Where(c => ReferenceEquals(c.DataContext, dataContext) && BoundPath(c, TextBox.TextProperty) == path)
            .ToList();

        Assert.True(boxes.Count == 1, $"Expected one text box bound to {path}, found {boxes.Count}.");
        Assert.True(boxes[0].IsVisible && boxes[0].IsEnabled, $"The text box bound to {path} cannot be used.");

        boxes[0].Text = text;

        await SettleAsync();
    }

    /// <summary>The texts the window shows right now (for "the badge is on the screen" checks).</summary>
    public static List<string> VisibleTexts(Window window)
        => Descendants<TextBlock>(window).Where(t => t.IsVisible && !string.IsNullOrEmpty(t.Text)).Select(t => t.Text).ToList();

    public static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);

        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);

            if (child is T match)
                yield return match;

            foreach (var deeper in Descendants<T>(child))
                yield return deeper;
        }
    }

    private static string? BoundPath(DependencyObject control, DependencyProperty property)
        => BindingOperations.GetBinding(control, property)?.Path?.Path;

    /// <summary>The application-level resources the views expect from their host (fonts, MahApps, Maptor styles).</summary>
    private static void EnsureResources()
    {
        var cache = typeof(IRI.Maptor.Presentation.Wpf.Helpers.SharedResourceDictionary)
            .GetField("_cache", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .GetValue(null) as System.Collections.IDictionary;

        lock (cache!)
            cache.Clear();

        WpfTestHost.EnsureMahAppsResources();

        foreach (var source in new[]
                 {
                     "pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/Styles/Controls.All.xaml",
                     "pack://application:,,,/IRI.Maptor.Presentation.Wpf;component/Assets/IRI.Maptor.Fonts.xaml",
                 })
        {
            Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(source, UriKind.Absolute) });
        }
    }
}
