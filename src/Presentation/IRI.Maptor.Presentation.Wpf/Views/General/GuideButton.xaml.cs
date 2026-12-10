using System.Windows;
using System.Windows.Controls;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>
/// The graduation-cap button that opens a tool's guide page in a <see cref="GuideWindow"/>. Put one in the tool's
/// header (a <see cref="MapSidePanel"/> shows one by itself when its <see cref="MapSidePanel.GuideSource"/> is set).
/// </summary>
/// <remarks>
/// Two levels of help: an <see cref="InfoTip"/> (lightbulb) answers a short question
/// beside one input; the guide explains the whole tool. Use the guide only where a tool needs it (the analysis
/// panels), not on every view. Opening a window is a view concern, so this is code-behind, not a command.
/// </remarks>
public partial class GuideButton : UserControl
{
    public GuideButton()
    {
        InitializeComponent();
    }

    /// <summary>The guide's base path, e.g. <c>/MyApp;component/Guides/SpanAnalysis</c>; see <see cref="GuideWindow"/>.</summary>
    public string? Source
    {
        get => (string?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public static readonly DependencyProperty SourceProperty =
        DependencyProperty.Register(nameof(Source), typeof(string), typeof(GuideButton), new PropertyMetadata(null));

    /// <summary>The guide window's title, usually the tool's name. Bind it to a key: it is read again after a language switch.</summary>
    public string? Title
    {
        get => (string?)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(GuideButton), new PropertyMetadata(null));

    /// <summary>The section the guide opens on: the name of its heading in the page (see <see cref="GuideSections.IndexOf"/>). Empty: the top.</summary>
    public string? Section
    {
        get => (string?)GetValue(SectionProperty);
        set => SetValue(SectionProperty, value);
    }

    public static readonly DependencyProperty SectionProperty =
        DependencyProperty.Register(nameof(Section), typeof(string), typeof(GuideButton), new PropertyMetadata(null));

    /// <summary>
    /// The small lamp instead of the cap: for a button beside one part of a tool (a card, a group of settings) that
    /// opens the guide on that part's <see cref="Section"/>. The cap stays the tool's one way into the whole guide.
    /// </summary>
    public bool IsLamp
    {
        get => (bool)GetValue(IsLampProperty);
        set => SetValue(IsLampProperty, value);
    }

    public static readonly DependencyProperty IsLampProperty =
        DependencyProperty.Register(nameof(IsLamp), typeof(bool), typeof(GuideButton),
            new PropertyMetadata(false, (d, e) => ((GuideButton)d).button.Style = (Style)((GuideButton)d).Resources[(bool)e.NewValue ? "LampButton" : "CapButton"]));

    /// <summary>
    /// A short text for the tooltip instead of "Help": the one-line answer, for which nobody has to open the guide.
    /// </summary>
    public string? Hint
    {
        get => (string?)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    public static readonly DependencyProperty HintProperty =
        DependencyProperty.Register(nameof(Hint), typeof(string), typeof(GuideButton),
            new PropertyMetadata(null, (d, e) =>
            {
                // a local value while there is a hint; cleared, the "Help" binding of the markup comes back
                var button = ((GuideButton)d).button;

                if (string.IsNullOrWhiteSpace(e.NewValue as string))
                    button.ClearValue(ToolTipProperty);
                else
                    button.ToolTip = new ToolTip { Content = new TextBlock { Text = (string)e.NewValue, TextWrapping = TextWrapping.Wrap, MaxWidth = 320 } };
            }));

    private void Button_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Source))
            return;

        GuideWindow.Open(Source, () => Title, Window.GetWindow(this), Section);
    }
}
