using System.Windows;
using System.Windows.Controls;

using IRI.Maptor.Presentation.Wpf.Topology;

namespace IRI.Maptor.Presentation.Wpf.Controls;

/// <summary>A Topology side panel; all state is in its view model (see the XAML header).</summary>
public partial class TopologyRulesPanelView : UserControl
{
    public TopologyRulesPanelView()
    {
        InitializeComponent();
    }

    /// <summary>The lamp beside a rule (on its header, or on its row where the row names the rule): opens the rule's guide.</summary>
    private void GuideLamp_Click(object sender, RoutedEventArgs e)
    {
        var page = (sender as FrameworkElement)?.DataContext switch
        {
            TopologyRuleGroup group => TopologyRuleGuide.For(group.Rows),
            TopologyRuleRow row => TopologyRuleGuide.For(new[] { row }),
            _ => null,
        };

        if (page is not null)
            TopologyRuleGuideWindow.Show(page, Window.GetWindow(this));
    }
}